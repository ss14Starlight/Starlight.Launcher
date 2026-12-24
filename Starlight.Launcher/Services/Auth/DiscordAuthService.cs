using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.DiscordAuthService;

namespace Starlight.Launcher.Services.Auth;

public sealed class DiscordAuthService(StarlightAuthApi api, LoginManager loginManager, ILocalizationManager loc)
    : StarlightOAuthService(api, loginManager, loc)
{
    protected override bool IsSteam => false;

    protected override string ProviderSlug => "discord";

    protected override string DisplayName => "Discord";

    protected override Exception Error(string message) => new DiscordAuthException(message);

    protected override async Task<(Guid UserId, string Username)> GetUserAsync(string token, CancellationToken cancel)
    {
        var info = await Api.GetDiscordUserAsync(token, cancel);

        return (info.UserId, info.Username);
    }
}
