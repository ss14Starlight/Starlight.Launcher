using Starlight.Launcher.UI.Native.Kit;
using Robust.Launcher.Api.Models.ServerStatus;
using Starlight.Launcher.UI.Components.Atoms.Dialogs;
using Starlight.Launcher.UI.Components.Pages;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Services;
using Starlight.Launcher.UI.Localization;
using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Models.DiscordRichPresence;
using Starlight.Launcher.UI.Models.Journal;
using Starlight.Launcher.UI.Models.Ratings;

namespace Starlight.Launcher.UI.Components.Atoms.ServerList;

public partial class ServerItem : LocalizedComponentBase, IDisposable
{
    [Inject] private IBridge _bridge { get; set; } = default!;
    [Inject] private ServerStatusCache _cache { get; set; } = default!;
    [Inject] private IDialogService _dialogService { get; set; } = default!;
    [Inject] private UiTicker _ticker { get; set; } = default!;
    [Parameter, EditorRequired] public ServerStatusData Data { get; set; } = default!;
    [Parameter] public EventCallback<ServerStatusData> OnIgnore { get; set; }
    [Parameter] public EventCallback<ServerStatusData> OnEdit { get; set; }
    [Parameter] public string? CustomName { get; set; }
    [Parameter] public bool Reorderable { get; set; }

    [Parameter] public ISet<string>? ExpandedServers { get; set; }

    private bool _expanded;
    private bool _inlineInfo;
    private ServerStatusData? _infoRequestedFor;
    private IPresenceScope? _viewingScope;

    private List<string>? _displayTags;

    private int? _rating;
    private ServerRating? _communityRating;
    private bool _watched;
    private bool _queued;
    private bool _hasProfile;
    private ServerActivity? _activity;

    protected override void OnParametersSet() => LoadData();

    private void LoadData()
    {
        _displayTags = Data.Tags?.Select(ParseTag)
            .Where(t => !string.IsNullOrEmpty(t))
            .Take(3)
            .ToList();
        LoadJournal();
    }

    private void LoadJournal()
    {
        _rating = _bridge.GetPersonalRating(Data.Address);
        _communityRating = _bridge.GetServerRating(Data.Address);
        _watched = _bridge.GetServerWatch(Data.Address) is not null;
        _queued = _bridge.GetServerQueueEntry(Data.Address) is not null;
        _hasProfile = _bridge.GetLaunchProfile(Data.Address) is not null;
        if (_expanded)
            _activity = _bridge.GetServerActivity(Data.Address);
    }

    private async void OnJournalChanged()
    {
        try
        {
            await InvokeAsync(() =>
            {
                LoadJournal();
                StateHasChanged();
            });
        }
        catch (ObjectDisposedException) { }
    }

    private List<(string Icon, string Text, string Title)> _infoChips
    {
        get
        {
            var chips = new List<(string, string, string)>();
            if (Data.Map is { } map)
                chips.Add((Icons.Material.Outlined.Map, map, L["servers-list-item-map"]));

            if (Data.Preset is { } preset)
                chips.Add((Icons.Material.Outlined.Casino, preset, L["servers-list-item-preset"]));

            if (Data.RoundId is { } round)
                chips.Add((Icons.Material.Outlined.Tag, round.ToString(), L["servers-list-item-round-id"]));

            if (Data.PanicBunker)
                chips.Add((Icons.Material.Outlined.Shield, L["servers-list-item-panic-bunker"], L["servers-list-item-panic-bunker-tooltip"]));

            return chips;
        }
    }

    private async Task OpenWatch()
    {
        var parameters = new DialogParameters<ServerWatchDialog>
        {
            { x => x.Address, Data.Address },
            { x => x.ServerName, Data.Name },
            { x => x.HubAddress, Data.HubAddress },
            { x => x.SoftMaxPlayers, Data.SoftMaxPlayerCount },
        };

        _ = await _dialogService.ShowAsync<ServerWatchDialog>(null, parameters, new DialogOptions
        {
            MaxWidth = MaxWidth.ExtraSmall,
            FullWidth = true,
            CloseOnEscapeKey = true,
        });
    }

    private Task OpenLaunchProfile() => LaunchProfileDialog.ShowAsync(_dialogService, Data.Address, Data.Name);

    private static string ParseTag(string tag)
    {
        if (tag.StartsWith("region:", StringComparison.OrdinalIgnoreCase))
            return Servers.ParseRegionTag(tag);

        if (tag.StartsWith("lang:", StringComparison.OrdinalIgnoreCase))
            return Servers.ParseLangTag(tag);

        if (tag.StartsWith("rp:", StringComparison.OrdinalIgnoreCase))
            return Servers.ParseRPTag(tag);

        return "";
    }

    protected override void OnInitialized()
    {
        _expanded = ExpandedServers?.Contains(Data.Address) ?? false;
        _inlineInfo = _bridge.GetSettings().ServerListShowRoundInfoCollapsed;
        Data.Changed += OnDataChanged;
        _ticker.Tick += OnTick;
        _bridge.ServerNotesChanged += OnJournalChanged;
        _bridge.ServerRatingsChanged += OnJournalChanged;
        _bridge.ServerWatchesChanged += OnJournalChanged;
        _bridge.ServerQueueChanged += OnJournalChanged;
        _bridge.LaunchProfilesChanged += OnJournalChanged;
    }

