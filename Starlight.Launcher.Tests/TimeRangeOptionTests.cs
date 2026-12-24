using System.Reflection;
using Avalonia;
using Avalonia.Headless;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Components.Atoms.Settings;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Native;
using Starlight.Launcher.UI.Native.Rendering;

namespace Starlight.Launcher.Tests;

[Collection(StartupDialogTests.HeadlessCollection)]
public sealed class TimeRangeOptionTests
{
    private sealed class TestApp : Application
    {
        public static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<TestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }

#pragma warning disable CA1852 // DispatchProxy needs a class that is not sealed.
    private class Stub : DispatchProxy
#pragma warning restore CA1852
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
            => targetMethod?.ReturnType == typeof(string) ? args![0] : null;
    }

    private sealed class Page : ComponentBase
    {
        public static (bool Enabled, TimeOnly Start, TimeOnly End)? Saved { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenComponent<TimeRangeOption>(0);
            builder.AddAttribute(1, nameof(TimeRangeOption.Title), "Title");
            builder.AddAttribute(2, nameof(TimeRangeOption.Initialization),
                () => Task.FromResult((false, new TimeOnly(1, 0), new TimeOnly(7, 0))));
            builder.AddAttribute(3, nameof(TimeRangeOption.Changed),
                (Action<(bool, TimeOnly, TimeOnly)>)(x => Saved = x));
            builder.CloseComponent();
        }
    }

    private static IEnumerable<ElementNode> Tree(ElementNode node)
        => node.StyleChildren.Cast<ElementNode>().SelectMany(Tree).Prepend(node);

    [Fact]
    public async Task SwitchShowsTimes_AndOnlyValidTimeIsSaved()
    {
        var session = HeadlessUnitTestSession.StartNew(typeof(TestApp));
        try
        {
            _ = await session.Dispatch(CheckAsync, TestContext.Current.CancellationToken);
        }
        finally
        {
            // Test goes on in the thread of the session, disposing right there would wait for itself.
            await Task.Run(session.Dispose, CancellationToken.None);
        }
    }

    private static async Task<bool> CheckAsync()
    {
        await using var services = new ServiceCollection().AddLogging().AddNativeUi()
            .AddSingleton(DispatchProxy.Create<IBridge, Stub>())
            .AddSingleton(DispatchProxy.Create<ILocalizationManager, Stub>())
            .BuildServiceProvider();
        var host = new NativeHost(services, typeof(Page));

        List<ElementNode> Boxes() => [.. Tree(ElementNode.Of(host.Child)!).Where(x => x.Tag == "sl-textbox")];

        Assert.Empty(Boxes());
        Tree(ElementNode.Of(host.Child)!).First(x => x.Attributes.ContainsValue("switch")).Click();
        await Task.Delay(50, TestContext.Current.CancellationToken);

        Assert.Equal((true, new TimeOnly(1, 0), new TimeOnly(7, 0)), Page.Saved);
        Assert.Equal(2, Boxes().Count);
        Assert.Contains("01:00", Boxes()[0].Attributes.Values);

        await Boxes()[0].Raise("onchange", new ChangeEventArgs { Value = "25:00" });
        Assert.Equal(new TimeOnly(1, 0), Page.Saved!.Value.Start);
        Assert.Contains("25:00", Boxes()[0].Attributes.Values);

        await Boxes()[0].Raise("onchange", new ChangeEventArgs { Value = "9:30" });
        Assert.Equal((true, new TimeOnly(9, 30), new TimeOnly(7, 0)), Page.Saved);
        Assert.Contains("09:30", Boxes()[0].Attributes.Values);

        await host.CloseAsync();
        return true;
    }
}
