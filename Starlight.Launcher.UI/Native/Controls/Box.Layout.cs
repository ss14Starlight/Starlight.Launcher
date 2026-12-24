using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using IconElement = Starlight.Launcher.UI.Native.Rendering.IconElement;

namespace Starlight.Launcher.UI.Native.Controls;

// Constraints here differ from the usual Avalonia ones: a finite height always means "this is the height",
// an unknown height is infinite. Widths are "at most this". Sizes are computed by the pure SizeFor with a cache,
// the measure and arrange passes only replay the result.
public partial class Box
{
    private sealed class Slot
    {
        public required Control Child;
        public Thickness Margin;
        public Rect Rect;
        public double Main;
        public double Natural;
        public double Minimum = double.NaN;
        public double Cross;
        public bool Frozen;
    }

    // Every width of a window being resized is a new constraint, old ones are useless.
    internal const int MaxCachedSizes = 64;

    private readonly List<Slot> _slots = [];
    private readonly Dictionary<Size, Size> _sizes = [];
    private readonly Dictionary<(Control Child, Size Available), Size> _measured = [];
    private double _minContentWidth = double.NaN;

    double IContentSized.MinContentWidth
    {
        get
        {
            if (double.IsNaN(_minContentWidth))
                _minContentWidth = ComputeMinContentWidth();

            return _minContentWidth;
        }
    }

    double IContentSized.FirstBaseline
    {
        get
        {
            var first = _children.Find(c => c.IsVisible && Css.GetPosition(c) == Position.Static);
            return first is IContentSized sized
                ? Padding.Top + BorderThickness.Top + first.Margin.Top + sized.FirstBaseline
                : double.NaN;
        }
    }

    /// <summary>Forgets every size this box could have influenced and schedules a new layout.</summary>
    internal void Relayout()
    {
        for (var box = this; box is not null; box = box.Parent as Box)
        {
            box._sizes.Clear();
            box._measured.Clear();
            box._minContentWidth = double.NaN;
            box.InvalidateMeasure();
        }
    }

    internal static void ContentChanged(Control child) => (child.Parent as Box)?.Relayout();

    public Size SizeFor(Size available)
    {
        if (_sizes.TryGetValue(available, out var size))
            return size;

        size = Flow(available);
        Remember(available, size);
        return size;
    }

    private void Remember(Size available, Size size)
    {
        if (_sizes.Count >= MaxCachedSizes)
            _sizes.Clear();

        _sizes[available] = size;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _measured.Clear();
        var size = Flow(availableSize);
        Remember(availableSize, size);

        // Measuring a child runs its own Flow, never ours, so the slots stay intact.
        foreach (var slot in _slots)
            slot.Child.Measure(Outside(slot.Rect.Size, slot.Margin));

        foreach (var extra in Extras())
            extra.Measure(availableSize);

        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _ = Flow(finalSize);
        UpdateScroll(finalSize);

        foreach (var slot in _slots)
        {
            var rect = slot.Rect.Inflate(slot.Margin);
            slot.Child.Arrange(rect.Translate(-ScrollOffset));
        }

        _backdrop?.Arrange(new Rect(finalSize));
        _outline?.Arrange(new Rect(finalSize));
        ArrangeScrollBars(finalSize);
        return finalSize;
    }

    private IEnumerable<Control> Extras()
    {
        if (_backdrop is not null)
            yield return _backdrop;

        if (_outline is not null)
            yield return _outline;

        if (_verticalBar is not null)
            yield return _verticalBar;

        if (_horizontalBar is not null)
            yield return _horizontalBar;
    }

    private Size Flow(Size available)
    {
        _slots.Clear();
        var chrome = Padding + BorderThickness;
        var width = Math.Max(0, available.Width - chrome.Left - chrome.Right);
        var height = Math.Max(0, available.Height - chrome.Top - chrome.Bottom);

        foreach (var child in _children)
        {
            if (child.IsVisible && Css.GetPosition(child) == Position.Static && child is not TextNode { Text: "" })
                _slots.Add(new Slot { Child = child, Margin = child.Margin });
        }

        var content = Css.GetDisplay(this) switch
        {
            Display.Flex or Display.InlineFlex => FlowFlex(width, height),
            Display.Grid => FlowGrid(width, height),
            _ => FlowBlock(width, height),
        };

        foreach (var slot in _slots)
            slot.Rect = slot.Rect.Translate(new Vector(chrome.Left, chrome.Top));

        PlaceAbsolute(available);
        return new Size(content.Width + chrome.Left + chrome.Right, content.Height + chrome.Top + chrome.Bottom);
    }

    internal static bool DependsOnViewport(Control child)
        => Css.GetHeight(child).ViewportHeight != 0
            || Css.GetMinHeight(child).ViewportHeight != 0
            || Css.GetMaxHeight(child).ViewportHeight != 0;

