using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Models.Connector;

namespace Starlight.Launcher.Services.Bridge;

public sealed partial class Bridge : IBridge
{
    public event Action? LaunchProfilesChanged
    {
        add => _launchProfiles.Changed += value;
        remove => _launchProfiles.Changed -= value;
    }

    public LaunchProfile? GetLaunchProfile(string address) => _launchProfiles.Get(address);

    public void SetLaunchProfile(LaunchProfile profile) => _launchProfiles.Set(profile);
}
