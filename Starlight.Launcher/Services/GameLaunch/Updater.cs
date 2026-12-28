using Avalonia.Threading;
using Dapper;
using Microsoft.Data.Sqlite;
using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Models.ContentManagement;
using Robust.Launcher.Api.Utility;
using Serilog;
using Starlight.Launcher.Services.ContentManagement;
using Starlight.Launcher.Services.Discord;
using Starlight.Launcher.Services.EngineManager;
using Starlight.Launcher.Services.GameLaunch;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.DiscordRichPresence;
using Starlight.Launcher.UI.Models.Updater;
using System.Diagnostics;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Starlight.Launcher.Services;

public sealed partial class Updater(IEngineManager engineManager, HttpClient http, SettingsService settings, ContentManager manager, DiscordRichPresence presence)
{
    private const int ManifestDownloadProtocolVersion = 1;

    // How many bytes a compression attempt needs to save to be considered "worth it".
    private const int CompressionSavingsThreshold = 10;

    // Pauses before each automatic retry of a download that failed on a network error.
    // Content blobs that made it are kept as an interrupted download, so each retry only fetches the rest.
    private static readonly TimeSpan[] _retryDelays =
    [
        TimeSpan.FromSeconds(2),
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(10),
        TimeSpan.FromSeconds(20),
    ];

    internal TimeSpan CheckpointInterval { get; init; } = TimeSpan.FromSeconds(5);

    private static readonly IDeserializer _resourceManifestDeserializer =
        new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .IgnoreUnmatchedProperties()
            .Build();

    private readonly IEngineManager _engineManager = engineManager;
    private readonly HttpClient _http = http;
    private readonly SettingsService _settings = settings;
    private readonly ContentManager _manager = manager;
    private readonly DiscordRichPresence _presence = presence;

    // Note: these get updated from different threads. Observe responsibly.
    public UpdateStatus Status { get; private set; }
    public (long downloaded, long total, ProgressUnit unit)? Progress { get; private set; }
    public long? ProgressBytes { get; private set; }
    public (int attempt, int max)? Retry { get; private set; }

    private readonly SemaphoreSlim _updateLock = new(1, 1);

    public bool IsUpdating => _updateLock.CurrentCount == 0;

    private volatile YieldingRun? _preload;

    private volatile YieldingRun? _exclusive;

    public Task<ContentLaunchInfo> RunUpdateForLaunchAsync(ServerBuildInformation buildInformation, EngineLaunchTrust trust, CancellationToken cancel = default) => GuardUpdateAsync(() => RunUpdate(buildInformation, trust, true, cancel), cancel);

    public Task<ContentLaunchInfo> InstallContentBundleForLaunchAsync(ZipArchive archive, byte[] zipHash, ContentBundleMetadata metadata, CancellationToken cancel = default) => GuardUpdateAsync(() => InstallContentBundle(archive, zipHash, metadata, cancel), cancel);

    public async Task<bool> TryPreloadAsync(ServerBuildInformation buildInformation, EngineLaunchTrust trust, CancellationToken cancel)
    {
        if (!_updateLock.Wait(0, cancel))
            return false;

        var run = new YieldingRun(CancellationTokenSource.CreateLinkedTokenSource(cancel));
        _preload = run;

        try
        {
            // A foreign engine needs the player's consent, which a background preload must not ask for.
            if (!string.IsNullOrEmpty(buildInformation.EngineVersion)
                && await _engineManager.IsEngineFromForeignSourceAsync(buildInformation.EngineVersion, run.Cts.Token))
            {
                Log.Debug("Not preloading {ForkId}/{Version}: engine {EngineVersion} is not on the Starlight CDN",
                    buildInformation.ForkId, buildInformation.Version, buildInformation.EngineVersion);
                return true;
            }

            using var background = DownloadThrottle.EnterBackground();
            var installed = await RunUpdate(buildInformation, trust, false, run.Cts.Token);

            Status = UpdateStatus.CullingEngine;
            await CullEngineVersionsMaybe(installed.ModuleInfo, run.Cts.Token);
            return true;
        }
        catch (ForeignEngineSourceException e)
        {
            Log.Debug(e, "Preload of {ForkId}/{Version} stopped at a foreign engine", buildInformation.ForkId, buildInformation.Version);
            return true;
        }
        catch (InsecureEngineException e)
        {
            Log.Debug(e, "Preload of {ForkId}/{Version} stopped at an insecure engine", buildInformation.ForkId, buildInformation.Version);
            return true;
        }
        finally
        {
            _preload = null;
            Status = UpdateStatus.Ready;
            Progress = null;
            ProgressBytes = null;
            Retry = null;
            _ = _updateLock.Release();
            run.Done.SetResult();
            run.Cts.Dispose();
        }
    }

    /// <summary>
    /// Returns unused space of the content DB to the disk, unless an update is running.
    /// </summary>
    public async Task TryCompactContentAsync(CancellationToken cancel)
    {
        if (!_updateLock.Wait(0, cancel))
            return;

        var run = new YieldingRun(CancellationTokenSource.CreateLinkedTokenSource(cancel));
        _preload = run;

        try
        {
            await _manager.Compact(run.Cts.Token);
        }
        finally
        {
            _preload = null;
            _ = _updateLock.Release();
            run.Done.SetResult();
            run.Cts.Dispose();
        }
    }

