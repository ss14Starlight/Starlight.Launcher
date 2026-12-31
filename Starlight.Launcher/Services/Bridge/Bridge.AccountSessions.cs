using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Models.Auth;

namespace Starlight.Launcher.Services.Bridge;

public sealed partial class Bridge : IBridge
{
    public Task<AccountSessionsResult> GetAccountSessionsAsync(LoggedInAccount account, CancellationToken cancel = default)
        => _accountSessions.GetAsync(account, cancel);

    public Task<AccountSessionsStatus> RevokeAccountSessionAsync(LoggedInAccount account, string sessionId, CancellationToken cancel = default)
        => _accountSessions.RevokeAsync(account, sessionId, cancel);

    public Task<AccountSessionsStatus> RevokeAllAccountSessionsAsync(LoggedInAccount account, CancellationToken cancel = default)
        => _accountSessions.RevokeAllAsync(account, cancel);
}
