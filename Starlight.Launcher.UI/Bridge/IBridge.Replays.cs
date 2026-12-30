using Starlight.Launcher.UI.Models.Replays;

namespace Starlight.Launcher.UI.Bridge;

public partial interface IBridge
{
    Task<ReplaysResult> GetReplaysAsync(CancellationToken cancel = default);

    bool IsReplayDownloaded(ReplayEntry replay);

    bool IsReplayPinned(ReplayEntry replay);

    void SetReplayPinned(ReplayEntry replay, bool pinned);

    long GetReplayPartialSize(ReplayEntry replay);

    Task<ReplayDownload> DownloadReplayAsync(ReplayEntry replay, bool pin, IProgress<double>? progress, CancellationToken cancel = default);
}
