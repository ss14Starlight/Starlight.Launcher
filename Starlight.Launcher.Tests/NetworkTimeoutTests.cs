using System.Collections.Immutable;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Robust.Launcher.Api.Utility;
using Starlight.Launcher.Models.EngineManager;
using Starlight.Launcher.Services.EngineManager;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Tests;

public sealed class NetworkTimeoutTests
{
    private static readonly TimeSpan _short = TimeSpan.FromMilliseconds(200);

    [Fact]
    public async Task HttpClientTimeout_IsTimeout()
    {
        using var http = new HttpClient(new FakeCdnHandler()) { Timeout = _short };

        var e = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => http.GetAsync("https://hang.example/", TestContext.Current.CancellationToken));

        Assert.True(NetworkTimeout.IsTimeout(e));
    }

    [Fact]
    public void PlainCancellation_IsNotTimeout()
        => Assert.False(NetworkTimeout.IsTimeout(new OperationCanceledException("Player declined")));

    [Fact]
    public async Task FallbackSetTimeout_KeepsCause()
    {
        using var http = new HttpClient(new FakeCdnHandler()) { Timeout = _short };

        var e = await Assert.ThrowsAsync<AggregateException>(
            () => new UrlFallbackSet("https://hang.example/").GetAsync(http, TestContext.Current.CancellationToken));

        Assert.Equal(DownloadErrorKind.Transient, TransientDownloadError.Classify(e, true));
    }

    [Theory]
    [InlineData("https://hang.example/")]
    [InlineData("https://hang-body.example/")]
    public async Task ModuleManifest_Timeout_FallsBackToNextCdn(string broken)
    {
        using var http = new HttpClient(new FakeCdnHandler());

        var manifest = await Manager(http, broken, "https://ok.example/")
            .GetEngineModuleManifest(TestContext.Current.CancellationToken);

        Assert.Empty(manifest.Modules);
    }

    [Fact]
    public async Task ModuleManifest_AllTimedOut_IsTransientError()
    {
        using var http = new HttpClient(new FakeCdnHandler());

        var e = await Assert.ThrowsAsync<InvalidDataException>(
            () => Manager(http, "https://hang.example/").GetEngineModuleManifest(TestContext.Current.CancellationToken));

        Assert.Equal(DownloadErrorKind.Transient, TransientDownloadError.Classify(e, true));
    }

    [Fact]
    public async Task ModuleManifest_Cancellation_DoesNotFallBack()
    {
        using var http = new HttpClient(new FakeCdnHandler());
        using var cts = new CancellationTokenSource(_short);
        var manager = Manager(http, TimeSpan.FromMinutes(1), "https://hang.example/", "https://ok.example/");

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => manager.GetEngineModuleManifest(cts.Token));
    }

    [Theory]
    [InlineData("https://hang.example/")]
    [InlineData("https://hang-body.example/")]
    public async Task EngineManifest_Timeout_FallsBackToNextCdn(string broken)
    {
        var dir = Directory.CreateTempSubdirectory("network-timeout-");
        try
        {
            var settingsPath = Path.Combine(dir.FullName, "settings.json");
            await File.WriteAllTextAsync(
                settingsPath,
                JsonSerializer.Serialize(new AppSettings { DirLauncherData = dir.FullName }),
                TestContext.Current.CancellationToken);

            await using var settings = new SettingsService(NullLogger<SettingsService>.Instance, null!, settingsPath);
            using var http = new HttpClient(new FakeCdnHandler());
            var manager = new EngineManagerDynamic(http, settings, new FakeCdnRegistry([broken, "https://ok.example/"]), new EngineSourceGuard())
            {
                ManifestTimeout = _short,
            };

            // First CDN is the preferred one, so the engine counts as foreign only if the second CDN served it.
            Assert.True(await manager.IsEngineFromForeignSourceAsync("1.0.0", TestContext.Current.CancellationToken));
        }
        finally
        {
            dir.Delete(true);
        }
    }

    [Theory]
    [InlineData("https://hang.example/")]
    [InlineData("https://hang-body.example/")]
    public async Task EngineManifest_AllTimedOut_IsTransientError(string broken)
    {
        using var http = new HttpClient(new FakeCdnHandler());

        var e = await Assert.ThrowsAsync<TimeoutException>(
            () => Manager(http, broken).IsEngineFromForeignSourceAsync("1.0.0", TestContext.Current.CancellationToken));

        Assert.Equal(DownloadErrorKind.Transient, TransientDownloadError.Classify(e, true));
    }

    [Fact]
    public async Task EngineManifest_Cancellation_IsNotTimeout()
    {
        using var http = new HttpClient(new FakeCdnHandler());
        using var cts = new CancellationTokenSource(_short);
        var manager = Manager(http, TimeSpan.FromMinutes(1), "https://hang.example/", "https://ok.example/");

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => manager.IsEngineFromForeignSourceAsync("1.0.0", cts.Token));
    }

    private static EngineManagerDynamic Manager(HttpClient http, params string[] cdns) => Manager(http, _short, cdns);

    private static EngineManagerDynamic Manager(HttpClient http, TimeSpan timeout, params string[] cdns)
        => new(http, null!, new FakeCdnRegistry(cdns), new EngineSourceGuard()) { ManifestTimeout = timeout };

    private sealed class FakeCdnRegistry(string[] urls) : ICdnRegistry
    {
        public ImmutableArray<RobustCdn> Cdns { get; } = [.. urls.Select((u, i) => new RobustCdn(u) { PublicKey = "", Important = i == 0 })];

        public event Action? Changed
        {
            add
            {
            }
            remove
            {
            }
        }
    }

    private sealed class FakeCdnHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var host = request.RequestUri!.Host;
            if (host == "hang.example")
                await Task.Delay(Timeout.Infinite, cancellationToken);

            HttpContent content = host == "hang-body.example"
                ? new StreamContent(new HangingStream())
                : new StringContent(request.RequestUri.AbsolutePath == "/manifest.json"
                    ? /*lang=json,strict*/ """{"1.0.0":{"insecure":false,"platforms":{}}}"""
                    : /*lang=json,strict*/ """{"modules":{}}""");

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        }
    }

    private sealed class HangingStream : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override async Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
            => await Task.Delay(Timeout.Infinite, cancellationToken);
    }
}
