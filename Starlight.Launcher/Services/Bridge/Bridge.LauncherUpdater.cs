using System.Runtime.InteropServices;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Models.LauncherUpdater;

namespace Starlight.Launcher.Services.Bridge;

public sealed partial class Bridge : IBridge
{
    public event Action<(long downloaded, long total)>? DownloadProgress
    {
        add => _launcherUpdater.DownloadProgress += value;
        remove => _launcherUpdater.DownloadProgress -= value;
    }

    public Task<UpdateInfo> IsUpdateAvailable() => _launcherUpdater.IsUpdateAvailable();

    public async Task<string> DownloadAsset(ReleaseAsset asset, CancellationToken ct = default) => await _launcherUpdater.DownloadAsset(asset, ct);

    public async Task RunInstallerAndExit(string downloadedPath)
    {
        try
        {
            await _localServer.StopAndWaitAsync();
        }
        catch (Exception e)
        {
            Serilog.Log.Warning(e, "Failed to stop the local server before updating");
        }

        await FlushUserDataAsync();
        await _settings.FlushPendingSavesAsync();

        if (LauncherUpdater.IsDelta(downloadedPath))
            await _launcherUpdater.ApplyDeltaAndRestart(downloadedPath);
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) || RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            await _launcherUpdater.RunInstallerAndExit(downloadedPath, AppContext.BaseDirectory);
        else
            await _launcherUpdater.RunInstallerAndExit(downloadedPath, LauncherUpdater.GetMacAppBundleRoot(AppContext.BaseDirectory));
    }

    private async Task FlushUserDataAsync()
    {
        try
        {
            await Task.WhenAll(
                _journal.FlushAsync(),
                _journalSync.FlushAsync(),
                _sharedActivity.FlushAsync(),
                _ratings.FlushAsync(),
                _gameData.FlushAsync(),
                _launchProfiles.FlushAsync())
                .WaitAsync(TimeSpan.FromSeconds(5));
        }
        catch (Exception e)
        {
            Serilog.Log.Warning(e, "Failed to save user data before updating");
        }
    }

    public void CleanupOldInstallers() => _launcherUpdater.CleanupOldInstallers();

    public string? TakeFailedUpdateReport() => LauncherUpdater.TakeFailedUpdateReport();

    public bool ShouldShowChangelog() => _launcherUpdater.ShouldShowChangelog();

    public async Task<IReadOnlyList<ChangelogEntry>> GetChangelogsToShow() => await _launcherUpdater.GetChangelogsToShow();

    public async Task<IReadOnlyList<ChangelogEntry>> GetAllChangelogs() => await _launcherUpdater.GetAllChangelogs();

    public void MarkChangelogSeen() => _launcherUpdater.MarkChangelogSeen();

    public string GetVersion() => LauncherUpdater.GetVersion();
}