    private static double Length(AttachedProperty<Length> property, Control child, double parent)
        => child.GetValue(property).Resolve(parent, ViewportHeight);

    private static double Clamp(double value, double min, double max)
    {
        if (!double.IsNaN(max))
            value = Math.Min(value, max);

        return double.IsNaN(min) ? value : Math.Max(value, min);
    }

    private static double ClampWidth(Control child, double value, double parent)
        => Clamp(value, Length(Css.MinWidthProperty, child, parent), Length(Css.MaxWidthProperty, child, parent));

    private static double ClampHeight(Control child, double value, double parent)
        => Clamp(value, Length(Css.MinHeightProperty, child, parent), Length(Css.MaxHeightProperty, child, parent));

    private static Size Outside(Size size, Thickness margin)
        => new(Math.Max(0, size.Width + margin.Left + margin.Right), Math.Max(0, size.Height + margin.Top + margin.Bottom));

    // Measuring a child during the arrange pass changes its desired size, which makes this box invalid in the middle
    // of the pass, and nothing below it is laid out any more. So arrange has to reuse sizes of the measure pass.
    private Size ContentSize(Control child, Size available)
    {
        if (child is IContentSized sized)
            return sized.SizeFor(available);

        if (!child.IsMeasureValid || _measured.Count >= MaxCachedSizes)
            _measured.Clear();
        else if (_measured.TryGetValue((child, available), out var known))
            return known;

        child.Measure(Outside(available, child.Margin));
        return _measured[(child, available)] = child.DesiredSize.Deflate(child.Margin);
    }

    /// <summary>Size of a child without its margin. NaN width or height means "as the child wants".</summary>
    private Size Fit(Slot slot, double parentWidth, double parentHeight, double width = double.NaN, double height = double.NaN)
    {
        var child = slot.Child;
        if (double.IsNaN(width))
        {
            width = Length(Css.WidthProperty, child, parentWidth);
            if (!double.IsNaN(width))
                width = ClampWidth(child, width, parentWidth);
        }

        if (double.IsNaN(height))
        {
            height = Length(Css.HeightProperty, child, parentHeight);
            if (!double.IsNaN(height))
                height = ClampHeight(child, height, parentHeight);
        }

        var available = double.IsNaN(width)
            ? ClampWidth(child, Math.Max(0, parentWidth - slot.Margin.Left - slot.Margin.Right), parentWidth)
            : width;

        if (!double.IsNaN(width) && !double.IsNaN(height))
            return new Size(width, height);

        var size = ContentSize(child, new Size(available, double.IsNaN(height) ? double.PositiveInfinity : height));
        var fitWidth = double.IsNaN(width) ? ClampWidth(child, Math.Min(size.Width, available), parentWidth) : width;
        var fitHeight = height;
        if (double.IsNaN(height))
            fitHeight = Css.GetSquare(child) ? fitWidth : ClampHeight(child, size.Height, parentHeight);

        return new Size(fitWidth, fitHeight);
    }

    private static bool IsInline(Control child) => child is TextNode or IconElement or Spinner
        || Css.GetDisplay(child) is Display.Inline or Display.InlineFlex;

    private Size FlowBlock(double width, double height)
    {
        double y = 0, natural = 0, previousMargin = 0;

        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            if (IsInline(slot.Child))
            {
                y += previousMargin;
                previousMargin = 0;
                var end = i;
                while (end < _slots.Count && IsInline(_slots[end].Child))
                    end++;

                var size = FlowInline(i, end, width, height, y);
                natural = Math.Max(natural, size.Width);
                y += size.Height;
                i = end - 1;
                continue;
            }

            var margin = slot.Margin;
            var size2 = Fit(slot, width, height);
            natural = Math.Max(natural, size2.Width + margin.Left + margin.Right);

            var boxWidth = size2.Width;
            if (Css.GetWidth(slot.Child).IsAuto && double.IsFinite(width))
            {
                boxWidth = ClampWidth(slot.Child, Math.Max(0, width - margin.Left - margin.Right), width);
                size2 = Fit(slot, width, height, boxWidth);
            }

            // Adjacent vertical margins collapse.
            y += Math.Max(previousMargin, margin.Top);
            var x = margin.Left + AutoMargin(slot.Child, width - boxWidth - margin.Left - margin.Right);
            slot.Rect = new Rect(x, y, boxWidth, size2.Height);
            y += size2.Height;
            previousMargin = margin.Bottom;
        }

