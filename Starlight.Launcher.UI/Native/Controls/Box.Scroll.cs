using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Starlight.Launcher.UI.Native.Controls;

public partial class Box
{
    private const double WheelStep = 100;
    private const double BarSize = 10;

    private Vector _target;
    private Vector _limit;
    private bool _gliding;
    private ScrollThumb? _verticalBar;
    private ScrollThumb? _horizontalBar;

    /// <summary>Keeps the end of the content in view while it grows.</summary>
    public bool StickToEnd
    {
        get;
        set
        {
            field = value;
            if (value)
                InvalidateArrange();
        }
    }

    public Vector ScrollOffset { get; private set; }

    public void ScrollTo(Vector offset)
    {
        _target = ScrollOffset = ClampOffset(offset);
        InvalidateArrange();
    }

    private Vector ClampOffset(Vector offset)
        => new(Math.Clamp(offset.X, 0, _limit.X), Math.Clamp(offset.Y, 0, _limit.Y));

    private void UpdateScroll(Size size)
    {
        if (Css.GetOverflow(this) != Overflow.Auto)
        {
            _limit = ScrollOffset = _target = default;
            return;
        }

        double right = 0, bottom = 0;
        foreach (var slot in _slots)
        {
            if (Css.GetPosition(slot.Child) != Position.Static)
                continue;

            right = Math.Max(right, slot.Rect.Right + slot.Margin.Right);
            bottom = Math.Max(bottom, slot.Rect.Bottom + slot.Margin.Bottom);
        }

        _limit = new Vector(
            Math.Max(0, Math.Ceiling(right + Padding.Right + BorderThickness.Right - size.Width - 0.5)),
            Math.Max(0, Math.Ceiling(bottom + Padding.Bottom + BorderThickness.Bottom - size.Height - 0.5)));

        if (StickToEnd)
            ScrollOffset = _target = ScrollOffset.WithY(_limit.Y);

        ScrollOffset = ClampOffset(ScrollOffset);
        _target = ClampOffset(_target);
    }

    private void ArrangeScrollBars(Size size)
    {
        ShowBar(ref _verticalBar, true, _limit.Y > 0);
        ShowBar(ref _horizontalBar, false, _limit.X > 0);
        _verticalBar?.Update(size.Height, _limit.Y, ScrollOffset.Y, new Rect(size.Width - BarSize, 0, BarSize, size.Height));
        _horizontalBar?.Update(size.Width, _limit.X, ScrollOffset.X, new Rect(0, size.Height - BarSize, size.Width, BarSize));
    }

    private void ShowBar(ref ScrollThumb? bar, bool vertical, bool needed)
    {
        if (needed && bar is null)
        {
            bar = new ScrollThumb(this, vertical) { ZIndex = 1000 };
            VisualChildren.Add(bar);
            bar.Measure(Bounds.Size);
        }

        bar?.IsVisible = needed;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (e.Handled || _limit == default)
            return;

        var delta = e.Delta;
        if ((e.KeyModifiers.HasFlag(KeyModifiers.Shift) || _limit.Y <= 0) && delta.X == 0)
            delta = new Vector(delta.Y, 0);

        var target = ClampOffset(_target - (delta * WheelStep));
        if (target == _target)
            return;

        e.Handled = true;
        GlideTo(target);
    }

    internal void GlideTo(Vector target)
    {
        _target = ClampOffset(target);
        if (_gliding || TopLevel.GetTopLevel(this) is not { } top)
            return;

        _gliding = true;
        TimeSpan? last = null;
        top.RequestAnimationFrame(Step);

        void Step(TimeSpan now)
        {
            var seconds = last is { } previous ? (now - previous).TotalSeconds : 1 / 60d;
            last = now;
            var left = _target - ScrollOffset;
            if (left.Length < 0.5 || !this.IsAttachedToVisualTree())
            {
                ScrollOffset = _target;
                _gliding = false;
            }
            else
            {
                ScrollOffset += left * (1 - Math.Exp(-seconds * 18));
                top.RequestAnimationFrame(Step);
            }

            InvalidateArrange();
        }
    }

    private static void OnBringIntoView(Box box, RequestBringIntoViewEventArgs e)
    {
        if (box._limit == default
            || e.TargetObject is not Visual visual
            || visual == box
            || visual.TranslatePoint(e.TargetRect.TopLeft, box) is not { } point)
        {
            return;
        }

        var target = box.ScrollOffset;
        if (point.Y < 0)
            target += new Vector(0, point.Y - 8);
        else if (point.Y + e.TargetRect.Height > box.Bounds.Height)
            target += new Vector(0, point.Y + e.TargetRect.Height - box.Bounds.Height + 8);

        if (target != box.ScrollOffset)
            box.GlideTo(target);

        e.Handled = true;
    }

    /// <summary>A draggable scroll thumb drawn over the content.</summary>
    private sealed class ScrollThumb(Box owner, bool vertical) : ThemedVisual
    {
        private const double MinLength = 28;

        private double _view;
        private double _limit;
        private double _start;
        private double _length;
        private double? _grab;

        public void Update(double view, double limit, double offset, Rect rect)
        {
            _view = view;
            _limit = limit;
            _length = limit > 0 ? Math.Max(MinLength, view * view / (view + limit)) : 0;
            _start = limit > 0 ? (view - _length) * offset / limit : 0;
            Arrange(rect);
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            // The whole track must catch the pointer.
            context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
            var active = IsPointerOver || _grab is not null;
            var brush = Styling.LauncherTheme.Current.Brush(active ? "primary/50" : "primary/25");
            var rect = vertical ? new Rect(2, _start + 2, BarSize - 4, _length - 4) : new Rect(_start + 2, 2, _length - 4, BarSize - 4);
            context.DrawRectangle(brush, null, new RoundedRect(rect, 3));
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property == IsPointerOverProperty)
                InvalidateVisual();
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            var position = Along(e);
            _grab = position >= _start && position <= _start + _length ? position - _start : _length / 2;
            e.Pointer.Capture(this);
            e.Handled = true;
            Drag(position);
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            if (_grab is not null)
                Drag(Along(e));
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            _grab = null;
            e.Handled = true;
            InvalidateVisual();
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) => _grab = null;

        private double Along(PointerEventArgs e)
        {
            var point = e.GetPosition(this);
            return vertical ? point.Y : point.X;
        }

        private void Drag(double position)
        {
            var offset = (position - _grab.GetValueOrDefault()) / Math.Max(1, _view - _length) * _limit;
            owner.ScrollTo(vertical ? owner.ScrollOffset.WithY(offset) : owner.ScrollOffset.WithX(offset));
        }
    }
}
