using Starlight.Launcher.UI.Models.Helpers;
using Starlight.Launcher.UI.Models.Replays;

namespace Starlight.Launcher.UI.Bridge;

public partial interface IBridge
{
    Task<ReplaysResult> GetReplaysAsync(CancellationToken cancel = default);

    bool IsReplayDownloaded(ReplayEntry replay);

    Task<IFileResult> DownloadReplayAsync(ReplayEntry replay, IProgress<double>? progress, CancellationToken cancel = default);
}
