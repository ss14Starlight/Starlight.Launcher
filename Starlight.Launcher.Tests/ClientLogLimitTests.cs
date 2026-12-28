using System.Text;
using Starlight.Launcher.Models.Logging;
using Starlight.Launcher.Services.Logging;

namespace Starlight.Launcher.Tests;

public sealed class ClientLogLimitTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("client-logs-").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    private string PathOf(string name) => Path.Combine(_dir, name);

    private void AddLog(string name, int size, int ageHours)
    {
        File.WriteAllBytes(PathOf(name), new byte[size]);
        File.SetLastWriteTimeUtc(PathOf(name), DateTime.UtcNow.AddHours(-ageHours));
    }

    private string[] Files() => [.. Directory.GetFiles(_dir).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)];

    [Theory]
    [InlineData("client.log", "client")]
    [InlineData("client.old.log", "client")]
    [InlineData("client-launch-3.stdout.log", "client-launch-3")]
    [InlineData("client-launch-3.stderr.old.log", "client-launch-3")]
    public void BaseName_IgnoresStreamAndRotation(string file, string expected)
        => Assert.Equal(expected, ClientLogTarget.GetBaseName(file));

    [Fact]
    public async Task Write_OverLimit_KeepsNewestTextInTwoFiles()
    {
        var path = PathOf("client.stdout.log");
        await using (var target = ClientLogTarget.OpenAppend(path, 10))
        {
            foreach (var part in (string[])["11111", "22222", "33333", "44444", "55555"])
                await target.WriteTextAsync(part, TestContext.Current.CancellationToken);
        }

        Assert.Equal("55555", File.ReadAllText(path));
        Assert.Equal("3333344444", File.ReadAllText(PathOf("client.stdout.old.log")));
    }

    [Fact]
    public async Task Write_NoLimit_NeverRotates()
    {
        await using (var target = ClientLogTarget.OpenAppend(PathOf("client.log")))
        {
            for (var i = 0; i < 100; i++)
                await target.WriteTextAsync("0123456789", TestContext.Current.CancellationToken);
        }

        Assert.Equal(["client.log"], Files());
        Assert.Equal(1000, new FileInfo(PathOf("client.log")).Length);
    }

    [Fact]
    public async Task Open_OversizedFile_KeepsTail()
    {
        File.WriteAllText(PathOf("client.log"), new string('a', 100) + "tail", Encoding.ASCII);

        await using (ClientLogTarget.OpenAppend(PathOf("client.log"), 4))
        {
        }

        Assert.Equal(["client.log"], Files());
        Assert.Equal("tail", File.ReadAllText(PathOf("client.log")));
    }

    [Fact]
    public void Cleanup_OverSize_DeletesOldestWholeLogs()
    {
        AddLog("client-launch-1.stdout.log", 10, 3);
        AddLog("client-launch-2.stdout.log", 30, 2);
        AddLog("client-launch-2.stderr.log", 30, 2);
        AddLog("client-launch-3.stdout.log", 50, 1);

        ClientLogManager.TryCleanup(_dir, 20, 100, "client-launch-4", []);

        Assert.Equal(["client-launch-3.stdout.log"], Files());
    }

    [Fact]
    public void Cleanup_KeepsCurrentAndActiveLogs()
    {
        AddLog("client-launch-1.log", 500, 3);
        AddLog("client-launch-2.log", 500, 2);
        AddLog("client-launch-3.log", 500, 1);

        ClientLogManager.TryCleanup(_dir, 1, 100, "client-launch-2", ["client-launch-1"]);

        Assert.Equal(["client-launch-1.log", "client-launch-2.log"], Files());
    }

    [Fact]
    public void Cleanup_NoSizeLimit_OnlyCounts()
    {
        AddLog("client-launch-1.log", 500, 3);
        AddLog("client-launch-2.log", 500, 2);
        AddLog("client-launch-3.log", 500, 1);

        ClientLogManager.TryCleanup(_dir, 2, 0, "client-launch-4", []);

        Assert.Equal(["client-launch-2.log", "client-launch-3.log"], Files());
    }
}
