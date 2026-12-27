using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using Avalonia;
using Avalonia.Headless;
using Microsoft.Extensions.DependencyInjection;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Components.Atoms.Dialogs;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Native;
using Starlight.Launcher.UI.Native.Kit;
using Starlight.Launcher.UI.Native.Rendering;

namespace Starlight.Launcher.Tests;

[Collection(HeadlessCollection)]
public sealed class StartupDialogTests
{
    // Avalonia keeps its services in statics, so only one headless session may run at a time.
    public const string HeadlessCollection = "Headless";

    private sealed class TestApp : Application
    {
        public static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<TestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }

#pragma warning disable CA1852 // DispatchProxy needs a class that is not sealed.
    private class FavoritesBridge : DispatchProxy
#pragma warning restore CA1852
    {
        public static List<FavoriteServer>? Written { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            switch (targetMethod?.Name)
            {
                case nameof(IBridge.GetFavorites):
                    return new List<FavoriteServer> { new("Server", "ss14://a.example.com", "") { CustomName = "Old" } };
                case nameof(IBridge.WriteFavoritesAsync):
                    Written = (List<FavoriteServer>)args![0]!;
                    return Task.CompletedTask;
                default:
                    throw new NotSupportedException(targetMethod?.Name);
            }
        }
    }

    private sealed class Keys : ILocalizationManager
    {
        public event Action? Changed
        {
            add
            {
            }
            remove
            {
            }
        }

        public string this[string key] => key;

        public string GetString(string key) => key;
        public string GetString(string key, params (string, object?)[] args) => key;
        public Task SwitchLanguageAsync(string cultureName) => Task.CompletedTask;
        public Task SwitchLanguageAsync(CultureInfo? culture) => Task.CompletedTask;
        public List<string> EnumarateAllLoadedLanguages() => [];
        public Task Initialize() => Task.CompletedTask;
    }

    private static async Task Run(Func<IDialogService, NativeHost, Task> check)
    {
        var session = HeadlessUnitTestSession.StartNew(typeof(TestApp));
        try
        {
            _ = await session.Dispatch(async () =>
            {
                await using var services = new ServiceCollection().AddLogging().AddNativeUi()
                    .AddSingleton(DispatchProxy.Create<IBridge, FavoritesBridge>())
                    .AddSingleton<ILocalizationManager, Keys>()
                    .BuildServiceProvider();
                var host = new NativeHost(services, typeof(SlDialogProvider));
                await check(services.GetRequiredService<IDialogService>(), host);
                await host.CloseAsync();
                return true;
            }, TestContext.Current.CancellationToken);
        }
        finally
        {
            // Test goes on in the thread of the session, disposing right there would wait for itself.
            await Task.Run(session.Dispose, CancellationToken.None);
        }
    }

    private static IEnumerable<ElementNode> Tree(ElementNode node)
        => node.StyleChildren.Cast<ElementNode>().SelectMany(Tree).Prepend(node);

    private static async Task<ElementNode> Find(NativeHost host, Func<ElementNode, bool> match, int seconds = 5)
    {
        var elapsed = Stopwatch.StartNew();
        while (true)
        {
            if (Tree(ElementNode.Of(host.Child)!).LastOrDefault(match) is { } found)
                return found;

            Assert.True(elapsed.Elapsed.TotalSeconds < seconds, "element did not appear");
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public Task EpilepsyWarning_CanBeAcceptedOnlyAfterCountdown() => Run(async (dialogs, host) =>
    {
        var dialog = await dialogs.ShowAsync<EpilepsyWarningDialog>();
        var button = await Find(host, x => x.Tag == "button");
        Assert.True(button.IsDisabled);

        button = await Find(host, x => x.Tag == "button" && !x.IsDisabled, 15);
        button.Click();

        Assert.False((await dialog.Result.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken)).Canceled);
    });

    [Fact]
    public Task FavoriteEdit_OpensWithCurrentValues_AndSaves() => Run(async (dialogs, host) =>
    {
        await FavoriteEditDialog.ShowAsync(dialogs, "ss14://a.example.com", "Server");
        _ = await Find(host, x => x.Tag == "sl-textbox" && x.Attributes.ContainsValue("Old"));
        _ = await Find(host, x => x.Tag == "sl-textbox" && x.Attributes.ContainsValue("ss14://a.example.com"));

        (await Find(host, x => x.Tag == "button")).Click();

        var elapsed = Stopwatch.StartNew();
        while (FavoritesBridge.Written is null && elapsed.Elapsed.TotalSeconds < 5)
            await Task.Delay(20, TestContext.Current.CancellationToken);

        Assert.Equal("Old", Assert.Single(FavoritesBridge.Written!).CustomName);
    });

    [Fact]
    public Task ImportPreview_ReturnsOnlyTickedSections() => Run(async (dialogs, host) =>
    {
        var preview = new UserDataImportPreview(UserDataImportStatus.Success)
        {
            Changes =
            [
                new("RobustCdns", UserDataImportSections.Cdns, "old cdn", "new cdn"),
                new("Proxy", UserDataImportSections.Proxy, "old proxy", "new proxy"),
                new("Theme", UserDataImportSections.None, "old theme", "new theme"),
            ],
        };
        var dialog = await dialogs.ShowAsync<ImportPreviewDialog>(null, new DialogParameters<ImportPreviewDialog>
        {
            { x => x.FileName, "file.json" },
            { x => x.Preview, preview },
        });

        _ = await Find(host, x => x.Tag == "button");
        var boxes = Tree(ElementNode.Of(host.Child)!).Where(x => x.Attributes.ContainsValue("checkbox")).ToList();
        Assert.Equal([false, false, true], boxes.Select(x => x.IsDisabled));

        Tree(ElementNode.Of(host.Child)!).First(x => x.Tag == "button").Click();
        _ = await Find(host, x => x.Tag == "pre");

        boxes[1].Click();
        (await Find(host, x => x.Tag == "button" && !x.IsDisabled)).Click();

        var result = await dialog.Result.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(UserDataImportSections.Cdns, result.Data);
    });
}
