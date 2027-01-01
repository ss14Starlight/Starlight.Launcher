using Robust.Loader;

namespace Starlight.Launcher.Tests;

public sealed class RedialEnvironmentTests
{
    private static string[] Clear(params string[] names)
    {
        var environment = names.ToDictionary(n => n, _ => (string?)"value");
        RedialEnvironment.Clear(environment);
        return [.. environment.Keys.Order(StringComparer.Ordinal)];
    }

    [Fact]
    public void TokensAndLauncherConfig_AreNotPassedOn()
        => Assert.Equal(
            ["PATH", "ROBUST_OTHER"],
            Clear("PATH", "ROBUST_OTHER", "ROBUST_AUTH_TOKEN", "robust_auth_server", "STARLIGHT_AUTH_TOKEN", "ROBUST_MODULE_X", "SS14_LOADER_CONTENT_DB", "DOTNET_gcServer"));

    [Fact]
    public void ProxyOfPlayer_IsKept_ProxyOfLauncherIsNot()
    {
        Assert.Equal(["PATH", "https_proxy"], Clear("PATH", "https_proxy"));
        Assert.Equal(["PATH"], Clear("PATH", "http_proxy", "https_proxy", "all_proxy", "no_proxy", "STARLIGHT_LAUNCHER_PROXY"));
    }
}
