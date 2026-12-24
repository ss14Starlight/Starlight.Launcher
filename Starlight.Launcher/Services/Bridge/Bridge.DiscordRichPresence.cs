using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Models.DiscordRichPresence;

namespace Starlight.Launcher.Services.Bridge;

public sealed partial class Bridge : IBridge
{
    public IPresenceController Presence => _discordRichPresence;
}
