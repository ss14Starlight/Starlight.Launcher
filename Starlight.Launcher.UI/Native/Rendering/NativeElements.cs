using Avalonia;
using Avalonia.Controls;
using Microsoft.AspNetCore.Components.Web;
using Starlight.Launcher.UI.Native.Controls;

namespace Starlight.Launcher.UI.Native.Rendering;

/// <summary>A control that takes markup attributes of its own.</summary>
internal interface INativeElement
{
    void SetAttribute(string name, object? value);
}

/// <summary>A control whose children live in another place, such as a popup.</summary>
internal interface IContentHost
{
    Box Content { get; }
}

/// <summary>The part of an element visible inside of its scrolling parents.</summary>
public sealed class ViewportEventArgs(Rect visible, Control control) : EventArgs
{
    public Rect Visible { get; } = visible;

    /// <summary>Full height of the element.</summary>
    public double Height { get; } = control.Bounds.Height;

    public IReadOnlyList<double> MeasureChildren() => control is Box box ? [.. box.Items.Select(x => x.Bounds.Height)] : [];
}

internal static class NativeElements
{
    private static readonly Dictionary<string, Func<ElementNode, Control>> _factories = new()
    {
        ["sl-icon"] = _ => new IconElement(),
        ["sl-spinner"] = _ => new Controls.Spinner(),
        ["sl-textbox"] = node => new TextBoxElement(node),
        ["sl-outline"] = _ => new OutlineElement(),
        ["sl-popup"] = node => new PopupElement(node),
        ["sl-background"] = _ => new Background.AnimatedBackground(),
        ["sl-page-view"] = _ => new PageView(),
        ["img"] = _ => new ImageElement(),
    };

    public static Control Create(string tag, ElementNode node)
        => _factories.TryGetValue(tag, out var factory) ? factory(node) : new Box { Element = tag };

    /// <summary>Subscribes to events that are not worth listening to everywhere.</summary>
    public static void Connect(ElementNode node, string name)
    {
        var control = node.Control;
        switch (name)
        {
            case "onmouseenter":
                control.PointerEntered += (_, _) => _ = node.Raise(name, new MouseEventArgs());
                break;
            case "onmouseleave":
                control.PointerExited += (_, _) => _ = node.Raise(name, new MouseEventArgs());
                break;
            case "onfocus":
                control.GotFocus += (_, e) => RaiseOwn(e);
                break;
            case "onblur":
                control.LostFocus += (_, e) => RaiseOwn(e);
                break;
            case "onmousedown":
                control.PointerPressed += (_, e) =>
                {
                    if (!e.Properties.IsLeftButtonPressed)
                        return;

                    for (var inner = ElementNode.Of(e.Source); inner is not null && inner != node; inner = inner.Host)
                    {
                        if (inner.Attributes.ContainsKey("data-no-drag"))
                            return;
                    }

                    var point = e.GetPosition(control);
                    _ = node.Raise(name, new MouseEventArgs { OffsetX = point.X, OffsetY = point.Y, Detail = e.ClickCount });
                };
                break;
            case "onviewport":
                control.EffectiveViewportChanged += (_, e) => _ = node.Raise(name, new ViewportEventArgs(e.EffectiveViewport, control));
                break;
            case "onresize":
                control.SizeChanged += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = node.Raise(name, new ViewportEventArgs(default, control)));
                break;
        }

        // In Avalonia focus events bubble, in a browser they do not.
        void RaiseOwn(Avalonia.Interactivity.RoutedEventArgs e)
        {
            if (e.Source == control)
                _ = node.Raise(name, new FocusEventArgs());
        }
    }
}
