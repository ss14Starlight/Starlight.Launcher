using System.ComponentModel;
using System.Diagnostics;
using Starlight.Launcher.Services.GameData;

namespace Starlight.Launcher.Tests;

public sealed class GameDataExecuteBlockTests
{
    private const int AccessDenied = 5;

    [Fact]
    public void BlocksExecution_ButNotReadingWritingOrDeleting()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only");
        if (!OperatingSystem.IsWindows())
            return;

        var dir = Path.Combine(Path.GetTempPath(), "starlight-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.True(GameDataExecuteBlock.ApplyTo(dir));
            Assert.False(GameDataExecuteBlock.ApplyTo(dir));

            var sub = Directory.CreateDirectory(Path.Combine(dir, "sub")).FullName;
            var exe = Path.Combine(sub, "where.exe");
            File.WriteAllBytes(exe, File.ReadAllBytes(Path.Combine(Environment.SystemDirectory, "where.exe")));
            File.AppendAllText(exe, "x");

            var error = Assert.Throws<Win32Exception>(() => Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false }));
            Assert.Equal(AccessDenied, error.NativeErrorCode);
        }
        finally
        {
            Directory.Delete(dir, true);
        }

        Assert.False(Directory.Exists(dir));
    }
}
