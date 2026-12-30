using Starlight.Launcher.Services.Diagnostics;

namespace Starlight.Launcher.Tests;

public sealed class MonitorAuthHeaderTests
{
    [Fact]
    public void KeyIsTakenAndMasked()
    {
        var line = "      Authorization: Bearer abc.DEF-1_2.xyz";

        Assert.Equal("Authorization: Bearer abc.DEF-1_2.xyz", DotnetTools.TakeAuthHeader(ref line));
        Assert.Equal("      Authorization: Bearer ***", line);
    }

    [Fact]
    public void OtherOutputIsUntouched()
    {
        var line = "Now listening on: http://127.0.0.1:52323";

        Assert.Null(DotnetTools.TakeAuthHeader(ref line));
        Assert.Equal("Now listening on: http://127.0.0.1:52323", line);
    }
}
