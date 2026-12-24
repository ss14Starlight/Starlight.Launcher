using Starlight.Launcher.UI.Models.Connector;

namespace Starlight.Launcher.UI.Bridge;

public partial interface IBridge
{
    event Action? LaunchProfilesChanged;

    LaunchProfile? GetLaunchProfile(string address);

    /// <summary>
    /// Saves the profile, an empty one is removed.
    /// </summary>
    void SetLaunchProfile(LaunchProfile profile);
}
