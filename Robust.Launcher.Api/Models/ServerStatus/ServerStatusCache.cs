using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Robust.Launcher.Api.Api;
using Robust.Launcher.Api.Utility;

namespace Robust.Launcher.Api.Models.ServerStatus;

/// <summary>
///     Caches information pulled from servers and updates it asynchronously.
/// </summary>
public sealed class ServerStatusCache(HttpClient http, IWebProxy proxy, ILogger<ServerStatusCache> logger) : IServerSource
{
    private readonly ConcurrentDictionary<string, CacheReg> _cachedData = new();
    private readonly HttpClient _http = http;
    private readonly IWebProxy _proxy = proxy;
    private readonly ILogger<ServerStatusCache> _logger = logger;

    /// <summary>
    ///     Gets an uninitialized status for a server address.
    ///     This does NOT start fetching the data.
    /// </summary>
    /// <param name="serverAddress">The address of the server to fetch data for.</param>
    /// <param name="hubAddress">The address of the hub to fetch data for.</param>
    public ServerStatusData GetStatusFor(string serverAddress, string? hubAddress = null)
        => _cachedData.GetOrAdd(
            serverAddress,
            static (addr, hub) => new CacheReg(hub != null ? new(addr, hub) : new(addr)),
            hubAddress).Data;

    /// <summary>
    ///     Gets the status of a server that is already known, without registering a new one.
    /// </summary>
    public ServerStatusData? FindStatus(string serverAddress)
        => _cachedData.TryGetValue(serverAddress, out var reg) ? reg.Data : null;

    /// <summary>
    ///     Do the initial status update for a server status. This only acts once.
    /// </summary>
    public bool TryInitialUpdateStatus(ServerStatusData data)
    {
        var reg = _cachedData[data.Address];
        if (reg.DidInitialStatusUpdate)
            return false;

        UpdateStatusFor(reg);
        return true;
    }

    private async void UpdateStatusFor(CacheReg reg)
    {
        reg.DidInitialStatusUpdate = true;
        lock (reg)
            reg.LastPingAttempt = DateTime.UtcNow;

        try
        {
            await reg.Semaphore.WaitAsync();
            var cancelSource = reg.Cancellation = new CancellationTokenSource();
            var cancel = cancelSource.Token;
            try
            {
                await UpdateStatusFor(reg.Data, _http, cancel);
            }
            finally
            {
                _ = reg.Semaphore.Release();
            }
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Status update failed for {Address}", reg.Data.Address);
        }
    }

    private const int MaxConcurrentPings = 16;

    private static readonly TimeSpan _pingTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan _pingRetryDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _pingMaxAge = TimeSpan.FromMinutes(2);
    private static readonly SemaphoreSlim _pingGate = new(MaxConcurrentPings, MaxConcurrentPings);

    private async Task MeasurePing(ServerStatusData data, Uri address, CancellationToken cancel)
    {
        var api = UriHelper.GetServerApiAddress(address);

        await _pingGate.WaitAsync(cancel).ConfigureAwait(false);
        try
        {
            using var pingCancel = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            pingCancel.CancelAfter(_pingTimeout);

            if (await Task.Run(() => IsProxied(api), pingCancel.Token).ConfigureAwait(false))
            {
                data.Ping = null;
                return;
            }

            var addresses = IPAddress.TryParse(api.DnsSafeHost, out var literal)
                ? [literal]
                : await Dns.GetHostAddressesAsync(api.DnsSafeHost, pingCancel.Token).ConfigureAwait(false);

            if (addresses.Length == 0)
            {
                data.Ping = null;
                return;
            }

            using var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
            var sw = Stopwatch.StartNew();
            await socket.ConnectAsync(addresses, api.Port, pingCancel.Token).ConfigureAwait(false);
            sw.Stop();
            data.Ping = sw.Elapsed;
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            data.Ping = null;
        }
        finally
        {
            _ = _pingGate.Release();
        }
    }

    private bool IsProxied(Uri address)
        => _proxy.GetProxy(address) is { } proxy && proxy != address;

    public bool TryInitialPing(ServerStatusData data)
    {
        if (!_cachedData.TryGetValue(data.Address, out var reg))
            return false;

        lock (reg)
        {
            if (reg.PingInFlight)
                return false;

            if (reg.LastPingAttempt is { } last)
            {
                var age = DateTime.UtcNow - last;
                var retry = data.Ping is null ? age >= _pingRetryDelay : age >= _pingMaxAge;
                if (!retry)
                    return false;
            }

            reg.PingInFlight = true;
            reg.LastPingAttempt = DateTime.UtcNow;
        }

        PingFor(reg);
        return true;
    }

