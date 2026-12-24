using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Robust.Launcher.Api.Models;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.LauncherUpdater;

namespace Starlight.Launcher.Tests;

public sealed class LauncherUpdaterTimeoutTests
{
    private const string HangingHeaders = "https://hang.example/";
    private const string HangingBody = "https://hang-body.example/";

    private static readonly TimeSpan _short = TimeSpan.FromMilliseconds(200);

    [Theory]
    [InlineData(HangingHeaders)]
    [InlineData(HangingBody)]
    public async Task Signature_Stall_Throws(string url)
    {
        using var http = new HttpClient(new HangingHandler());

        _ = await Assert.ThrowsAsync<DownloadStalledException>(
            () => Updater(http, _short).DownloadSignature(url, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(HangingHeaders)]
    [InlineData(HangingBody)]
    public async Task Asset_Stall_Throws(string url)
    {
        using var http = new HttpClient(new HangingHandler());

        _ = await Assert.ThrowsAsync<DownloadStalledException>(
            () => DownloadAsset(Updater(http, _short), url, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(HangingHeaders)]
    [InlineData(HangingBody)]
    public async Task Asset_Cancellation_IsNotStall(string url)
    {
        using var http = new HttpClient(new HangingHandler());
        using var cts = new CancellationTokenSource(_short);

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => DownloadAsset(Updater(http, TimeSpan.FromMinutes(1)), url, cts.Token));
    }

    private static LauncherUpdater Updater(HttpClient http, TimeSpan timeout)
        => new(null!, http, NullLogger<LauncherUpdater>.Instance) { StallTimeout = timeout };

    private static async Task DownloadAsset(LauncherUpdater updater, string url, CancellationToken cancel)
    {
        var path = Path.GetTempFileName();
        try
        {
            _ = await updater.DownloadAndVerify(new ReleaseAsset("update.zip", url, 100, new string('0', 64), null), path, cancel);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private sealed class HangingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsoluteUri == HangingHeaders)
                await Task.Delay(Timeout.Infinite, cancellationToken);

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new HangingStream()) };
        }
    }

    private sealed class HangingStream : MemoryStream
    {
        private bool _started;

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (!_started)
            {
                _started = true;
                buffer.Span[0] = 1;
                return 1;
            }

            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }
}
