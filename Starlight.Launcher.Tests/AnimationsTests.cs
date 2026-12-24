using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Starlight.Launcher.UI.Native.Styling;

namespace Starlight.Launcher.Tests;

[Collection(StartupDialogTests.HeadlessCollection)]
public sealed class AnimationsTests
{
    private sealed class TestApp : Application
    {
        public static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<TestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }

    [Fact]
    public async Task LoopRunsUntilCancelled()
    {
        var session = HeadlessUnitTestSession.StartNew(typeof(TestApp));
        try
        {
            await session.Dispatch(Check, TestContext.Current.CancellationToken);
        }
        finally
        {
            await Task.Run(session.Dispose, CancellationToken.None);
        }
    }

    private static void Check()
    {
        foreach (var name in new[] { "spin", "pulse", "skeleton", "twinkle", "nebula" })
        {
            using var cancel = new CancellationTokenSource();
            var run = Animations.Create(name).RunAsync(new Border(), cancel.Token);
            Assert.False(run.IsCompleted, name);

            cancel.Cancel();
            Assert.True(run.IsCompletedSuccessfully, name);
        }
    }
}