    private async void PingFor(CacheReg reg)
    {
        var data = reg.Data;
        try
        {
            if (!UriHelper.TryParseSs14Uri(data.Address, out var parsed))
                return;

            await MeasurePing(data, parsed, CancellationToken.None);
            data.NotifyChanged();
        }
        catch (Exception e)
        {
            _logger.LogDebug(e, "Ping failed for {Address}", data.Address);
        }
        finally
        {
            lock (reg)
                reg.PingInFlight = false;
        }
    }

    public async Task UpdateStatusFor(ServerStatusData data, HttpClient http, CancellationToken cancel)
    {
        try
        {
            if (!UriHelper.TryParseSs14Uri(data.Address, out var parsedAddress))
            {
                _logger.LogWarning("Server {Server} has invalid URI {Uri}", data.Name, data.Address);
                data.Status = ServerStatusCode.Offline;
                data.NotifyChanged();
                return;
            }

            using var pingCancel = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            var ping = MeasurePing(data, parsedAddress, pingCancel.Token);
            try
            {
                await FetchStatus(data, parsedAddress, http, cancel);

                // Status is already applied, so cancellation of a late ping must not turn server offline.
                await ping.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
                data.NotifyChanged();
            }
            finally
            {
                // Ping must not outlive this update, otherwise it could overwrite results of the next one.
                await pingCancel.CancelAsync();
                await ping.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            }
        }
        catch (OperationCanceledException)
        {
            data.Ping = null;
            data.Status = ServerStatusCode.Offline;
            data.NotifyChanged();
        }
    }

    private static async Task FetchStatus(ServerStatusData data, Uri address, HttpClient http, CancellationToken cancel)
    {
        var statusAddr = UriHelper.GetServerStatusAddress(address);
        data.Status = ServerStatusCode.FetchingStatus;

        ServerApi.ServerStatus status;
        try
        {
            using (var linkedToken = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                linkedToken.CancelAfter(TimeSpan.FromSeconds(5));

                using var response = await http.GetAsync(
                    statusAddr,
                    HttpCompletionOption.ResponseHeadersRead,
                    linkedToken.Token);

                _ = response.EnsureSuccessStatusCode();

                status = await response.Content
                    .ReadFromJsonAsync<ServerApi.ServerStatus>(linkedToken.Token)
                    ?? throw new InvalidDataException();
            }

            cancel.ThrowIfCancellationRequested();
        }
        catch (Exception e) when (e is JsonException or HttpRequestException or InvalidDataException or IOException
            or SocketException)
        {
            data.Status = ServerStatusCode.Offline;
            data.NotifyChanged();
            return;
        }

        ApplyStatus(data, status);
    }

    public static void ApplyStatus(ServerStatusData data, ServerApi.ServerStatus status)
    {
        data.Status = ServerStatusCode.Online;
        data.Name = status.Name;
        data.PlayerCount = Math.Max(0, status.PlayerCount);
        data.SoftMaxPlayerCount = Math.Max(0, status.SoftMaxPlayerCount);

        data.RoundStatus = status.RunLevel switch
        {
            ServerApi.GameRunLevel.InRound => GameRoundStatus.InRound,
            ServerApi.GameRunLevel.PostRound or ServerApi.GameRunLevel.PreRoundLobby => GameRoundStatus.InLobby,
            _ => GameRoundStatus.Unknown,
        };
        data.RoundStartTime = status.RoundStartTime != null
            && DateTime.TryParse(status.RoundStartTime, null, System.Globalization.DateTimeStyles.RoundtripKind, out var roundStart)
            ? roundStart
            : null;

        data.Map = string.IsNullOrWhiteSpace(status.Map) ? null : status.Map;
        data.Preset = string.IsNullOrWhiteSpace(status.Preset) ? null : status.Preset;
        data.RoundId = status.RoundId is > 0 ? status.RoundId : null;
        data.PanicBunker = status.PanicBunker == true;

        var baseTags = status.Tags ?? [];
        var inferredTags = ServerTagInfer.InferTags(status);

        data.Tags = [.. baseTags, .. inferredTags];

        data.NotifyChanged();
    }

