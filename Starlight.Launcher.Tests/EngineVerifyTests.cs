using System.Collections.Immutable;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using NSec.Cryptography;
using Robust.Launcher.Api.Models.Data;
using Starlight.Launcher.Models.EngineManager;
using Starlight.Launcher.Services.EngineManager;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Tests;

public sealed class EngineVerifyTests : IAsyncLifetime
{
    private const string EngineVersion = "1.0.0";
    private const string ModuleName = "Robust.Client.WebView";
    private const string ModuleVersion = "2.0.0";

    private static readonly byte[] _engine = "engine zip contents"u8.ToArray();

    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("engine-verify-");
    private readonly Key _key = Key.Create(SignatureAlgorithm.Ed25519);
    private SettingsService _settings = null!;
    private EngineManagerDynamic _manager = null!;
    private HttpClient _http = null!;
    private EngineModuleManifest _modules = null!;

    private string _enginePath => Path.Combine(_settings.GetSettings().DirEngineInstallations, $"{EngineVersion}.zip");
    private string _modulePath => _manager.GetEngineModule(ModuleName, ModuleVersion);
    private string _hashesPath => _modulePath + ".hashes.json";

    public async ValueTask InitializeAsync()
    {
        var settingsPath = Path.Combine(_dir.FullName, "settings.json");
        await File.WriteAllTextAsync(settingsPath, JsonSerializer.Serialize(new AppSettings { DirLauncherData = _dir.FullName }));
        _settings = new SettingsService(NullLogger<SettingsService>.Instance, null!, settingsPath);
        Assert.StartsWith(_dir.FullName, _settings.GetSettings().DirEngineInstallations);

        var zip = CreateModuleZip();
        var signature = Convert.ToHexString(SignatureAlgorithm.Ed25519.Sign(_key, zip));
        _modules = new EngineModuleManifest(new()
        {
            [ModuleName] = new EngineModuleData(new()
            {
                [ModuleVersion] = new EngineModuleVersionData(new()
                {
                    [RuntimeInformation.RuntimeIdentifier] = new EngineModulePlatformData("https://cdn.example/module.zip", "", signature),
                }),
            }),
        });

        _http = new HttpClient(new FileHandler(zip));
        var publicKey = Encoding.UTF8.GetString(_key.PublicKey.Export(KeyBlobFormat.PkixPublicKeyText));
        _manager = new EngineManagerDynamic(_http, _settings, new SingleCdnRegistry(publicKey), new EngineSourceGuard());

        InstallEngine(Convert.ToHexString(SHA256.HashData(_engine)));
        Assert.True(await InstallModule());
    }

    public async ValueTask DisposeAsync()
    {
        await _settings.DisposeAsync();
        _http.Dispose();
        _key.Dispose();
        _dir.Delete(true);
    }

