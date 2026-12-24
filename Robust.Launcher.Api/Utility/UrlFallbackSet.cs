using System;
using System.Collections.Immutable;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Serilog;

namespace Robust.Launcher.Api.Utility;

public sealed class UrlFallbackSet
{
    public static readonly TimeSpan AttemptDelay = TimeSpan.FromSeconds(3);

    public ImmutableArray<string> Urls { get; }
    public UrlFallbackSetStats Stats { get; }

    public UrlFallbackSet(ImmutableArray<string> urls, UrlFallbackSetStats? stats = null)
    {
        if (urls.Length == 0)
            throw new ArgumentException("Urls must not be empty.", nameof(urls));

        if (stats != null && stats.Count != urls.Length)
            throw new ArgumentException("Stats has wrong length!", nameof(stats));

        Urls = urls;
        Stats = stats ?? new UrlFallbackSetStats(urls.Length);
    }

    public UrlFallbackSet(string url) : this([url])
    {
    }

    public async Task<T?> GetFromJsonAsync<T>(HttpClient client, CancellationToken cancel = default) where T : notnull
    {
        var msg = await GetAsync(client, cancel).ConfigureAwait(false);
        _ = msg.EnsureSuccessStatusCode();

        return await msg.Content.ReadFromJsonAsync<T>(cancel).ConfigureAwait(false);
    }

    public async Task<byte[]> GetByteArrayAsync(HttpClient client, CancellationToken cancel = default)
    {
        var msg = await GetAsync(client, cancel).ConfigureAwait(false);
        _ = msg.EnsureSuccessStatusCode();

        return await msg.Content.ReadAsByteArrayAsync(cancel).ConfigureAwait(false);
    }

    public async Task<string> GetStringAsync(HttpClient client, CancellationToken cancel = default)
    {
        var msg = await GetAsync(client, cancel).ConfigureAwait(false);
        _ = msg.EnsureSuccessStatusCode();

        return await msg.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
    }

    public async Task<HttpResponseMessage> GetAsync(HttpClient httpClient, CancellationToken cancel = default)
        => await SendAsync(httpClient, url => new HttpRequestMessage(HttpMethod.Get, url), cancel)
            .ConfigureAwait(false);

    public async Task<HttpResponseMessage> PostAsync(HttpClient httpClient, HttpContent content,
        CancellationToken cancel = default) => await SendAsync(httpClient, url => new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = content
        }, cancel);

    public async Task<HttpResponseMessage> SendAsync(
        HttpClient httpClient,
        Func<string, HttpRequestMessage> builder,
        CancellationToken cancel = default)
    {
        var order = GetAttemptOrder();

        var (response, attempt) = await HappyEyeballsHttp.ParallelTask(
            Urls.Length,
            (i, token) => AttemptConnection(httpClient, builder(Urls[order[i]]), token),
            AttemptDelay,
            cancel)
            .ConfigureAwait(false);

        var index = order[attempt];
        Stats.AddSuccessfulRequest(index);

        Log.Verbose("Successfully connected to {Url}", Urls[index]);

        return response;
    }

    private static async Task<HttpResponseMessage> AttemptConnection(HttpClient httpClient, HttpRequestMessage message, CancellationToken cancel)
    {
        var response = await httpClient.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);

        try
        {
            // Throttled connections often deliver headers and then stall, so a route only wins with its whole body.
            await response.Content.LoadIntoBufferAsync(cancel).ConfigureAwait(false);
        }
        catch
        {
            response.Dispose();
            throw;
        }

        return response;
    }

    private int[] GetAttemptOrder()
    {
        var preferred = Stats.PreferredIndex;
        return [preferred, .. Enumerable.Range(0, Urls.Length).Where(i => i != preferred)];
    }

    /// <summary>
    /// Url requests currently start with.
    /// </summary>
    public string GetPreferredUrl() => Urls[Stats.PreferredIndex];

    public static UrlFallbackSet operator +(UrlFallbackSet set, string s) => new([.. set.Urls.Select(x => x + s)], set.Stats);

    public static UrlFallbackSet FromSingle(Uri url) => FromSingle(url.ToString());

    public static UrlFallbackSet FromSingle(string url) => new([url]);
}

/// <summary>
/// Remembers which url a group of <see cref="UrlFallbackSet"/>s should try first.
/// Share one between sets behind the same infrastructure, so a blocked primary is only waited for once.
/// </summary>
public sealed class UrlFallbackSetStats(int countUrls)
{
    private int _preferredIndex;

    public int Count { get; } = countUrls;

    /// <summary>
    /// Only moves forward: a primary that had to be covered for once is not tried first again in this session.
    /// </summary>
    public int PreferredIndex => Volatile.Read(ref _preferredIndex);

    public void AddSuccessfulRequest(int idx)
    {
        int current;
        do
        {
            current = PreferredIndex;
            if (idx <= current)
                return;
        } while (Interlocked.CompareExchange(ref _preferredIndex, idx, current) != current);

        Log.Warning("Route #{Old} does not answer, using route #{New} from now on", current, idx);
    }
}

public static class UrlFallbackSetHttpClientExtensions
{
    public static async Task<HttpResponseMessage> PostAsJsonAsync<TValue>(
        this HttpClient httpClient,
        UrlFallbackSet fallbackSet,
        TValue value,
        CancellationToken cancel = default)
    {
        var content = JsonContent.Create(value);
        return await fallbackSet.PostAsync(httpClient, content, cancel).ConfigureAwait(false);
    }
}
