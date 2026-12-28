using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Transformation;
using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Native.Controls;
using PointerEventArgs = Avalonia.Input.PointerEventArgs;

namespace Starlight.Launcher.UI.Native.Rendering;

/// <summary>
/// Lets the user drag items of a scrolling list. Items are the elements with "data-reorder-key",
/// dragging starts on the ones with "data-reorder-handle" inside of them.
/// </summary>
public sealed class ListReorder : IDisposable
{
    private readonly record struct Slot(Control Control, double Top, double Height);

    private sealed record Drag(IPointer Pointer, ElementNode Item, List<Slot> Slots, int From, double Grab)
    {
        public int To { get; set; } = From;

        public double PointerY { get; set; }
    }

    private const double Threshold = 5;
    private const double ScrollEdge = 40;
    private const double ScrollSpeed = 12;
    private const string DraggingClass = "reorder-dragging";

    private readonly ElementNode _list;
    private readonly Box _box;
    private readonly Func<string, int, Task> _move;
    private TopLevel? _top;
    private (ElementNode Item, Point Start)? _pending;
    private Drag? _drag;

    /// <param name="list">The scrolling element around the items.</param>
    /// <param name="move">Gets the key of the item and its new index, has to complete after the new order is rendered.</param>
    public ListReorder(ElementReference list, Func<string, int, Task> move)
    {
        _list = ((AvaloniaRenderer.IElementContext)list.Context!).Node;
        _box = _list.Content!;
        _move = move;

        _box.AddHandler(InputElement.PointerPressedEvent, OnPressed, handledEventsToo: true);
        _box.AddHandler(InputElement.PointerMovedEvent, OnMoved, handledEventsToo: true);
        _box.AddHandler(InputElement.PointerReleasedEvent, OnReleased, handledEventsToo: true);
        _box.PointerCaptureLost += OnCaptureLost;
    }

    public void Dispose()
    {
        _box.RemoveHandler(InputElement.PointerPressedEvent, OnPressed);
        _box.RemoveHandler(InputElement.PointerMovedEvent, OnMoved);
        _box.RemoveHandler(InputElement.PointerReleasedEvent, OnReleased);
        _box.PointerCaptureLost -= OnCaptureLost;
        _pending = null;
        if (_drag is { } drag)
        {
            _drag = null;
            Reset(drag);
        }
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        _pending = null;
        if (_drag is not null || !e.Properties.IsLeftButtonPressed)
            return;

        var onHandle = false;
        for (var node = ElementNode.Of(e.Source); node is not null && node != _list; node = node.Host)
        {
            if (node.Tag is "button" or "a" or "sl-textbox" or "sl-popup")
                return;

            onHandle |= node.Attributes.ContainsKey("data-reorder-handle");
            if (!node.Attributes.ContainsKey("data-reorder-key"))
                continue;

            if (onHandle)
                _pending = (node, e.GetPosition(_box));

            return;
        }
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        var position = e.GetPosition(_box);
        if (_drag is { } drag)
        {
            drag.PointerY = position.Y;
            Update(drag);
        }
        else if (_pending is { } pending
            && (Math.Abs(position.X - pending.Start.X) >= Threshold || Math.Abs(position.Y - pending.Start.Y) >= Threshold))
        {
            _pending = null;
            Start(e.Pointer, pending.Item, pending.Start.Y, position.Y);
        }
    }

