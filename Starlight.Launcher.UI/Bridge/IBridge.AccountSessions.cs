using Starlight.Launcher.UI.Models.Auth;

namespace Starlight.Launcher.UI.Bridge;

public partial interface IBridge
{
    Task<AccountSessionsResult> GetAccountSessionsAsync(LoggedInAccount account, CancellationToken cancel = default);

    Task<AccountSessionsStatus> RevokeAccountSessionAsync(LoggedInAccount account, string sessionId, CancellationToken cancel = default);

    Task<AccountSessionsStatus> RevokeAllAccountSessionsAsync(LoggedInAccount account, CancellationToken cancel = default);
}
