using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging.Abstractions;
using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Utility;
using Starlight.Launcher.Services;
using Starlight.Launcher.Services.ContentManagement;
using Starlight.Launcher.Services.Discord;
using Starlight.Launcher.Services.EngineManager;
using Starlight.Launcher.Services.GameLaunch;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Tests;

public sealed class ContentInstallTests : IAsyncLifetime
{
    private const string Engine = "1.0.0";
    private const string Module = "Robust.Client.WebView";

    private static readonly string _bigFile = new('x', 50_000);

    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("content-install-");
    private readonly ContentServer _server = new();
    private SettingsService _settings = null!;
    private ContentManager _content = null!;
    private DiscordRichPresence _presence = null!;
    private HttpClient _http = null!;
    private Updater _updater = null!;

    public ValueTask InitializeAsync()
    {
        _settings = TestSettings.Create(_dir, new AppSettings { MaxForkVersionsToKeep = 2 });
        _content = new ContentManager(_settings);
        _content.StartInitialization();
        _http = new HttpClient(_server);
        _presence = new DiscordRichPresence(_settings, _http, NullLogger<DiscordRichPresence>.Instance);
        _updater = new Updater(DispatchProxy.Create<IEngineManager, FakeEngines>(), _http, _settings, _content, _presence);
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        _presence.Dispose();
        _http.Dispose();
        await _settings.DisposeAsync();
        _dir.Delete(true);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Manifest_InstallsFilesAndDependencies_SecondLaunchDownloadsNothing(bool preCompressed)
    {
        _server.PreCompressed = preCompressed;
        var build = _server.Publish("1", new()
        {
            ["Assemblies/a.dll"] = "code",
            ["Textures/big.png"] = _bigFile,
            ["Textures/copy.png"] = _bigFile,
            ["manifest.yml"] = $"modules: [ {Module} ]",
        });

        var installed = await Install(build);

        Assert.Equal([("Robust", Engine), (Module, Engine)], installed.ModuleInfo.OrderByDescending(m => m.Module == "Robust"));
        Assert.Equal(3, Assert.Single(_server.RequestedBlobs).Length);

        await using (var con = await OpenDatabase())
        {
            Assert.Equal("code", ReadFile(con, installed.Version, "Assemblies/a.dll"));
            Assert.Equal(_bigFile, ReadFile(con, installed.Version, "Textures/big.png"));
            Assert.Equal(_bigFile, ReadFile(con, installed.Version, "Textures/copy.png"));
            Assert.Null(ReadFile(con, installed.Version, "missing.txt"));
            Assert.Equal(0, Count(con, "InterruptedDownload"));
        }

        var requests = _server.Requests;
        Assert.Equal(installed.Version, (await Install(build)).Version);
        Assert.Equal(requests, _server.Requests);
    }

    [Fact]
    public async Task NewVersion_DownloadsOnlyChangedFiles()
    {
        _ = await Install(_server.Publish("1", new() { ["a.txt"] = "same", ["b.txt"] = "old" }));
        var updated = await Install(_server.Publish("2", new() { ["a.txt"] = "same", ["b.txt"] = "new" }));

        Assert.Equal([1], _server.RequestedBlobs[1]);
        await using var con = await OpenDatabase();
        Assert.Equal("same", ReadFile(con, updated.Version, "a.txt"));
        Assert.Equal("new", ReadFile(con, updated.Version, "b.txt"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CorruptBlob_IsRejected_AndRetryFetchesOnlyTheRest(bool preCompressed)
    {
        _server.PreCompressed = preCompressed;
        _server.Corrupt = "b.txt";
        var build = _server.Publish("1", new() { ["a.txt"] = "first", ["b.txt"] = "second", ["c.txt"] = "third" });

        _ = await Assert.ThrowsAsync<UpdateException>(() => Install(build));
        await using (var con = await OpenDatabase())
        {
            Assert.Equal(0, Count(con, "ContentVersion"));
            Assert.Equal(1, Count(con, "Content"));
        }

        _server.Corrupt = null;
        var installed = await Install(build);

        Assert.Equal([1, 2], _server.RequestedBlobs[1]);
        await using (var con = await OpenDatabase())
        {
            Assert.Equal("first", ReadFile(con, installed.Version, "a.txt"));
            Assert.Equal("second", ReadFile(con, installed.Version, "b.txt"));
            Assert.Equal("third", ReadFile(con, installed.Version, "c.txt"));
        }
    }

    [Fact]
    public async Task ManifestWithWrongHash_IsRejected_BeforeDownloadingFiles()
    {
        var build = _server.Publish("1", new() { ["a.txt"] = "a" });
        build.ManifestHash = Convert.ToHexString(new byte[32]);

        _ = await Assert.ThrowsAsync<UpdateException>(() => Install(build));

        Assert.Empty(_server.RequestedBlobs);
    }

    [Fact]
    public async Task UnsupportedProtocol_IsRejected_BeforeDownloadingFiles()
    {
        _server.MinProtocol = 2;

        _ = await Assert.ThrowsAsync<UpdateException>(() => Install(_server.Publish("1", new() { ["a.txt"] = "a" })));

        Assert.Empty(_server.RequestedBlobs);
    }

    [Fact]
    public async Task OldVersionsOfFork_AreCulledWithTheirFiles()
    {
        for (var i = 1; i <= 3; i++)
        {
            var installed = await Install(_server.Publish($"{i}", new() { ["a.txt"] = $"content {i}" }));

            await using var con = await OpenDatabase();
            _ = con.Execute("UPDATE ContentVersion SET LastUsed = datetime('now', @Age) WHERE Id = @Id", new { Age = $"-{10 - i} hours", Id = installed.Version });
        }

        _ = await Install(_server.Publish("4", new() { ["a.txt"] = "content 4" }));

        await using var result = await OpenDatabase();
        Assert.Equal(["3", "4"], result.Query<string>("SELECT ForkVersion FROM ContentVersion ORDER BY ForkVersion"));
        Assert.Equal(2, Count(result, "Content"));
    }

    [Fact]
    public async Task ContentBundle_AddsFilesToBaseBuild_AndIsInstalledOnce()
    {
        var build = _server.Publish("1", new() { ["a.txt"] = "base", ["b.txt"] = "base" });
        var metadata = new ContentBundleMetadata(
            null,
            Engine,
            new ContentBundleBaseBuild(
                ForkId: build.ForkId,
                Version: build.Version,
                DownloadUrl: null,
                Hash: null,
                ManifestDownloadUrl: build.ManifestDownloadUrl,
                ManifestUrl: build.ManifestUrl,
                ManifestHash: build.ManifestHash));

        var zip = CreateZip(new() { ["b.txt"] = "bundle", ["c.txt"] = _bigFile });

        var first = await InstallBundle(zip, metadata);
        var second = await InstallBundle(zip, metadata);

        Assert.Equal(first.Version, second.Version);
        await using var con = await OpenDatabase();
        Assert.Equal("base", ReadFile(con, first.Version, "a.txt"));
        Assert.Equal("base", ReadFile(con, first.Version, "b.txt"));
        Assert.Equal(_bigFile, ReadFile(con, first.Version, "c.txt"));
    }

    private Task<ContentLaunchInfo> Install(ServerBuildInformation build)
        => _updater.RunUpdateForLaunchAsync(build, EngineLaunchTrust.NullLink, TestContext.Current.CancellationToken);

    private async Task<ContentLaunchInfo> InstallBundle(byte[] zip, ContentBundleMetadata metadata)
    {
        await using var archive = new ZipArchive(new MemoryStream(zip));
        return await _updater.InstallContentBundleForLaunchAsync(archive, SHA256.HashData(zip), metadata, TestContext.Current.CancellationToken);
    }

    private Task<SqliteConnection> OpenDatabase() => _content.GetSqliteConnectionAsync(TestContext.Current.CancellationToken);

    private static long Count(SqliteConnection con, string table) => con.QuerySingle<long>($"SELECT COUNT(*) FROM {table}");

    private static string? ReadFile(SqliteConnection con, long version, string path)
    {
        if (ContentManager.OpenBlob(con, version, path) is not { } blob)
            return null;

        using var reader = new StreamReader(blob);
        return reader.ReadToEnd();
    }

    private static byte[] CreateZip(Dictionary<string, string> files)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
        {
            foreach (var (name, text) in files)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                writer.Write(text);
            }
        }

        return stream.ToArray();
    }

#pragma warning disable CA1852 // DispatchProxy needs a class that is not sealed.
    private class FakeEngines : DispatchProxy
#pragma warning restore CA1852
    {
        private static readonly EngineModuleManifest _modules = new(new()
        {
            [Module] = new EngineModuleData(new() { [Engine] = new EngineModuleVersionData([]) }),
        });

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            nameof(IEngineManager.EnsureEngineAllowedAsync) => Task.CompletedTask,
            nameof(IEngineManager.GetEngineModuleManifest) => Task.FromResult(_modules),
            nameof(IEngineManager.DownloadEngineIfNecessary) => Task.FromResult(new EngineInstallationResult((string)args![0]!, false)),
            nameof(IEngineManager.DownloadModuleIfNecessary) => Task.FromResult(false),
            _ => throw new NotSupportedException(targetMethod?.Name),
        };
    }

    private sealed class ContentServer : HttpMessageHandler
    {
        private readonly Dictionary<string, (string Manifest, (string Path, byte[] Data)[] Files)> _builds = [];

        public bool PreCompressed { get; set; }
        public int MinProtocol { get; set; } = 1;
        public string? Corrupt { get; set; }
        public int Requests { get; private set; }
        public List<int[]> RequestedBlobs { get; } = [];

        public ServerBuildInformation Publish(string version, Dictionary<string, string> files)
        {
            var sorted = files.OrderBy(f => f.Key, StringComparer.Ordinal).Select(f => (f.Key, Encoding.UTF8.GetBytes(f.Value))).ToArray();
            var manifest = "Robust Content Manifest 1\n" + string.Concat(sorted.Select(f => $"{Hash(f.Item2)} {f.Key}\n"));
            _builds[version] = (manifest, sorted);

            return new ServerBuildInformation
            {
                ForkId = "fork",
                Version = version,
                EngineVersion = Engine,
                ManifestUrl = $"https://server.example/{version}/manifest",
                ManifestDownloadUrl = $"https://server.example/{version}/download",
                ManifestHash = Hash(Encoding.UTF8.GetBytes(manifest)),
            };
        }

        private static string Hash(byte[] data) => Convert.ToHexString(Blake2B.HashStream(new MemoryStream(data), 32));

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            var (manifest, files) = _builds[request.RequestUri!.Segments[1].TrimEnd('/')];
            var response = new HttpResponseMessage(HttpStatusCode.OK);

            if (request.Method == HttpMethod.Options)
            {
                response.Headers.Add("X-Robust-Download-Min-Protocol", $"{MinProtocol}");
                response.Headers.Add("X-Robust-Download-Max-Protocol", "9");
            }
            else if (request.Method == HttpMethod.Post)
            {
                var body = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
                var indexes = body.Chunk(4).Select(c => BinaryPrimitives.ReadInt32LittleEndian(c)).ToArray();
                RequestedBlobs.Add(indexes);
                response.Content = new ByteArrayContent(WriteBlobs(indexes.Select(i => files[i])));
            }
            else
            {
                response.Content = new StringContent(manifest);
            }

            return response;
        }

        private byte[] WriteBlobs(IEnumerable<(string Path, byte[] Data)> files)
        {
            using var context = new ZStdCCtx();
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(PreCompressed ? 1 : 0);

            foreach (var (path, original) in files)
            {
                var data = original.ToArray();
                if (path == Corrupt)
                    data[0] ^= 1;

                writer.Write(data.Length);
                if (PreCompressed)
                {
                    var buffer = new byte[ZStd.CompressBound(data.Length)];
                    var length = context.Compress(buffer, data);
                    writer.Write(length);
                    writer.Write(buffer, 0, length);
                }
                else
                {
                    writer.Write(data);
                }
            }

            return stream.ToArray();
        }
    }
}
