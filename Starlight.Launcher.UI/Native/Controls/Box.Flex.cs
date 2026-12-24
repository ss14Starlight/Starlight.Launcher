using Avalonia;
using Avalonia.Controls;
using IconElement = Starlight.Launcher.UI.Native.Rendering.IconElement;

namespace Starlight.Launcher.UI.Native.Controls;

public partial class Box
{
    private Size FlowFlex(double width, double height)
    {
        var row = Css.GetDirection(this) == Direction.Row;
        var available = row ? width : height;
        var crossAvailable = row ? height : width;
        var gap = row ? Css.GetColumnGap(this) : Css.GetRowGap(this);
        var lineGap = row ? Css.GetRowGap(this) : Css.GetColumnGap(this);

        if (_slots.Exists(s => Css.GetOrder(s.Child) != 0))
        {
            var ordered = _slots.OrderBy(s => Css.GetOrder(s.Child)).ToList();
            _slots.Clear();
            _slots.AddRange(ordered);
        }

        foreach (var slot in _slots)
            SetBase(slot, row, width, height);

        double naturalMain = 0, crossTotal = 0, naturalCross = 0;
        var wrap = Css.GetWrap(this) && double.IsFinite(available);
        for (var start = 0; start < _slots.Count;)
        {
            var end = start;
            double used = 0;
            while (end < _slots.Count)
            {
                var next = Outer(_slots[end], row, _slots[end].Main) + (end > start ? gap : 0);
                if (wrap && end > start && used + next > available + 0.5)
                    break;

                used += next;
                end++;
            }

            var single = start == 0 && end == _slots.Count;
            var natural = gap * (end - start - 1);
            for (var i = start; i < end; i++)
                natural += Outer(_slots[i], row, _slots[i].Natural);

            naturalMain = Math.Max(naturalMain, natural);

            if (double.IsFinite(available))
                Distribute(start, end, available - (gap * (end - start - 1)), row, width, height);

            if (start > 0)
                crossTotal += lineGap;

            var cross = PlaceLine(start, end, row, gap, available, crossAvailable, single, crossTotal, out var lineNaturalCross);
            crossTotal += cross;
            naturalCross = Math.Max(naturalCross, lineNaturalCross);
            start = end;
        }

        // Along a known height or width the natural size still has to be reported, not the stretched one.
        return row
            ? new Size(naturalMain, wrap ? crossTotal : naturalCross)
            : new Size(naturalCross, naturalMain);
    }

    private static double Outer(Slot slot, bool row, double size)
        => size + (row ? slot.Margin.Left + slot.Margin.Right : slot.Margin.Top + slot.Margin.Bottom);

    private Align AlignOf(Control child)
    {
        var self = Css.GetAlignSelf(child);
        return self == Align.Auto ? Css.GetAlign(this) : self;
    }

    private static bool CanStretch(Control child, bool row)
        => child is not (IconElement or Spinner) && (row ? Css.GetHeight(child) : Css.GetWidth(child)).IsAuto && !(row && Css.GetSquare(child));

    private void SetBase(Slot slot, bool row, double width, double height)
    {
        var child = slot.Child;
        var available = row ? width : height;
        var basis = Css.GetBasis(child).Resolve(available, ViewportHeight);

        // In a column the width is known before the height, text wraps by it.
        var stretched = double.NaN;
        if (!row && double.IsFinite(width) && AlignOf(child) == Align.Stretch && CanStretch(child, false))
            stretched = ClampWidth(child, Math.Max(0, width - slot.Margin.Left - slot.Margin.Right), width);

        if (double.IsNaN(basis))
        {
            var size = Fit(slot, width, height, stretched);
            slot.Main = row ? size.Width : size.Height;
            slot.Natural = slot.Main;
        }
        else
        {
            slot.Main = row ? ClampWidth(child, basis, width) : ClampHeight(child, basis, height);
            var available2 = Math.Max(0, width - slot.Margin.Left - slot.Margin.Right);
            var content = ContentSize(child, new Size(double.IsNaN(stretched) ? available2 : stretched, double.PositiveInfinity));
            slot.Natural = row
                ? ClampWidth(child, Math.Max(slot.Main, Math.Min(content.Width, available2)), width)
                : ClampHeight(child, Math.Max(slot.Main, content.Height), height);
            if (!double.IsFinite(available))
                slot.Main = slot.Natural;
        }
    }

