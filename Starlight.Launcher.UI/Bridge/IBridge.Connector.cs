using Starlight.Launcher.UI.Models.Connector;
using Starlight.Launcher.UI.Models.Helpers;

namespace Starlight.Launcher.UI.Bridge;

/// <summary>
/// Bridged parts from Connector.cs
/// </summary>
public partial interface IBridge
{
    ILaunchState LaunchContentBundle(IFileResult file, CancellationToken cancel = default);

    ILaunchState Connect(string address, string? displayName, CancellationToken cancel = default);
}
