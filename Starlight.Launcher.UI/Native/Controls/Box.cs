using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering;

namespace Starlight.Launcher.UI.Native.Controls;

/// <summary>A control that reports its size for a constraint without going through the Avalonia measure pass.</summary>
internal interface IContentSized
{
    Size SizeFor(Size available);

    /// <summary>The narrowest width that does not cut the content.</summary>
    double MinContentWidth { get; }

    /// <summary>Distance from the top to the first text baseline, NaN when there is no text.</summary>
    double FirstBaseline { get; }
}

/// <summary>
/// The container every markup element becomes. Lays its children out as a block, a flex line or a grid,
/// see <see cref="Css"/>, and scrolls them when they overflow.
/// </summary>
public partial class Box : Border, ICustomHitTest, IContentSized
{
    private readonly List<Control> _children = [];
    private DashedOutline? _outline;
    private BackdropBlur? _backdrop;
    private Transitions? _transitions;

    /// <summary>Height of the window, the base of "vh" lengths.</summary>
    internal static double ViewportHeight { get; set; } = 800;

    /// <summary>Name of the markup element, also added to the classes as "tag-name".</summary>
    public string Element { get; init; } = "div";

    public IReadOnlyList<Control> Items => _children;

    static Box()
    {
        RelayoutOn(static c => ContentChanged(c),
            MarginProperty, IsVisibleProperty,
            Css.DisplayProperty, Css.GrowProperty, Css.ShrinkProperty, Css.BasisProperty, Css.OrderProperty,
            Css.AlignSelfProperty, Css.FullRowProperty, Css.WidthProperty, Css.HeightProperty, Css.MinWidthProperty,
            Css.MinHeightProperty, Css.MaxWidthProperty, Css.MaxHeightProperty, Css.AutoLeftProperty, Css.AutoRightProperty,
            Css.AutoTopProperty, Css.SquareProperty, Css.PositionProperty, Css.LeftProperty, Css.TopProperty,
            Css.RightProperty, Css.BottomProperty);

        RelayoutOn(static c => (c as Box)?.Relayout(),
            PaddingProperty, BorderThicknessProperty,
            Css.DisplayProperty, Css.DirectionProperty, Css.WrapProperty, Css.JustifyProperty, Css.AlignProperty,
            Css.RowGapProperty, Css.ColumnGapProperty, Css.ColumnsProperty, Css.OverflowProperty, Css.TextAlignProperty,
            Css.WhiteSpaceProperty);

        _ = Css.DisplayProperty.Changed.AddClassHandler<Control>((c, _) => c.IsVisible = Css.GetDisplay(c) != Display.None);
        _ = Css.OverflowProperty.Changed.AddClassHandler<Box>((b, _) => b.ClipToBounds = Css.GetOverflow(b) != Overflow.Visible);
        _ = Css.BorderDashedProperty.Changed.AddClassHandler<Box>((b, _) => b.UpdateOutline());
        _ = BorderBrushProperty.Changed.AddClassHandler<Box>((b, _) => b._outline?.InvalidateVisual());
        _ = Css.BackdropBlurProperty.Changed.AddClassHandler<Box>((b, _) => b.UpdateBackdrop());
        BackgroundProperty.OverrideMetadata<Box>(new StyledPropertyMetadata<IBrush?>(coerce: static (o, v) => ((Box)o).Lift(v, border: false)));
        BorderBrushProperty.OverrideMetadata<Box>(new StyledPropertyMetadata<IBrush?>(coerce: static (o, v) => ((Box)o).Lift(v, border: true)));
        _ = RequestBringIntoViewEvent.AddClassHandler<Box>(OnBringIntoView);
    }

    private static void RelayoutOn(Action<Control> relayout, params ReadOnlySpan<AvaloniaProperty> properties)
    {
        foreach (var property in properties)
            _ = property.Changed.AddClassHandler<Control>((c, _) => relayout(c));
    }

