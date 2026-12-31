namespace Starlight.Launcher.UI.Models.Connector;

public enum ConnectionStatus
{
    None,
    Updating,
    UpdateError,
    Connecting,
    AwaitingPrivacyPolicyAcceptance,
    ConnectionFailed,
    StartingClient,
    ClientRunning,
    ClientExited,
    Cancelled,
    NotAContentBundle,

    /// <summary>
    /// The content bundle zip is damaged and automatic recovery failed.
    /// </summary>
    CorruptArchive,

    /// <summary>
    /// The launcher couldn't write to the data folder (e.g. it requires admin rights).
    /// </summary>
    AccessDenied,

    /// <summary>
    /// The download stopped receiving data (usually a VPN/proxy or unstable connection).
    /// </summary>
    DownloadStalled,

    /// <summary>
    /// Another client is already launching or running and multiple clients are disabled.
    /// </summary>
    AlreadyRunning,

    /// <summary>
    /// Server outside NullLink needs an engine with known vulnerabilities and there is no patched one.
    /// </summary>
    InsecureEngine,

    /// <summary>
    /// Account chosen in the launch profile of the server is no longer in the launcher.
    /// </summary>
    ProfileAccountMissing,

    /// <summary>
    /// Engine or one of its modules has no build for this OS or CPU.
    /// </summary>
    UnsupportedPlatform,

    /// <summary>
    /// Loader is gone from the launcher folder, usually because of an antivirus.
    /// </summary>
    LauncherFilesMissing,

    /// <summary>
    /// Server did not say which game build it runs, so there is nothing to download.
    /// </summary>
    MissingBuildInfo
}
