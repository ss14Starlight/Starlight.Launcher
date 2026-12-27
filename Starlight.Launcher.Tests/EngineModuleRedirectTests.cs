using System.Text.Json;
using Robust.Launcher.Api.Models;
using Starlight.Launcher.Services.EngineManager;

namespace Starlight.Launcher.Tests;

public sealed class EngineModuleRedirectTests
{
    private static string Resolve(string versions, string engine)
    {
        var modules = JsonSerializer.Deserialize<Dictionary<string, EngineModuleVersionData>>(versions)!;
        var manifest = new EngineModuleManifest(new() { ["Robust.Client.WebView"] = new EngineModuleData(modules) });
        return IEngineManager.ResolveEngineModuleVersion(manifest, "Robust.Client.WebView", engine);
    }

    [Fact]
    public void NoRedirect_PicksNewestSupported()
        => Assert.Equal("2.0.0", Resolve(/*lang=json,strict*/ """{"1.0.0":{"Platforms":{}},"2.0.0":{"Platforms":{}},"3.0.0":{"Platforms":{}}}""", "2.5.0"));

    [Fact]
    public void Redirect_IsFollowed_EvenToNewerThanEngine()
        => Assert.Equal("3.0.0", Resolve(
            /*lang=json,strict*/ """{"1.0.0":{"Platforms":{},"redirect":"2.0.0"},"2.0.0":{"Platforms":{},"redirect":"3.0.0"},"3.0.0":{"Platforms":{}}}""",
            "1.5.0"));

    [Theory]
    [InlineData(/*lang=json,strict*/ """{"1.0.0":{"Platforms":{},"redirect":"1.0.0"}}""")]
    [InlineData(/*lang=json,strict*/ """{"1.0.0":{"Platforms":{},"redirect":"2.0.0"},"2.0.0":{"Platforms":{},"redirect":"1.0.0"}}""")]
    [InlineData(/*lang=json,strict*/ """{"1.0.0":{"Platforms":{},"redirect":"9.0.0"}}""")]
    public void BrokenRedirect_Throws(string versions)
        => _ = Assert.Throws<UpdateException>(() => Resolve(versions, "1.5.0"));
}
