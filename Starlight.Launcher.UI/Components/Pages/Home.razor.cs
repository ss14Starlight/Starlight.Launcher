using Microsoft.AspNetCore.Components;
using Robust.Launcher.Api.Models.ServerStatus;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Components.Atoms.Dialogs;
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

    private List<ServerStatusData> _favoriteServers { get; set; } = null!;

    private Dictionary<string, string> _customNames = [];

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
        foreach (var server in _favoriteServers ?? Enumerable.Empty<ServerStatusData>())
            server.Changed -= OnServerDataChanged;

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
            _reorder = new ListReorder(_panel, (address, index) => InvokeAsync(() => MoveItem(address, index)));
    }

    private void RefreshServers() => _statusCache.Refresh([.. _favoriteServers]);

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
        _customNames = servers
            .Where(x => !string.IsNullOrWhiteSpace(x.CustomName))
            .DistinctBy(x => x.Address)
            .ToDictionary(x => x.Address, x => x.CustomName!);

        foreach (var s in _favoriteServers ?? Enumerable.Empty<ServerStatusData>())
            s.Changed -= OnServerDataChanged;

        var settings = _bridge.GetSettings();

        var filteredServers = servers.Where(x => !settings.IgnoredServers.Any(s => s.Matches(x.Name, x.Address)));

        _favoriteServers = [.. filteredServers.Select(x =>
        {
            var data = _statusCache.GetStatusFor(x.Address, x.HubAddress);
            _ = _statusCache.TryInitialUpdateStatus(data);
            data.Changed += OnServerDataChanged;
            return data;
        })];
    }

    private void UpdateFavorites(List<ServerStatusData> servers)
    {
        foreach (var s in _favoriteServers ?? Enumerable.Empty<ServerStatusData>())
            s.Changed -= OnServerDataChanged;

        var settings = _bridge.GetSettings();

        var filteredServers = servers.Where(x => !settings.IgnoredServers.Any(s => s.Matches(x.Name, x.Address)));

        _favoriteServers = [.. filteredServers.Select(x =>
        {
            _ = _statusCache.TryInitialUpdateStatus(x);
            x.Changed += OnServerDataChanged;
            return x;
        })];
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

    private async Task HandleFavorite(ServerStatusData server)
    {
        var favorites = _bridge.GetFavorites();
        var alreadyExist = favorites.FirstOrDefault(x => x.Address == server.Address);

        if ((alreadyExist == null || alreadyExist == default) && server.HubAddress != null)
        {
            favorites.Add(new FavoriteServer(server.Name, server.Address, server.HubAddress));
            await _bridge.WriteFavoritesAsync(favorites);
        }
        else if (alreadyExist != null)
        {
            _ = favorites.Remove(alreadyExist);
            await _bridge.WriteFavoritesAsync(favorites);
        }
    }

    private Task EditFavorite(ServerStatusData server)
        => FavoriteEditDialog.ShowAsync(_dialogService, server.Address, server.Name);

    private async Task MoveItem(string address, int toIndex)
    {
        var from = _favoriteServers.FindIndex(x => x.Address == address);
        if (from < 0)
            return;

        var server = _favoriteServers[from];
        _favoriteServers.RemoveAt(from);
        _favoriteServers.Insert(Math.Clamp(toIndex, 0, _favoriteServers.Count), server);

        _renderedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        StateHasChanged();
        await _renderedTcs.Task;
        _renderedTcs = null;

        await SaveFavoritesOrder();
    }

    private async Task SaveFavoritesOrder()
    {
        var order = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < _favoriteServers.Count; i++)
            _ = order.TryAdd(_favoriteServers[i].Address, i);

        var favorites = _bridge.GetFavorites();

        var visible = new Queue<FavoriteServer>(favorites
            .Where(f => order.ContainsKey(f.Address))
            .OrderBy(f => order[f.Address]));

        var reordered = favorites
            .ConvertAll(f => order.ContainsKey(f.Address) ? visible.Dequeue() : f)
;

        if (reordered.SequenceEqual(favorites))
            return;

        await _bridge.WriteFavoritesAsync(reordered);
    }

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

        UpdateFavorites(_favoriteServers);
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
        if (favorites.Any(x => x.Address == address))
            return;

        favorites.Add(new FavoriteServer(address, address, ""));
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
