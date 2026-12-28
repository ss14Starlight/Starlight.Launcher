using Microsoft.AspNetCore.Components;
using Robust.Launcher.Api.Models.ServerStatus;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Components.Atoms.Dialogs;
using Starlight.Launcher.UI.Components.Atoms.ServerList;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Models.HubServerFetcher;
using Starlight.Launcher.UI.Models.Settings;
using Starlight.Launcher.UI.Native.Kit;
using Starlight.Launcher.UI.Native.Rendering;

namespace Starlight.Launcher.UI.Components.Pages;

public partial class Home : LocalizedComponentBase
{
    [Inject] private IBridge _bridge { get; set; } = default!;
    [Inject] private ServerStatusCache _statusCache { get; set; } = default!;
    [Inject] private IDialogService _dialogService { get; set; } = default!;

    /// <summary>
    /// Header of a category, or a server in it.
    /// </summary>
    private sealed record Row(ServerCategory Category, int Count, FavoriteServer? Server = null, ServerStatusData? Status = null)
    {
        // Server may be in several categories at once.
        public string Key { get; } = $"{Category.Name}\n{Server?.Address}";
    }

    private List<(FavoriteServer Server, ServerStatusData Status)> _servers = [];
    private List<ServerCategory> _categories = [];
    private List<Row> _rows = [];

    private readonly CancellationTokenSource _disposeCts = new();
    private int _rebuildScheduled;

    private ElementReference _panel;
    private ListReorder? _reorder;
    private TaskCompletionSource? _renderedTcs;
    private bool _reorderLocked;

    private bool _disposed;

    public override void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        base.Dispose();
        _bridge.FavoritesChanged -= HandleFavorites;
        _bridge.ServersChanged -= OnServersChanged;
        _bridge.StatusChanged -= OnStatusChanged;
        foreach (var (_, status) in _servers)
            status.Changed -= OnServerDataChanged;

