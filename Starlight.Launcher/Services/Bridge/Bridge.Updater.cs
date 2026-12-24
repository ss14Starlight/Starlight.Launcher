using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Models.Updater;

namespace Starlight.Launcher.Services.Bridge;

public sealed partial class Bridge : IBridge
{
    public (long downloaded, long total, ProgressUnit unit)? GetUpdateProgress() => _updater.Progress;

    public long? GetUpdateReceivedBytes() => _updater.ProgressBytes;

    public UpdateStatus GetUpdateStatus() => _updater.Status;

    public (int attempt, int max)? GetUpdateRetry() => _updater.Retry;
}
