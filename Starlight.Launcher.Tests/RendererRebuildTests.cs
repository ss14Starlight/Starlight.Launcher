using System.Reflection;
using Avalonia;
using Avalonia.Headless;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Native;
using Starlight.Launcher.UI.Native.Controls;
using Starlight.Launcher.UI.Native.Rendering;

namespace Starlight.Launcher.Tests;

[Collection(StartupDialogTests.HeadlessCollection)]
public sealed class RendererRebuildTests
{
    private sealed class TestApp : Application
    {
        public static AppBuilder BuildAvaloniaApp()
            => AppBuilder.Configure<TestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
    }

#pragma warning disable CA1852 // DispatchProxy needs a class that is not sealed.
    private class UnusedBridge : DispatchProxy
#pragma warning restore CA1852
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
            => throw new NotSupportedException(targetMethod?.Name);
    }

    private sealed class Inner : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "p");
            builder.AddContent(1, "inner");
            builder.CloseElement();
        }
    }

    private sealed class Page : ComponentBase
    {
        public static Page? Current { get; private set; }

        private bool _more;

        public Page() => Current = this;

        public void ShowMore()
        {
            _more = true;
            StateHasChanged();
        }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "main");
            AddSection(builder, "first");
            if (_more)
                AddSection(builder, "second");

            builder.CloseElement();
        }

        private static void AddSection(RenderTreeBuilder builder, string name)
        {
            builder.OpenElement(1, "section");
            builder.SetKey(name);
            builder.OpenElement(2, "span");
            builder.AddContent(3, name);
            builder.CloseElement();
            builder.OpenComponent<Inner>(4);
            builder.CloseComponent();
            builder.AddMarkupContent(5, "<b>bold</b>");
            builder.CloseElement();
        }
    }

    [Fact]
    public async Task NewElementsAreRebuiltOnce()
    {
        var session = HeadlessUnitTestSession.StartNew(typeof(TestApp));
        try
        {
            _ = await session.Dispatch(CheckRebuilds, TestContext.Current.CancellationToken);
        }
        finally
        {
            // Test goes on in the thread of the session, disposing right there would wait for itself.
            await Task.Run(session.Dispose, CancellationToken.None);
        }
    }

    private static async Task<bool> CheckRebuilds()
    {
        await using var services = new ServiceCollection().AddLogging().AddNativeUi()
            .AddSingleton(DispatchProxy.Create<IBridge, UnusedBridge>())
            .BuildServiceProvider();
        var host = new NativeHost(services, typeof(Page));
        var body = ElementNode.Of(host.Child)!;

        var main = Assert.Single(Elements(body));
        var first = Assert.Single(Elements(main));
        AssertSection(first, "first");
        Assert.All(Tree(body), e => Assert.Equal((e.Tag, 1), (e.Tag, e.RebuildCount)));

        var before = Tree(first).ToArray();
        Page.Current!.ShowMore();

        Assert.Equal(2, main.RebuildCount);
        Assert.All(before, e => Assert.Equal((e.Tag, 1), (e.Tag, e.RebuildCount)));
        var second = Elements(main).Last();
        Assert.NotSame(first, second);
        AssertSection(second, "second");
        Assert.All(Tree(second), e => Assert.Equal((e.Tag, 1), (e.Tag, e.RebuildCount)));
        Assert.Equal([first.Control, second.Control], main.Content!.Items);

        await host.CloseAsync();
        return true;
    }

    private static void AssertSection(ElementNode section, string name)
    {
        var children = Elements(section).ToArray();
        Assert.Equal(["span", "p", "b"], children.Select(e => e.Tag));
        Assert.Equal(children.Select(e => e.Control), section.Content!.Items);
        Assert.Equal([name, "inner", "bold"], children.Select(e => Assert.IsType<TextNode>(Assert.Single(e.Content!.Items)).Text));
        Assert.Contains("first", children[0].Control.Classes);
        Assert.Contains("last", children[2].Control.Classes);
        Assert.DoesNotContain("last", children[0].Control.Classes);
    }

    private static IEnumerable<ElementNode> Elements(ElementNode node) => node.StyleChildren.Cast<ElementNode>();

    private static IEnumerable<ElementNode> Tree(ElementNode node) => Elements(node).SelectMany(Tree).Prepend(node);
}