    public async Task TryCullEnginesAsync(IReadOnlyCollection<(string Module, string Version)> inUse, CancellationToken cancel = default)
    {
        if (!_updateLock.Wait(0, cancel))
            return;

        var run = new YieldingRun(CancellationTokenSource.CreateLinkedTokenSource(cancel));
        _preload = run;

        try
        {
            await CullEngineVersionsMaybe(inUse, run.Cts.Token);
        }
        catch (OperationCanceledException) when (run.Cts.IsCancellationRequested)
        {
            Log.Debug("Engine culling gave way to another operation");
        }
        finally
        {
            _preload = null;
            _ = _updateLock.Release();
            run.Done.SetResult();
            run.Cts.Dispose();
        }
    }

    public Task CancelPreloadAsync() => CancelRunAsync(_preload);

    private static Task CancelRunAsync(YieldingRun? run)
    {
        if (run is null)
            return Task.CompletedTask;

        try
        {
            run.Cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        return run.Done.Task;
    }

    public async Task<(bool Ran, T Result)> TryRunExclusiveAsync<T>(Func<CancellationToken, Task<T>> func, CancellationToken cancel = default)
    {
        await CancelPreloadAsync();

        if (!_updateLock.Wait(0, cancel))
            return (false, default!);

        var run = new YieldingRun(CancellationTokenSource.CreateLinkedTokenSource(cancel));
        _exclusive = run;

        try
        {
            return (true, await func(run.Cts.Token));
        }
        finally
        {
            _exclusive = null;
            _ = _updateLock.Release();
            run.Done.SetResult();
            run.Cts.Dispose();
        }
    }

    private async Task<T> GuardUpdateAsync<T>(Func<Task<T>> func, CancellationToken cancel)
    {
        _ = CancelPreloadAsync();

        if (_exclusive is { } maintenance)
        {
            Log.Information("Cancelling content maintenance to start the update");
            _ = CancelRunAsync(maintenance);
        }

        if (!_updateLock.Wait(0, cancel))
        {
            Log.Information("Another update is in progress, waiting for it to finish");
            await _updateLock.WaitAsync(cancel);
        }

        _presence.SetActive(PresenceState.DownloadingContent, true);

        try
        {
            var ret = await func();
            Status = UpdateStatus.Ready;
            return ret;
        }
        catch (OperationCanceledException e) when (!NetworkTimeout.IsTimeout(e))
        {
            throw;
        }
        catch (Exception e)
        {
            Status = UpdateStatus.Error;
            Log.Error(e, "Exception while trying to run updates");
            throw;
        }
        finally
        {
            Progress = null;
            ProgressBytes = null;
            Retry = null;
            _presence.SetActive(PresenceState.DownloadingContent, false);
            _ = _updateLock.Release();
        }
    }

    private async Task<ContentLaunchInfo> RunUpdate(
        ServerBuildInformation buildInfo,
        EngineLaunchTrust trust,
        bool interactive,
        CancellationToken cancel)
    {
        Status = UpdateStatus.CheckingClientUpdate;

        await EnsureEngineAllowedAsync(buildInfo.EngineVersion, trust, interactive, cancel);

        // Both content downloading and engine downloading MAY need the manifest.
        // So use a Lazy<Task<T>> to avoid loading it twice.
        var moduleManifest = NewModuleManifest(cancel);

        await using var con = await _manager.GetSqliteConnectionAsync(cancel);
        var versionRowId = await RetryTransientAsync(
            () => Task.Run(
                () => TouchOrDownloadContentUpdateTransacted(buildInfo, con, moduleManifest, cancel),
                CancellationToken.None),
            () => moduleManifest = ResetIfFaulted(moduleManifest, cancel),
            cancel);

        Log.Debug("Checking to cull old content versions...");

        await Task.Run(() => CullOldContentVersions(con), CancellationToken.None);

        return await InstallEnginesForVersion(con, moduleManifest, versionRowId, trust, interactive, cancel);
    }

    // Asked before downloading any content, so nobody waits for a download only to be refused afterwards.
    private async Task EnsureEngineAllowedAsync(string? engineVersion, EngineLaunchTrust trust, bool interactive, CancellationToken cancel)
    {
        if (string.IsNullOrEmpty(engineVersion))
            return;

        _ = await RetryTransientAsync(
            async () =>
            {
                await _engineManager.EnsureEngineAllowedAsync(engineVersion, trust, interactive, cancel);
                return true;
            },
            null,
            cancel);
    }

    private async Task<ContentLaunchInfo> InstallContentBundle(
        ZipArchive archive,
        byte[] zipHash,
        ContentBundleMetadata metadata,
        CancellationToken cancel)
    {
        Status = UpdateStatus.CheckingClientUpdate;

        await EnsureEngineAllowedAsync(metadata.EngineVersion, EngineLaunchTrust.AskPlayer, true, cancel);

        await using var con = await _manager.GetSqliteConnectionAsync(cancel);

        Status = UpdateStatus.LoadingContentBundle;

        // Both content downloading and engine downloading MAY need the manifest.
        // So use a Lazy<Task<T>> to avoid loading it twice.
        var moduleManifest = NewModuleManifest(cancel);

        var versionId = await Task.Run(async () =>
        {
            // The launcher interprets a "content bundle" zip differently from one loaded via server download.
            // As such, we must keep these distinct in the database, even if the file is the same.
            // We do this by just doing another unique transformation on the hash.
            var transformedZipHash = TransformContentBundleZipHash(zipHash);
            var transformedZipHashHex = Convert.ToHexString(transformedZipHash);

            Log.Debug(
                "Real zip file hash is {Hash}. Transformed is {TransformedHash}",
                Convert.ToHexString(zipHash),
                transformedZipHashHex
            );

            Log.Debug("Checking if we already have this content bundle ingested...");
            var existing = CheckExisting(
                con,
                new ServerBuildInformation { Hash = transformedZipHashHex }
            );

            long? baseBuildId = null;
            if (existing == null && metadata.BaseBuild is not null)
            {
                Log.Debug("Content bundle has base build info, downloading...");

                baseBuildId = await TouchOrDownloadContentUpdateTransacted(
                    metadata.GetBaseBuildInformation(),
                    con,
                    moduleManifest,
                    cancel);
            }

            await using var transaction = con.BeginTransaction();

            long versionId;
            if (existing == null)
            {
                versionId = con.ExecuteScalar<long>(
                    @"INSERT INTO ContentVersion(Hash, ForkId, ForkVersion, LastUsed, ZipHash)
                    VALUES (zeroblob(32), 'AnonymousContentBundle', @ForkVersion, datetime('now'), @ZipHash)
                    RETURNING Id",
                    new
                    {
                        ZipHash = transformedZipHash,
                        ForkVersion = transformedZipHashHex
                    }
                );

                Log.Debug("Did not already have this content bundle, ingesting as new version {Version}", versionId);

                if (baseBuildId is not null)
                {
                    // Copy base build manifest into new version before loading the rest of the zip contents.
                    _ = con.Execute(
                        @"INSERT INTO ContentManifest (VersionId, Path, ContentId)
                        SELECT @NewVersion, Path, ContentId
                        FROM ContentManifest
                        WHERE VersionId = @OldVersion",
                        new
                        {
                            NewVersion = versionId,
                            OldVersion = baseBuildId
                        }
                    );
                }

                Status = UpdateStatus.LoadingIntoDb;

                Log.Debug("Ingesting zip file...");
                ZipIngest(con, versionId, archive, true, cancel);

                // Insert real manifest hash into the database.
                var manifestHash = GenerateContentManifestHash(con, versionId);
                _ = con.Execute("UPDATE ContentVersion SET Hash = @Hash WHERE Id = @Version",
                    new { Hash = manifestHash, Version = versionId });

                Log.Debug("Manifest hash of new version is {Hash}", Convert.ToHexString(manifestHash));
                Log.Debug("Resolving content dependencies...");

                if (baseBuildId is not { } baseId
                    || !TryCopyContentDependencies(con, versionId, baseId, metadata.EngineVersion))
                {
                    await ResolveContentDependencies(con, versionId, metadata.EngineVersion, moduleManifest);
                }
            }
            else
            {
                Log.Debug("Already had content bundle, updating last used time.");

                TouchVersion(con, existing.Id);
                versionId = existing.Id;
            }

            Status = UpdateStatus.CommittingDownload;

            transaction.Commit();

            Log.Debug("Checking to cull old content versions...");

            CullOldContentVersions(con);

            return versionId;
        }, CancellationToken.None);

        return await InstallEnginesForVersion(con, moduleManifest, versionId, EngineLaunchTrust.AskPlayer, true, cancel);
    }

    private async Task<ContentLaunchInfo> InstallEnginesForVersion(
        SqliteConnection con,
        Lazy<Task<EngineModuleManifest>> moduleManifest,
        long versionRowId,
        EngineLaunchTrust trust,
        bool interactive,
        CancellationToken cancel)
    {
        (string, string)[] modules;

        {
            Status = UpdateStatus.CheckingClientUpdate;
            modules = [.. con.Query<(string, string)>(
                "SELECT ModuleName, moduleVersion FROM ContentEngineDependency WHERE VersionId = @Version",
                new { Version = versionRowId })];

            var robustIndex = Array.FindIndex(modules, m => m.Item1 == "Robust");
            if (robustIndex < 0)
                throw new UpdateException("Content version has no engine dependency!");

            // Engine version may change here due to manifest version redirects.
            var engineVersion = await RetryTransientAsync(
                () => InstallEngineVersionIfMissing(modules[robustIndex].Item2, trust, interactive, cancel),
                null,
                cancel);
            modules[robustIndex] = ("Robust", engineVersion);

            for (var index = 0; index < modules.Length; index++)
            {
                if (index == robustIndex)
                    continue;

                var (name, storedVersion) = modules[index];
                var version = await RetryTransientAsync(
                    async () =>
                    {
                        Status = UpdateStatus.DownloadingEngineModules;

                        var manifest = await moduleManifest.Value;

                        // Stored version may be outdated: module could get a fixed release or a redirect since then.
                        var resolved = IEngineManager.ResolveEngineModuleVersion(manifest, name, engineVersion);

                        _ = await _engineManager.DownloadModuleIfNecessary(
                            name,
                            resolved,
                            manifest,
                            trust,
                            DownloadProgressCallback,
                            interactive,
                            cancel);
                        return resolved;
                    },
                    () => moduleManifest = ResetIfFaulted(moduleManifest, cancel),
                    cancel);

                modules[index] = (name, version);
                if (version == storedVersion)
                    continue;

                Log.Information("Module {ModuleName} resolved to {ModuleVersion}, was {OldModuleVersion}", name, version, storedVersion);

                // Engine culling deletes everything not listed in this table, including what was just installed.
                _ = con.Execute(
                    @"UPDATE ContentEngineDependency SET ModuleVersion = @ModVersion
                        WHERE VersionId = @Version AND ModuleName = @ModName",
                    new { Version = versionRowId, ModName = name, ModVersion = version });
            }
        }

        Status = UpdateStatus.CommittingDownload;

        Log.Information("Update done!");
        return new ContentLaunchInfo(versionRowId, modules);
    }

    private async Task<T> RetryTransientAsync<T>(Func<Task<T>> attempt, Action? beforeRetry, CancellationToken cancel)
    {
        for (var i = 0; ; i++)
        {
            DownloadErrorKind kind;
            try
            {
                var result = await attempt();
                Retry = null;
                return result;
            }
            catch (Exception e) when (!cancel.IsCancellationRequested
                && (kind = TransientDownloadError.Classify(e)) != DownloadErrorKind.Fatal
                && i < MaxRetries(kind))
            {
                var delay = _retryDelays[i];
                var maxAttempts = MaxRetries(kind) + 1;
                Log.Warning(e, "Download failed on a network error ({Kind}), retrying in {Delay} (attempt {Attempt}/{Max})",
                    kind, delay, i + 2, maxAttempts);

                Progress = null;
                ProgressBytes = null;
                Retry = (i + 2, maxAttempts);
                Status = UpdateStatus.RetryingDownload;

                await Task.Delay(delay, cancel);
                beforeRetry?.Invoke();
            }
        }
    }

    private const int MaxOfflineRetries = 1;

    private static int MaxRetries(DownloadErrorKind kind)
        => kind == DownloadErrorKind.Offline ? MaxOfflineRetries : _retryDelays.Length;

    private Lazy<Task<EngineModuleManifest>> NewModuleManifest(CancellationToken cancel)
        => new(() => _engineManager.GetEngineModuleManifest(cancel));

    private Lazy<Task<EngineModuleManifest>> ResetIfFaulted(Lazy<Task<EngineModuleManifest>> manifest, CancellationToken cancel)
        => manifest is { IsValueCreated: true, Value.IsFaulted: true } ? NewModuleManifest(cancel) : manifest;

    private void CullOldContentVersions(SqliteConnection con)
    {
        using var tx = con.BeginTransaction();

        Status = UpdateStatus.CullingContent;

        var anythingRemoved = false;

        //
        // Cull old content versions.
        //

        // We keep at most MaxVersionsToKeep TOTAL.
        // We keep at most MaxForkVersionsToKeep of a specific ForkID.
        // Old builds get culled first.

        var settings = _settings.GetSettings();

        var maxVersions = Math.Max(1, settings.MaxVersionsToKeep);
        var maxForkVersions = Math.Max(1, settings.MaxForkVersionsToKeep);

        var versions = con.Query<ContentVersion>("SELECT * FROM ContentVersion ORDER BY LastUsed DESC").ToArray();

        // NOTE: GetRunningClientVersions may modify DB, best to let it commit for cleanup.
        var usedVersions = ContentManager.GetRunningClientVersions(con);

        var forkCounts = versions.Select(x => x.ForkId).Distinct().ToDictionary(x => x, _ => 0);

        var totalCount = 0;
        foreach (var version in versions)
        {
            ref var count = ref CollectionsMarshal.GetValueRefOrAddDefault(forkCounts, version.ForkId, out _);

            var keep = count < maxForkVersions && totalCount < maxVersions;
            if (keep)
            {
                count++;
                totalCount++;
            }
            else if (usedVersions.Contains(version.Id))
            {
                Log.Debug(
                    "Not culling version {ForkId}/{ForkVersion}: in use by running client",
                    version.ForkId,
                    version.ForkVersion);
            }
            else
            {
                Log.Debug("Culling version {ForkId}/{ForkVersion}", version.ForkId, version.ForkVersion);
                _ = con.Execute("DELETE FROM ContentVersion WHERE Id = @Id", new { version.Id });
                anythingRemoved = true;
            }
        }

        //
        // Cull old interrupted downloads.
        //

        var interruptedKeepHours = settings.InterruptibleDownloadKeepHours;
        var affected = con.Execute(
            "DELETE FROM InterruptedDownload WHERE Added < @Threshold",
            new { Threshold = DateTime.UtcNow - TimeSpan.FromHours(interruptedKeepHours) });

        if (affected > 0)
        {
            Log.Debug("Deleted {DeletedCount} old interrupted downloads", affected);
            anythingRemoved = true;
        }

        if (anythingRemoved)
        {
            var rows = con.Execute("""
                DELETE FROM Content
                WHERE Id NOT IN (SELECT ContentId FROM ContentManifest)
                    AND Id NOT IN (SELECT ContentId FROM InterruptedDownloadContent)
                """);
            Log.Debug("Culled {RowsCulled} orphaned content blobs", rows);
        }

        tx.Commit();

        CullPartialZips(settings);

        if (usedVersions.Count > 0)
            return;

        try
        {
            ContentManager.ReleaseFreePages(con);
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to shrink content DB after culling");
        }
    }

    private static ContentVersion? CheckExisting(SqliteConnection con, ServerBuildInformation buildInfo)
    {
        // Check if we already have this version installed in the content DB.

        Log.Debug(
            "Checking to see if we already have version for fork {ForkId}/{ForkVersion} ZipHash: {ZipHash} ManifestHash: {ManifestHash}",
            buildInfo.ForkId, buildInfo.Version, buildInfo.Hash, buildInfo.ManifestHash);

        // We ORDER BY ... DESC so that a hopeful exact match always comes first.
        // This way, we avoid DuplicateExistingVersion() unless absolutely necessary.

        ContentVersion? found;
        if (buildInfo.ManifestHash is { } manifestHashHex)
        {
            // Manifest hash is ultimate source of truth.
            var hash = Convert.FromHexString(manifestHashHex);

            found = con.QueryFirstOrDefault<ContentVersion>(
                "SELECT * FROM ContentVersion cv "
                    + "WHERE Hash = @Hash "
                    + "ORDER BY ForkVersion = @ForkVersion "
                    + "AND ForkId = @ForkId "
                    + "AND (SELECT ModuleVersion FROM ContentEngineDependency ced WHERE ced.VersionId = cv.Id AND ModuleName = 'Robust') = @EngineVersion "
                    + "DESC",
                new { Hash = hash, ForkVersion = buildInfo.Version, buildInfo.ForkId, buildInfo.EngineVersion });
        }
        else if (buildInfo.Hash is { } hashHex)
        {
            // If the server ONLY provides a zip hash, look up purely by it.
            var hash = Convert.FromHexString(hashHex);

            found = con.QueryFirstOrDefault<ContentVersion>(
                "SELECT * FROM ContentVersion cv WHERE ZipHash = @ZipHash "
                    + "ORDER BY ForkVersion = @ForkVersion "
                    + "AND ForkId = @ForkId "
                    + "AND (SELECT ModuleVersion FROM ContentEngineDependency ced WHERE ced.VersionId = cv.Id AND ModuleName = 'Robust') = @EngineVersion "
                    + "DESC",
                new { ZipHash = hash, ForkVersion = buildInfo.Version, buildInfo.ForkId, buildInfo.EngineVersion });
        }
        else
        {
            // If no hash, just use forkID/Version and hope for the best.
            // Why do I even support this?
            // Testing I guess?

            found = con.QueryFirstOrDefault<ContentVersion>(
                "SELECT * FROM ContentVersion cv WHERE ForkId = @ForkId AND ForkVersion = @Version "
                    + "ORDER BY (SELECT ModuleVersion FROM ContentEngineDependency ced WHERE ced.VersionId = cv.Id AND ModuleName = 'Robust') = @EngineVersion "
                    + "DESC",
                new { buildInfo.ForkId, buildInfo.Version, buildInfo.EngineVersion });
        }

        if (found == null)
        {
            Log.Debug("Did not find matching version");
            return null;
        }

        Log.Debug("Found matching version: {Version}", found.Id);

        return found;
    }

    private async Task<long> TouchOrDownloadContentUpdate(
        ServerBuildInformation buildInfo,
        SqliteConnection con,
        Lazy<Task<EngineModuleManifest>> moduleManifest,
        TransactedDownloadState state,
        CancellationToken cancel)
    {
        // Check if we already have this version KNOWN GOOD installed in the content DB.
        var existingVersion = CheckExisting(con, buildInfo);

        long versionId;
        var engineVersion = buildInfo.EngineVersion;
        versionId = existingVersion == null
            ? await DownloadNewVersion(buildInfo, con, moduleManifest, state, engineVersion, cancel)
            : await DuplicateExistingVersion(buildInfo, con, moduleManifest, existingVersion, engineVersion);

        Status = UpdateStatus.CommittingDownload;

        return versionId;
    }

    private async Task<long> TouchOrDownloadContentUpdateTransacted(
        ServerBuildInformation buildInfo,
        SqliteConnection con,
        Lazy<Task<EngineModuleManifest>> moduleManifest,
        CancellationToken cancel)
    {
        await using var state = new TransactedDownloadState(con);

        long versionId;
        try
        {
            versionId = await TouchOrDownloadContentUpdate(buildInfo, con, moduleManifest, state, cancel);
        }
        // Avoid catching SQLite exceptions.
        // Those probably indicate it's unsafe for us to go any further so avoid making anything worse.
        catch (Exception e) when (e is not SqliteException)
        {
            if (state.UnsavedContentEntries.Count > 0)
            {
                Status = UpdateStatus.CommittingDownload;

                Log.Error(
                    "Exception occured while downloading, saving {InterruptedCount} more blobs as interrupted",
                    state.UnsavedContentEntries.Count);

                state.Checkpoint();
            }

            throw;
        }

        state.Complete();

        return versionId;
    }

    private static async Task<long> DuplicateExistingVersion(
        ServerBuildInformation buildInfo,
        SqliteConnection con,
        Lazy<Task<EngineModuleManifest>> moduleManifest,
        ContentVersion existingVersion,
        string engineVersion)
    {
        long versionId;

        // If version info does not match server-provided info exactly,
        // we have to create a clone with the different data.
        // This can happen if the server, for some reason,
        // reports a different ForkID/version/engine version for a zip file we already have.

        var curEngineVersion =
            con.ExecuteScalar<string>(
                "SELECT ModuleVersion FROM ContentEngineDependency WHERE ModuleName = 'Robust' AND VersionId = @Version",
                new { Version = existingVersion.Id });

        var changedFork = buildInfo.ForkId != existingVersion.ForkId
            || buildInfo.Version != existingVersion.ForkVersion;
        var changedEngineVersion = engineVersion != curEngineVersion;

        if (changedFork || changedEngineVersion)
        {
            Log.Debug("Mismatching ContentVersion info, duplicating to new entry");

            versionId = con.ExecuteScalar<long>(
                @"INSERT INTO ContentVersion (Hash, ForkId, ForkVersion, LastUsed, ZipHash)
                    VALUES (@Hash, @ForkId, @ForkVersion, datetime('now'), @ZipHash)
                    RETURNING Id", new
                {
                    existingVersion.Hash,
                    buildInfo.ForkId,
                    ForkVersion = buildInfo.Version,
                    existingVersion.ZipHash
                });

            // Copy entire manifest over.
            _ = con.Execute(@"
                    INSERT INTO ContentManifest (VersionId, Path, ContentId)
                    SELECT @NewVersion, Path, ContentId
                    FROM ContentManifest
                    WHERE VersionId = @OldVersion",
                new
                {
                    NewVersion = versionId,
                    OldVersion = existingVersion.Id
                });

            if (changedEngineVersion)
            {
                _ = con.Execute(@"
                        INSERT INTO ContentEngineDependency (VersionId, ModuleName, ModuleVersion)
                        VALUES (@VersionId, 'Robust', @EngineVersion)",
                    new
                    {
                        EngineVersion = engineVersion,
                        VersionId = versionId
                    });

                // Recalculate module dependencies.
                var oldDependencies = con.Query<string>(@"
                        SELECT ModuleName
                        FROM ContentEngineDependency
                        WHERE VersionId = @OldVersion AND ModuleName != 'Robust'", new
                {
                    OldVersion = existingVersion.Id
                })
                    .ToArray();

                if (oldDependencies.Length > 0)
                {
                    var manifest = await moduleManifest.Value;

                    foreach (var module in oldDependencies)
                    {
                        var version = IEngineManager.ResolveEngineModuleVersion(manifest, module, engineVersion);

                        _ = con.Execute(@"
                                INSERT INTO ContentEngineDependency(VersionId, ModuleName, ModuleVersion)
                                VALUES (@Version, @ModName, @ModVersion)",
                            new
                            {
                                Version = versionId,
                                ModName = module,
                                ModVersion = version
                            });
                    }
                }
            }
            else
            {
                // Copy module dependencies.
                _ = con.Execute(@"
                    INSERT INTO ContentEngineDependency (VersionId, ModuleName, ModuleVersion)
                    SELECT @NewVersion, ModuleName, ModuleVersion
                    FROM ContentEngineDependency
                    WHERE VersionId = @OldVersion",
                    new
                    {
                        NewVersion = versionId,
                        OldVersion = existingVersion.Id
                    });
            }
        }
        else
        {
            versionId = existingVersion.Id;
            // If we do have an exact match we are not changing anything, *except* the LastUsed column.
            TouchVersion(con, versionId);
        }

        return versionId;
    }

    private static void TouchVersion(SqliteConnection con, long versionId) => con.Execute("UPDATE ContentVersion SET LastUsed = datetime('now') WHERE Id = @Version", new { Version = versionId });

    /// <summary>
    /// Downloads new version of server build
    /// </summary>
    /// <returns>The manifest hash</returns>
    private async Task<long> DownloadNewVersion(
        ServerBuildInformation buildInfo,
        SqliteConnection con,
        Lazy<Task<EngineModuleManifest>> moduleManifest,
        TransactedDownloadState state,
        string engineVersion,
        CancellationToken cancel)
    {
        // Don't have this version, download it.

        long versionId;
        byte[] manifestHash;
        if (!string.IsNullOrEmpty(buildInfo.ManifestUrl)
            && !string.IsNullOrEmpty(buildInfo.ManifestDownloadUrl)
            && !string.IsNullOrEmpty(buildInfo.ManifestHash))
        {
            var manifest = await ManifestDownloadContent(buildInfo, con, state, cancel);

            versionId = InsertNewVersion(con, buildInfo);
            ManifestFillContentManifest(con, versionId, manifest);
            manifestHash = manifest.ManifestHash;

            Debug.Assert(GenerateContentManifestHash(con, versionId).AsSpan().SequenceEqual(manifestHash));
        }
        else if (!string.IsNullOrEmpty(buildInfo.DownloadUrl))
        {
            versionId = InsertNewVersion(con, buildInfo);
            manifestHash = await ZipDownloadNewVersion(buildInfo, con, versionId, cancel);
        }
        else
        {
            throw new InvalidOperationException("No download information provided at all!");
        }

        Log.Debug("Manifest hash: {ManifestHash}", Convert.ToHexString(manifestHash));

        _ = con.Execute(
            "UPDATE ContentVersion SET Hash = @Hash WHERE Id = @Id",
            new { Hash = manifestHash, Id = versionId });

        // Insert engine dependencies.

        await ResolveContentDependencies(con, versionId, engineVersion, moduleManifest);

        return versionId;
    }

    private static long InsertNewVersion(SqliteConnection con, ServerBuildInformation buildInfo)
        => con.ExecuteScalar<long>(
            @"INSERT INTO ContentVersion(Hash, ForkId, ForkVersion, LastUsed, ZipHash)
                VALUES (zeroblob(32), @ForkId, @Version, datetime('now'), NULL)
                RETURNING Id",
            new
            {
                buildInfo.ForkId,
                buildInfo.Version
            });

    private static async Task ResolveContentDependencies(
        SqliteConnection con,
        long versionId,
        string engineVersion,
        Lazy<Task<EngineModuleManifest>> moduleManifest)
    {
        // Engine version.
        _ = con.Execute(
            @"INSERT INTO ContentEngineDependency(VersionId, ModuleName, ModuleVersion)
                VALUES (@Version, 'Robust', @EngineVersion)",
            new
            {
                Version = versionId,
                EngineVersion = engineVersion
            });

        Log.Debug("Inserting dependency: {ModuleName} {ModuleVersion}", "Robust", engineVersion);

        // If we have a manifest file, load module dependencies from manifest file.
        if (LoadManifestData(con, versionId) is not { } manifestData)
            return;

        var modules = manifestData.Modules;

        if (modules.Length == 0)
            return;

        var manifest = await moduleManifest.Value;

        foreach (var module in modules)
        {
            var version = IEngineManager.ResolveEngineModuleVersion(manifest, module, engineVersion);

            _ = con.Execute(
                @"INSERT INTO ContentEngineDependency(VersionId, ModuleName, ModuleVersion)
                        VALUES (@Version, @ModName, @ModVersion)",
                new
                {
                    Version = versionId,
                    ModName = module,
                    ModVersion = version
                });

            Log.Debug("Inserting dependency: {ModuleName} {ModuleVersion}", module, version);
        }
    }

    /// <summary>
    /// Copies engine dependencies from a base build version, if they are guaranteed to resolve identically.
    /// This is the case when the engine version matches and the content bundle didn't override manifest.yml.
    /// </summary>
    /// <returns>True if dependencies were copied, false if they need to be resolved from scratch.</returns>
    private static bool TryCopyContentDependencies(
        SqliteConnection con,
        long versionId,
        long baseVersionId,
        string engineVersion)
    {
        var baseEngineVersion = con.ExecuteScalar<string?>(
            "SELECT ModuleVersion FROM ContentEngineDependency WHERE ModuleName = 'Robust' AND VersionId = @Version",
            new { Version = baseVersionId });

        if (baseEngineVersion != engineVersion)
            return false;

        // Module list comes from manifest.yml, so it must be the exact same blob (or absent in both).
        var sameManifest = con.ExecuteScalar<bool>(
            @"SELECT
                (SELECT ContentId FROM ContentManifest WHERE VersionId = @NewVersion AND Path = 'manifest.yml')
                IS
                (SELECT ContentId FROM ContentManifest WHERE VersionId = @OldVersion AND Path = 'manifest.yml')",
            new { NewVersion = versionId, OldVersion = baseVersionId });

        if (!sameManifest)
            return false;

        var copied = con.Execute(
            @"INSERT INTO ContentEngineDependency (VersionId, ModuleName, ModuleVersion)
            SELECT @NewVersion, ModuleName, ModuleVersion
            FROM ContentEngineDependency
            WHERE VersionId = @OldVersion",
            new { NewVersion = versionId, OldVersion = baseVersionId });

        Log.Debug("Copied {Count} engine dependencies from base build version {BaseVersion}", copied, baseVersionId);
        return true;
    }

    private static void EnsureBuffer(ref byte[] buf, int needsFit)
    {
        if (buf.Length >= needsFit)
            return;

        var newLen = 2 << BitOperations.Log2((uint)needsFit - 1);

        buf = new byte[newLen];
    }

    private static byte[] GenerateContentManifestHash(SqliteConnection con, long versionId)
    {
        var manifestQuery = con.Query<(string, byte[])>(
            @"SELECT
                Path, Hash
            FROM
                ContentManifest
            INNER JOIN
                Content
            ON
                Content.Id = ContentManifest.ContentId
            WHERE
                ContentManifest.VersionId = @VersionId
            ORDER BY
                Path
            ",
            new
            {
                VersionId = versionId
            }
        );

        var manifestStream = new MemoryStream();
        var manifestWriter = new StreamWriter(manifestStream, new UTF8Encoding(false));
        manifestWriter.Write("Robust Content Manifest 1\n");

        foreach (var (path, hash) in manifestQuery)
        {
            manifestWriter.Write($"{Convert.ToHexString(hash)} {path}\n");
        }

        manifestWriter.Flush();

        _ = manifestStream.Seek(0, SeekOrigin.Begin);

        return Blake2B.HashStream(manifestStream, 32);
    }

    private async Task CullEngineVersionsMaybe(IReadOnlyCollection<(string Module, string Version)> inUse, CancellationToken cancel)
    {
        try
        {
            await using var con = await _manager.GetSqliteConnectionAsync(cancel);
            await _engineManager.DoEngineCullMaybeAsync(con, inUse, cancel);
        }
        catch (Exception e) when (!cancel.IsCancellationRequested)
        {
            Log.Warning(e, "Failed to cull engine versions");
        }
    }

    private async Task<string> InstallEngineVersionIfMissing(string engineVer, EngineLaunchTrust trust, bool interactive, CancellationToken cancel)
    {
        Status = UpdateStatus.DownloadingEngineVersion;
        var (changedVersion, _) = await _engineManager.DownloadEngineIfNecessary(engineVer, trust, DownloadProgressCallback, interactive, cancel);

        Progress = null;
        ProgressBytes = null;
        return changedVersion;
    }

    private void DownloadProgressCallback(long downloaded, long total)
    {
        if (total > 0)
            _presence.SetProgress(PresenceState.DownloadingContent, (int)((double)downloaded / total * 100));

        Dispatcher.UIThread.Post(() => Progress = (downloaded, total, ProgressUnit.Bytes));
    }

    internal static byte[] HashFileSha256(Stream stream)
    {
        using var sha = SHA256.Create();
        return sha.ComputeHash(stream);
    }

    public static ResourceManifestData? LoadManifestData(SqliteConnection contentConnection, long versionId)
    {
        if (ContentManager.OpenBlob(contentConnection, versionId, "manifest.yml") is not { } resourceManifest)
            return null;

        using var streamReader = new StreamReader(resourceManifest);
        return _resourceManifestDeserializer.Deserialize<ResourceManifestData?>(streamReader);
    }

    private static byte[] TransformContentBundleZipHash(ReadOnlySpan<byte> zipHash)
    {
        // Append some data to it and hash it again. No way you're finding a collision against THAT.
        var modifiedData = new byte[zipHash.Length * 2];
        zipHash.CopyTo(modifiedData);

        "content bundle change"u8.CopyTo(modifiedData.AsSpan(zipHash.Length));

        return SHA256.HashData(modifiedData);
    }

    public sealed class ResourceManifestData
    {
        public string[] Modules = [];
        public bool MultiWindow;
    }

    private sealed class YieldingRun(CancellationTokenSource cts)
    {
        public readonly CancellationTokenSource Cts = cts;
        public readonly TaskCompletionSource Done = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class TransactedDownloadState(SqliteConnection con) : IAsyncDisposable
    {
        public readonly List<long> UnsavedContentEntries = [];

        private SqliteTransaction _transaction = con.BeginTransaction();
        private long? _interruptedId;

        /// <summary>
        /// Commits blobs downloaded so far, marked as an interrupted download so that they are not garbage collected.
        /// Must not be called with a content version in progress or with a blob open for writing.
        /// </summary>
        public void Checkpoint()
        {
            if (UnsavedContentEntries.Count == 0)
                return;

            _interruptedId ??= con.ExecuteScalar<long>("""
                INSERT INTO InterruptedDownload (Added)
                VALUES (datetime('now'))
                RETURNING Id
                """);

            foreach (var contentId in UnsavedContentEntries)
            {
                _ = con.Execute("""
                    INSERT INTO InterruptedDownloadContent(InterruptedDownloadId, ContentId)
                    VALUES (@DownloadId, @ContentId)
                    """,
                    new { DownloadId = _interruptedId, ContentId = contentId });
            }

            _transaction.Commit();
            _transaction.Dispose();
            UnsavedContentEntries.Clear();
            _transaction = con.BeginTransaction();
        }

        public void Complete()
        {
            if (_interruptedId is { } id)
                _ = con.Execute("DELETE FROM InterruptedDownload WHERE Id = @Id", new { Id = id });

            _transaction.Commit();
        }

        public ValueTask DisposeAsync() => _transaction.DisposeAsync();
    }
}
