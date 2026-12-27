using Starlight.Launcher.Services.LocalServer;

namespace Starlight.Launcher.Tests;

public sealed class LocalServerStorageTests : IDisposable
{
    private const string Source = "source";

    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("local-server-storage");
    private readonly LocalServerStorage _storage;

    public LocalServerStorageTests() => _storage = new LocalServerStorage(_dir.FullName);

    public void Dispose() => _dir.Delete(recursive: true);

    [Fact]
    public void MoveDataOutOfBuilds_KeepsLastUsedAsCurrentAndTheRestAside()
    {
        AddOldLayoutBuild("aa", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        AddOldLayoutBuild("bb", new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc));

        _storage.MoveDataOutOfBuilds(Source);
        _storage.DeleteOldBuilds(Source, "cc");

        var server = _storage.GetServerDirectory(Source);
        Assert.Equal("bb", File.ReadAllText(Path.Combine(_storage.GetDataDirectory(Source), "preferences.db")));
        Assert.Equal("bb", File.ReadAllText(Path.Combine(server, "logs", "log.txt")));
        Assert.Equal("aa", File.ReadAllText(Path.Combine(server, "old-builds", "aa-20260101000000", "preferences.db")));
        Assert.Contains("\"bb\"", File.ReadAllText(_storage.GetConfigPath(Source)));
    }

    [Fact]
    public void MoveDataOutOfBuilds_DoesNotReplaceCurrentData()
    {
        Write(Path.Combine(_storage.GetDataDirectory(Source), "preferences.db"), "current");
        AddOldLayoutBuild("aa", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        _storage.MoveDataOutOfBuilds(Source);

        Assert.Equal("current", File.ReadAllText(Path.Combine(_storage.GetDataDirectory(Source), "preferences.db")));
        _ = Assert.Single(Directory.GetDirectories(Path.Combine(_storage.GetServerDirectory(Source), "old-builds")));
    }

    [Fact]
    public void DeleteOldBuilds_KeepsCurrentBuildOtherSourcesAndUnknownFolders()
    {
        foreach (var name in new[] { "AA", "bb", "not-a-build" })
            Write(Path.Combine(_storage.GetBuildDirectory(Source, name), "file"), "");

        Write(Path.Combine(_storage.GetBuildDirectory("other", "bb"), "file"), "");

        _storage.DeleteOldBuilds(Source, "aa");

        var left = Directory.GetDirectories(Path.Combine(_storage.BuildsRoot, Source)).Select(Path.GetFileName).Order();
        Assert.Equal(["AA", "not-a-build"], left);
        Assert.True(Directory.Exists(_storage.GetBuildDirectory("other", "bb")));
    }

    [Fact]
    public void UpdateConfig_KeepsUserValuesButNotBuildInfo()
    {
        var build = _storage.GetBuildDirectory(Source, "aa");
        Write(Path.Combine(build, "server_config.toml"), "[game]\nhostname = \"Default\"\nnew = 1\n[build]\nversion = \"2\"\n");
        Write(_storage.GetConfigPath(Source), "[game]\nhostname = \"Mine\"\n[build]\nversion = \"1\"\ndownload_url = \"old\"\n");

        _storage.UpdateConfig(Source, build);

        Assert.Equal(
            "[game]\nhostname = \"Mine\"\nnew = 1\n[build]\nversion = \"2\"\n",
            File.ReadAllText(_storage.GetConfigPath(Source)));
    }

    [Fact]
    public void UpdateConfig_LeavesFileAloneWhenNothingIsNew()
    {
        const string Config = "# My comment\n[game]\nhostname = \"Mine\"\n";
        var build = _storage.GetBuildDirectory(Source, "aa");
        Write(Path.Combine(build, "server_config.toml"), "[game]\nhostname = \"Default\"\n");
        Write(_storage.GetConfigPath(Source), Config);

        _storage.UpdateConfig(Source, build);

        Assert.Equal(Config, File.ReadAllText(_storage.GetConfigPath(Source)));
    }

    [Theory]
    [InlineData("", "logs")]
    [InlineData("[log]\npath = \"my\\\\logs\" # comment\n", "my\\logs")]
    [InlineData("[log]\npath = 'other'\n", "other")]
    public void GetLogsDirectory_IsRelativeToServerFolder(string config, string expected)
    {
        Write(_storage.GetConfigPath(Source), config);

        Assert.Equal(Path.Combine(_storage.GetServerDirectory(Source), expected), _storage.GetLogsDirectory(Source));
    }

    private void AddOldLayoutBuild(string hash, DateTime lastUsed)
    {
        var dir = _storage.GetBuildDirectory(Source, hash);
        var save = Path.Combine(dir, "data", "preferences.db");
        Write(save, hash);
        File.SetLastWriteTimeUtc(save, lastUsed);
        Write(Path.Combine(dir, "logs", "log.txt"), hash);
        Write(Path.Combine(dir, "server_config.toml"), $"[game]\nhostname = \"{hash}\"\n");
    }

    private static void Write(string path, string text)
    {
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
}