    [Fact]
    public async Task HealthyInstallations_AreLeftAlone()
    {
        await File.WriteAllTextAsync(Path.Combine(_modulePath, "debug.log"), "written at runtime", TestContext.Current.CancellationToken);

        Assert.Equal(new EngineRepairResult(DataResetResult.Success, CheckedEngines: 1, CheckedModules: 1), await Verify());
        Assert.True(File.Exists(_enginePath));
        Assert.True(File.Exists(_hashesPath));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CorruptEngine_WithSameSizeAndTime_IsRemoved(bool hasSha)
    {
        if (!hasSha)
        {
            InstallEngine(null);
            Assert.False((await Verify()).FoundProblems);
        }

        // Fills the signature cache, the check must not rely on it.
        _ = _manager.GetEnginePublicKeyPath(EngineVersion);

        var time = File.GetLastWriteTimeUtc(_enginePath);
        var damaged = _engine.ToArray();
        damaged[3] ^= 1;
        await File.WriteAllBytesAsync(_enginePath, damaged, TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(_enginePath, time);

        var result = await Verify();

        Assert.Equal(1, result.RemovedEngines);
        Assert.Equal(0, result.RemovedModules);
        Assert.Empty(_settings.GetEngines());
        Assert.False(File.Exists(_enginePath));
    }

    [Fact]
    public async Task MissingEngine_IsForgotten()
    {
        File.Delete(_enginePath);

        Assert.Equal(1, (await Verify()).RemovedEngines);
        Assert.Empty(_settings.GetEngines());
    }

    [Theory]
    [InlineData("corrupt")]
    [InlineData("missing")]
    [InlineData("no hashes and no files")]
    [InlineData("broken hashes")]
    public async Task BadModule_IsRemoved_AndInstalledAgain(string problem)
    {
        var file = Path.Combine(_modulePath, "locales", "en.pak");
        switch (problem)
        {
            case "corrupt":
                await File.WriteAllTextAsync(file, "l0cale", TestContext.Current.CancellationToken);
                break;
            case "missing":
                File.Delete(file);
                break;
            case "no hashes and no files":
                File.Delete(_hashesPath);
                Directory.Delete(_modulePath, true);
                break;
            case "broken hashes":
                await File.WriteAllTextAsync(_hashesPath, "{", TestContext.Current.CancellationToken);
                break;
        }

        var result = await Verify();

        Assert.Equal(1, result.RemovedModules);
        Assert.Equal(0, result.RemovedEngines);
        Assert.Empty(_settings.GetModules());
        Assert.False(Directory.Exists(_modulePath));
        Assert.False(File.Exists(_hashesPath));

        Assert.True(await InstallModule());
        Assert.False((await Verify()).FoundProblems);
    }

    [Fact]
    public async Task ModuleWithoutHashes_IsKept_AsUnverified()
    {
        File.Delete(_hashesPath);

        var expected = new EngineRepairResult(DataResetResult.Success, CheckedEngines: 1, UnverifiedModules: 1);

        Assert.Equal(expected, await Verify());
        Assert.Equal(expected, await Verify());
        _ = Assert.Single(_settings.GetModules());
        Assert.True(File.Exists(Path.Combine(_modulePath, "locales", "en.pak")));
        Assert.False(File.Exists(_hashesPath));
    }

    [Fact]
    public async Task Leftovers_AreCleanedUp()
    {
        var engine = Path.Combine(_settings.GetSettings().DirEngineInstallations, "0.1.0.zip");
        var module = _manager.GetEngineModule(ModuleName, "0.1.0");
        await File.WriteAllTextAsync(engine, "old", TestContext.Current.CancellationToken);
        _ = Directory.CreateDirectory(module);
        await File.WriteAllTextAsync(module + ".hashes.json", "{}", TestContext.Current.CancellationToken);

        Assert.Equal(new EngineRepairResult(DataResetResult.Success, 1, 1, RemovedLeftovers: 2), await Verify());
        Assert.False(File.Exists(engine));
        Assert.False(Directory.Exists(module));
        Assert.False(File.Exists(module + ".hashes.json"));
        Assert.False((await Verify()).FoundProblems);
    }

    [Fact]
    public async Task Cancellation_RemovesNothing()
    {
        await File.WriteAllTextAsync(_hashesPath, "{", TestContext.Current.CancellationToken);
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _manager.VerifyAndRepairAsync(cts.Token));
        _ = Assert.Single(_settings.GetEngines());
        _ = Assert.Single(_settings.GetModules());
    }

    private Task<EngineRepairResult> Verify() => _manager.VerifyAndRepairAsync(TestContext.Current.CancellationToken);

    private Task<bool> InstallModule()
        => _manager.DownloadModuleIfNecessary(ModuleName, ModuleVersion, _modules, EngineLaunchTrust.NullLink, cancel: TestContext.Current.CancellationToken);

    private void InstallEngine(string? sha)
    {
        _ = Directory.CreateDirectory(_settings.GetSettings().DirEngineInstallations);
        File.WriteAllBytes(_enginePath, _engine);
        var signature = Convert.ToHexString(SignatureAlgorithm.Ed25519.Sign(_key, _engine));
        _settings.AddInstalledEngine(new InstalledEngineVersion(EngineVersion, signature, sha));
    }

    private static byte[] CreateModuleZip()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            foreach (var (name, text) in new[] { (ModuleName, "binary"), ("locales/en.pak", "locale") })
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        return stream.ToArray();
    }

    private sealed class SingleCdnRegistry(string publicKey) : ICdnRegistry
    {
        public ImmutableArray<RobustCdn> Cdns { get; } = [new RobustCdn("https://cdn.example/") { PublicKey = publicKey, Important = true }];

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

    private sealed class FileHandler(byte[] content) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) });
    }
}