        return new Size(natural, y + previousMargin);
    }

    private static double AutoMargin(Control child, double free)
    {
        if (!double.IsFinite(free) || free <= 0 || !Css.GetAutoLeft(child))
        {
            return 0;
        }
        else if (Css.GetAutoRight(child))
        {
            return free / 2;
        }
        else
        {
            return free;
        }
    }

    private Size FlowInline(int start, int end, double width, double height, double top)
    {
        double x = 0, y = 0, natural = 0;
        var lineStart = start;

        for (var i = start; i < end; i++)
        {
            var slot = _slots[i];
            var size = Fit(slot, width, height);
            var outer = size.Width + slot.Margin.Left + slot.Margin.Right;

            if (x > 0 && x + outer > width + 0.5 && slot.Child is not TextNode { IsSpace: true })
            {
                y += FinishLine(lineStart, i, x, width, top + y);
                lineStart = i;
                x = 0;
            }

            slot.Rect = new Rect(x + slot.Margin.Left, 0, size.Width, size.Height);
            x += outer;
            natural = Math.Max(natural, x);
        }

        y += FinishLine(lineStart, end, x, width, top + y);
        return new Size(natural, y);
    }

    private double FinishLine(int start, int end, double lineWidth, double width, double top)
    {
        var shift = double.IsFinite(width)
            ? Css.GetTextAlign(this) switch
            {
                TextAlignment.Center => (width - lineWidth) / 2,
                TextAlignment.Right or TextAlignment.End => width - lineWidth,
                _ => 0,
            }
            : 0;

        // A lone text takes the whole line so that its own wrapped lines are aligned too.
        if (end - start == 1 && _slots[start].Child is TextNode && double.IsFinite(width))
        {
            var only = _slots[start];
            only.Rect = new Rect(0, top, width, only.Rect.Height);
            return only.Rect.Height;
        }

        return AlignLine(start, end, Math.Max(0, shift), top, _strut);
    }

    /// <summary>A line of text inside a block is never lower than the line height of the block itself.</summary>
    private double _strut => Css.GetDisplay(this) == Display.Block ? Css.GetLineHeight(this) * GetValue(TextElement.FontSizeProperty) : 0;

    private double AlignLine(int start, int end, double shift, double top, double minHeight = 0)
    {
        double ascent = 0, height = 0;
        for (var i = start; i < end; i++)
        {
            var baseline = Baseline(_slots[i]);
            if (!double.IsNaN(baseline))
                ascent = Math.Max(ascent, baseline);
        }

        for (var i = start; i < end; i++)
        {
            var baseline = Baseline(_slots[i]);
            var below = _slots[i].Rect.Height + _slots[i].Margin.Top + _slots[i].Margin.Bottom;
            height = Math.Max(height, double.IsNaN(baseline) ? below : ascent - baseline + below);
        }

        if (height < minHeight)
        {
            top += (minHeight - height) / 2;
            minHeight -= height;
        }
        else
        {
            minHeight = 0;
        }

        for (var i = start; i < end; i++)
        {
            var slot = _slots[i];
            var baseline = Baseline(slot);
            var y = double.IsNaN(baseline) ? ((height - slot.Rect.Height - slot.Margin.Top - slot.Margin.Bottom) / 2) + slot.Margin.Top : ascent - baseline + slot.Margin.Top;
            slot.Rect = new Rect(slot.Rect.X + shift, top + y, slot.Rect.Width, slot.Rect.Height);
        }

        return height + minHeight;
    }

    private static double Baseline(Slot slot)
        => slot.Child is IContentSized sized ? slot.Margin.Top + sized.FirstBaseline : double.NaN;

    private Size FlowGrid(double width, double height)
    {
        var columnGap = Css.GetColumnGap(this);
        var rowGap = Css.GetRowGap(this);
        var tracks = (Css.GetColumns(this) ?? GridColumns.Parse("1fr")).Resolve(width, columnGap, _slots.Count);
        var rows = new List<(int Start, int End, double Height)>();
        var column = 0;
        var rowStart = 0;
        double rowHeight = 0;

        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            var full = Css.GetFullRow(slot.Child);
            if (column >= tracks.Length || (full && column > 0))
            {
                rows.Add((rowStart, i, rowHeight));
                (rowStart, column, rowHeight) = (i, 0, 0);
            }

            var x = tracks.Take(column).Sum() + (columnGap * column);
            var cell = full ? tracks.Sum() + (columnGap * (tracks.Length - 1)) : tracks[column];
            column = full ? tracks.Length : column + 1;

            var margin = slot.Margin;
            var boxWidth = Css.GetWidth(slot.Child).IsAuto && slot.Child is not IconElement
                ? ClampWidth(slot.Child, Math.Max(0, cell - margin.Left - margin.Right), cell)
                : double.NaN;
            var size = Fit(slot, cell, double.NaN, boxWidth);
            slot.Rect = new Rect(x + margin.Left, 0, size.Width, size.Height);
            rowHeight = Math.Max(rowHeight, size.Height + margin.Top + margin.Bottom);
        }

        if (_slots.Count > 0)
            rows.Add((rowStart, _slots.Count, rowHeight));

        var natural = rows.Sum(r => r.Height) + (rowGap * Math.Max(0, rows.Count - 1));
        var extra = double.IsFinite(height) && rows.Count > 0 && Css.GetOverflow(this) != Overflow.Auto ? (height - natural) / rows.Count : 0;
        if (extra < 0 && rows.Count > 1)
            extra = 0;

        double y = 0;
        var align = Css.GetAlign(this);
        foreach (var row in rows)
        {
            var cellHeight = row.Height + extra;
            for (var i = row.Start; i < row.End; i++)
            {
                var slot = _slots[i];
                var stretch = align == Align.Stretch && Css.GetHeight(slot.Child).IsAuto && !Css.GetSquare(slot.Child);
                var free = cellHeight - slot.Margin.Top - slot.Margin.Bottom;
                var boxHeight = stretch ? ClampHeight(slot.Child, Math.Max(0, free), cellHeight) : slot.Rect.Height;
                var top = align == Align.Center ? (free - boxHeight) / 2 : 0;
                slot.Rect = new Rect(slot.Rect.X, y + slot.Margin.Top + top, slot.Rect.Width, boxHeight);
            }

            y += cellHeight + rowGap;
        }

        return new Size(double.IsFinite(width) ? width : tracks.Sum() + (columnGap * (tracks.Length - 1)), natural);
    }

    private void PlaceAbsolute(Size available)
    {
        var border = BorderThickness;
        foreach (var child in _children)
        {
            if (!child.IsVisible || Css.GetPosition(child) == Position.Static)
                continue;

            var slot = new Slot { Child = child, Margin = child.Margin };
            _slots.Add(slot);

            // Only the arrange pass knows the final size, until then the child just needs some valid slot.
            if (!double.IsFinite(available.Width) || !double.IsFinite(available.Height))
                available = new Size(double.IsFinite(available.Width) ? available.Width : 0, double.IsFinite(available.Height) ? available.Height : 0);

            var width = Math.Max(0, available.Width - border.Left - border.Right);
            var height = Math.Max(0, available.Height - border.Top - border.Bottom);
            var (left, right) = (Length(Css.LeftProperty, child, width), Length(Css.RightProperty, child, width));
            var (top, bottom) = (Length(Css.TopProperty, child, height), Length(Css.BottomProperty, child, height));
            var margin = slot.Margin;

            var stretchWidth = !double.IsNaN(left) && !double.IsNaN(right) && Css.GetWidth(child).IsAuto
                ? ClampWidth(child, Math.Max(0, width - left - right - margin.Left - margin.Right), width)
                : double.NaN;
            var stretchHeight = !double.IsNaN(top) && !double.IsNaN(bottom) && Css.GetHeight(child).IsAuto
                ? ClampHeight(child, Math.Max(0, height - top - bottom - margin.Top - margin.Bottom), height)
                : double.NaN;
            var size = Fit(slot, width, height, stretchWidth, stretchHeight);

            var x = double.IsNaN(left) && !double.IsNaN(right)
                ? width - right - size.Width - margin.Right
                : (double.IsNaN(left) ? 0 : left) + margin.Left;
            if (!double.IsNaN(left) && !double.IsNaN(right))
                x += AutoMargin(child, width - left - right - size.Width);

            var y = double.IsNaN(top) && !double.IsNaN(bottom)
                ? height - bottom - size.Height - margin.Bottom
                : (double.IsNaN(top) ? 0 : top) + margin.Top;
            slot.Rect = new Rect(x + border.Left, y + border.Top, size.Width, size.Height);
        }
    }

    private double ComputeMinContentWidth()
    {
        var chrome = Padding.Left + Padding.Right + BorderThickness.Left + BorderThickness.Right;
        var display = Css.GetDisplay(this);
        var row = display is Display.Flex or Display.InlineFlex && Css.GetDirection(this) == Direction.Row && !Css.GetWrap(this);
        double total = 0, widest = 0;
        var count = 0;

        foreach (var child in _children)
        {
            if (!child.IsVisible || Css.GetPosition(child) != Position.Static)
                continue;

            var width = MinWidthOf(child) + child.Margin.Left + child.Margin.Right;
            total += width;
            widest = Math.Max(widest, width);
            count++;
        }

        return chrome + (row ? total + (Css.GetColumnGap(this) * Math.Max(0, count - 1)) : widest);
    }

    private static double MinWidthOf(Control child)
    {
        var width = Length(Css.WidthProperty, child, double.PositiveInfinity);
        if (double.IsNaN(width))
            width = child is IContentSized sized ? sized.MinContentWidth : 0;

        return ClampWidth(child, width, double.PositiveInfinity);
    }
}
