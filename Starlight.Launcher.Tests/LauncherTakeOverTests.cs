using System.IO.Pipes;
using Serilog;
using Serilog.Core;
using Starlight.Launcher.Services.DeepLink;
using Starlight.Launcher.Services.Settings;

namespace Starlight.Launcher.Tests;

public sealed class LauncherTakeOverTests
{
    private static readonly LauncherActivationMessage[] _connect = [LauncherActivationMessage.Connect(new Uri("ss14://localhost"))];

    private readonly string _suffix = "-" + Guid.NewGuid().ToString("N")[..8];
    private readonly Logger _logger = new LoggerConfiguration().CreateLogger();

    [Theory]
    [InlineData("1.2.0", "1.1.9", true)]
    [InlineData("v1.2.0", "1.2.0-beta.1", true)]
    [InlineData("1.2.0", "1.2.0", false)]
    [InlineData("1.1.0", "1.2.0", false)]
    [InlineData("garbage", "1.2.0", false)]
    [InlineData(null, "1.2.0", false)]
    public void IsNewer_ComparesVersions(string? version, string than, bool expected)
        => Assert.Equal(expected, LauncherUpdater.IsNewer(version, than));

    private (LauncherMessaging Messaging, LauncherCommands Commands) StartPrimary(bool yields)
    {
        // Commands only queue messages here, nothing touches the services.
        var commands = new LauncherCommands(null!, null!, null!, null!, null!, null!, null!, null!);
        var primary = new LauncherMessaging { PipeNameSuffix = _suffix, CanYieldTo = _ => yields };

        Assert.False(primary.SendMessagesOrClaim([], _logger));
        primary.YieldRequested += () => Task.Run(primary.StopAndWait);
        primary.StartServerTask(commands);
        return (primary, commands);
    }

    [Fact]
    public void OlderInstance_Closes_AndNewOneBecomesPrimary()
    {
        var (_, commands) = StartPrimary(yields: true);
        var newer = new LauncherMessaging { PipeNameSuffix = _suffix };

        Assert.False(newer.SendMessagesOrClaim(_connect, _logger));
        Assert.False(commands.CommandChannel.Reader.TryRead(out _));

        newer.StopAndWait();
    }

    [Fact]
    public async Task BusyInstance_Stays_AndGetsMessages()
    {
        var (primary, commands) = StartPrimary(yields: false);
        var newer = new LauncherMessaging { PipeNameSuffix = _suffix };

        Assert.True(newer.SendMessagesOrClaim(_connect, _logger));

        var message = await commands.CommandChannel.Reader.ReadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(LauncherActivationKind.Connect, message.Kind);
        primary.StopAndWait();
    }

    [Fact]
    public async Task InstanceThatNeverAnswers_StillGetsMessages()
    {
        // Pipe path is built from the environment on Linux.
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only");

        var name = "Starlight.Launcher.CommandPipe_" + Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(Environment.UserName)) + _suffix;
        await using var old = new NamedPipeServerStream(
            name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var cancel = TestContext.Current.CancellationToken;
        var received = Task.Run(async () =>
        {
            await old.WaitForConnectionAsync(cancel);
            using var reader = new StreamReader(old, leaveOpen: true);
            return await reader.ReadToEndAsync(cancel);
        }, cancel);

        Assert.True(new LauncherMessaging { PipeNameSuffix = _suffix }.SendMessagesOrClaim(_connect, _logger));
        Assert.Contains("ss14://localhost", await received);
    }
}
