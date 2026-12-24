using Robust.Launcher.Api.Models.ServerStatus;
using Starlight.Launcher.UI.Models.HubServerFetcher;

namespace Starlight.Launcher.UI.Bridge;

public partial interface IBridge
{
    event Action? ServersChanged;
    event Action<RefreshListStatus>? StatusChanged;

    RefreshListStatus GetFetchStatus();

    void UpdateInfoFor(ServerStatusData statusData);

    void RequestRefresh();

    IReadOnlyList<ServerStatusData> GetAllServers();
}
