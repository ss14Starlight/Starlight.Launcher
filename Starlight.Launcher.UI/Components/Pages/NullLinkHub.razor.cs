using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Native.Kit;
using Starlight.Launcher.UI.Components.Atoms.Dialogs;
using Starlight.Launcher.UI.Components.Atoms.ServerList;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Services;

namespace Starlight.Launcher.UI.Components.Pages;

public sealed partial class NullLinkHub : LocalizedComponentBase, IAsyncDisposable
{
    [Inject] private HttpClient _client { get; set; } = default!;
    [Inject] private IBridge _bridge { get; set; } = default!;
    [Inject] private IDialogService _dialog { get; set; } = default!;
    [Inject] private UiActivity _activity { get; set; } = default!;

    private List<ServerListItem>? _servers;
    private string? _error;
    private CancellationTokenSource? _cts;
    private DateTime _lastUpdated;
    private bool _isRefreshing;

    private static readonly TimeSpan _refreshInterval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _requestTimeout = TimeSpan.FromSeconds(15);

    private IReadOnlySet<string> _favoriteAddresses =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    private bool _hideAdult = true;

    private IEnumerable<ServerListItem> _visibleServers
        => _servers is null ? [] : _hideAdult ? _servers.Where(s => !s.IsAdultOnly) : _servers;

    private void ToggleHideAdult()
    {
        _hideAdult = !_hideAdult;
        var hide = _hideAdult;
        _bridge.UpdateSettings(s => s with { HubHideAdult = hide });
    }

    protected override async Task OnInitializedAsync()
    {
        _cts = new CancellationTokenSource();
        _hideAdult = _bridge.GetSettings().HubHideAdult;
        _favoriteAddresses = _bridge.GetFavoriteAddressesSnapshot();
        _bridge.FavoritesChanged += OnFavoritesChanged;

        await LoadAsync(_cts.Token);
        _ = PollLoopAsync(_cts.Token);
    }

    private async Task PollLoopAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(_refreshInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(token))
            {
                await _activity.WaitUntilActiveAsync(token);
                await LoadAsync(token);
                await InvokeAsync(StateHasChanged);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task RefreshAsync()
    {
        if (_cts is null)
            return;

        _isRefreshing = true;
        await LoadAsync(_cts.Token);
        _isRefreshing = false;
    }

    private async Task LoadAsync(CancellationToken token)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(_requestTimeout);

            var baseUrl = _bridge.GetSettings().StarlightAPIUrl;
            var url = new Uri(new Uri(baseUrl), "api/servers");

            var result = await _client.GetFromJsonAsync<List<ServerListItem>>(url, timeout.Token);

            _servers = result ?? [];
            _lastUpdated = DateTime.UtcNow;
            _error = null;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (OperationCanceledException)
        {
            _error = L["hub-menu-timeout"];
        }
        catch (Exception ex)
        {
            _error = ex.Message;
        }
    }

    private async Task Connect(ServerListItem server)
    {
        if (!await ServerQueueDialog.ConfirmConnectAsync(_dialog, _bridge, server.ConnectionString, ServerMarkup.Strip(server.Title)))
            return;

        var parameters = new DialogParameters<ConnectingDialog>
        {
            { x => x.Address, server.ConnectionString },
            { x => x.Title, ServerMarkup.Strip(server.Title) },
        };

        var options = new DialogOptions
        {
            BackdropClick = false,
            CloseOnEscapeKey = false,
            CloseButton = false,
            MaxWidth = MaxWidth.ExtraSmall,
            FullWidth = true
        };

        _ = await _dialog.ShowAsync<ConnectingDialog>("Connecting", parameters, options);
    }

    private bool IsFavorite(ServerListItem server)
        => _favoriteAddresses.Contains(server.ConnectionString);

    private async Task ToggleFavorite(ServerListItem server)
    {
        var favorites = _bridge.GetFavorites();
        var alreadyExist = favorites.FirstOrDefault(x => x.Address == server.ConnectionString);

        if (alreadyExist is null or default(FavoriteServer?))
        {
            favorites.Add(new FavoriteServer(ServerMarkup.Strip(server.Title), server.ConnectionString, ""));
            await _bridge.WriteFavoritesAsync(favorites);
        }
        else if (alreadyExist != null)
        {
            _ = favorites.Remove(alreadyExist);
            await _bridge.WriteFavoritesAsync(favorites);
        }
    }

    private async void OnFavoritesChanged()
    {
        try
        {
            await InvokeAsync(() =>
            {
                _favoriteAddresses = _bridge.GetFavoriteAddressesSnapshot();
                StateHasChanged();
            });
        }
        catch (ObjectDisposedException) { }
    }

    public async ValueTask DisposeAsync()
    {
        if (_cts is not null)
        {
            await _cts.CancelAsync();
            _cts.Dispose();
        }

        _bridge.FavoritesChanged -= OnFavoritesChanged;
    }
}

public sealed record ServerListItem
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string? Description { get; init; }
    public ServerType Type { get; init; }
    public bool IsAdultOnly { get; init; }
    public required string ConnectionString { get; init; }
    public ServerStatus? Status { get; init; }
    public int? Players { get; init; }
    public int? MaxPlayers { get; init; }
    public DateTime? CurrentStateStartedAt { get; init; }
}

public enum ServerStatus : byte
{
    Offline,
    Lobby,
    Round,
    RoundEnding,
}

public enum ServerType : byte
{
    NRP,
    LRP_minus,
    LRP,
    LRP_plus,
    MRP_minus,
    MRP,
    MRP_plus,
    HRP_minus,
    HRP,
    HRP_plus,
}
