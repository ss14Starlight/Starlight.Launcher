using Robust.Launcher.Api.Api;
using Robust.Launcher.Api.Models.ServerStatus;
using Robust.Launcher.Api.Utility;
using Serilog;
using Starlight.Launcher.Services.Journal;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.HubServerFetcher;
using Starlight.Launcher.UI.Models.Settings;
using System.Collections.Concurrent;
using System.Diagnostics;

namespace Starlight.Launcher.Services.ServerStatus;

public sealed class HubServerFetcher(HubApi hub, SettingsService settings, ServerStatusCache cache) : IServerSource, IDisposable
{
    #region Injections

    private readonly HubApi _hubApi = hub;
    private readonly SettingsService _settings = settings;
    private readonly ServerStatusCache _cache = cache;

    #endregion Injections

    #region Data and state

    private readonly JsonFileStore<ServerListDocument> _savedList =
        new(Path.Combine(settings.GetSettings().DirLauncherData, "server-list-cache.json"));

    private volatile bool _disposed;

    private const int MaxConcurrentPerHub = 2;

    #endregion Data and state

    #region Public Data Access

    public RefreshListStatus Status { get; private set; } = RefreshListStatus.NotUpdated;
    public IReadOnlyList<ServerStatusData> AllServers { get; private set; } = [];

    #endregion Public Data Access

    #region Synchronization

    private CancellationTokenSource? _refreshCancel;

    private readonly Lock _serversLock = new();
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _hubThrottles =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, DateTimeOffset> _hubBackoffUntil = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly Dictionary<string, int> _hubFailCount = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly Lock _backoffLock = new();

    #endregion Synchronization

    #region Actions

    public event Action? ServersChanged;
    public event Action<RefreshListStatus>? StatusChanged;

    #endregion Actions

    #region Public Methods

    /// <summary>
    /// This function shows the server list saved by the previous run and requests the initial update
    /// if one hasn't already been requested.
    /// </summary>
    public void RequestInitialUpdate()
    {
        if (_disposed) return;

        _lock.Wait();
        try
        {
            if (Status == RefreshListStatus.NotUpdated)
            {
                PublishSavedList();
                RequestRefresh();
            }
        }
        finally
        {
            _ = _lock.Release();
        }
    }

    /// <summary>
    /// This function performs a refresh.
    /// </summary>
    public void RequestRefresh()
    {
        if (_disposed) return;

        var newCts = new CancellationTokenSource();
        var oldCts = Interlocked.Exchange(ref _refreshCancel, newCts);

        try { oldCts?.Cancel(); }
        catch (ObjectDisposedException) { }

        if (oldCts != null)
            _ = DisposeCtsAfterDelay(oldCts);

        _ = RefreshServerListSafe(newCts.Token);
    }

    #endregion Public Methods

    #region Main Logic

