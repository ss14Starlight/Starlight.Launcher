using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using Robust.Launcher.Api.Models;
using Starlight.Launcher.UI.Models.Data;
using static Robust.Launcher.Api.Utility.Helpers;

namespace Starlight.Launcher.Services.EngineManager;
// This is an interface instead of a class because
// I was originally planning to make Steam builds bundle the engine with the Steam download.

/// <summary>
///     Manages engine installations.
/// </summary>
public interface IEngineManager
{
    string GetEnginePath(string engineVersion);
    string GetEngineSignature(string engineVersion);
    string GetEnginePublicKeyPath(string engineVersion);

    /// <summary>
    ///     True if the installed engine is signed with the Starlight key, no matter which CDN served it.
    /// </summary>
    bool IsStarlightEngine(string engineVersion);

    Task<EngineModuleManifest> GetEngineModuleManifest(CancellationToken cancel = default);

    /// <summary>
    ///     Checks up front that an engine version may run, asking the player if needed.
    /// </summary>
    Task EnsureEngineAllowedAsync(
        string engineVersion,
        EngineLaunchTrust trust,
        bool interactive = true,
        CancellationToken cancel = default);

    Task<EngineInstallationResult> DownloadEngineIfNecessary(
        string engineVersion,
        EngineLaunchTrust trust,
        DownloadProgressCallback? progress = null,
        bool interactive = true,
        CancellationToken cancel = default);

    /// <summary>
    ///     True if this engine version would come from a CDN other than the Starlight one,
    ///     i.e. installing it would ask the player first.
    /// </summary>
    Task<bool> IsEngineFromForeignSourceAsync(string engineVersion, CancellationToken cancel = default);

    /// <summary>
    /// Downloads engine module if necessary
    /// </summary>
    ///<returns>True if something new had to be installed.</returns>
    Task<bool> DownloadModuleIfNecessary(
        string moduleName,
        string moduleVersion,
        EngineModuleManifest manifest,
        EngineLaunchTrust trust,
        DownloadProgressCallback? progress = null,
        bool interactive = true,
        CancellationToken cancel = default);

    Task DoEngineCullMaybeAsync(
        SqliteConnection contenCon,
        IReadOnlyCollection<(string Module, string Version)> inUse,
        CancellationToken cancel = default);

    void ClearAllEngines();

    Task<EngineRepairResult> VerifyAndRepairAsync(CancellationToken cancel = default);

    string GetEngineModule(string moduleName, string moduleVersion);

    static string ResolveEngineModuleVersion(EngineModuleManifest manifest, string moduleName, string engineVersion)
    {
        if (!manifest.Modules.TryGetValue(moduleName, out var moduleData))
            throw new UpdateException("Unable to find engine module in manifest!");

        // Because engine modules are solely identified by *minimum* version,
        // we have to double-check that there isn't a newer version of the module available for the relevant engine.
        var engineVersionObj = Version.Parse(engineVersion);
        var selectedVersion = moduleData.Versions
            .Select(kv => new { Version = Version.Parse(kv.Key), kv.Key, kv.Value })
            .Where(kv => engineVersionObj >= kv.Version)
            .MaxBy(kv => kv.Version)
            ?? throw new UpdateException("Unable to find suitable module version in manifest!");

        // Redirect targets may be newer than the engine: the manifest vouches for them.
        var key = selectedVersion.Key;
        var versionData = selectedVersion.Value;
        var seen = new HashSet<string> { key };
        while (versionData.Redirect is { } redirect)
        {
            if (!seen.Add(redirect))
                throw new UpdateException($"Module {moduleName} has a version redirect loop in manifest!");

            if (!moduleData.Versions.TryGetValue(redirect, out var redirected))
                throw new UpdateException($"Module {moduleName} redirects to version {redirect}, which is not in manifest!");

            key = redirect;
            versionData = redirected;
        }

        return key;
    }
}

public sealed class ForeignEngineSourceException(string message) : Exception(message);

public sealed class InsecureEngineException(string message) : UpdateException(message);

public record struct EngineInstallationResult(string Version, bool Changed);

public sealed record EngineModuleManifest(
    Dictionary<string, EngineModuleData> Modules
);

public sealed record EngineModuleData(
    Dictionary<string, EngineModuleVersionData> Versions
);

public sealed record EngineModuleVersionData(
    Dictionary<string, EngineModulePlatformData> Platforms,
    bool Insecure = false,
    [property: JsonPropertyName("redirect")] string? Redirect = null
);

public sealed record EngineModulePlatformData(
    string Url,
    string Sha256,
    string Sig
);
