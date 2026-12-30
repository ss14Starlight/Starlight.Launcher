using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Models.Replays;

namespace Starlight.Launcher.Services.Bridge;

public sealed partial class Bridge : IBridge
{
    public Task<ReplaysResult> GetReplaysAsync(CancellationToken cancel = default) => _replays.GetAsync(cancel);

    public bool IsReplayDownloaded(ReplayEntry replay) => _replays.IsDownloaded(replay);

    public bool IsReplayPinned(ReplayEntry replay) => _replays.IsPinned(replay);

    public void SetReplayPinned(ReplayEntry replay, bool pinned) => _replays.SetPinned(replay, pinned);

    public long GetReplayPartialSize(ReplayEntry replay) => _replays.GetPartialSize(replay);

    public Task<ReplayDownload> DownloadReplayAsync(ReplayEntry replay, bool pin, IProgress<double>? progress, CancellationToken cancel = default)
        => _replays.DownloadAsync(replay, pin, progress, cancel);
}
