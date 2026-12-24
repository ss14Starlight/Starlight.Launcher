using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Services.Bridge;

public sealed partial class Bridge
{
    public Task<string> GetProxyPasswordAsync() => _proxy.GetPasswordAsync();

    public Task<bool> SaveCustomProxyAsync(ProxyAddress address) => _proxy.SaveCustomAsync(address);
}
