using Starlight.Launcher.UI.Models.Auth;

namespace Starlight.Launcher.UI.Bridge;

public partial interface IBridge
{
    Task<LoggedInAccount> LoginAsync(bool steam, CancellationToken cancel = default);

    Task AttachToAccountAsync(bool steam, LoggedInAccount account, CancellationToken cancel = default);
}
