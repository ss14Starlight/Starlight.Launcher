using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using NSec.Cryptography;
using SpaceWizards.Sodium;
using Starlight.Launcher.DeltaPacker;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.Services.Settings.Delta;

namespace Starlight.Launcher.Tests;

public sealed class DeltaUpdateTests : IDisposable
{
    private const string PackUrl = "https://example.com/pack";

    private readonly string _root = Directory.CreateTempSubdirectory("delta-test-").FullName;

    private string _install => Path.Combine(_root, "install");
    private string _build => Path.Combine(_root, "build");
    private string _payload => Path.Combine(_root, "payload");
    private string _output => Path.Combine(_root, "out");

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static void Write(string dir, string path, string text)
    {
        var full = Path.Combine(dir, path);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private static Dictionary<string, string> Snapshot(string dir)
        => Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
            .ToDictionary(p => Path.GetRelativePath(dir, p).Replace('\\', '/'), File.ReadAllText);

    private void CreateOldInstall()
    {
        Write(_install, "app.dll", "old app");
        Write(_install, "runtime.dll", "runtime");
        Write(_install, "loader/runtime.dll", "runtime");
        Write(_install, "dropped/gone.dll", "gone");
        _ = DeltaPackWriter.Write(_install, Path.Combine(_root, "old"), "1.0.0");
        Write(_install, "user.txt", "not ours");
    }

    private DeltaManifest CreateNewBuild()
    {
        Write(_build, "app.dll", "new app");
        Write(_build, "runtime.dll", "runtime");
        Write(_build, "loader/runtime.dll", "runtime");
        Write(_build, "added/a.dll", "added");
        Write(_build, "added/b.dll", "added");
        return DeltaPackWriter.Write(_build, _output, "99.0.0");
    }

    private async Task Download(DeltaManifest manifest)
    {
        _ = Directory.CreateDirectory(_payload);
        var handler = new RangeHandler(await File.ReadAllBytesAsync(_output + DeltaManifest.PackExtension, TestContext.Current.CancellationToken));
        using var http = new HttpClient(handler);
        var updater = new LauncherUpdater(null!, http, NullLogger<LauncherUpdater>.Instance);
        await updater.DownloadDeltaFiles(PackUrl, DeltaInstaller.FindChanged(manifest, _install, TestContext.Current.CancellationToken), _payload, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Update_InstallsNewBuild_AndKeepsForeignFiles()
    {
        CreateOldInstall();
        var manifest = CreateNewBuild();

        Assert.Equal(
            ["added/a.dll", "added/b.dll", "app.dll", "launcher-files.txt"],
            DeltaInstaller.FindChanged(manifest, _install, TestContext.Current.CancellationToken).Select(f => f.Path));

        await Download(manifest);
        DeltaInstaller.Apply(manifest, _payload, _install);

        var expected = Snapshot(_build);
        expected.Add("user.txt", "not ours");
        Assert.Equal(expected.OrderBy(p => p.Key), Snapshot(_install).OrderBy(p => p.Key));
        Assert.Empty(DeltaInstaller.FindChanged(manifest, _install, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Packing_KeepsFileListWrittenBeforeSigning()
    {
        Write(_build, "Contents/MacOS/app.dll", "app");
        Write(_build, "Contents/_CodeSignature/CodeResources", "seal");
        _ = DeltaPackWriter.WriteFileList(_build);
        var signed = Snapshot(_build);

        _ = DeltaPackWriter.Write(_build, _output, "99.0.0");

        Assert.Contains("Contents/_CodeSignature/CodeResources", signed["Contents/Resources/launcher-files.txt"]);
        Assert.Equal(signed.OrderBy(p => p.Key), Snapshot(_build).OrderBy(p => p.Key));
    }

    [Fact]
    public void EqualFiles_ShareOneCopyInPack()
    {
        var files = CreateNewBuild().Files.ToDictionary(f => f.Path);

        Assert.Equal(files["runtime.dll"].Offset, files["loader/runtime.dll"].Offset);
        Assert.NotEqual(files["app.dll"].Offset, files["runtime.dll"].Offset);
    }

    [Fact]
    public async Task ServerWithoutRanges_IsRejected()
    {
        CreateOldInstall();
        var manifest = CreateNewBuild();
        _ = Directory.CreateDirectory(_payload);
        using var http = new HttpClient(new RangeHandler([1, 2, 3]) { IgnoreRange = true });
        var updater = new LauncherUpdater(null!, http, NullLogger<LauncherUpdater>.Instance);

        _ = await Assert.ThrowsAsync<InvalidDataException>(() => updater.DownloadDeltaFiles(
            PackUrl, DeltaInstaller.FindChanged(manifest, _install, TestContext.Current.CancellationToken), _payload, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CorruptedPack_IsRejected()
    {
        CreateOldInstall();
        var manifest = CreateNewBuild();
        var wrongHash = manifest.Files.Select(f => f with { Sha256 = new string('0', 64) }).ToList();

        _ = await Assert.ThrowsAsync<InvalidDataException>(() => Download(manifest with { Files = wrongHash }));
    }

    [Fact]
    public async Task ChangedPayload_LeavesInstallUntouched()
    {
        CreateOldInstall();
        var before = Snapshot(_install);
        var manifest = CreateNewBuild();
        await Download(manifest);
        await File.WriteAllTextAsync(
            Path.Combine(_payload, manifest.Files.Single(f => f.Path == "app.dll").Sha256), "evil app", TestContext.Current.CancellationToken);

        _ = Assert.Throws<InvalidDataException>(() => DeltaInstaller.Apply(manifest, _payload, _install));
        Assert.Equal(before, Snapshot(_install));
    }

    [Fact]
    public async Task FailureHalfway_RollsBack()
    {
        CreateOldInstall();

        _ = Directory.CreateDirectory(Path.Combine(_install, "zzz.dll"));
        var before = Snapshot(_install);
        Write(_build, "zzz.dll", "last");
        var manifest = CreateNewBuild();
        await Download(manifest);

        _ = Assert.ThrowsAny<Exception>(() => DeltaInstaller.Apply(manifest, _payload, _install));
        Assert.Equal(before, Snapshot(_install));
        Assert.Empty(Directory.EnumerateDirectories(_install, ".starlight-delta-*"));
    }

    [Fact]
    public async Task RunningExecutable_IsReplaced()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only");

        CreateOldInstall();
        var exe = Path.Combine(_install, "app.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), exe);
        Write(_build, "app.exe", "new exe");
        var manifest = CreateNewBuild();
        await Download(manifest);

        using (var process = Process.Start(new ProcessStartInfo(exe, "-n 60 127.0.0.1") { CreateNoWindow = true })!)
        {
            try
            {
                DeltaInstaller.Apply(manifest, _payload, _install);
                Assert.False(process.HasExited);
                Assert.Equal("new exe", await File.ReadAllTextAsync(exe, TestContext.Current.CancellationToken));

                DeltaInstaller.CleanupLeftovers(_install);
                _ = Assert.Single(Directory.EnumerateDirectories(_install, ".starlight-delta-*"));
            }
            finally
            {
                process.Kill();
                await process.WaitForExitAsync(TestContext.Current.CancellationToken);
            }
        }

        var timeout = Stopwatch.StartNew();
        while (true)
        {
            DeltaInstaller.CleanupLeftovers(_install);
            if (!Directory.EnumerateDirectories(_install, ".starlight-delta-*").Any() || timeout.Elapsed > TimeSpan.FromSeconds(10))
                break;

            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        Assert.Empty(Directory.EnumerateDirectories(_install, ".starlight-delta-*"));
    }

    [Fact]
    public void Cleanup_KeepsOldFilesOfInterruptedUpdate()
    {
        Write(_install, ".starlight-delta-1/old/0", "last copy");
        Write(_install, ".starlight-delta-2/new/0", "only staged");

        DeltaInstaller.CleanupLeftovers(_install);

        Assert.True(File.Exists(Path.Combine(_install, ".starlight-delta-1/old/0")));
        Assert.False(Directory.Exists(Path.Combine(_install, ".starlight-delta-2")));
    }

    [Fact]
    public void InterruptedAtAnyPoint_IsRolledBack()
    {
        const int Moves = 6;

        for (var stop = 0; stop <= Moves; stop++)
        {
            CreateInterrupted(stop);

            Assert.True(DeltaInstaller.HasInterrupted(_install));
            DeltaInstaller.CleanupLeftovers(_install);
            Assert.True(DeltaInstaller.RollBackInterrupted(_install));

            Assert.Equal(_beforeInterrupted, Snapshot(_install));
            Assert.False(DeltaInstaller.HasInterrupted(_install));
            Assert.Empty(Directory.EnumerateDirectories(_install, ".starlight-delta-*"));
            Assert.False(DeltaInstaller.RollBackInterrupted(_install));
        }
    }

    [Fact]
    public void RunningUpdate_IsNotRolledBack()
    {
        var workDir = CreateInterrupted(stop: 3);
        var before = Snapshot(_install);
        var lockPath = Path.Combine(workDir, "lock");

        using (new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.False(DeltaInstaller.HasInterrupted(_install));
            Assert.False(DeltaInstaller.RollBackInterrupted(_install));
            DeltaInstaller.CleanupLeftovers(_install);
        }

        File.Delete(lockPath);
        Assert.Equal(before, Snapshot(_install));
        Assert.True(DeltaInstaller.HasInterrupted(_install));
    }

    [Fact]
    public void FailedRollback_RestoresTheRest_AndCanBeRepeated()
    {
        _ = CreateInterrupted(stop: 6);

        // Folder in place of a removed file doesn't let it be put back.
        var blocker = Path.Combine(_install, "dropped.dll");
        _ = Directory.CreateDirectory(blocker);

        _ = Assert.Throws<IOException>(() => DeltaInstaller.RollBackInterrupted(_install));
        Assert.Equal("old app", File.ReadAllText(Path.Combine(_install, "app.dll")));
        Assert.True(DeltaInstaller.HasInterrupted(_install));

        Directory.Delete(blocker);
        Assert.True(DeltaInstaller.RollBackInterrupted(_install));
        Assert.Equal(_beforeInterrupted, Snapshot(_install));
    }

    private static readonly Dictionary<string, string> _beforeInterrupted = new()
    {
        ["app.dll"] = "old app",
        ["dropped.dll"] = "dropped",
        ["same.dll"] = "same",
        ["z.dll"] = "old z",
    };

    private string CreateInterrupted(int stop)
    {
        foreach (var (path, text) in _beforeInterrupted)
            Write(_install, path, text);

        var workDir = Path.Combine(_install, ".starlight-delta-1");
        _ = Directory.CreateDirectory(Path.Combine(workDir, "old"));
        Write(workDir, "new/0", "added");
        Write(workDir, "new/1", "new app");
        Write(workDir, "new/2", "new z");
        File.WriteAllBytes(Path.Combine(workDir, "journal.json"), new DeltaJournal(["added.dll", "app.dll", "z.dll"], ["dropped.dll"]).Serialize());

        (string From, string To)[] moves =
        [
            (".starlight-delta-1/new/0", "added.dll"),
            ("app.dll", ".starlight-delta-1/old/1"),
            (".starlight-delta-1/new/1", "app.dll"),
            ("z.dll", ".starlight-delta-1/old/2"),
            (".starlight-delta-1/new/2", "z.dll"),
            ("dropped.dll", ".starlight-delta-1/old/r0"),
        ];
        foreach (var (from, to) in moves.Take(stop))
            File.Move(Path.Combine(_install, from), Path.Combine(_install, to));

        return workDir;
    }

    [Fact]
    public void UninstallKey_MatchesInstaller()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Starlight.Launcher.slnx")))
            dir = dir.Parent;

        var appId = File.ReadLines(Path.Combine(dir!.FullName, "installer", "Starlight.iss"))
            .Single(l => l.StartsWith("AppId=", StringComparison.Ordinal))["AppId=".Length..]
            .Trim();

        // Inno Setup unescapes "{{" only.
        Assert.Equal(LauncherUpdater.UninstallKeyName, appId.Replace("{{", "{") + "_is1");
    }

    [Fact]
    public void DistantFiles_AreSeparateRanges()
    {
        static DeltaFile File(long offset, int length) => new("f", 1, new string('0', 64), false, offset, length);

        var ranges = LauncherUpdater.GroupRanges([File(0, 10), File(10, 10), File(1000, 10), File(10_000_000, 10)]);

        Assert.Equal([3, 1], ranges.Select(r => r.Count));
    }

    [Theory]
    [InlineData("a.dll", true)]
    [InlineData("loader/a.dll", true)]
    [InlineData("../a.dll", false)]
    [InlineData("a/../../b", false)]
    [InlineData("/etc/passwd", false)]
    [InlineData("C:/a", false)]
    [InlineData("a\\b", false)]
    [InlineData("a//b", false)]
    [InlineData("", false)]
    public void UnsafePaths_AreRejected(string path, bool safe)
    {
        var json = new DeltaManifest(1, "1.0.0", [new DeltaFile(path, 1, new string('0', 64), false, 0, 1)]).Serialize();

        if (safe)
            _ = DeltaManifest.Parse(json);
        else
            _ = Assert.Throws<InvalidDataException>(() => DeltaManifest.Parse(json));
    }

    [Theory]
    [InlineData("99.0.0", null, true)]
    [InlineData("99.0.0", "Starlight.Launcher-other-99.0.0.files.json", false)]
    [InlineData("0.0.1", null, false)]
    public void Manifest_MustBeSignedForThisPlatform_AndNewer(string version, string? signedName, bool valid)
    {
        var rid = OperatingSystem.IsWindows() ? "win-x64"
            : OperatingSystem.IsLinux() ? "linux-x64"
            : System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64
                ? "osx-arm64"
                : "osx-x64";
        signedName ??= DeltaManifest.GetManifestName(rid, version);

        var json = new DeltaManifest(1, version, [new DeltaFile("a", 1, new string('0', 64), false, 0, 1)]).Serialize();
        using var key = Key.Create(SignatureAlgorithm.Ed25519);
        _ = Directory.CreateDirectory(_payload);
        File.WriteAllBytes(Path.Combine(_payload, "manifest.json"), json);
        File.WriteAllText(Path.Combine(_payload, "manifest.minisig"), Sign(key, json, $"file:{signedName} version:{version}"));
        var publicKey = new MinisignVerifier.PublicKeyInfo(new byte[8], key.PublicKey);

        if (valid)
            Assert.Equal(version, LauncherUpdater.ReadVerifiedManifest(_payload, publicKey).Version);
        else
            _ = Assert.Throws<InvalidDataException>(() => LauncherUpdater.ReadVerifiedManifest(_payload, publicKey));
    }

    private static string Sign(Key key, byte[] data, string comment)
    {
        var hash = new byte[MinisignVerifier.HashLength];
        _ = CryptoGenericHashBlake2B.Hash(hash, data, []);
        var signature = SignatureAlgorithm.Ed25519.Sign(key, hash);
        byte[] line = [(byte)'E', (byte)'D', .. new byte[8], .. signature];
        var global = SignatureAlgorithm.Ed25519.Sign(key, [.. signature, .. Encoding.UTF8.GetBytes(comment)]);
        return $"untrusted comment: x\n{Convert.ToBase64String(line)}\ntrusted comment: {comment}\n{Convert.ToBase64String(global)}\n";
    }

    private sealed class RangeHandler(byte[] content) : HttpMessageHandler
    {
        public bool IgnoreRange { get; init; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (IgnoreRange)
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) });

            var range = request.Headers.Range!.Ranges.Single();
            var (from, to) = ((int)range.From!.Value, (int)range.To!.Value);
            var response = new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new ByteArrayContent(content[from..(to + 1)]) };
            response.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, to, content.Length);
            return Task.FromResult(response);
        }
    }
}
