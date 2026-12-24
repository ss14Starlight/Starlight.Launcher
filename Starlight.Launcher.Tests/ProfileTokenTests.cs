using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Models.Data;
using Starlight.Launcher.Services.Bridge;

namespace Starlight.Launcher.Tests;

public sealed class ProfileTokenTests
{
    [Theory]
    [InlineData(1, 1, null, "discord")]
    [InlineData(-1, 1, null, "steam")]
    [InlineData(1, -1, null, "discord")]
    [InlineData(-1, -1, null, "discord")]
    [InlineData(-1, null, null, "discord")]
    [InlineData(null, 1, null, "steam")]
    [InlineData(null, null, null, null)]
    [InlineData(1, 1, "discord", "steam")]
    [InlineData(1, null, "discord", null)]
    public void PickProfileToken_PrefersLiveToken(int? discordHours, int? steamHours, string? rejected, string? expected)
    {
        var info = new LoginInfo
        {
            DiscordToken = Make("discord", discordHours),
            SteamToken = Make("steam", steamHours),
        };

        Assert.Equal(expected, Bridge.PickProfileToken(info, rejected));
    }

    private static LoginToken? Make(string token, int? hours)
        => hours is { } h ? new LoginToken { Token = token, ExpireTime = DateTimeOffset.UtcNow.AddHours(h) } : null;
}