    private void Start(IPointer pointer, ElementNode item, double startY, double y)
    {
        var items = _list.StyleChildren.OfType<ElementNode>().Where(n => n.Attributes.ContainsKey("data-reorder-key")).ToList();
        var from = items.IndexOf(item);
        _top = TopLevel.GetTopLevel(_box);
        if (from < 0 || _top is null)
            return;

        var slots = items.ConvertAll(n => new Slot(n.Control, ContentY(TopOf(n.Control)), n.Control.Bounds.Height));
        var drag = new Drag(pointer, item, slots, from, ContentY(startY) - slots[from].Top) { PointerY = y };
        foreach (var slot in slots)
        {
            if (slot.Control != item.Control)
            {
                slot.Control.Transitions =
                [
                    new TransformOperationsTransition
                    {
                        Property = Visual.RenderTransformProperty,
                        Duration = TimeSpan.FromMilliseconds(150),
                        Easing = new CubicEaseOut(),
                    },
                ];
            }
        }

        // The press must not end as a click on the item.
        _list.Owner.ReleasePressed();
        pointer.Capture(_box);
        _drag = drag;
        item.Control.Classes.Add(DraggingClass);
        _box.Cursor = new Cursor(StandardCursorType.SizeAll);
        _top.AddHandler(InputElement.KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _top.RequestAnimationFrame(_ => AutoScroll(drag));
        Update(drag);
    }

    private double TopOf(Control control) => control.TranslatePoint(default, _box)?.Y ?? 0;

    private double ContentY(double y) => y + _box.ScrollOffset.Y;

    private void Update(Drag drag)
    {
        var slots = drag.Slots;
        var dragged = slots[drag.From];
        var top = ContentY(drag.PointerY) - drag.Grab;
        var center = top + (dragged.Height / 2);
        var last = slots[^1];
        var shown = Math.Max(slots[0].Top, Math.Min(top, last.Top + last.Height - dragged.Height));
        Shift(dragged.Control, shown - dragged.Top);

        var to = drag.From;
        for (var i = 0; i < slots.Count; i++)
        {
            if (i == drag.From)
                continue;

            var middle = slots[i].Top + (slots[i].Height / 2);
            var shift = 0d;
            if (i < drag.From && center < middle)
            {
                shift = dragged.Height;
                to--;
            }
            else if (i > drag.From && center > middle)
            {
                shift = -dragged.Height;
                to++;
            }

            Shift(slots[i].Control, shift);
        }

        drag.To = to;
    }

    private static void Shift(Control control, double y)
    {
        var builder = TransformOperations.CreateBuilder(1);
        builder.AppendTranslate(0, y);
        control.RenderTransform = builder.Build();
    }

    private void AutoScroll(Drag drag)
    {
        if (_drag != drag)
            return;

        double speed;
        if (drag.PointerY < ScrollEdge)
        {
            speed = -ScrollSpeed;
        }
        else if (drag.PointerY > _box.Bounds.Height - ScrollEdge)
        {
            speed = ScrollSpeed;
        }
        else
        {
            speed = 0;
        }

        if (speed != 0)
        {
            _box.ScrollTo(_box.ScrollOffset + new Vector(0, speed));
            Update(drag);
        }

        _top?.RequestAnimationFrame(_ => AutoScroll(drag));
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        _pending = null;
        if (_drag is { } drag)
            _ = FinishAsync(drag, true);
    }

    private void OnCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_drag is { } drag && e.Pointer == drag.Pointer && e.Source == _box)
            _ = FinishAsync(drag, false);
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || _drag is not { } drag)
            return;

        e.Handled = true;
        _ = FinishAsync(drag, false);
    }

    private async Task FinishAsync(Drag drag, bool commit)
    {
        _drag = null;
        drag.Pointer.Capture(null);
        try
        {
            if (commit && drag.To != drag.From)
                await _move((string)drag.Item.Attributes["data-reorder-key"]!, drag.To);
        }
        finally
        {
            Reset(drag);
        }
    }

    private void Reset(Drag drag)
    {
        _top?.RemoveHandler(InputElement.KeyDownEvent, OnKey);
        _box.ClearValue(InputElement.CursorProperty);
        _ = drag.Item.Control.Classes.Remove(DraggingClass);
        foreach (var slot in drag.Slots)
        {
            slot.Control.Transitions = null;
            slot.Control.ClearValue(Visual.RenderTransformProperty);
        }
    }
}
