using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Robust.Launcher.Api.Utility;

public static class ServerJson
{
    public const long MaxResponseSize = 1024 * 1024;

    public static async Task<T?> GetAsync<T>(HttpClient http, Uri address, CancellationToken cancel)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(http.Timeout);

        using var response = await http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        _ = response.EnsureSuccessStatusCode();

        await response.Content.LoadIntoBufferAsync(MaxResponseSize, timeout.Token).ConfigureAwait(false);
        return await response.Content.ReadFromJsonAsync<T>(timeout.Token).ConfigureAwait(false);
    }
}
