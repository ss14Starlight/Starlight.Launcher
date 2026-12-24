using Robust.Launcher.Api.Models.ServerStatus;

namespace Starlight.Launcher.UI.Bridge;

public partial interface IBridge
{
    void Request(ServerStatusData? data);
}
