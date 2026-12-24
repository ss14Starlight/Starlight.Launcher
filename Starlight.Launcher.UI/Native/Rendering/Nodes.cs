using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Microsoft.AspNetCore.Components.Web;
using Starlight.Launcher.UI.Native.Controls;
using Starlight.Launcher.UI.Native.Styling;

namespace Starlight.Launcher.UI.Native.Rendering;

/// <summary>A node of the rendered tree. Components and raw markup have nodes too, but no controls of their own.</summary>
internal abstract class Node
{
    public ContainerNode? Parent { get; set; }

    /// <summary>The closest element that contains this node.</summary>
    public ElementNode? Host
    {
        get
        {
            var parent = Parent;
            while (parent is not null and not ElementNode)
                parent = parent.Parent;

            return (ElementNode?)parent;
        }
    }
}

internal sealed class TextFrame(string text) : Node
{
    public string Text { get; set; } = text;

    /// <summary>Exists for the first of adjacent text frames, they are shown as one text.</summary>
    public TextNode? Control { get; set; }
}

internal abstract class ContainerNode : Node
{
    public List<Node> Children { get; } = [];

    public void Insert(int index, Node child)
    {
        child.Parent = this;
        Children.Insert(index, child);
    }
}

internal sealed class ComponentNode : ContainerNode;

/// <summary>A piece of ready markup, its children are created by <see cref="MarkupParser"/>.</summary>
internal sealed class MarkupNode : ContainerNode;

internal sealed class ElementNode : ContainerNode, IStyledNode
{
    public static readonly AttachedProperty<ElementNode?> NodeProperty =
        AvaloniaProperty.RegisterAttached<ElementNode, Control, ElementNode?>("Node");

    private readonly Dictionary<string, ulong> _handlers = [];
    private readonly HashSet<string> _connected = [];
    private readonly HashSet<string> _stopped = [];
    private HashSet<string> _markupClasses = [];

    public NativeHost Owner { get; }

    public string Tag { get; }

    public Control Control { get; }

    /// <summary>The box children go to, null when the element cannot have any.</summary>
    public Box? Content { get; }

    public Dictionary<string, object?> Attributes { get; } = [];

    /// <summary>Set once the element has been styled for the first time.</summary>
    public bool IsStyled { get; set; }

    /// <summary>Set once the element has been removed, it never comes back.</summary>
    public bool IsReleased { get; set; }

    internal int RebuildCount { get; private set; }

    public IReadOnlyList<KeyValuePair<AvaloniaProperty, object?>> InlineStyle { get; private set; } = [];

    public AppliedStyle Applied { get; } = new();

    public IStyledNode? StyleParent => Host;

    public IEnumerable<IStyledNode> StyleChildren => Elements(this);

    public ElementNode(NativeHost host, string tag)
    {
        Owner = host;
        Tag = tag;
        Control = NativeElements.Create(tag, this);
        Content = Control as Box ?? (Control as IContentHost)?.Content;
        Control.SetValue(NodeProperty, this);
        Control.Classes.Add("tag-" + tag);
        Control.Focusable = _isFocusableTag;

        Control.Classes.CollectionChanged += OnClassesChanged;
    }

    private bool _isFocusableTag => Tag is "button" or "a" or "sl-textbox";

    public static ElementNode? Of(object? source)
    {
        for (var control = source as Visual; control is not null; control = Avalonia.VisualTree.VisualExtensions.GetVisualParent(control))
        {
            if (control.GetValue(NodeProperty) is { } node)
                return node;
        }

        return null;
    }

    private static IEnumerable<ElementNode> Elements(ContainerNode node)
    {
        foreach (var child in node.Children)
        {
            if (child is ElementNode element)
            {
                yield return element;
            }
            else if (child is ContainerNode container)
            {
                foreach (var inner in Elements(container))
                    yield return inner;
            }
        }
    }

    private void OnClassesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (!IsStyled)
            return;

