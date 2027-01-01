using System.Text;
using Starlight.Launcher.Services.GameData;
using Starlight.Launcher.UI.Models.GameData;

namespace Starlight.Launcher.Tests;

public sealed class GameDataGuardTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("game-data-guard-");
    private readonly List<string?> _notified = [];
    private readonly string _root;

    public GameDataGuardTests() => _root = Path.Combine(_dir.FullName, "data");

    public void Dispose() => _dir.Delete(true);

    private GameDataGuard Create() => new(_root, Path.Combine(_dir.FullName, "trusted.json"), _notified.Add);

    private string Write(string name, string text)
    {
        var path = Path.Combine(_root, name);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, Encoding.Latin1);
        return path;
    }

    private static async Task Play(GameDataGuard guard, string server, Action? inGame = null)
    {
        await using var session = await guard.BeginSessionAsync(server);
        inGame?.Invoke();
    }

    [Theory]
    [InlineData("a.exe", ".exe")]
    [InlineData("a.EXE", ".exe")]
    [InlineData("a.exe. .", ".exe")]
    [InlineData("picture.png.bat", ".bat")]
    [InlineData("libfoo.so", ".so")]
    [InlineData("libfoo.so.1.2", ".so")]
    [InlineData("notes.so.txt", null)]
    [InlineData("exe", null)]
    [InlineData("replay.zip", null)]
    [InlineData("client_config.toml", null)]
    public void ExecutableExtensions(string name, string? expected)
        => Assert.Equal(expected, ExecutableScanner.GetExecutableExtension(name));

    [Theory]
    [InlineData("MZ\u0090", true)]
    [InlineData("\u007fELF\u0002", true)]
    [InlineData("#!/bin/sh", true)]
    [InlineData("\r\n  @ECHO off", true)]
    [InlineData("\u00EF\u00BB\u00BF#!/bin/sh", true)]
    [InlineData("\u0089PNG\r\n", false)]
    [InlineData("PK\u0003\u0004", false)]
    [InlineData("[game]", false)]
    [InlineData("", false)]
    public void ExecutableContent(string header, bool executable)
        => Assert.Equal(executable, ExecutableScanner.MatchSignature(Encoding.Latin1.GetBytes(header)) is not null);

    [Theory]
    [InlineData("changelog_last_seen_example.com", "12", false)]
    [InlineData("changelog_last_seen_example.com", "MZ", true)]
    [InlineData("changelog_last_seen_example.com", "start calc", true)]
    [InlineData("sub/changelog_last_seen_example.com", "12", true)]
    public void ChangelogMarkerOfDomain_IsNotAnExecutable(string name, string content, bool suspicious)
    {
        Assert.True(ExecutableScanner.TryInspect(_root, Write(name, content), out var found));
        Assert.Equal(suspicious, found is not null);
    }

    [Fact]
    public async Task NewExecutable_IsBlamedOnServer_ExistingOneIsNot()
    {
        var guard = Create();
        var old = Write("old.exe", "MZ");
        var disguised = Path.Combine(_root, "sub", "picture.png");

        await Play(guard, "Evil", () =>
        {
            _ = Write("sub/picture.png", "MZ");
            _ = Write("harmless.txt", "text");
        });

        var findings = guard.GetFindings().ToDictionary(f => f.Path);
        Assert.Equal(2, findings.Count);
        Assert.Null(findings[old].Server);
        Assert.Equal("Evil", findings[disguised].Server);
        Assert.Equal(SuspiciousFileReason.Signature, findings[disguised].Reason);
        Assert.Equal([null], _notified);
    }

    [Fact]
    public async Task TrustedFile_IsNotReportedAfterRestart_UntilItChanges()
    {
        var guard = Create();
        _ = Write("tool.exe", "MZ");
        await Play(guard, "Server");
        guard.Trust(guard.GetFindings());
        Assert.Empty(guard.GetFindings());
        await guard.FlushAsync();

        var restarted = Create();
        await Play(restarted, "Server");
        Assert.Empty(restarted.GetFindings());

        await Play(restarted, "Evil", () => Write("tool.exe", "MZ changed"));
        Assert.Equal("Evil", Assert.Single(restarted.GetFindings()).Server);
    }

    [Fact]
    public async Task DismissedFile_IsHidden_UntilItChanges()
    {
        var guard = Create();
        _ = Write("tool.exe", "MZ");
        await Play(guard, "Server");
        guard.Dismiss(guard.GetFindings());

        await Play(guard, "Server");
        Assert.Empty(guard.GetFindings());

        _ = Write("tool.exe", "MZ changed");
        await Play(guard, "Server");
        _ = Assert.Single(guard.GetFindings());
    }

    [Fact]
    public async Task HarmlessFile_ThatBecomesExecutable_IsFound()
    {
        var guard = Create();
        _ = Write("save.dat", "data");
        await Play(guard, "Server");
        Assert.Empty(guard.GetFindings());

        await Play(guard, "Evil", () => Write("save.dat", "MZ code"));

        Assert.Equal("Evil", Assert.Single(guard.GetFindings()).Server);
    }
}
