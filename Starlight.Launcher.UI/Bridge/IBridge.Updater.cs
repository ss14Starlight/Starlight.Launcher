using Starlight.Launcher.UI.Models.Updater;

namespace Starlight.Launcher.UI.Bridge;

/// <summary>
/// Bridged parts from Updater.cs
/// </summary>
public partial interface IBridge
{
    /// <returns>Returns value from Updater.Progress/></returns>
    (long downloaded, long total, ProgressUnit unit)? GetUpdateProgress();

    /// <summary>
    /// Bytes received so far when the server does not say how large the whole download is.
    /// </summary>
    long? GetUpdateReceivedBytes();

    UpdateStatus GetUpdateStatus();

    (int attempt, int max)? GetUpdateRetry();
}
