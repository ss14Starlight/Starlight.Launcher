using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Starlight.Launcher.Services.GameLaunch;
using Starlight.Launcher.Services.Network;
using Starlight.Launcher.UI.Models.Settings;

namespace Starlight.Launcher.Tests;

public sealed class PreloadConditionsTests
{
    // REGDB_E_CLASSNOTREG
    private const int ClassNotRegistered = unchecked((int)0x80040154);

    private static TimeOnly Time(string text) => TimeOnly.ParseExact(text, "HH:mm", CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("01:00", "07:00", "01:00", 0)]
    [InlineData("01:00", "07:00", "06:59", 0)]
    [InlineData("01:00", "07:00", "07:00", 18 * 60)]
    [InlineData("01:00", "07:00", "00:50", 10)]
    [InlineData("23:00", "06:00", "23:30", 0)]
    [InlineData("23:00", "06:00", "05:59", 0)]
    [InlineData("23:00", "06:00", "06:00", 17 * 60)]
    [InlineData("12:00", "12:00", "03:00", 0)]
    public void Schedule_UntilOpen(string start, string end, string now, int minutes)
        => Assert.Equal(TimeSpan.FromMinutes(minutes), PreloadSchedule.UntilOpen(Time(start), Time(end), Time(now)));

    [Theory]
    [InlineData(0x0, false)]
    [InlineData(0x1, false)]
    [InlineData(0x2, true)]
    [InlineData(0x4, true)]
    [InlineData(0x20001, false)]
    [InlineData(0x40001, true)]
    public void WindowsCost(uint cost, bool metered)
        => Assert.Equal(metered, MeteredConnection.IsMeteredCost(cost));

    [Theory]
    [InlineData("u 0\n", false)]
    [InlineData("u 1\n", true)]
    [InlineData("u 2\n", false)]
    [InlineData("u 3\n", true)]
    [InlineData("u 4\n", false)]
    public void NetworkManagerAnswer(string output, bool metered)
        => Assert.Equal(metered, MeteredConnection.ParseNetworkManagerMetered(output));

    [Fact]
    public void NetworkManagerAnswer_Unexpected_Throws()
        => Assert.Throws<FormatException>(() => MeteredConnection.ParseNetworkManagerMetered(""));

    [Fact]
    public async Task WindowsCost_CanBeQueried()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only");

        try
        {
            if (OperatingSystem.IsWindows())
                _ = await Task.Run(MeteredConnection.GetWindowsCost, TestContext.Current.CancellationToken);
        }
        catch (COMException e) when (e.HResult == ClassNotRegistered)
        {
            // Windows Server images, including GitHub runners, may lack Network List Manager.
            Assert.Skip("Network List Manager is not available");
        }
    }

    [Fact]
    public void Schedule_SurvivesSerialization()
    {
        var settings = new AppSettings { PreloadScheduleStart = new(23, 30), PreloadScheduleEnd = new(5, 15) };
        var restored = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;

        Assert.Equal(settings.PreloadScheduleStart, restored.PreloadScheduleStart);
        Assert.Equal(settings.PreloadScheduleEnd, restored.PreloadScheduleEnd);
    }
}
