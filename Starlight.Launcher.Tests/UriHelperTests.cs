using Robust.Launcher.Api.Utility;

namespace Starlight.Launcher.Tests;

public sealed class UriHelperTests
{
    [Theory]
    [InlineData("play.example.com", "http://play.example.com:1212/info")]
    [InlineData("ss14://play.example.com", "http://play.example.com:1212/info")]
    [InlineData("ss14://play.example.com:1300", "http://play.example.com:1300/info")]
    [InlineData("ss14s://play.example.com", "https://play.example.com/info")]
    [InlineData("ss14s://play.example.com:8443/server", "https://play.example.com:8443/server/info")]
    [InlineData("ss14://[::1]:1212/", "http://[::1]:1212/info")]
    public void InfoAddress(string address, string expected)
        => Assert.Equal(new Uri(expected), UriHelper.GetServerInfoAddress(address));

    [Theory]
    [InlineData("")]
    [InlineData("ss14://")]
    [InlineData("https://play.example.com")]
    [InlineData("file:///etc/passwd")]
    public void OtherAddresses_AreRejected(string address)
        => Assert.False(UriHelper.TryParseSs14Uri(address, out _));
}
