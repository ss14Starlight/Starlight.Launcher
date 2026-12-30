using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.UI.Components.Atoms.Settings;

/// <summary>
/// Names of <see cref="AppSettings"/> properties as they are shown on settings pages.
/// </summary>
public static class SettingLabels
{
    // HidePresence is left out: its option on the settings page shows the opposite value.
    public static IReadOnlyDictionary<string, string> Keys { get; } = new Dictionary<string, string>
    {
        [nameof(AppSettings.Hubs)] = "settings-menu-hub-list-option",
        [nameof(AppSettings.AuthServerUrls)] = "settings-menu-auth-list-option",
        [nameof(AppSettings.SelectedAuthServer)] = "settings-menu-auth-selected",
        [nameof(AppSettings.DeauthOnChange)] = "settings-menu-deauth-onchange-option",
        [nameof(AppSettings.RobustCdns)] = "settings-cdns-option",
        [nameof(AppSettings.Proxy)] = "settings-menu-proxy-option",
        [nameof(AppSettings.LocalServerSources)] = "local-server-sources-option-title",
        [nameof(AppSettings.LocalServerBackupBeforeUpdate)] = "local-server-backup-option",
        [nameof(AppSettings.LocalServerBackupsToKeep)] = "local-server-backups-keep-option",
        [nameof(AppSettings.LocalServerAutoRestart)] = "local-server-auto-restart-option",
        [nameof(AppSettings.IgnoredServers)] = "settings-menu-ignored-servers-option",
        [nameof(AppSettings.ServerCategories)] = "servers-list-item-categories",
        [nameof(AppSettings.SelectedLanguage)] = "settings-menu-language-option",
        [nameof(AppSettings.PreventMultipleClients)] = "settings-menu-multiple-clients-option",
        [nameof(AppSettings.ClaimGameLinks)] = "settings-menu-claim-game-links-option",
        [nameof(AppSettings.ReceivePrereleases)] = "settings-menu-prereleases-option",
        [nameof(AppSettings.ClientReadyToRun)] = "settings-menu-ready-to-run-option",
        [nameof(AppSettings.AudioOutputMode)] = "settings-menu-audio-output-mode-option",
        [nameof(AppSettings.AudioFollowDefaultDevice)] = "settings-menu-audio-follow-device-option",
        [nameof(AppSettings.DownloadSpeedLimitKb)] = "settings-menu-download-speed-limit-option",
        [nameof(AppSettings.PreloadFavoriteContent)] = "settings-menu-preload-favorites-option",
        [nameof(AppSettings.PreloadScheduleEnabled)] = "settings-menu-preload-schedule-option",
        [nameof(AppSettings.PreloadScheduleStart)] = "settings-menu-preload-schedule-start",
        [nameof(AppSettings.PreloadScheduleEnd)] = "settings-menu-preload-schedule-end",
        [nameof(AppSettings.PreloadSpeedLimitKb)] = "settings-menu-preload-speed-limit-option",
        [nameof(AppSettings.PreloadPauseOnMetered)] = "settings-menu-preload-metered-option",
        [nameof(AppSettings.ClientLogSplitMode)] = "settings-menu-logs-split-mode-option",
        [nameof(AppSettings.ClientLogCombineStreams)] = "settings-menu-logs-combine-streams-option",
        [nameof(AppSettings.ClientLogRetainFiles)] = "settings-menu-log-retain-amount-option",
        [nameof(AppSettings.ClientLogMaxSizeMb)] = "settings-menu-log-max-size-option",
        [nameof(AppSettings.TrackServerActivity)] = "settings-menu-track-activity-option",
        [nameof(AppSettings.RecordPlayHistory)] = "settings-menu-play-history-option",
        [nameof(AppSettings.DesktopNotifications)] = "settings-menu-desktop-notifications-option",
        [nameof(AppSettings.Theme)] = "settings-menu-theme-option",
        [nameof(AppSettings.Navigation)] = "settings-menu-navigation-bar-option",
        [nameof(AppSettings.AnimatedBackground)] = "settings-menu-animated-background-option",
        [nameof(AppSettings.HolidayThemes)] = "settings-menu-holiday-themes-option",
        [nameof(AppSettings.ServerListToolbarBottomSearch)] = "settings-menu-bottom-search-option",
        [nameof(AppSettings.ServerListToolBarSearchPosition)] = "settings-menu-bottom-search-bar-option",
        [nameof(AppSettings.ServerListToolBarBottomTagsPosition)] = "settings-menu-bottom-tags-bar-option",
        [nameof(AppSettings.ServerListToolBarTagsBarOpen)] = "settings-menu-tags-bar-open-option",
        [nameof(AppSettings.ServerListShowRoundInfoCollapsed)] = "settings-menu-round-info-collapsed-option",
        [nameof(AppSettings.CollapseInTrayOnStart)] = "settings-menu-tray-collapse-start-option",
        [nameof(AppSettings.CollapseInTrayAfterRun)] = "settings-menu-tray-collapse-run-option",
        [nameof(AppSettings.UnCollapseFromTrayAfterEnd)] = "settings-menu-tray-uncollapse-end-option",
        [nameof(AppSettings.CollapseInTrayOnClose)] = "settings-menu-tray-collapse-close-option",
        [nameof(AppSettings.CollapseInTrayOnMinimize)] = "settings-menu-tray-collapse-minimize-option",
        [nameof(AppSettings.ShowPresenceButtons)] = "settings-menu-discord-presence-buttons-option",
        [nameof(AppSettings.PresenceStates)] = "settings-menu-discord-presence-states-option",
        [nameof(AppSettings.CompatMode)] = "settings-menu-development-gles-option",
        [nameof(AppSettings.RobustManifestCacheTime)] = "settings-menu-development-robust-manifest-cache-time-option",
        [nameof(AppSettings.MaxVersionsToKeep)] = "settings-menu-development-max-versions-option",
        [nameof(AppSettings.MaxForkVersionsToKeep)] = "settings-menu-development-max-fork-versions-option",
        [nameof(AppSettings.ClientLogLevel)] = "development-log-level-option",
        [nameof(AppSettings.ClientCVarOverrides)] = "settings-menu-development-cvars-option",
        [nameof(AppSettings.TracyEnabled)] = "settings-menu-development-tracy-option",
        [nameof(AppSettings.TracyOnlyLocalhost)] = "settings-menu-development-tracy-localhost-option",
        [nameof(AppSettings.TracyLaunchProfiler)] = "settings-menu-development-tracy-launch-option",
        [nameof(AppSettings.RenderDocEnabled)] = "development-renderdoc-option",
        [nameof(AppSettings.CrashDumpsEnabled)] = "settings-menu-development-crash-dumps-option",
        [nameof(AppSettings.CrashDumpsRetain)] = "settings-menu-development-crash-dumps-retain-option",
    };

    public static string Get(ILocalizationManager localization, string key)
        => Keys.TryGetValue(key, out var label) ? localization[label] : key;
}
