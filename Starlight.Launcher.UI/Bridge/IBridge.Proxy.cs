using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.UI.Bridge;

public partial interface IBridge
{
    /// <summary>
    /// Saved proxy password, empty if there is none or it can't be decrypted.
    /// </summary>
    Task<string> GetProxyPasswordAsync();

    /// <summary>
    /// Saves the custom proxy and switches to it. Returns false if the password could not be encrypted.
    /// </summary>
    Task<bool> SaveCustomProxyAsync(ProxyAddress address);
}
