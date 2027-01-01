using Starlight.Launcher.Models.EngineManager;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Tests;

public sealed class CdnRegistryTests : IDisposable
{
    private const string Key = AppSettings.OfficialCdnPublicKey;

    private static readonly string[] _defaults = [.. AppSettings.DefaultRobustCdns.Select(c => c.Name)];

    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("cdn-registry-");

    public void Dispose() => _dir.Delete(true);

    private static RobustCdnConfig Cdn(string name, string url = "https://cdn.example/") => new() { Name = name, Urls = [url], PublicKey = Key };

    [Fact]
    public async Task UnsafeAndDisabledCdns_AreSkipped()
    {
        await using var settings = TestSettings.Create(_dir, new AppSettings
        {
            RobustCdns =
            [
                Cdn("http", "http://cdn.example/"),
                Cdn("bad key") with { PublicKey = "key" },
                Cdn("disabled") with { Enabled = false },
                Cdn("mixed") with { Urls = ["http://cdn.example/", "https://cdn.example/", "https://mirror.example/"] },
            ],
        });
        using var registry = new CdnRegistry(settings);

        var cdn = Assert.Single(registry.Cdns);
        Assert.Equal("mixed", cdn.Name);
        Assert.Equal(["https://cdn.example/", "https://mirror.example/"], cdn.BaseUrl.Urls);
    }

    [Fact]
    public async Task NothingUsable_FallsBackToDefaults()
    {
        await using var settings = TestSettings.Create(_dir, new AppSettings { RobustCdns = [Cdn("http", "http://cdn.example/")] });
        using var registry = new CdnRegistry(settings);
        Assert.Equal(_defaults, registry.Cdns.Select(c => c.Name));

        settings.UpdateSettings(s => s with { RobustCdns = [Cdn("disabled") with { Enabled = false }] });
        Assert.Equal(_defaults, registry.Cdns.Select(c => c.Name));
    }

    [Fact]
    public async Task OnlyChangeOfCdns_IsReported()
    {
        await using var settings = TestSettings.Create(_dir);
        using var registry = new CdnRegistry(settings);
        var changes = 0;
        registry.Changed += () => changes++;

        settings.UpdateSettings(s => s with { Theme = AppTheme.Midnight });
        Assert.Equal(0, changes);

        settings.UpdateSettings(s => s with { RobustCdns = [Cdn("new")] });
        Assert.Equal(1, changes);
        Assert.Equal("new", Assert.Single(registry.Cdns).Name);
    }
}