    private static double MinimumOf(Slot slot, bool row, double width, double height)
    {
        if (!double.IsNaN(slot.Minimum))
            return slot.Minimum;

        var child = slot.Child;
        var limit = row ? Length(Css.MinWidthProperty, child, width) : Length(Css.MinHeightProperty, child, height);
        if (double.IsNaN(limit))
        {
            if (Css.GetOverflow(child) != Overflow.Visible)
            {
                limit = 0;
            }
            else if (row)
            {
                limit = child is IContentSized sized ? sized.MinContentWidth : 0;
                var set = Length(Css.WidthProperty, child, width);
                if (!double.IsNaN(set))
                    limit = Math.Min(limit, set);
            }
            else
            {
                limit = Math.Min(slot.Natural, double.IsNaN(Length(Css.HeightProperty, child, height)) ? slot.Natural : slot.Main);
            }
        }

        slot.Minimum = Math.Max(0, limit);
        return slot.Minimum;
    }

    private void Distribute(int start, int end, double available, bool row, double width, double height)
    {
        for (var i = start; i < end; i++)
        {
            available -= Outer(_slots[i], row, 0);
            _slots[i].Frozen = false;
        }

        var bases = new double[end - start];
        for (var i = start; i < end; i++)
            bases[i - start] = _slots[i].Main;

        var growing = bases.Sum() < available;

        // Each round freezes the items that hit their limits and shares the rest again.
        for (var round = 0; round <= end - start; round++)
        {
            double free = available, weight = 0;
            for (var i = start; i < end; i++)
            {
                var slot = _slots[i];
                free -= slot.Frozen ? slot.Main : bases[i - start];
                if (!slot.Frozen)
                    weight += growing ? Css.GetGrow(slot.Child) : Css.GetShrink(slot.Child) * bases[i - start];
            }

            if (weight <= 0 || Math.Abs(free) < 0.01 || growing != (free > 0))
                break;

            var limited = false;
            for (var i = start; i < end; i++)
            {
                var slot = _slots[i];
                if (slot.Frozen)
                    continue;

                var share = growing ? Css.GetGrow(slot.Child) : Css.GetShrink(slot.Child) * bases[i - start];
                var wanted = bases[i - start] + (free * share / weight);
                var clamped = row ? ClampWidth(slot.Child, wanted, width) : ClampHeight(slot.Child, wanted, height);
                clamped = Math.Max(clamped, share > 0 || !growing ? MinimumOf(slot, row, width, height) : 0);
                slot.Main = clamped;
                if (Math.Abs(clamped - wanted) > 0.01)
                    slot.Frozen = limited = true;
            }

            if (!limited)
                break;
        }
    }