    private async Task RefreshServerList(CancellationToken cancel)
    {
        var sw = Stopwatch.StartNew();

        var previous = AllServers;

        SetStatus(RefreshListStatus.UpdatingMaster);

        var allSucceeded = true;
        var skippedDueToBackoff = 0;
        var skippedDueToFailure = 0;

        var settings = await _settings.GetSettingsAsync().ConfigureAwait(false);
        Log.Information("Refreshing server list from {Count} hubs", settings.Hubs.Count);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));
        var requestToken = timeoutCts.Token;

        var unavailableHubs = new List<Hub>();
        var requests = new Dictionary<Task<HubApi.ServerListEntry[]>, (int Index, Hub Hub)>();

        // Queue requests
        foreach (var hub in settings.Hubs.OrderBy(h => h.Priority))
        {
            if (IsHubBackedOff(hub.HubUri.AbsoluteUri, out var remaining))
            {
                Log.Information("Skipping hub {Hub}: backoff {Remaining} remaining",
                    hub.HubUri, remaining);
                skippedDueToBackoff++;
                unavailableHubs.Add(hub);
                allSucceeded = false;
                continue;
            }

            requests.Add(
                _hubApi.GetServers(OfficialMirrors.For(hub.HubUri), requestToken),
                (requests.Count, hub));
        }

        var results = new IReadOnlyList<HubServerListEntry>?[requests.Count];
        var applied = new Dictionary<string, HubServerListEntry>(StringComparer.OrdinalIgnoreCase);

        await foreach (var task in Task.WhenEach(requests.Keys).ConfigureAwait(false))
        {
            var (index, hubConfig) = requests[task];
            var hub = hubConfig.HubUri;

            if (!task.IsCompletedSuccessfully)
            {
                allSucceeded = false;
                skippedDueToFailure++;
                unavailableHubs.Add(hubConfig);
                HandleHubFailure(task, hub, cancel);
                continue;
            }

            ResetHubFailures(hub.AbsoluteUri);
            var hubEntries = task.Result;
            Log.Information("Hub {Hub} returned {Count} servers in {Elapsed}ms",
                hub, hubEntries.Length, sw.ElapsedMilliseconds);

            results[index] = [.. hubEntries
                .Where(e => e.Address != null)
                .Select(e => new HubServerListEntry(e.Address, hub.AbsoluteUri, e.StatusData))];

            PublishServers(MergeByPriority(results), applied, previous, cancel);
        }

        cancel.ThrowIfCancellationRequested();

        var entries = MergeByPriority(results);
        var keepPrevious = entries.Count == 0 && !allSucceeded;

        var freshCount = entries.Count;
        if (freshCount > 0 && unavailableHubs.Count > 0)
        {
            entries = _savedList.Read(doc => MergeWithSaved(results, doc.Servers, unavailableHubs));

            foreach (var server in previous)
            {
                if (entries.TryGetValue(server.Address, out var entry))
                    _ = applied.TryAdd(server.Address, entry);
            }
        }

        PublishServers(entries, applied, keepPrevious ? previous : [], cancel);

        cancel.ThrowIfCancellationRequested();

        var totalCount = entries.Count;
        Log.Information(
            "Refresh done in {Elapsed}ms: {Total} servers ({Saved} kept from unavailable hubs), {SkippedBackoff} hubs skipped due to backoff, {Skipped} skipped due to failure, success={Success}",
            sw.ElapsedMilliseconds, totalCount, totalCount - freshCount, skippedDueToBackoff, skippedDueToFailure, allSucceeded);

        if (totalCount > 0)
        {
            _savedList.Update(doc => doc.Servers = [.. entries.Values]);
            _ = _savedList.FlushAsync();
        }

        if (totalCount == 0)
            SetStatus(RefreshListStatus.Error);
        else if (!allSucceeded)
            SetStatus(RefreshListStatus.PartialError);
        else
            SetStatus(RefreshListStatus.Updated);
    }

    /// <summary>
    /// Merges hub responses ordered by priority. Earlier hubs win when several list the same server.
    /// </summary>
    public static Dictionary<string, HubServerListEntry> MergeByPriority(
        IEnumerable<IReadOnlyList<HubServerListEntry>?> results)
    {
        var merged = new Dictionary<string, HubServerListEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in results.SelectMany(r => r ?? []))
            _ = merged.TryAdd(entry.Address, entry);

        return merged;
    }

    /// <summary>
    /// Merges hub responses and fills in saved servers of hubs that didn't answer. Fresh entries always win.
    /// </summary>
    public static Dictionary<string, HubServerListEntry> MergeWithSaved(
        IEnumerable<IReadOnlyList<HubServerListEntry>?> results,
        IEnumerable<HubServerListEntry?>? saved,
        IEnumerable<Hub> unavailableHubs)
        => MergeByPriority(results.Append(FilterSaved(saved, unavailableHubs)));

    /// <summary>
    /// Drops saved entries that are broken or came from a hub that is no longer configured.
    /// </summary>
    public static List<HubServerListEntry> FilterSaved(
        IEnumerable<HubServerListEntry?>? saved,
        IEnumerable<Hub> hubs)
    {
        var known = hubs.Select(h => h.HubUri.AbsoluteUri).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. (saved ?? [])
            .OfType<HubServerListEntry>()
            .Where(e => e.Address != null && e.StatusData != null && e.HubAddress != null && known.Contains(e.HubAddress))];
    }

    private void PublishSavedList()
    {
        var saved = _savedList.Read(doc => FilterSaved(doc.Servers, _settings.GetSettings().Hubs));
        if (saved.Count == 0)
            return;

        PublishServers(MergeByPriority([saved]), [], [], CancellationToken.None);
        Log.Information("Showing {Count} servers from the saved list", saved.Count);
    }

    private void PublishServers(
        Dictionary<string, HubServerListEntry> entries,
        Dictionary<string, HubServerListEntry> applied,
        IReadOnlyList<ServerStatusData> previous,
        CancellationToken cancel)
    {
        lock (_serversLock)
        {
            if (cancel.IsCancellationRequested)
                return;

            var servers = new List<ServerStatusData>(entries.Count);
            foreach (var (address, entry) in entries)
            {
                var data = _cache.GetStatusFor(entry.Address, entry.HubAddress);

                if (!applied.TryGetValue(address, out var old) || !ReferenceEquals(old, entry))
                {
                    data.HubAddress = entry.HubAddress;
                    ServerStatusCache.ApplyStatus(data, entry.StatusData);
                    applied[address] = entry;
                }

                servers.Add(data);
            }

            servers.AddRange(previous.Where(s => !entries.ContainsKey(s.Address)));
            AllServers = servers;
        }

        ServersChanged?.Invoke();
    }

    public Task UpdateInfoForAsync(ServerStatusData statusData)
    {
        if (statusData.HubAddress == null)
        {
            Log.Error("Tried to get info for hubbed server {Name} without HubAddress", statusData.Name);
            statusData.StatusInfo = ServerStatusInfoCode.Error;
            return Task.CompletedTask;
        }

        return FireAndForgetUpdateInfo(statusData);
    }

    private async Task FireAndForgetUpdateInfo(ServerStatusData statusData)
    {
        var hubAddress = statusData.HubAddress!;

        if (IsHubBackedOff(hubAddress, out var remaining))
        {
            Log.Verbose("Skip info for {Address}: hub {Hub} in backoff for {Remaining}",
                statusData.Address, hubAddress, remaining);
            statusData.StatusInfo = ServerStatusInfoCode.Error;
            return;
        }

        var throttle = GetHubThrottle(hubAddress);

        try
        {
            await _cache.UpdateInfoForCore(
                statusData,
                async token =>
                {
                    await throttle.WaitAsync(token).ConfigureAwait(false);
                    try
                    {
                        return await _hubApi
                            .GetServerInfo(statusData.Address, hubAddress, token)
                            .ConfigureAwait(false);
                    }
                    finally
                    {
                        _ = throttle.Release();
                    }
                })
                .ConfigureAwait(false);
        }
        catch (HubApiException ex) when (ex.IsRateLimited)
        {
            _ = SetHubBackoff(hubAddress, ex.RetryAfter);
            Log.Warning("GetServerInfo for {Address} hit 429 on {Hub}",
                statusData.Address, hubAddress);
            statusData.StatusInfo = ServerStatusInfoCode.Error;
        }
        catch (HubApiException ex) when (ex.IsTimeout)
        {
            Log.Warning("GetServerInfo for {Address} timed out", statusData.Address);
            statusData.StatusInfo = ServerStatusInfoCode.Error;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Error(ex, "Error fetching info for {Address} from {Hub}",
                statusData.Address, hubAddress);
            statusData.StatusInfo = ServerStatusInfoCode.Error;
        }
    }

    #endregion Main Logic

    #region BackOff(Drop on failure)

    private bool IsHubBackedOff(string hubAddress, out TimeSpan remaining)
    {
        lock (_backoffLock)
        {
            if (_hubBackoffUntil.TryGetValue(hubAddress, out var until))
            {
                remaining = until - DateTimeOffset.UtcNow;
                if (remaining > TimeSpan.Zero)
                    return true;

                _ = _hubBackoffUntil.Remove(hubAddress);
            }
        }

        remaining = TimeSpan.Zero;
        return false;
    }

    private TimeSpan SetHubBackoff(string hubAddress, TimeSpan? hint = null)
    {
        TimeSpan duration;
        lock (_backoffLock)
        {
            var count = _hubFailCount.TryGetValue(hubAddress, out var c) ? c + 1 : 1;
            _hubFailCount[hubAddress] = count;
            if (hint > TimeSpan.FromSeconds(5))
            {
                duration = hint.Value;
            }
            else
            {
                // 30s, 60s, 120s, 240s, ..., max 600s
                var seconds = Math.Min(30 * Math.Pow(2, count - 1), 600);
                duration = TimeSpan.FromSeconds(seconds);
            }

            _hubBackoffUntil[hubAddress] = DateTimeOffset.UtcNow + duration;
        }

        Log.Warning("Hub {Hub} backed off for {Duration} (hint: {Hint})",
            hubAddress, duration, hint);
        return duration;
    }

    #endregion BackOff(Drop on failure)

    #region Helpers

    private SemaphoreSlim GetHubThrottle(string hubAddress)
        => _hubThrottles.GetOrAdd(hubAddress, _ => new SemaphoreSlim(MaxConcurrentPerHub, MaxConcurrentPerHub));

    void IServerSource.UpdateInfoFor(ServerStatusData statusData) => _ = UpdateInfoForAsync(statusData);

    private void HandleHubFailure(Task task, Uri hub, CancellationToken cancel)
    {
        var ex = task.Exception?.InnerException ?? task.Exception;
        if (ex == null && task.IsCanceled)
        {
            if (cancel.IsCancellationRequested)
                Log.Information("Hub {Hub} request canceled by caller", hub);
            else
                Log.Warning("Hub {Hub} request timed out", hub);

            return;
        }

        if (ex is HubApiException hubEx)
        {
            if (hubEx.IsRateLimited)
            {
                _ = SetHubBackoff(hub.AbsoluteUri, hubEx.RetryAfter);
                Log.Warning("Hub {Hub} returned 429 (Retry-After: {RetryAfter})",
                    hub, hubEx.RetryAfter);
            }
            else if (hubEx.IsTimeout)
            {
                Log.Warning("Hub {Hub} timed out", hub);
            }
            else
            {
                Log.Warning(hubEx, "Hub {Hub} failed: status={Status}", hub, hubEx.StatusCode);
                if ((int?)hubEx.StatusCode >= 500)
                    _ = SetHubBackoff(hub.AbsoluteUri);
            }
        }
        else
        {
            Log.Warning(ex, "Hub {Hub} request failed with unexpected error", hub);
        }
    }

    private static async Task DisposeCtsAfterDelay(CancellationTokenSource cts)
    {
        await Task.Delay(TimeSpan.FromSeconds(15)).ConfigureAwait(false);
        try { cts.Dispose(); } catch { }
    }

    private async Task RefreshServerListSafe(CancellationToken cancel)
    {
        try
        {
            await RefreshServerList(cancel).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            Log.Debug("Server list refresh cancelled");
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Unhandled exception in RefreshServerList");
            SetStatus(RefreshListStatus.Error);
        }
    }

    private void ResetHubFailures(string hubAddress)
    {
        lock (_backoffLock)
        {
            _ = _hubFailCount.Remove(hubAddress);
            _ = _hubBackoffUntil.Remove(hubAddress);
        }
    }

    private void SetStatus(RefreshListStatus newStatus)
    {
        if (Status == newStatus) return;
        Log.Information("Server list status: {Old} -> {New}", Status, newStatus);
        Status = newStatus;
        StatusChanged?.Invoke(newStatus);
    }

    #endregion Helpers

    #region Implementations

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try { _refreshCancel?.Cancel(); } catch { }

        try { _refreshCancel?.Dispose(); } catch { }

        foreach (var sem in _hubThrottles.Values)
        {
            try { sem.Dispose(); } catch { }
        }

        _hubThrottles.Clear();

        try { _lock.Dispose(); } catch { }
    }

    #endregion Implementations

    private sealed class ServerListDocument
    {
        public List<HubServerListEntry>? Servers { get; set; } = [];
    }
}
