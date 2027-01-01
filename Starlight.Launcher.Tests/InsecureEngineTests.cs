using System.Collections.Immutable;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using Starlight.Launcher.Models.EngineManager;
using Starlight.Launcher.Services.EngineManager;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Tests;

public sealed class InsecureEngineTests : IAsyncLifetime
{
    private const string Requested = "1.0.0";
    private const string Patched = "1.0.1";
    private const string OwnHost = "own.example";

    private static readonly string _officialHost = new Uri(AppSettings.OfficialCdnUrl).Host;

    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("insecure-engine-");
    private readonly ManifestHandler _cdns = new();
    private readonly EngineSourceGuard _guard = new();
    private SettingsService _settings = null!;
    private HttpClient _http = null!;
    private EngineManagerDynamic _manager = null!;
    private int _questions;

    public ValueTask InitializeAsync()
    {
        _settings = TestSettings.Create(_dir);
        _http = new HttpClient(_cdns);
        _manager = new EngineManagerDynamic(_http, _settings, new Registry(), _guard);
        _cdns.Manifests[OwnHost] = Manifest((Requested, false, null));
        _cdns.Manifests[_officialHost] = Manifest((Requested, true, null));
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _settings.DisposeAsync();
        _dir.Delete(true);
    }

    private void Answer(bool accept) => _guard.ConfirmInsecureEngine += _ =>
    {
        _questions++;
        return Task.FromResult(accept);
    };

    private Task<string> Resolve(EngineLaunchTrust trust, bool interactive = true)
        => _manager.ResolveEngineVersionAsync(Requested, trust, interactive, TestContext.Current.CancellationToken);

    [Theory]
    [InlineData(EngineLaunchTrust.Untrusted)]
    [InlineData(EngineLaunchTrust.AskPlayer)]
    [InlineData(EngineLaunchTrust.NullLink)]
    public async Task SecureEngine_IsUsedWithoutAsking(EngineLaunchTrust trust)
    {
        Answer(false);
        _cdns.Manifests[_officialHost] = Manifest((Requested, false, null));

        Assert.Equal(Requested, await Resolve(trust));
        Assert.Equal(0, _questions);
    }

    [Fact]
    public async Task UntrustedServer_GetsPatchedEngine_EvenIfOtherCdnHidesTheProblem()
    {
        Answer(true);
        _cdns.Manifests[_officialHost] = Manifest((Requested, true, Patched), (Patched, false, null));

        Assert.Equal(Patched, await Resolve(EngineLaunchTrust.Untrusted));
        Assert.Equal(0, _questions);
    }

    [Fact]
    public async Task UntrustedServer_WithoutPatchedEngine_IsRefused()
    {
        Answer(true);

        _ = await Assert.ThrowsAsync<InsecureEngineException>(() => Resolve(EngineLaunchTrust.Untrusted));
        Assert.Equal(0, _questions);
    }

    [Fact]
    public async Task PatchThatIsInsecureToo_IsNotUsed()
    {
        _cdns.Manifests[_officialHost] = Manifest((Requested, true, Patched), (Patched, true, null));

        _ = await Assert.ThrowsAsync<InsecureEngineException>(() => Resolve(EngineLaunchTrust.Untrusted));
    }

    [Fact]
    public async Task PlayerAccepts_IsAskedOnce()
    {
        Answer(true);

        Assert.Equal(Requested, await Resolve(EngineLaunchTrust.AskPlayer));
        Assert.Equal(Requested, await Resolve(EngineLaunchTrust.AskPlayer));
        Assert.Equal(1, _questions);
    }

    [Fact]
    public async Task PlayerDeclines_LaunchIsCancelled_AndAskedAgainNextTime()
    {
        Answer(false);

        _ = await Assert.ThrowsAsync<OperationCanceledException>(() => Resolve(EngineLaunchTrust.AskPlayer));
        _ = await Assert.ThrowsAsync<OperationCanceledException>(() => Resolve(EngineLaunchTrust.AskPlayer));
        Assert.Equal(2, _questions);
    }

    [Fact]
    public async Task BackgroundUpdate_NeverAsks()
    {
        Answer(true);

        _ = await Assert.ThrowsAsync<InsecureEngineException>(() => Resolve(EngineLaunchTrust.AskPlayer, interactive: false));
        Assert.Equal(0, _questions);
    }

    [Fact]
    public async Task ForeignEngine_IsRefusedWithoutUi_AndAskedOncePerCdn()
    {
        var cancel = TestContext.Current.CancellationToken;
        var warning = new ForeignEngineWarning(Requested, "Foreign", "Starlight");
        Assert.False(await _guard.ConfirmAsync(warning, cancel));

        var accept = false;
        _guard.ConfirmForeignEngine += _ =>
        {
            _questions++;
            return Task.FromResult(accept);
        };

        Assert.False(await _guard.ConfirmAsync(warning, cancel));
        accept = true;
        Assert.True(await _guard.ConfirmAsync(warning, cancel));
        Assert.True(await _guard.ConfirmAsync(warning, cancel));
        Assert.Equal(2, _questions);

        _ = await _guard.ConfirmAsync(warning with { CdnName = "Another" }, cancel);
        Assert.Equal(3, _questions);
    }

    private static string Manifest(params (string Version, bool Insecure, string? Redirect)[] versions)
        => JsonSerializer.Serialize(versions.ToDictionary(v => v.Version, v => new
        {
            insecure = v.Insecure,
            redirect = v.Redirect,
            platforms = new Dictionary<string, object>
            {
                [RuntimeInformation.RuntimeIdentifier] = new { url = "https://cdn.example/engine.zip", sha256 = "", sig = "" },
            },
        }));

    private sealed class Registry : ICdnRegistry
    {
        public ImmutableArray<RobustCdn> Cdns { get; } =
        [
            new RobustCdn($"https://{OwnHost}/") { PublicKey = "own", Important = true },
            new RobustCdn(AppSettings.OfficialCdnUrl) { PublicKey = AppSettings.OfficialCdnPublicKey },
        ];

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

    private sealed class ManifestHandler : HttpMessageHandler
    {
        public Dictionary<string, string> Manifests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(Manifests.TryGetValue(request.RequestUri!.Host, out var manifest)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(manifest) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
