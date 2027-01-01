using Starlight.Launcher.Services.Auth;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Models.Auth;
using Starlight.Launcher.UI.Models.NullLink;

namespace Starlight.Launcher.Services.Bridge;

public sealed partial class Bridge : IBridge
{
    public async Task<NullLinkProfileResult> GetNullLinkProfileAsync(LoggedInAccount account, CancellationToken cancel = default)
    {
        if (ProfileToken(account) is null)
            return new(NullLinkProfileStatus.NotLinked);

        string? rejected = null;
        for (var attempt = 0; ; attempt++)
        {
            if (ProfileToken(account, rejected) is not { } token)
                return new(NullLinkProfileStatus.Unauthorized);

            var (outcome, profile) = await _starlightAuth.GetProfileAsync(token, cancel);
            switch (outcome)
            {
                case TokenCheckOutcome.Valid:
                    return new(NullLinkProfileStatus.Loaded, profile);
                case TokenCheckOutcome.Invalid when attempt == 0:
                    rejected = token;
                    _ = await _loginManager.EnsureFreshAsync(account, cancel);
                    continue;
                case TokenCheckOutcome.Invalid:
                    return new(NullLinkProfileStatus.Unauthorized);
                default:
                    return new(NullLinkProfileStatus.Unavailable);
            }
        }
    }

    private static string? ProfileToken(LoggedInAccount account, string? rejected = null)
        => StarlightBackend.PickToken(account.LoginInfo, rejected);
}
