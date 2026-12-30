using System.Text.Json.Serialization;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Models.DiscordRichPresence;
using Starlight.Launcher.UI.Models.Logging;
using Starlight.Launcher.UI.Models.ServerStatus;

namespace Starlight.Launcher.UI.Models.Settings;

public record AppSettings
{
    #region Paths

    /// <summary>
    /// Base directory for all launcher data. This is currently the one "real" hardcoded path.
    /// </summary>
    [NotTrackedDefault]
    [NotExported]
    public string DirLauncherData { get; init; } = GetDefaultDataDirectory();

    private static string GetDefaultDataDirectory()
    {
        var baseDir = OperatingSystem.IsMacOS()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Library", "Application Support")
            : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        return Path.Combine(baseDir, "Starlight.Launcher");
    }

    /// <summary>
    /// Where the launcher itself is installed. Used to locate the loader/engine (release builds).
    /// </summary>
    [JsonIgnore]
    public string DirLauncherInstall { get; init; } = AppContext.BaseDirectory;

    /// <summary>
    /// SQLite content DB the loader reads versions/blobs from.
    /// <remark>
    /// IMPORTANT: this MUST point at the same file that ContentManager.GetSqliteConnection() uses,
    /// otherwise the loader won't find the version the Updater just wrote.
    /// </remark>
    /// </summary>
    public string PathContentDb => Path.Combine(DirLauncherData, "content.db");

    public string DirPartialDownloads => Path.Combine(DirLauncherData, "partial-downloads");
    public string DirEngineInstallations => Path.Combine(DirLauncherData, "engines");
    public string DirModuleInstallations => Path.Combine(DirLauncherData, "modules");
    public string DirEngineManifests => Path.Combine(DirLauncherData, "manifests");

    #endregion Paths

    #region General

    /// <summary>
    /// Save interval in milliseconds
    /// </summary>
    public int SaveIntervalMs { get; init; } = 500;
    /// <summary>
    /// A list of hub urls to use for server lists
    /// </summary>
    public List<Hub> Hubs { get; init; } = [new Hub() { HubUri = new Uri("https://hub.spacestation14.com/"), Priority = 0 }];
    /// <summary>
    /// List of server names and IPs which will be ignored in servers list.
    /// </summary>
    [NotTrackedDefault]
    public List<IgnoredServer> IgnoredServers { get; init; } = [];
    /// <summary>
    /// Currently selected language. Should be a key from LocalizationsIndex. Default is "en-US"
    /// </summary>
    [NotTrackedDefault]
    public string? SelectedLanguage { get; init; }

    /// <summary>
    /// Prevents launch of multiple game instances
    /// </summary>
    public bool PreventMultipleClients { get; set; } = true;

    /// <summary>
    /// Take ss14:// and ss14s:// links over from other launchers on every start (Windows only).
    /// </summary>
    public bool ClaimGameLinks { get; init; } = true;

    /// <summary>
    /// Offer launcher updates from GitHub pre-releases too. Off means only stable releases are offered.
    /// </summary>
    public bool ReceivePrereleases { get; init; }

    /// <summary>
    /// Last version for which the changelog popup was shown to the user.
    /// Empty means never shown.
    /// </summary>
    [NotTrackedDefault]
    [NotExported]
    public string LastSeenChangelogVersion { get; set; } = "";

    /// <summary>
    /// Player has read the photosensitivity warning.
    /// </summary>
    [NotTrackedDefault]
    [NotExported]
    public bool EpilepsyWarningAccepted { get; init; }

    /// <summary>
    /// Proxy for all HTTP traffic of the launcher, a custom one is also passed to the game and the local server.
    /// </summary>
    [NotTrackedDefault]
    public ProxySettings Proxy
    {
        get;
        init => field = value ?? new();
    } = new();

    #endregion General

    #region Appearance

    /// <summary>
    /// App theme
    /// </summary>
    public AppTheme Theme { get; init; } = AppTheme.System;

    /// <summary>
    /// Determines should we place navigation menu at the bottom of app or at the left side
    /// </summary>
    public ElementPosition Navigation { get; init; } = ElementPosition.Bottom;

    /// <summary>
    /// Drifting background and camera flights between pages. Off leaves a still background, which
    /// saves most of the launcher's CPU while its window is open.
    /// </summary>
    public bool AnimatedBackground { get; init; } = true;

    /// <summary>
    /// Replaces the chosen theme with a holiday one while a holiday is active
    /// </summary>
    public bool HolidayThemes { get; init; } = true;

