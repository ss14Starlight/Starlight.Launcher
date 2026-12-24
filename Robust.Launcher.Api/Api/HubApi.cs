using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Utility;

namespace Robust.Launcher.Api.Api;

/// <summary>
/// Provides methods for interacting with the hub API.
/// </summary>
public sealed class HubApi(HttpClient http, ILogger<HubApi> logger)
{
    private readonly HttpClient _http = http;
    private readonly ILogger<HubApi> _logger = logger;

    /// <summary>
    /// Retrieves the list of available servers from the hub.
    /// </summary>
    public async Task<ServerListEntry[]> GetServers(UrlFallbackSet hubUri, CancellationToken cancel)
    {
        var urls = hubUri.Urls.Select(url =>
        {
            if (url.EndsWith('/'))
                return url;

            _logger.LogWarning("Hub URL {Url} is missing a trailing slash; appending one", url);
            return url + '/';
        });

        var set = new UrlFallbackSet([.. urls], hubUri.Stats) + "api/servers";

        _logger.LogDebug("Fetching server list from {Url}", set.GetPreferredUrl());
        var result = await RequestJsonAsync<ServerListEntry[]>(set, cancel).ConfigureAwait(false);
        _logger.LogDebug("Got {Count} servers from {Url}", result.Length, set.GetPreferredUrl());
        return result;
    }

    /// <summary>
    /// Retrieves information about a server from the hub.
    /// </summary>
    public async Task<ServerInfo> GetServerInfo(
        string serverAddress,
        string hubAddress,
        CancellationToken cancel)
    {
        var urls = OfficialMirrors.For(hubAddress) + $"api/servers/info?url={Uri.EscapeDataString(serverAddress)}";

#if DEBUG
        _logger.LogDebug("Requesting info for {ServerAddress} via {Url}", serverAddress, urls.GetPreferredUrl());
#endif

        return await RequestJsonAsync<ServerInfo>(urls, cancel).ConfigureAwait(false);
    }

    /// <summary>
    /// Sends a request and deserializes the JSON response.
    /// </summary>
    private async Task<T> RequestJsonAsync<T>(UrlFallbackSet urls, CancellationToken cancel)
    {
        var url = urls.GetPreferredUrl();
        HttpResponseMessage response;
        try
        {
            response = await urls.GetAsync(_http, cancel).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            throw new HubApiException($"Request to {url} timed out",
                requestUrl: url, isTimeout: true);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (HttpRequestException ex)
        {
            throw new HubApiException(
                $"HTTP error requesting {url}: {ex.Message}",
                statusCode: ex.StatusCode,
                requestUrl: url,
                inner: ex);
        }
        catch (AggregateException ex)
        {
            var cause = ex.InnerExceptions[0];
            throw new HubApiException(
                $"HTTP error requesting {url}: {cause.Message}",
                statusCode: (cause as HttpRequestException)?.StatusCode,
                requestUrl: url,
                isTimeout: cause is OperationCanceledException,
                inner: ex);
        }

        using (response)
        {
            url = response.RequestMessage?.RequestUri?.ToString() ?? url;

            if (!response.IsSuccessStatusCode)
            {
                TimeSpan? retryAfter = null;
                if (response.Headers.RetryAfter is { } ra)
                {
                    if (ra.Delta.HasValue)
                        retryAfter = ra.Delta.Value;
                    else if (ra.Date.HasValue)
                        retryAfter = ra.Date.Value - DateTimeOffset.UtcNow;
                }

                throw new HubApiException(
                    $"Hub returned {(int)response.StatusCode} {response.ReasonPhrase} for {url}",
                    statusCode: response.StatusCode,
                    retryAfter: retryAfter,
                    requestUrl: url);
            }

            try
            {
                return await response.Content.ReadFromJsonAsync<T>(cancellationToken: cancel).ConfigureAwait(false)
                    ?? throw new HubApiException($"Response body was null for {url}", requestUrl: url);
            }
            catch (JsonException ex)
            {
                throw new HubApiException(
                    $"Failed to parse JSON from {url}: {ex.Message}",
                    requestUrl: url, inner: ex);
            }
            catch (NotSupportedException ex)
            {
                throw new HubApiException(
                    $"Hub at {url} returned non-JSON content ({response.Content.Headers.ContentType}): {ex.Message}",
                    requestUrl: url, inner: ex);
            }
        }
    }

    /// <summary>
    /// Represents a server entry returned by the hub.
    /// </summary>
    public sealed record ServerListEntry(string Address, ServerApi.ServerStatus StatusData);
}