    /// <summary>Replaces the children, keeping the ones that stay attached to the tree.</summary>
    internal void SetItems(IReadOnlyList<Control> items)
    {
        if (_children.Count == items.Count && _children.SequenceEqual(items))
            return;

        var keep = new HashSet<Control>(items);
        for (var i = _children.Count - 1; i >= 0; i--)
        {
            if (keep.Contains(_children[i]))
                continue;

            _ = VisualChildren.Remove(_children[i]);
            _ = LogicalChildren.Remove(_children[i]);
            _children.RemoveAt(i);
        }

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (i < _children.Count && _children[i] == item)
                continue;

            var old = _children.IndexOf(item, Math.Min(i, _children.Count));
            if (old >= 0)
            {
                _children.RemoveAt(old);
                VisualChildren.Move(VisualChildren.IndexOf(item), VisualIndex(i));
            }
            else
            {
                LogicalChildren.Add(item);
                VisualChildren.Insert(VisualIndex(i), item);
            }

            _children.Insert(i, item);
        }

        Relayout();
    }

    // The backdrop sits below the children, scroll bars and the dashed outline above them.
    private int VisualIndex(int index) => index + (_backdrop is null ? 0 : 1);

    private void UpdateOutline()
    {
        if (Css.GetBorderDashed(this) == (_outline is not null))
            return;

        if (_outline is not null)
        {
            _ = VisualChildren.Remove(_outline);
            _outline = null;
        }
        else
        {
            _outline = new DashedOutline(this);
            VisualChildren.Add(_outline);
        }

        InvalidateArrange();
    }

    private void UpdateBackdrop()
    {
        var radius = Css.GetBackdropBlur(this);
        if (radius <= 0 && _backdrop is not null)
        {
            _ = VisualChildren.Remove(_backdrop);
            _backdrop = null;
        }
        else if (radius > 0)
        {
            if (_backdrop is null)
            {
                _backdrop = new BackdropBlur(this);
                VisualChildren.Insert(0, _backdrop);
            }

            _backdrop.Radius = radius;
        }

        CoerceValue(BackgroundProperty);
        CoerceValue(BorderBrushProperty);
        ShareTransitions();
        InvalidateArrange();
    }

    /// <summary>Sets all transitions of the box, the ones of a lifted fill and border go to the layer that draws them.</summary>
    internal void SetTransitions(Transitions? transitions)
    {
        _transitions = transitions;
        ShareTransitions();
    }

    private void ShareTransitions()
    {
        if (_backdrop is null || _transitions is null)
        {
            Transitions = _transitions;
            _ = _backdrop?.Surface.Transitions = null;
            return;
        }

        var (own, lifted) = (new Transitions(), new Transitions());
        foreach (var transition in _transitions.OfType<TransitionBase>())
            (transition.Property == BackgroundProperty || transition.Property == BorderBrushProperty ? lifted : own).Add(transition);

        (Transitions, _backdrop.Surface.Transitions) = (own, lifted);
    }

    // A border always draws itself below its children, so a box with a blur hands its fill over to the layer above the blur.
    private IBrush? Lift(IBrush? brush, bool border)
    {
        if (_backdrop is null)
            return brush;

        if (border)
            _backdrop.Surface.BorderBrush = brush;
        else
            _backdrop.Surface.Background = brush;

        return null;
    }

    public bool HitTest(Point point) => !Css.GetPassThrough(this) && new Rect(Bounds.Size).Contains(point);

    /// <summary>Draws the border of a box as dashes; the box itself keeps only the space for it.</summary>
    private sealed class DashedOutline(Box owner) : ThemedVisual
    {
        public override void Render(DrawingContext context)
        {
            var pen = new Pen(s_outlineBrush, 1, new DashStyle([4, 3], 0));
            context.DrawRectangle(null, pen, new RoundedRect(new Rect(Bounds.Size).Deflate(0.5), owner.CornerRadius));
        }
    }

    /// <summary>A part of the box that takes its colours right from the theme.</summary>
    private abstract class ThemedVisual : Control
    {
        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            Styling.LauncherTheme.Changed += InvalidateVisual;
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnDetachedFromVisualTree(e);
            Styling.LauncherTheme.Changed -= InvalidateVisual;
        }
    }

    // The solid border of a dashed box is transparent and only reserves the space.
    private static IBrush s_outlineBrush => Styling.LauncherTheme.Current.Brush("lines-default");
}