    /// <summary>
    /// Hides 18+ servers in the NullLink hub.
    /// </summary>
    public bool HubHideAdult { get; init; } = true;

    /// <summary>
    /// Determines should we place search bar at the bottom of TOOLBAR or at the top
    /// </summary>
    public bool ServerListToolbarBottomSearch { get; init; }

    /// <summary>
    /// Determines should we place search bar at the bottom of APP or at the top
    /// </summary>
    public ElementPosition ServerListToolBarSearchPosition { get; init; } = ElementPosition.Top;

    /// <summary>
    /// Determines should we place TAGS bar at the bottom of APP or at the top
    /// </summary>
    public ElementPosition ServerListToolBarBottomTagsPosition { get; init; } = ElementPosition.Left;
    /// <summary>
    /// Determines should we open TAGS bar by default or it should be closed by default
    /// </summary>
    public bool ServerListToolBarTagsBarOpen { get; init; } = true;

    /// <summary>
    /// Shows the round info chips (map, preset, round id) in the server row itself, so they're visible without expanding it
    /// </summary>
    public bool ServerListShowRoundInfoCollapsed { get; init; }

    /// <summary>
    /// Locks drag reordering of the favorite servers list, so the layout can't be changed by accident
    /// </summary>
    public bool FavoritesReorderLocked { get; init; }

    /// <summary>
    /// Categories of the home page in their order. Use <see cref="CategoryEditor.Resolve"/> to get the full list.
    /// </summary>
    [NotTrackedDefault]
    public List<ServerCategory> ServerCategories { get; init; } = [];

    /// <summary>
    /// Determines should we collapse app to tray on start or not
    /// </summary>
    public bool CollapseInTrayOnStart { get; init; }

    /// <summary>
    /// Determines should we collapse app to tray after launching game or not
    /// </summary>
    public bool CollapseInTrayAfterRun { get; init; }

    /// <summary>
    /// Determines should we uncollapse app from tray after game closing or not
    /// </summary>
    public bool UnCollapseFromTrayAfterEnd { get; init; }

    /// <summary>
    /// Determines should we collapse app to tray on close or not
    /// </summary>
    public bool CollapseInTrayOnClose { get; init; }

    /// <summary>
    /// Determines should we collapse app to tray on minimize or not
    /// </summary>
    public bool CollapseInTrayOnMinimize { get; init; }

    /// <summary>
    /// Determines which Discord Rich Presence will be used by default, should be a key from DiscordRichPresencesIndex.
    /// </summary>
    public string DiscordRichPresenceID { get; set; } = "1512750736927228005";

    /// <summary>
    /// Determines should we hide Discord Rich Presence or not. If true, presence won't be started.
    /// </summary>
    public bool HidePresence { get; set; }

    /// <summary>
    /// Determines should we show Discord Rich Presence buttons or not. If true, presence buttons won't be shown.
    /// </summary>
    public bool ShowPresenceButtons { get; set; } = true;

    public List<PresenceStateOption> PresenceStates { get; set; } = DiscordRichPresence.PresenceStates.CreateDefault();

    #endregion Appearance

    #region Cache

    [NotTrackedDefault]
    [NotExported]
    public ServerListFilters CachedFilters { get; set; } = new ServerListFilters();

    #endregion Cache

    #region Game / launch

    /// <summary>
    /// Force render compatibility mode (GLES2).
    /// </summary>
    public bool CompatMode { get; init; }

    /// <summary>
    /// Let the client use precompiled .NET code (<c>DOTNET_ReadyToRun</c>). Off makes the runtime JIT everything
    /// from scratch, which makes every launch slower.
    /// </summary>
    public bool ClientReadyToRun { get; init; } = true;

    /// <summary>
    /// Disable engine signature verification. For debugging/development only.
    /// </summary>
    [NotExported]
    public bool DisableSigning { get; init; }

    /// <summary>
    /// Enable local overriding of engine versions.
    /// </summary>
    /// <remarks>
    /// If enabled and on a development build,
    /// the launcher will pull all engine versions and modules from <see cref="EngineOverridePath"/>.
    /// This can be set to <c>RobustToolbox/release/</c> to instantly pull in packaged engine builds.
    /// </remarks>
    [NotExported]
    public bool EngineOverrideEnabled { get; init; }

    [NotExported]
    public string EngineOverridePath { get; init; } = "";

