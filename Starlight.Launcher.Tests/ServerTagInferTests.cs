using Robust.Launcher.Api.Api;
using Robust.Launcher.Api.Utility;

namespace Starlight.Launcher.Tests;

public sealed class ServerTagInferTests
{
    private static IEnumerable<string> Infer(string name, params string[] tags)
        => ServerTagInfer.InferTags(new ServerApi.ServerStatus(name, 0, 0, null, null, tags));

    [Theory]
    [InlineData("[WL] Station")]
    [InlineData("Station [Whitelist]")]
    [InlineData("[EN][whitelisted] Station")]
    public void WhitelistInName_AddsTag(string name)
        => Assert.Contains(ServerApi.Tags.TagWhitelist, Infer(name));

    [Fact]
    public void Whitelist_NotInferred_WhenAbsentPresentOrForbidden()
    {
        Assert.DoesNotContain(ServerApi.Tags.TagWhitelist, Infer("Whitelist Station"));
        Assert.DoesNotContain(ServerApi.Tags.TagWhitelist, Infer("[WL] Station", ServerApi.Tags.TagWhitelist));
        Assert.Empty(Infer("[WL] Station", ServerApi.Tags.TagNoTagInfer));
    }
}
