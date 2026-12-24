using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Settings;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Atoms.Settings;

public partial class ProxyOption : LocalizedComponentBase
{
    [Inject] private IBridge _bridge { get; set; } = default!;
    [Inject] private ISnackbar _snackbar { get; set; } = default!;

    private ProxyMode _mode;
    private string _address = "";
    private string _username = "";
    private string _password = "";
    private bool _addressInvalid;
    private bool _saving;

    protected override async Task OnInitializedAsync()
    {
        await base.OnInitializedAsync();

        var proxy = (await _bridge.GetSettingsAsync()).Proxy;
        _mode = proxy.Mode;
        _address = proxy.Address;
        _username = proxy.Username;
        _password = await _bridge.GetProxyPasswordAsync();
    }

    private async Task OnModeChanged(ProxyMode mode)
    {
        _mode = mode;
        if (mode != ProxyMode.Custom)
            await Task.Run(() => _bridge.UpdateSettings(s => s with { Proxy = s.Proxy with { Mode = mode } }));
    }

    private void OnAddressChanged(string address)
    {
        _address = address;
        _addressInvalid = false;
    }

    private async Task SaveAsync()
    {
        if (!ProxyAddress.TryParse(_address, out var address))
        {
            _addressInvalid = true;
            return;
        }

        if (address.Username.Length == 0)
            address = address with { Username = _username.Trim(), Password = _password };

        _saving = true;
        try
        {
            if (!await _bridge.SaveCustomProxyAsync(address))
            {
                _ = _snackbar.Add(L["settings-menu-proxy-save-failed"], Severity.Error);
                return;
            }
        }
        finally
        {
            _saving = false;
        }

        _address = address.Text;
        _username = address.Username;
        _password = address.Password;
        _ = _snackbar.Add(L["settings-menu-proxy-saved"], Severity.Success);
    }
}