    /// <summary>
    /// How long to keep cached copies of Robust manifests (builds/modules) before redownloading. Set to zero or negative to disable caching entirely.
    /// </summary>
    public TimeSpan RobustManifestCacheTime { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Maximum amount of TOTAL versions to keep in the content database.
    /// </summary>
    public int MaxVersionsToKeep { get; init; } = 15;

    /// <summary>
    /// Maximum amount of versions to keep of a specific fork ID.
    /// </summary>
    public int MaxForkVersionsToKeep { get; init; } = 3;

    /// <summary>
    /// Download speed limit for content, engines and modules in KB/s. Zero means unlimited.
    /// </summary>
    public int DownloadSpeedLimitKb { get; init; }

    /// <summary>
    /// While the launcher is idle, download the current build of favorite servers in the background,
    /// so connecting to them doesn't have to wait for content.
    /// </summary>
    public bool PreloadFavoriteContent { get; init; } = true;

    /// <summary>
    /// Preload only between <see cref="PreloadScheduleStart"/> and <see cref="PreloadScheduleEnd"/>, local time.
    /// </summary>
    public bool PreloadScheduleEnabled { get; init; }

    public TimeOnly PreloadScheduleStart { get; init; } = new(1, 0);

    /// <summary>
    /// May be earlier than the start, the window then crosses midnight.
    /// </summary>
    public TimeOnly PreloadScheduleEnd { get; init; } = new(7, 0);

    /// <summary>
    /// Speed limit of preloading in KB/s, applied on top of <see cref="DownloadSpeedLimitKb"/>. Zero means no separate limit.
    /// </summary>
    public int PreloadSpeedLimitKb { get; init; }

    /// <summary>
    /// Don't preload while the operating system reports a metered connection (Windows and Linux only).
    /// </summary>
    public bool PreloadPauseOnMetered { get; init; } = true;

    /// <summary>
    /// Launch the client with the Tracy profiler enabled (<c>prof.tracy.enabled</c>).
    /// </summary>
    public bool TracyEnabled { get; init; }

    /// <summary>
    /// Only accept Tracy connections from localhost (<c>TRACY_ONLY_LOCALHOST</c>). Tracy listens on all interfaces otherwise.
    /// </summary>
    public bool TracyOnlyLocalhost { get; init; } = true;

    /// <summary>
    /// Download the matching Tracy profiler on first use and open it connected to the game (Windows only).
    /// </summary>
    public bool TracyLaunchProfiler { get; init; } = true;

    /// <summary>
    /// Have the .NET runtime write a dump when the client crashes (<c>DOTNET_DbgEnableMiniDump</c>).
    /// </summary>
    public bool CrashDumpsEnabled { get; init; }

    /// <summary>
    /// How many crash dumps to keep, older ones are deleted before each launch. Heap dumps are often over a gigabyte.
    /// </summary>
    public int CrashDumpsRetain { get; init; } = 3;

    /// <summary>
    /// Root sawmill level passed as <c>--loglevel root=...</c> (Verbose, Debug, Info, Warning, Error). Null keeps the engine default.
    /// </summary>
    public string? ClientLogLevel { get; init; }

    /// <summary>
    /// Load RenderDoc into the client so frames can be captured (Robust <c>display.renderdoc</c>).
    /// </summary>
    public bool RenderDocEnabled { get; init; }

    [JsonIgnore]
    public string DirCrashDumps => Path.Combine(DirLauncherData, "crash-dumps");

    /// <summary>
    /// Traces, GC dumps, stacks and counter recordings made from the Development page.
    /// </summary>
    [JsonIgnore]
    public string DirDiagnosticCaptures => Path.Combine(DirLauncherData, "diagnostics", "captures");

    [JsonIgnore]
    public string DirTools => Path.Combine(DirLauncherData, "tools");

    /// <summary>
    /// Extra client cvars passed on launch, as <c>key=value</c> pairs separated by <c>;</c> or new lines.
    /// </summary>
    public string ClientCVarOverrides { get; init; } = "";

    /// <summary>
    /// Speaker layout passed to the client as <c>audio.output_mode</c>, e.g. <c>stereo</c> or <c>5.1</c>.
    /// Null means automatic, in which case nothing is passed and the client decides.
    /// </summary>
    /// <remarks>Only understood by the Starlight engine, official engines ignore unknown cvars.</remarks>
    public string? AudioOutputMode { get; init; }

    /// <summary>
    /// Passed to the client as <c>audio.follow_default_device</c>.
    /// </summary>
    /// <remarks>Only understood by the Starlight engine, official engines ignore unknown cvars.</remarks>
    public bool AudioFollowDefaultDevice { get; init; } = true;

    /// <summary>
    /// If a download gets interrupted, keep the files for a week.
    /// </summary>
    public int InterruptibleDownloadKeepHours { get; init; } = 7 * 24;

    #endregion Game / launch

    #region Journal

    /// <summary>
    /// Download shared server activity and poll favorite servers in the background for the activity heatmap.
    /// </summary>
    public bool TrackServerActivity { get; init; } = true;

    /// <summary>
    /// Record when and where the game was played, including round ids and maps.
    /// </summary>
    public bool RecordPlayHistory { get; init; } = true;

    /// <summary>
    /// Show watch alerts, friend requests and friends who start playing as operating system notifications, not only inside the launcher.
    /// </summary>
    public bool DesktopNotifications { get; init; } = true;

    #endregion Journal

    #region Starlight API

    /// <summary>
    /// Basic Api URL used for auth and hub.
    /// </summary>
    [NotExported]
    public string StarlightAPIUrl { get; set; } = "https://starlight.network/";

    #endregion Starlight API

    #region Privacy policies

    /// <summary>
    /// Determines if user accepted policy when entering development tab.
    /// </summary>
    [NotTrackedDefault]
    [NotExported]
    public bool DevPolicyAccepted { get; set; }

    /// <summary>
    /// Stored developer mode switch. Null for settings from before the switch existed.
    /// </summary>
    [NotTrackedDefault]
    [JsonPropertyName("DeveloperMode")]
    [NotExported]
    public bool? DeveloperModeStored { get; init; }

    /// <summary>
    /// Shows the Development page, and makes the launch options and tools set there apply.
    /// Whoever already accepted the old Development tab warning keeps it.
    /// </summary>
    [JsonIgnore]
    public bool DeveloperMode => DeveloperModeStored ?? DevPolicyAccepted;

    /// <summary>
    ///Privacy policies accepted by the user, the key is the policy identifier.
    /// </summary>
    [NotTrackedDefault]
    [NotExported]
    public Dictionary<string, AcceptedPrivacyPolicy> AcceptedPrivacyPolicies { get; init; } = [];

    #endregion Privacy policies

    #region Auth

    /// <summary>
    /// Currently selected login.
    /// </summary>
    [NotTrackedDefault]
    [NotExported]
    public Guid? SelectedLoginId { get; set; }

    /// <summary>
    /// Auth servers in priority order. User-editable, any count.
    /// </summary>
    public List<string> AuthServerUrls { get; init; } = ["https://auth.spacestation14.com/"];

    /// <summary>
    /// Currently selected auth server.
    /// </summary>
    public string? SelectedAuthServer { get; init; } = "https://auth.spacestation14.com/";

    /// <summary>
    /// Fallback name which will be used if there's no logins.
    /// </summary>
    public const string FallbackUsername = "JoeGenero";

    /// <summary>
    /// Determines should we deauth launcher if auth server was changed.
    /// </summary>
    public bool DeauthOnChange { get; init; } = true;

    #endregion Auth

    #region Logs

    /// <summary>
    /// Where client logs are written. If null, client logs will be written to AppSettings.DirClientLogsDefault.
    /// </summary>
    [NotTrackedDefault]
    [NotExported]
    public string? ClientLogDirectory { get; set; }
    /// <summary>
    /// How to split client logs into multiple files. If set to "Single", the logs will be written to client.stdout.log and client.stderr.log. If set to "Date", the logs will be split by date, e.g. client-2024-06-01.stdout.log and client-2024-06-01.stderr.log. If set to "Launch", the logs will be split by launch, e.g. client-launch-1.stdout.log and client-launch-2.stderr.log.
    /// </summary>
    public ClientLogSplitMode ClientLogSplitMode { get; set; } = ClientLogSplitMode.Launch;
    /// <summary>
    /// If true, client stdout/stderr logs will be combined into a single file instead of split into two.
    /// </summary>
    public bool ClientLogCombineStreams { get; set; }
    /// <summary>
    /// How many client log files to retain. Older files will be deleted when this limit is exceeded.
    /// </summary>
    public int ClientLogRetainFiles { get; set; } = 20;
    /// <summary>
    /// How much space all client logs may take, in megabytes. 0 means no limit.
    /// </summary>
    public int ClientLogMaxSizeMb { get; set; } = 200;
    /// <summary>
    /// Default directory for client logs if <see cref="ClientLogDirectory"/> is null.
    /// </summary>
    [JsonIgnore] // This is a computed property, not a setting.
    public string DirClientLogsDefault => Path.Combine(DirLauncherData, "client-logs");

    #endregion Logs

    #region Cdns

    /// <summary>
    /// Path to loader signing key, i.e. where we need to "unpack" signing key from launcher.
    /// </summary>
    public string PathLoaderSigningKey => Path.Combine(DirLauncherData, "loader_signing_key");

    private const string PrimaryCdnPublicKey = """
        -----BEGIN PUBLIC KEY-----
        MCowBQYDK2VwAyEAvF9h6FVrVhh9cYoSk0g/XluUVIrg40PQy8VPNaGu1vQ=
        -----END PUBLIC KEY-----
        """;

    public const string OfficialCdnName = "Space Station 14";
    public const string OfficialCdnUrl = "https://robust-builds.cdn.spacestation14.com/";

    public const string OfficialCdnPublicKey = """
        -----BEGIN PUBLIC KEY-----
        MCowBQYDK2VwAyEApQ9mAhMLbmhQqRH7itgNo75S5rCSMsMXvVRmMv1d9NQ=
        -----END PUBLIC KEY-----
        """;

    /// <summary>
    /// User's configured CDN list. If empty, <see cref="DefaultRobustCdns"/> will be used.
    /// </summary>
    public List<RobustCdnConfig>? RobustCdns { get; set; }

    /// <summary>
    /// Internal default CDN list. Used if <see cref="RobustCdns"/> is empty.
    /// </summary>
    public static List<RobustCdnConfig> DefaultRobustCdns { get; } =
    [
        new() { Name = "Starlight", Urls = ["https://robust-builds.starlight.network/"],              PublicKey = PrimaryCdnPublicKey },
        new() { Name = OfficialCdnName, Urls = [OfficialCdnUrl], PublicKey = OfficialCdnPublicKey },
    ];

    public static bool IsPrimaryCdnKey(string publicKey) => IsSameCdnKey(publicKey, PrimaryCdnPublicKey);

    /// <summary>
    /// Compares PEM keys ignoring whitespace, line endings differ between platforms.
    /// </summary>
    public static bool IsSameCdnKey(string a, string b)
        => a.Where(c => !char.IsWhiteSpace(c)).SequenceEqual(b.Where(c => !char.IsWhiteSpace(c)));

    /// <summary>
    /// Determines should we allow user to change cdn's public/verify key.
    /// </summary>
    [NotExported]
    public bool AllowCdnsKeyChange { get; set; }

    #endregion Cdns

    #region Local Server

    /// <summary>
    /// Determines if the user has acknowledged the risks of running unsandboxed local server
    /// builds fetched from a user-supplied manifest URL. Gates the "Local Server" page.
    /// </summary>
    [NotTrackedDefault]
    [NotExported]
    public bool LocalServerPolicyAccepted { get; set; }

    /// <summary>
    /// User-configured manifest sources for local server builds.
    /// </summary>
    public List<LocalServerSourceConfig> LocalServerSources { get; init; } = [new() { Name = "Starlight", Url = "https://cdn.starlight.network/fork/starlight/manifest", Enabled = true }, new() { Name = "Wizdens", Url = "https://wizards.cdn.spacestation14.com/fork/wizards/manifest", Enabled = true }];

    /// <summary>
    /// Archive data and config of a local server before a new build is started with them.
    /// </summary>
    public bool LocalServerBackupBeforeUpdate { get; init; } = true;

    /// <summary>
    /// How many backups to keep for each source, older ones are deleted after a new one is made.
    /// </summary>
    public int LocalServerBackupsToKeep { get; init; } = 3;

    /// <summary>
    /// Start the local server again after it exits with an error.
    /// </summary>
    public bool LocalServerAutoRestart { get; init; } = true;

    #endregion Local Server

}

public struct IgnoredServer(string? name, string address)
{
    public string? Name { get; set; } = name;
    public string Address { get; set; } = address;

    /// <summary>
    /// Servers without a name are matched only by address, otherwise ignoring one would hide all of them.
    /// </summary>
    public readonly bool Matches(string? name, string address)
        => Address == address || (!string.IsNullOrWhiteSpace(name) && Name == name);
}
