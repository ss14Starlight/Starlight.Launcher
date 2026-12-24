using Microsoft.AspNetCore.Components;
using Robust.Launcher.Api.Api;
using Robust.Launcher.Api.Utility;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Components.Pages;
using Starlight.Launcher.UI.Localization;

namespace Starlight.Launcher.UI.Components.Atoms.Auth;

public partial class ForgotPasswordView : LocalizedComponentBase
{
    [Parameter, EditorRequired] public Action<Mode>? OnModeSwitch { get; set; }

    [Inject] private AuthApi _authApi { get; set; } = default!;
    [Inject] private IBridge _bridge { get; set; } = default!;

    private bool _busy;
    private string _email = "";
    private string? _error;
    private bool _success;

    private async Task DoForgotPassword()
    {
        _error = null;

        if ((await _bridge.GetSettingsAsync()).SelectedAuthServer is not { } authServer)
        {
            _error = L["auth-menu-no-server-error"];
            return;
        }

        if (string.IsNullOrWhiteSpace(_email) || !_email.Contains('@'))
        {
            _error = L["auth-menu-forgot-notvalid-email-error"];
            return;
        }

        _busy = true;
        await InvokeAsync(StateHasChanged);
        try
        {
            var errors = await _authApi.ForgotPasswordAsync(_email, OfficialMirrors.For(authServer));
            if (errors == null)
                _success = true;
            else
                _error = L.AuthErrors(errors);
        }
        finally
        {
            _busy = false;
            await InvokeAsync(StateHasChanged);
        }
    }
}
