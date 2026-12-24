using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Models.Connector;
using Starlight.Launcher.UI.Models.Helpers;

namespace Starlight.Launcher.Services.Bridge;

public sealed partial class Bridge : IBridge
{
    public ILaunchState LaunchContentBundle(IFileResult file, CancellationToken cancel = default) => _connector.LaunchContentBundle(file, cancel);

    public ILaunchState Connect(string address, string? displayName, CancellationToken cancel = default) => _connector.Connect(address, displayName, cancel);
}