    public async Task UpdateInfoForCore(ServerStatusData data, Func<CancellationToken, Task<ServerInfo?>> fetch)
    {
        if (data.Status != ServerStatusCode.Online)
        {
            _logger.LogError("Refusing to fetch info for server {Server} before we know it's online", data.Address);
            return;
        }

        CancellationToken cancel;
        lock (data.InfoLock)
        {
            if (data.StatusInfo == ServerStatusInfoCode.Fetching)
                return;

            data.InfoCancel?.Cancel();
            data.InfoCancel?.Dispose();
            data.InfoCancel = new CancellationTokenSource();
            cancel = data.InfoCancel.Token;
            data.StatusInfo = ServerStatusInfoCode.Fetching;
        }

        ServerInfo info;
        try
        {
            using (var linkedToken = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                linkedToken.CancelAfter(TimeSpan.FromSeconds(5));
                info = await fetch(linkedToken.Token).ConfigureAwait(false) ?? throw new InvalidDataException("Hub returned null server info");
            }

            cancel.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException)
        {
            data.StatusInfo = ServerStatusInfoCode.NotFetched;
            data.NotifyChanged();
            return;
        }
        catch (Exception e) when (e is JsonException or HttpRequestException or InvalidDataException)
        {
            data.StatusInfo = ServerStatusInfoCode.Error;
            data.NotifyChanged();
            return;
        }
        catch (HubApiException apiException)
        {
            if (apiException.IsRateLimited)
                _logger.LogDebug("Hub: {Url} returned 429 exception(Too Many Requests)!", apiException.RequestUrl);

            data.StatusInfo = ServerStatusInfoCode.Error;
            data.NotifyChanged();
            return;
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Unexpected error fetching info for {Address}", data.Address);
            data.StatusInfo = ServerStatusInfoCode.Error;
            data.NotifyChanged();
            return;
        }

        data.Description = info.Desc;
        data.Links = info.Links;
        data.StatusInfo = ServerStatusInfoCode.Fetched;
        data.NotifyChanged();
    }

    /// <summary>
    ///     Re-fetches status for the given servers only.
    ///     Servers that never had an initial status update are skipped.
    /// </summary>
    public void Refresh(IEnumerable<ServerStatusData> servers)
    {
        foreach (var data in servers)
        {
            if (!_cachedData.TryGetValue(data.Address, out var datum) || !datum.DidInitialStatusUpdate)
                continue;

            datum.Cancellation?.Cancel();
            datum.Data.InfoCancel?.Cancel();

            datum.Data.StatusInfo = ServerStatusInfoCode.NotFetched;
            datum.Data.Links = null;
            datum.Data.Description = null;

            UpdateStatusFor(datum);
        }
    }

    public void Clear()
    {
        foreach (var value in _cachedData.Values)
        {
            value.Cancellation?.Cancel();
            value.Data.InfoCancel?.Cancel();
        }

        _cachedData.Clear();
    }

    void IServerSource.UpdateInfoFor(ServerStatusData statusData)
        => _ = UpdateInfoForCore(statusData, async cancel =>
        {
            var uriBuilder = new UriBuilder(
                UriHelper.GetServerInfoAddress(statusData.Address))
            {
                Query = "can_skip_build=1"
            };

            var url = uriBuilder.ToString();

            try
            {
                _logger.LogDebug(
                    "Updating server info. Address: {Address}, Url: {Url}",
                    statusData.Address,
                    url);

                var result = await _http.GetFromJsonAsync<ServerInfo>(
                    url,
                    cancel);

                if (result is null)
                {
                    _logger.LogWarning(
                        "Server info response was null. Address: {Address}",
                        statusData.Address);
                }
                else
                {
                    _logger.LogDebug(
                        "Server info updated successfully. Address: {Address}",
                        statusData.Address);
                }

                return result;
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation(
                    "Server info update cancelled. Address: {Address}",
                    statusData.Address);

                throw;
            }
            catch (HttpRequestException ex)
            {
                _logger.LogError(
                    ex,
                    "HTTP error while updating server info. Address: {Address}, Url: {Url}",
                    statusData.Address,
                    url);

                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Unexpected error while updating server info. Address: {Address}",
                    statusData.Address);

                throw;
            }
        });

    private sealed class CacheReg(ServerStatusData data)
    {
        public readonly ServerStatusData Data = data;
        public readonly SemaphoreSlim Semaphore = new(1);
        public CancellationTokenSource? Cancellation;
        public bool DidInitialStatusUpdate;
        public bool PingInFlight;
        public DateTime? LastPingAttempt;
    }
}
