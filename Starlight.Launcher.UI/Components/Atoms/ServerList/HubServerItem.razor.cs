using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Components.Atoms.Dialogs;
using Starlight.Launcher.UI.Components.Pages;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Native.Kit;
using Starlight.Launcher.UI.Services;

namespace Starlight.Launcher.UI.Components.Atoms.ServerList;

public sealed partial class HubServerItem : LocalizedComponentBase
{
    [Inject] private IBridge _bridge { get; set; } = default!;
    [Inject] private IDialogService _dialogService { get; set; } = default!;
    [Inject] private UiTicker _ticker { get; set; } = default!;

    [Parameter, EditorRequired] public ServerListItem Server { get; set; } = default!;
    [Parameter] public bool IsInFavorites { get; set; }
    [Parameter] public EventCallback<ServerListItem> OnConnect { get; set; }
    [Parameter] public EventCallback<ServerListItem> OnFavorite { get; set; }

    private bool _expanded;
    private bool _hasProfile;

    private bool _offline => Server.Status == ServerStatus.Offline;

    private bool _hasDescription => !string.IsNullOrWhiteSpace(Server.Description);

    private string _statusText => Server.Status switch
    {
        ServerStatus.Lobby => L["servers-list-item-round-lobby"],
        ServerStatus.Round => L["servers-list-item-round-in-round"],
        ServerStatus.RoundEnding => L["hub-menu-server-status-ending"],
        ServerStatus.Offline => L["hub-menu-server-status-offline"],
        _ => L["hub-menu-server-status-unknown"],
    };

    protected override void OnInitialized()
    {
        base.OnInitialized();
        _ticker.Tick += OnTick;
        _bridge.LaunchProfilesChanged += OnLaunchProfilesChanged;
    }

    protected override void OnParametersSet()
    {
        _expanded &= _hasDescription;
        LoadProfile();
    }

    private void LoadProfile() => _hasProfile = _bridge.GetLaunchProfile(Server.ConnectionString) is not null;

    private async void OnLaunchProfilesChanged()
    {
        try
        {
            await InvokeAsync(() =>
            {
                LoadProfile();
                StateHasChanged();
            });
        }
        catch (ObjectDisposedException) { }
    }

    private Task OpenLaunchProfile()
        => LaunchProfileDialog.ShowAsync(_dialogService, Server.ConnectionString, ServerMarkup.Strip(Server.Title));

    private async void OnTick()
    {
        if (Server.CurrentStateStartedAt is null)
            return;

        try { await InvokeAsync(StateHasChanged); }
        catch (ObjectDisposedException) { }
    }

    private void Toggle() => _expanded = !_expanded && _hasDescription;

    private Task Connect() => OnConnect.InvokeAsync(Server);

    private Task ToggleFavorite() => OnFavorite.InvokeAsync(Server);

    private static string FormatType(ServerType type)
        => type.ToString().Replace("_minus", "-").Replace("_plus", "+");

    public override void Dispose()
    {
        base.Dispose();
        _ticker.Tick -= OnTick;
        _bridge.LaunchProfilesChanged -= OnLaunchProfilesChanged;
    }
}
