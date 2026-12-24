using Starlight.Launcher.UI.Models.DiscordRichPresence;

namespace Starlight.Launcher.UI.Bridge;

public partial interface IBridge
{
    IPresenceController Presence { get; }
}
