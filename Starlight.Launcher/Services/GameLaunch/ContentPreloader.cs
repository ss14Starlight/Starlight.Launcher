using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Utility;
using Serilog;
using Starlight.Launcher.Services.Network;
using Starlight.Launcher.Services.ServerStatus;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Services.GameLaunch;

public sealed class ContentPreloader(SettingsService settings, Connector connector, Updater updater, NullLinkServers nullLink, MeteredConnection connection)
{
    private static readonly TimeSpan _startupDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan _interval = TimeSpan.FromMinutes(15);

    private static readonly TimeSpan _wakeDelay = TimeSpan.FromSeconds(15);

    private static readonly TimeSpan _watchInterval = TimeSpan.FromSeconds(15);

    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _wake = new(0, 1);
    private IDisposable? _settingsSubscription;

    public void Start()
    {
        settings.FavoritesChanged += Wake;
        _settingsSubscription = settings.Subscribe(
            s => (s.PreloadFavoriteContent, s.PreloadScheduleEnabled, s.PreloadScheduleStart, s.PreloadScheduleEnd, s.PreloadPauseOnMetered),
            _ => Wake());
        _ = Task.Run(() => RunAsync(_cts.Token));
    }

    public void Stop()
    {
        settings.FavoritesChanged -= Wake;
        _settingsSubscription?.Dispose();
        _cts.Cancel();
    }

    private void Wake()
    {
        try
        {
            _ = _wake.Release();
        }
        catch (SemaphoreFullException)
        {
        }
    }

    private async Task RunAsync(CancellationToken cancel)
    {
        try
        {
            await Task.Delay(_startupDelay, cancel);

            while (true)
            {
                await CompactContentAsync(cancel);

                await RunPassAsync(cancel);

                if (await _wake.WaitAsync(GetNextPassDelay(), cancel))
                    await Task.Delay(_wakeDelay, cancel);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task RunPassAsync(CancellationToken cancel)
    {
        if (!IsIdle() || !await IsAllowedAsync(cancel))
            return;

        using var pass = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        var watch = CancelWhenDisallowedAsync(pass);

        try
        {
            await PreloadFavoritesAsync(pass.Token);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException) when (pass.IsCancellationRequested)
        {
            Log.Debug("Favorite content preload paused by its settings");
        }
        catch (Exception e)
        {
            Log.Error(e, "Favorite content preload pass failed");
        }
        finally
        {
            await pass.CancelAsync();
            await watch;
        }
    }

    private async Task CancelWhenDisallowedAsync(CancellationTokenSource pass)
    {
        try
        {
            do
                await Task.Delay(_watchInterval, pass.Token);
            while (await IsAllowedAsync(pass.Token));

            await pass.CancelAsync();
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task<bool> IsAllowedAsync(CancellationToken cancel)
    {
        var appSettings = settings.GetSettings();

        return appSettings.PreloadFavoriteContent
            && GetTimeUntilScheduled(appSettings) == TimeSpan.Zero
            && !(appSettings.PreloadPauseOnMetered && await connection.IsMeteredAsync(cancel));
    }

    private static TimeSpan GetTimeUntilScheduled(AppSettings appSettings)
        => appSettings.PreloadScheduleEnabled
            ? PreloadSchedule.UntilOpen(appSettings.PreloadScheduleStart, appSettings.PreloadScheduleEnd, TimeOnly.FromDateTime(DateTime.Now))
            : TimeSpan.Zero;

    private TimeSpan GetNextPassDelay()
    {
        var untilScheduled = GetTimeUntilScheduled(settings.GetSettings());
        return untilScheduled > TimeSpan.Zero && untilScheduled < _interval
            ? untilScheduled + TimeSpan.FromSeconds(1)
            : _interval;
    }

    private async Task CompactContentAsync(CancellationToken cancel)
    {
        if (connector.ActiveLaunches > 0)
            return;

        try
        {
            await updater.TryCompactContentAsync(cancel);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            Log.Debug("Content DB compaction gave way to another operation");
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Log.Warning(e, "Failed to compact content DB");
        }
    }

    private bool IsIdle()
        => settings.GetSettings().PreloadFavoriteContent
            && connector.ActiveLaunches == 0
            && !updater.IsUpdating;

    private async Task PreloadFavoritesAsync(CancellationToken cancel)
    {
        if (!IsIdle())
            return;

        var appSettings = settings.GetSettings();

        var maxBuilds = Math.Max(0, appSettings.MaxVersionsToKeep - 1);
        var maxForkBuilds = Math.Max(1, appSettings.MaxForkVersionsToKeep);

        var builds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var forkBuilds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var favorite in settings.GetFavorites())
        {
            if (builds.Count >= maxBuilds)
                break;

            if (!IsIdle())
                return;

            if (await GetBuildAsync(favorite.Address, cancel) is not { } build)
                continue;

            var key = $"{build.ForkId}/{build.ManifestHash ?? build.Hash ?? build.Version}/{build.EngineVersion}";
            if (builds.Contains(key))
                continue;

            if (forkBuilds.GetValueOrDefault(build.ForkId) >= maxForkBuilds)
                continue;

            _ = builds.Add(key);
            forkBuilds[build.ForkId] = forkBuilds.GetValueOrDefault(build.ForkId) + 1;

            Log.Debug("Preloading content for favorite {Address}: {ForkId}/{Version}", favorite.Address, build.ForkId, build.Version);

            try
            {
                var trust = await nullLink.GetTrustAsync(favorite.Address, cancel);
                if (!await updater.TryPreloadAsync(build, trust, cancel))
                    return;
            }
            catch (OperationCanceledException e) when (!cancel.IsCancellationRequested && !NetworkTimeout.IsTimeout(e))
            {
                Log.Debug("Favorite content preload gave way to another update");
                return;
            }
            catch (Exception e) when (e is not OperationCanceledException || NetworkTimeout.IsTimeout(e))
            {
                Log.Warning(e, "Failed to preload content for favorite {Address}", favorite.Address);
            }
        }
    }

    private async Task<ServerBuildInformation?> GetBuildAsync(string address, CancellationToken cancel)
    {
        ServerInfo info;
        try
        {
            (info, _, _) = await connector.GetServerInfoAsync(address, cancel);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Log.Debug(e, "Can't get server info of favorite {Address} for preloading", address);
            return null;
        }

        if (info.PrivacyPolicy is { } policy
            && (!settings.HasAcceptedPrivacyPolicy(policy.Identifier, out var accepted) || accepted != policy.Version))
        {
            return null;
        }

        return info.BuildInformation;
    }
}