        Owner.ClassesChanged(this, [
            .. e.OldItems?.Cast<string>() ?? [],
            .. e.NewItems?.Cast<string>() ?? []]);
    }

    public bool Handles(string name) => _handlers.ContainsKey(name);

    public bool Stops(string name) => _stopped.Contains(name);

    public bool IsDisabled => Attributes.TryGetValue("disabled", out var disabled) && disabled is true or "";

    /// <summary>Calls the handler of this very element, without bubbling.</summary>
    public Task Raise(string name, EventArgs args)
        => _handlers.TryGetValue(name, out var handler) ? Owner.Dispatch(handler, args) : Task.CompletedTask;

    /// <summary>Raises an event on this element and its ancestors, returns whether anything has handled it.</summary>
    public bool Bubble(string name, EventArgs args)
    {
        var handled = false;
        for (var node = this; node is not null;)
        {
            var parent = node.Host;
            var stops = node.Stops(name);
            if (node.Handles(name) && !node.IsDisabled)
            {
                handled = true;
                _ = node.Raise(name, args);
            }

            if (stops)
                break;

            node = parent;
        }

        return handled;
    }

    public void Click(KeyModifiers modifiers = default)
    {
        // Listeners go first, they may close the menu the link is in.
        string? href = null;
        for (var node = this; node is not null && href is null; node = node.Stops("onclick") ? null : node.Host)
            href = node.IsDisabled ? null : node.Attributes.GetValueOrDefault("href") as string;

        _ = Bubble("onclick", new MouseEventArgs
        {
            Button = 0,
            CtrlKey = modifiers.HasFlag(KeyModifiers.Control),
            ShiftKey = modifiers.HasFlag(KeyModifiers.Shift),
        });

        if (!string.IsNullOrEmpty(href))
            Owner.Follow(href);
    }

    public void SetHandler(string name, ulong id)
    {
        _handlers[name] = id;

        // Handler may be removed and added again, but the subscription stays.
        if (_connected.Add(name))
            NativeElements.Connect(this, name);
    }

    public void SetAttribute(string name, object? value)
    {
        if (name.StartsWith("__internal_stopPropagation_", StringComparison.Ordinal))
        {
            var target = name["__internal_stopPropagation_".Length..];
            _ = value is true ? _stopped.Add(target) : _stopped.Remove(target);
            return;
        }

        if (value is null)
            _ = Attributes.Remove(name);
        else
            Attributes[name] = value;

        switch (name)
        {
            case "class":
                SetClasses(value as string);
                break;
            case "style":
                InlineStyle = InlineStyleParser.Parse(value as string);
                if (IsStyled)
                    Owner.ClassesChanged(this, []);

                break;
            case "disabled":
                Control.IsEnabled = !IsDisabled;
                break;
            case "tabindex":
                Control.Focusable = value is null ? _isFocusableTag : value is not "-1";
                break;
            case "title":
                ToolTip.SetTip(Control, value);
                ToolTip.SetPlacement(Control, PlacementMode.Bottom);
                ToolTip.SetVerticalOffset(Control, 2);
                break;
            case "hidden":
                Control.IsVisible = value is null or false;
                break;
            case "trap-focus":
                KeyboardNavigation.SetTabNavigation(Control, KeyboardNavigationMode.Cycle);
                TrapFocus(Control);
                break;
            case "stick-to-end":
                Content!.StickToEnd = value is true or "";
                break;
            default:
                (Control as INativeElement)?.SetAttribute(name, value);
                break;
        }
    }

    /// <summary>Takes the focus when the control appears and gives it back when the control is gone.</summary>
    private static void TrapFocus(Control control)
    {
        IInputElement? previous = null;
        control.AttachedToVisualTree += (_, _) =>
        {
            previous = TopLevel.GetTopLevel(control)?.FocusManager?.GetFocusedElement();
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (!control.IsKeyboardFocusWithin)
                    _ = control.Focus();
            });
        };
        control.DetachedFromVisualTree += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (TopLevel.GetTopLevel(previous as Visual)?.FocusManager is { } manager && manager.GetFocusedElement() is null)
                _ = previous!.Focus();
        });
    }

    public void RemoveAttribute(string name)
    {
        if (!_handlers.Remove(name))
            SetAttribute(name, null);
    }

    private void SetClasses(string? text)
    {
        HashSet<string> names = [.. (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)];
        Control.Classes.RemoveAll([.. _markupClasses.Except(names)]);
        Control.Classes.AddRange([.. names.Except(_markupClasses)]);
        _markupClasses = names;
    }

    /// <summary>Puts the controls of all nodes below into the box.</summary>
    public void Rebuild()
    {
        if (Content is null)
            return;

        RebuildCount++;
        var items = new List<Control>();
        var run = new List<TextFrame>();
        var texts = new List<(TextNode Control, string Text, int Index)>();
        ElementNode? previous = null;
        Collect(this);
        Flush();

        for (var i = 0; i < texts.Count; i++)
        {
            var (control, text, index) = texts[i];
            control.SetSource(text, index > 0, index < items.Count - 1);
        }

        Content.SetItems(items);
        MarkEnds(items);

        void Collect(ContainerNode container)
        {
            foreach (var child in container.Children)
            {
                switch (child)
                {
                    case TextFrame text:
                        run.Add(text);
                        break;
                    case ElementNode element:
                        Flush(element);
                        items.Add(element.Control);
                        previous = element;
                        break;
                    case ContainerNode inner:
                        Collect(inner);
                        break;
                }
            }
        }

        void Flush(ElementNode? next = null)
        {
            if (run.Count == 0)
                return;

            var text = run.Count == 1 ? run[0].Text : string.Concat(run.Select(r => r.Text));
            var separates = IsPhrase(previous) && IsPhrase(next) && !text.Contains('\n', StringComparison.Ordinal);
            if (Tag is "pre" || separates ? text.Length > 0 : !string.IsNullOrWhiteSpace(text))
            {
                var control = run[0].Control ??= new TextNode();
                texts.Add((control, text, items.Count));
                items.Add(control);
            }

            run.Clear();
            previous = null;
        }
    }

    // Only between these a lone space is a part of the text, elsewhere it is just formatting of the markup.
    private static bool IsPhrase(ElementNode? node) => node?.Tag is "span" or "a" or "b" or "i" or "strong" or "em" or "code";

    private static void MarkEnds(List<Control> items)
    {
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i] is TextNode)
                continue;

            items[i].Classes.Set("first", i == 0);
            items[i].Classes.Set("last", i == items.Count - 1);
        }
    }
}