    private async void OnTick()
    {
        if (Data.RoundStartTime is null)
            return;

        try { await InvokeAsync(StateHasChanged); }
        catch (ObjectDisposedException) { }
    }

    protected override void OnAfterRender(bool firstRender)
    {
        base.OnAfterRender(firstRender);
        RequestInfo();
        if (firstRender)
            _ = _cache.TryInitialPing(Data);
    }

    private void RequestInfo()
    {
        if (Data.Status != ServerStatusCode.Online || Data.StatusInfo is ServerStatusInfoCode.Fetched or ServerStatusInfoCode.Error)
        {
            _infoRequestedFor = null;
            return;
        }

        if (Data.StatusInfo != ServerStatusInfoCode.NotFetched || _infoRequestedFor == Data || string.IsNullOrEmpty(Data.HubAddress))
            return;

        _infoRequestedFor = Data;
        _bridge.Request(Data);
    }

    private async void OnDataChanged()
    {
        try
        {
            await InvokeAsync(() =>
            {
                LoadData();
                StateHasChanged();
            });
        }
        catch (ObjectDisposedException) { }
    }

    private async Task HandleClick()
    {
        var needsFetch = Data.Status == ServerStatusCode.Online
            && (Data.StatusInfo is ServerStatusInfoCode.NotFetched or ServerStatusInfoCode.Error
                || (string.IsNullOrEmpty(Data.Description) && Data.StatusInfo == ServerStatusInfoCode.Fetched));

        if (needsFetch)
            _bridge.Request(Data);

        _expanded = !_expanded;

        if (_expanded)
            _ = ExpandedServers?.Add(Data.Address);
        else
            _ = ExpandedServers?.Remove(Data.Address);

        if (_expanded)
        {
            _activity = _bridge.GetServerActivity(Data.Address);
            _viewingScope?.Dispose();
            _viewingScope = _bridge.Presence.Activate(PresenceState.ViewingServer, new ServerPresence(Data.Name, Data.PlayerCount, Data.SoftMaxPlayerCount));
        }

        await Task.CompletedTask;
    }

    private void HandleBlur() => _viewingScope?.Dispose();

    private async Task HandleIgnore() => await OnIgnore.InvokeAsync(Data);

    private void OnInfoClick(string url)
        => _bridge.OpenBrowser(url);

    private async Task Play()
    {
        if (_bridge.GetActiveAccount() == null && _bridge.GetLaunchProfile(Data.Address)?.AccountId is null)
        {
            var noaccountParams = new DialogParameters<NoAccountDialog>
            {
                { x => x.Address, Data.Address },
                { x => x.Title, Data.Name }
            };

            var noaccountOptions = new DialogOptions
            {
                BackdropClick = false,
                CloseOnEscapeKey = false,
                CloseButton = false,
                MaxWidth = MaxWidth.ExtraSmall,
                FullWidth = true
            };

            _ = await _dialogService.ShowAsync<NoAccountDialog>(L["no-account-dialog-title"], noaccountParams, noaccountOptions);
        }
        else if (await ServerQueueDialog.ConfirmConnectAsync(_dialogService, _bridge, Data.Address, Data.Name))
        {
            var parameters = new DialogParameters<ConnectingDialog>
            {
                { x => x.Address, Data.Address },
                { x => x.Title, Data.Name }
            };

            var options = new DialogOptions
            {
                BackdropClick = false,
                CloseOnEscapeKey = false,
                CloseButton = false,
                MaxWidth = MaxWidth.ExtraSmall,
                FullWidth = true
            };

            _ = await _dialogService.ShowAsync<ConnectingDialog>("Connecting", parameters, options);
        }
    }

    private int? _pingMs => Data.Ping is { } p ? (int)Math.Round(p.TotalMilliseconds) : null;

    private string _pingClass => _pingMs switch
    {
        null => "server-card__ping--unknown",
        <= 100 => "server-card__ping--good",
        <= 250 => "server-card__ping--ok",
        _ => "server-card__ping--bad",
    };

    private string? _roundTime => RoundTime.Format(Data.RoundStartTime);

    private string? _roundStatusText => Data.RoundStatus switch
    {
        GameRoundStatus.InLobby => L["servers-list-item-round-lobby"],
        GameRoundStatus.InRound => L["servers-list-item-round-in-round"],
        _ => null,
    };

    private static string? ParseIcon(string? icon) => icon switch
    {
        null => null,
        "discord" => Icons.Custom.Brands.Discord,
        "telegram" => Icons.Custom.Brands.Telegram,
        "github" => Icons.Custom.Brands.GitHub,
        "web" => Icons.Material.Outlined.Web,
        "forum" => Icons.Material.Outlined.Forum,
        "wiki" => Icons.Material.Outlined.Book,
        _ => Icons.Material.Outlined.Link,
    };

    public override void Dispose()
    {
        base.Dispose();

        _ticker.Tick -= OnTick;
        Data.Changed -= OnDataChanged;
        _bridge.ServerNotesChanged -= OnJournalChanged;
        _bridge.ServerRatingsChanged -= OnJournalChanged;
        _bridge.ServerWatchesChanged -= OnJournalChanged;
        _bridge.ServerQueueChanged -= OnJournalChanged;
        _bridge.LaunchProfilesChanged -= OnJournalChanged;
        _viewingScope?.Dispose();
        GC.SuppressFinalize(this);
    }
}
