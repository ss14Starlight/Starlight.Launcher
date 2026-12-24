using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Utility;
using Serilog;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Services.EngineManager;

public sealed partial class EngineManagerDynamic
{
    private static readonly TimeSpan _officialManifestTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _officialManifestRetryDelay = TimeSpan.FromMinutes(1);

    private readonly RobustCdn _officialCdn = new(AppSettings.OfficialCdnUrl)
    {
        Name = AppSettings.OfficialCdnName,
        PublicKey = AppSettings.OfficialCdnPublicKey,
    };

    private TimeSpan _officialRetryAt;

    public async Task EnsureEngineAllowedAsync(
        string engineVersion,
        EngineLaunchTrust trust,
        bool interactive = true,
        CancellationToken cancel = default)
    {
#if DEVELOPMENT
        if (_settings.GetSettings().EngineOverrideEnabled)
            return;
#endif

        _ = await ResolveEngineVersionAsync(engineVersion, trust, interactive, cancel);
    }

    internal async Task<string> ResolveEngineVersionAsync(string engineVersion, EngineLaunchTrust trust, bool interactive, CancellationToken cancel)
    {
        var found = await GetVersionInfo(engineVersion, cancel: cancel) ?? throw new UpdateException("Unable to find engine version in manifest!");
        return (await ResolveSecureEngineAsync(found, trust, interactive, cancel)).Version;
    }

    private async Task<FoundVersionInfo> ResolveSecureEngineAsync(
        FoundVersionInfo found,
        EngineLaunchTrust trust,
        bool interactive,
        CancellationToken cancel)
    {
        var insecure = found.Info.Insecure;
        if (!insecure && trust != EngineLaunchTrust.NullLink)
            insecure = await GetOfficialVersionInfo(found.Version, followRedirects: false, refresh: true, cancel) is { Info.Insecure: true };

        if (!insecure)
            return found;

        if (found.Info.Insecure || trust == EngineLaunchTrust.Untrusted)
        {
            if (await GetOfficialPatchedEngineAsync(found.Version, refresh: true, cancel) is { } patched)
            {
                Log.Information("Engine {Version} is insecure, using {Patched} from the official CDN", found.Version, patched.Version);
                return patched;
            }

            if (trust == EngineLaunchTrust.Untrusted)
                throw new InsecureEngineException($"Engine {found.Version} is insecure and has no patched replacement");
        }

        await ConfirmInsecureAsync(found.Version, interactive, cancel);
        return found;
    }

    private async Task ConfirmInsecureAsync(string version, bool interactive, CancellationToken cancel)
    {
        Log.Warning("Engine {Version} is insecure", version);

        if (!interactive)
            throw new InsecureEngineException($"Engine {version} is insecure, not asking the player outside of a launch");

        if (!await _sourceGuard.ConfirmInsecureAsync(version, cancel))
            throw new OperationCanceledException($"Player declined insecure engine {version}");
    }

    private async Task<FoundVersionInfo?> GetOfficialPatchedEngineAsync(string version, bool refresh, CancellationToken cancel)
    {
        if (!_cdns.Cdns.Any(c => IsSameKey(c.PublicKey, _officialCdn.PublicKey)))
            return null;

        var patched = await GetOfficialVersionInfo(version, followRedirects: true, refresh, cancel);

        return patched is { Info.Insecure: false } && RidUtility.FindBestRid(patched.Info.Platforms.Keys) != null
            ? patched
            : null;
    }

    private static bool IsSameKey(string a, string b)
        => string.Equals(a.ReplaceLineEndings("\n").Trim(), b.ReplaceLineEndings("\n").Trim(), StringComparison.Ordinal);

    private async Task<FoundVersionInfo?> GetOfficialVersionInfo(string version, bool followRedirects, bool refresh, CancellationToken cancel)
    {
        await _manifestSemaphore.WaitAsync(cancel);
        try
        {
            var cache = GetOrCreateCache(_officialCdn);
            var expired = cache.Versions == null || cache.ValidUntil <= _manifestStopwatch.Elapsed;

            if (refresh && expired && _officialRetryAt <= _manifestStopwatch.Elapsed)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                timeout.CancelAfter(_officialManifestTimeout);

                try
                {
                    await UpdateBuildManifest(_officialCdn, cache, timeout.Token);
                }
                catch (Exception e) when (!cancel.IsCancellationRequested)
                {
                    _officialRetryAt = _manifestStopwatch.Elapsed + _officialManifestRetryDelay;
                    Log.Warning(e, "Can't check engine {Version} against the official CDN, using the last known manifest if there is one", version);
                }
            }

            return FindVersionInfoInCached(_officialCdn, cache, version, followRedirects);
        }
        finally
        {
            _ = _manifestSemaphore.Release();
        }
    }
}