    private double PlaceLine(int start, int end, bool row, double gap, double available, double crossAvailable, bool single, double crossStart, out double naturalCross)
    {
        naturalCross = 0;
        var used = gap * (end - start - 1);
        var ascent = 0d;
        var baselines = row && Css.GetAlign(this) == Align.Baseline;

        for (var i = start; i < end; i++)
        {
            var slot = _slots[i];
            var stretch = AlignOf(slot.Child) == Align.Stretch && CanStretch(slot.Child, row);
            var margin = row ? slot.Margin.Top + slot.Margin.Bottom : slot.Margin.Left + slot.Margin.Right;
            Size size;
            if (row)
            {
                size = Fit(slot, available, crossAvailable, slot.Main);
                naturalCross = Math.Max(naturalCross, size.Height + margin);
                if (stretch && single && double.IsFinite(crossAvailable))
                    size = size.WithHeight(ClampHeight(slot.Child, Math.Max(0, crossAvailable - margin), crossAvailable));
            }
            else
            {
                size = Fit(slot, crossAvailable, available, double.NaN, slot.Main);
                naturalCross = Math.Max(naturalCross, size.Width + margin);
                if (stretch && double.IsFinite(crossAvailable))
                    size = size.WithWidth(ClampWidth(slot.Child, Math.Max(0, crossAvailable - margin), crossAvailable));
            }

            slot.Cross = row ? size.Height : size.Width;
            used += Outer(slot, row, slot.Main);
            if (baselines && Baseline(slot) is var baseline && !double.IsNaN(baseline))
                ascent = Math.Max(ascent, baseline);
        }

        if (baselines)
        {
            for (var i = start; i < end; i++)
            {
                var baseline = Baseline(_slots[i]);
                if (!double.IsNaN(baseline))
                    naturalCross = Math.Max(naturalCross, ascent - baseline + _slots[i].Cross + _slots[i].Margin.Top + _slots[i].Margin.Bottom);
            }
        }

        var lineCross = single && double.IsFinite(crossAvailable) ? crossAvailable : naturalCross;
        var free = double.IsFinite(available) ? available - used : 0;
        var autos = 0;
        for (var i = start; i < end; i++)
            autos += AutoCount(_slots[i].Child, row);

        var (position, between) = (0d, gap);
        if (autos == 0 && (free > 0 || Css.GetJustify(this) != Justify.SpaceBetween))
        {
            switch (Css.GetJustify(this))
            {
                case Justify.Center:
                    position = Css.GetOverflow(this) == Overflow.Auto ? Math.Max(0, free / 2) : free / 2;
                    break;
                case Justify.End:
                    position = free;
                    break;
                case Justify.SpaceBetween when end - start > 1:
                    between += free / (end - start - 1);
                    break;
            }
        }

        var auto = autos > 0 && free > 0 ? free / autos : 0;
        for (var i = start; i < end; i++)
        {
            var slot = _slots[i];
            var margin = slot.Margin;
            position += row ? margin.Left : margin.Top;
            if (row ? Css.GetAutoLeft(slot.Child) : Css.GetAutoTop(slot.Child))
                position += auto;

            var crossFree = lineCross - slot.Cross - (row ? margin.Top + margin.Bottom : margin.Left + margin.Right);
            var align = AlignOf(slot.Child);
            var stretch = align == Align.Stretch && CanStretch(slot.Child, row);
            if (row && stretch && !double.IsFinite(crossAvailable))
            {
                slot.Cross = ClampHeight(slot.Child, slot.Cross + crossFree, crossAvailable);
                crossFree = 0;
            }

            var cross = align switch
            {
                Align.Center => crossFree / 2,
                Align.End => crossFree,
                Align.Baseline when row && Baseline(slot) is var baseline && !double.IsNaN(baseline) => ascent - baseline,
                _ => 0,
            };
            if (!row && Css.GetAutoLeft(slot.Child))
                cross = AutoMargin(slot.Child, crossFree);

            cross += crossStart + (row ? margin.Top : margin.Left);
            slot.Rect = row
                ? new Rect(position, cross, slot.Main, slot.Cross)
                : new Rect(cross, position, slot.Cross, slot.Main);

            position += slot.Main + (row ? margin.Right : margin.Bottom) + between;
            if (row && Css.GetAutoRight(slot.Child))
                position += auto;
        }

        return lineCross;
    }

    private static int AutoCount(Control child, bool row)
        => row ? (Css.GetAutoLeft(child) ? 1 : 0) + (Css.GetAutoRight(child) ? 1 : 0) : Css.GetAutoTop(child) ? 1 : 0;
}
