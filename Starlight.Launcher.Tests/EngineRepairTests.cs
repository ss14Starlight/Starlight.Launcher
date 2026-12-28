using System.Collections.Immutable;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using NSec.Cryptography;
using Starlight.Launcher.Models.EngineManager;
using Starlight.Launcher.Services.EngineManager;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Tests;

public sealed class EngineRepairTests
{
    private const string EngineVersion = "1.0.0";

    private static readonly byte[] _engine = Encoding.UTF8.GetBytes("engine zip contents");

    [Theory]
    [InlineData("engine zip c0ntents", true)]
    [InlineData("engine", true)]
    [InlineData("", true)]
    [InlineData("engine zip contents", false)]
    public async Task InstalledEngine_IsDownloadedAgain_OnlyIfDamaged(string onDisk, bool redownloaded)
    {
        var cancel = TestContext.Current.CancellationToken;
        var dir = Directory.CreateTempSubdirectory("engine-repair-");
        try
        {
            var settingsPath = Path.Combine(dir.FullName, "settings.json");
            await File.WriteAllTextAsync(
                settingsPath,
                JsonSerializer.Serialize(new AppSettings { DirLauncherData = dir.FullName }),
                cancel);

            await using var settings = new SettingsService(NullLogger<SettingsService>.Instance, null!, settingsPath);
            Assert.StartsWith(dir.FullName, settings.GetSettings().DirEngineInstallations);

            using var key = Key.Create(SignatureAlgorithm.Ed25519);
            var handler = new EngineCdnHandler(Convert.ToHexString(SignatureAlgorithm.Ed25519.Sign(key, _engine)));
            using var http = new HttpClient(handler);
            var registry = new SingleCdnRegistry(Encoding.UTF8.GetString(key.PublicKey.Export(KeyBlobFormat.PkixPublicKeyText)));

            var first = await Manager().DownloadEngineIfNecessary(EngineVersion, EngineLaunchTrust.NullLink, cancel: cancel);
            Assert.True(first.Changed);

            var path = Manager().GetEnginePath(EngineVersion);
            await File.WriteAllTextAsync(path, onDisk, cancel);

            var manager = Manager();
            var second = await manager.DownloadEngineIfNecessary(EngineVersion, EngineLaunchTrust.NullLink, cancel: cancel);

            Assert.Equal(redownloaded, second.Changed);
            Assert.Equal(redownloaded ? 2 : 1, handler.EngineDownloads);
            Assert.Equal(_engine, await File.ReadAllBytesAsync(path, cancel));
            Assert.True(File.Exists(manager.GetEnginePublicKeyPath(EngineVersion)));

            Assert.False(manager.IsStarlightEngine(EngineVersion));

            EngineManagerDynamic Manager() => new(http, settings, registry, new EngineSourceGuard());
        }
        finally
        {
            dir.Delete(true);
        }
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

    private sealed class EngineCdnHandler(string signature) : HttpMessageHandler
    {
        public int EngineDownloads { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            HttpContent content;
            if (request.RequestUri!.AbsolutePath == "/engine.zip")
            {
                EngineDownloads++;
                content = new ByteArrayContent(_engine);
            }
            else
            {
                var build = new { url = "https://cdn.example/engine.zip", sha256 = Convert.ToHexString(SHA256.HashData(_engine)), sig = signature };
                content = new StringContent(JsonSerializer.Serialize(new Dictionary<string, object>
                {
                    [EngineVersion] = new
                    {
                        insecure = false,
                        platforms = new Dictionary<string, object> { [RuntimeInformation.RuntimeIdentifier] = build },
                    },
                }));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        }
    }
}
