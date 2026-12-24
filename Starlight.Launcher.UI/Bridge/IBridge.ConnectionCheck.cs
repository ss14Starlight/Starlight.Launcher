using Starlight.Launcher.UI.Models.Diagnostics;

namespace Starlight.Launcher.UI.Bridge;

public partial interface IBridge
{
    /// <summary>
    /// Checks everything the launcher needs from the network, with the saved settings and proxy.
    /// </summary>
    Task<ConnectionReport> CheckConnectionAsync(CancellationToken cancel = default);
}
