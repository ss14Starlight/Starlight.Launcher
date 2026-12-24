using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.SteamAuthService;

namespace Starlight.Launcher.Services.Auth;

public sealed class SteamAuthService(StarlightAuthApi api, LoginManager loginManager, ILocalizationManager loc)
    : StarlightOAuthService(api, loginManager, loc)
{
    protected override bool IsSteam => true;

    protected override string ProviderSlug => "steam";

    protected override string DisplayName => "Steam";

    protected override Exception Error(string message) => new SteamAuthException(message);

    protected override async Task<(Guid UserId, string Username)> GetUserAsync(string token, CancellationToken cancel)
    {
        var info = await Api.GetSteamUserAsync(token, cancel);

        return (info.UserId, info.Username);
    }
}