        _disposeCts.Cancel();
        _disposeCts.Dispose();
        _reorder?.Dispose();
        _ = _renderedTcs?.TrySetResult();
        GC.SuppressFinalize(this);
    }

    protected override void OnAfterRender(bool firstRender)
    {
        _ = _renderedTcs?.TrySetResult();
        if (firstRender)
            _reorder = new ListReorder(_panel, (key, index) => InvokeAsync(() => MoveItem(key, index)));
    }

    private void RefreshServers() => _statusCache.Refresh([.. _servers.Select(x => x.Status)]);

    protected override async Task OnInitializedAsync()
    {
        _reorderLocked = _bridge.GetSettings().FavoritesReorderLocked;
        var favorites = await _bridge.GetFavoritesAsync();

        if (_disposed)
            return;

        UpdateFavorites(favorites);
        _bridge.FavoritesChanged += HandleFavorites;
        _bridge.ServersChanged += OnServersChanged;
        _bridge.StatusChanged += OnStatusChanged;
        await base.OnInitializedAsync();
    }

    private async void OnServersChanged()
    {
        if (Interlocked.CompareExchange(ref _rebuildScheduled, 1, 0) != 0)
            return;

        try
        {
            await Task.Delay(200, _disposeCts.Token);
            await InvokeAsync(() =>
            {
                _ = Interlocked.Exchange(ref _rebuildScheduled, 0);
                if (_disposed)
                    return;

                UpdateFavorites(_bridge.GetFavorites());
                StateHasChanged();
            });
        }
        catch (OperationCanceledException) { _ = Interlocked.Exchange(ref _rebuildScheduled, 0); }
        catch (ObjectDisposedException) { _ = Interlocked.Exchange(ref _rebuildScheduled, 0); }
    }

    private async void OnStatusChanged(RefreshListStatus _)
    {
        try { await InvokeAsync(StateHasChanged); }
        catch (ObjectDisposedException) { }
    }

    private void UpdateFavorites(List<FavoriteServer> servers)
    {
        foreach (var (_, status) in _servers)
            status.Changed -= OnServerDataChanged;

        var settings = _bridge.GetSettings();

        _servers = [.. servers
            .Where(x => !settings.IgnoredServers.Any(s => s.Matches(x.Name, x.Address)))
            .DistinctBy(x => x.Address, StringComparer.OrdinalIgnoreCase)
            .Select(x =>
            {
                var status = _statusCache.GetStatusFor(x.Address, x.HubAddress);
                _ = _statusCache.TryInitialUpdateStatus(status);
                status.Changed += OnServerDataChanged;
                return (x, status);
            })];

        _categories = CategoryEditor.Resolve(settings.ServerCategories, servers);
        _rows = [];
        foreach (var category in _categories)
        {
            var content = _servers.FindAll(x => CategoryEditor.IsIn(x.Server, category.Name));
            _rows.Add(new Row(category, content.Count));
            if (!category.Collapsed)
                _rows.AddRange(content.Select(x => new Row(category, content.Count, x.Server, x.Status)));
        }
    }

    private async void OnServerDataChanged()
    {
        try { await InvokeAsync(StateHasChanged); }
        catch (ObjectDisposedException) { }
    }

    private async void HandleFavorites()
    {
        try
        {
            await InvokeAsync(async () =>
            {
                var favorites = await _bridge.GetFavoritesAsync();
                if (_disposed)
                    return;

                UpdateFavorites(favorites);
                StateHasChanged();
            });
        }
        catch (ObjectDisposedException) { }
    }

    private Task EditFavorite(ServerStatusData server)
        => FavoriteEditDialog.ShowAsync(_dialogService, server.Address, server.Name);

    private async Task MoveItem(string key, int toIndex)
    {
        var from = _rows.FindIndex(x => x.Key == key);
        if (from < 0 || _rows[from].Server is not { } server)
            return;

        var row = _rows[from];
        List<Row> rows = [.. _rows];
        rows.RemoveAt(from);

        toIndex = Math.Clamp(toIndex, 1, rows.Count);
        var target = rows[toIndex - 1].Category;
        rows.Insert(toIndex, row with { Category = target });

        List<string> order = target.Collapsed
            ? [.. _servers.Where(x => CategoryEditor.IsIn(x.Server, target.Name)).Select(x => x.Server.Address).Append(server.Address)]
            : [.. rows
                .Where((x, i) => x.Category == target && x.Server is not null && (i == toIndex || x.Server.Address != server.Address))
                .Select(x => x.Server!.Address)];

        var favorites = _bridge.GetFavorites();
        CategoryEditor.Move(favorites, server.Address, row.Category.Name, target.Name, order);
        UpdateFavorites(favorites);

        _renderedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        StateHasChanged();
        await _renderedTcs.Task;
        _renderedTcs = null;

        await _bridge.WriteFavoritesAsync(favorites);
    }

    #region Categories

    private void UpdateCategories(Func<List<ServerCategory>, IEnumerable<ServerCategory>> update)
    {
        CategoryCommands.UpdateCategories(_bridge, update);
        UpdateFavorites(_bridge.GetFavorites());
    }

    private void ToggleCategory(ServerCategory category)
        => UpdateCategories(all => all.Select(x => x.Name == category.Name ? x with { Collapsed = !category.Collapsed } : x));

    private void MoveCategory(ServerCategory category, int offset)
        => UpdateCategories(all =>
        {
            var from = all.FindIndex(x => x.Name == category.Name);
            var to = from + offset;
            if (from >= 0 && to >= 0 && to < all.Count)
                (all[from], all[to]) = (all[to], all[from]);

            return all;
        });

    private Task CreateCategory() => CategoryCommands.CreateAsync(_dialogService, _bridge);

    private Task RenameCategory(ServerCategory category) => CategoryCommands.RenameAsync(_dialogService, _bridge, category.Name);

    private Task DeleteCategory(ServerCategory category) => CategoryCommands.DeleteAsync(_dialogService, _bridge, L, category.Name);

    #endregion Categories

    private void ToggleReorderLock()
    {
        _reorderLocked = !_reorderLocked;
        _bridge.UpdateSettings(s => s with { FavoritesReorderLocked = _reorderLocked });
    }

    private void HandleIgnore(ServerStatusData server)
    {
        var settings = _bridge.GetSettings();

        if (settings.IgnoredServers.Any(x => x.Matches(server.Name, server.Address)))
            return;

        _bridge.UpdateSettings(s => s with { IgnoredServers = [.. s.IgnoredServers, new IgnoredServer(server.Name, server.Address)] });

        UpdateFavorites(_bridge.GetFavorites());
    }

    private async Task OpenDirectConnect()
    {
        var dialog = await _dialogService.ShowAsync<DirectConnectDialog>(
            L["home-menu-dirrect-connect"]);
        var dialogResult = await dialog.Result;

        if (dialogResult?.Canceled != false)
            return;

        var result = (DirectConnectResult)dialogResult.Data!;

        if (result.AddToFavorites)
            await AddDirectFavorite(result.Address);

        if (!await ServerQueueDialog.ConfirmConnectAsync(_dialogService, _bridge, result.Address, null))
            return;

        await ShowConnecting(p =>
        {
            p.Add(x => x.Address, result.Address);
            p.Add(x => x.Title, null);
        });
    }

    private async Task LoadReplay()
    {
        var file = await _bridge.PickFileAsync();
        if (file is null)
            return;

        var parameters = new DialogParameters<ConnectingDialog>
        {
            { x => x.ContentBundle, file },
            { x => x.Title, file.FileName }
        };

        var options = new DialogOptions
        {
            BackdropClick = false,
            CloseOnEscapeKey = false,
            CloseButton = false,
            MaxWidth = MaxWidth.ExtraSmall,
            FullWidth = true
        };

        _ = await _dialogService.ShowAsync<ConnectingDialog>("Loading replay", parameters, options);
    }

    private async Task AddDirectFavorite(string address)
    {
        var favorites = _bridge.GetFavorites();
        if (favorites.Any(x => x.Address == address && CategoryEditor.IsIn(x, ServerCategory.Favorites)))
            return;

        CategoryEditor.Toggle(favorites, new FavoriteServer(address, address, ""), ServerCategory.Favorites);
        await _bridge.WriteFavoritesAsync(favorites);
    }

    private Task<IDialogReference> ShowConnecting(Action<DialogParameters<ConnectingDialog>> configure)
    {
        var parameters = new DialogParameters<ConnectingDialog>();
        configure(parameters);

        var options = new DialogOptions
        {
            CloseOnEscapeKey = false,
            BackdropClick = false,
            CloseButton = false,
        };

        return _dialogService.ShowAsync<ConnectingDialog>("Connecting", parameters, options);
    }
}
