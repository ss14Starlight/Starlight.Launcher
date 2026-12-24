using Starlight.Launcher.UI.Models.Auth;
using Starlight.Launcher.UI.Models.NullLink;

namespace Starlight.Launcher.UI.Bridge;

public partial interface IBridge
{
    Task<NullLinkProfileResult> GetNullLinkProfileAsync(LoggedInAccount account, CancellationToken cancel = default);
}
