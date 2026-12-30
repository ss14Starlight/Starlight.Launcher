namespace Starlight.Launcher.UI.Models.LocalServer;

public enum LocalServerPhase
{
    Idle,
    FetchingManifest,
    Downloading,
    Extracting,
    DownloadingRuntime,
    InstallingRuntime,
    BackingUp,
    Starting,
    Running,
    Restarting,
    Stopping,
    Stopped,
    Error
}

public sealed record LocalServerState(
    LocalServerPhase Phase,
    string? SourceName = null,
    string? BuildHash = null,
    DateTimeOffset? BuildTime = null,
    long? DownloadedBytes = null,
    long? TotalBytes = null,
    string? ErrorMessage = null,
    string? RuntimeVersion = null,
    int? RestartAttempt = null,
    int? MaxRestartAttempts = null
);
