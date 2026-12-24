using System.Diagnostics.CodeAnalysis;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;

namespace Starlight.Launcher.UI.Native.Controls;

/// <summary>A run of text between elements. Has no style of its own, everything is inherited from the box around it.</summary>
public sealed class TextNode : Control, IContentSized
{
    private const char HardSpace = '\u00a0';

    private static readonly FontFeatureCollection _tabular = [new FontFeature { Tag = "tnum", Value = 1 }];

    private readonly Dictionary<double, Size> _sizes = [];
    private string _source = "";
    private bool _spaceBefore;
    private bool _spaceAfter;
    private TextLayout? _natural;
    private TextLayout? _wrapped;
    private double _wrappedWidth;
    private double _minWidth = double.NaN;

    static TextNode()
    {
        AvaloniaProperty[] shaping = [
            TextElement.FontFamilyProperty, TextElement.FontSizeProperty, TextElement.FontWeightProperty,
            TextElement.FontStyleProperty, Css.WhiteSpaceProperty, Css.EllipsisProperty, Css.LineClampProperty,
            Css.LineHeightProperty, Css.LetterSpacingProperty, Css.TextCaseProperty, Css.TabularProperty, Css.TextAlignProperty];
        foreach (var property in shaping)
            _ = property.Changed.AddClassHandler<TextNode>((t, _) => t.Reset());

        _ = TextElement.ForegroundProperty.Changed.AddClassHandler<TextNode>((t, _) => t.DropLayouts());
    }

    [AllowNull]
    public string Text
    {
        get => field ??= Transform(); private set;
    }

    internal bool IsSpace => Text is [HardSpace];

    /// <summary>
    /// Sets the text as written in markup. The flags tell whether another inline item stands next to it,
    /// only then a space at that edge is visible.
    /// </summary>
    internal void SetSource(string source, bool itemBefore, bool itemAfter)
    {
        if (_source == source && _spaceBefore == itemBefore && _spaceAfter == itemAfter)
            return;

        (_source, _spaceBefore, _spaceAfter) = (source, itemBefore, itemAfter);
        Reset();
    }

    // Sizes are also cached outside of the measure pass, so an already invalid control has to forget them as well.
    private void Reset()
    {
        Text = null;
        _sizes.Clear();
        _minWidth = double.NaN;
        DropLayouts();
        InvalidateMeasure();
        Box.ContentChanged(this);
    }

    private void DropLayouts()
    {
        _natural?.Dispose();
        _wrapped?.Dispose();
        _natural = _wrapped = null;
        InvalidateVisual();
    }

    private string Transform()
    {
        var text = _source;
        if (Css.GetWhiteSpace(this) is WhiteSpace.Normal or WhiteSpace.NoWrap)
        {
            var inline = Parent is Box box && Css.GetDisplay(box) is Display.Block or Display.Inline;
            text = Collapse(text, inline && _spaceBefore, inline && _spaceAfter);
        }

        return Css.GetTextCase(this) == TextCase.Upper ? text.ToUpper(System.Globalization.CultureInfo.CurrentCulture) : text;
    }

    private static string Collapse(string text, bool keepBefore, bool keepAfter)
    {
        var builder = new StringBuilder(text.Length);
        var space = false;
        foreach (var c in text)
        {
            if (c is ' ' or '\n' or '\r' or '\t')
            {
                space = true;
                continue;
            }

            if (space && builder.Length > 0)
                _ = builder.Append(' ');
            else if (space && keepBefore)
                _ = builder.Append(HardSpace);

            space = false;
            _ = builder.Append(c);
        }

        if (space && keepAfter && (builder.Length > 0 || keepBefore))
            _ = builder.Append(HardSpace);

        return builder.ToString();
    }

    private Typeface _typeface => new(GetValue(TextElement.FontFamilyProperty), GetValue(TextElement.FontStyleProperty), GetValue(TextElement.FontWeightProperty));

    private bool _wraps => Css.GetWhiteSpace(this) is WhiteSpace.Normal or WhiteSpace.PreWrap;

    /// <summary>Lines of an inline box are never lower than the lines of the block around it.</summary>
    private double LineHeightFor(double size)
    {
        var height = Css.GetLineHeight(this) * size;
        for (var box = Parent as Box; box?.Parent is Box outer && Css.GetDisplay(box) == Display.Inline; box = outer)
        {
            if (Css.GetDisplay(outer) is Display.Block or Display.Inline)
                height = Math.Max(height, Css.GetLineHeight(outer) * outer.GetValue(TextElement.FontSizeProperty));
        }

        return height;
    }

    private TextLayout Build(string text, double width)
    {
        var size = GetValue(TextElement.FontSizeProperty);
        var lineHeight = LineHeightFor(size);
        var clamp = Css.GetLineClamp(this);
        var trims = Css.GetEllipsis(this) || clamp > 0;

        return new TextLayout(
            text,
            _typeface,
            size,
            GetValue(TextElement.ForegroundProperty),
            double.IsFinite(width) ? Css.GetTextAlign(this) : TextAlignment.Left,
            _wraps ? TextWrapping.Wrap : TextWrapping.NoWrap,
            trims ? TextTrimming.CharacterEllipsis : TextTrimming.None,
            maxWidth: width,
            lineHeight: lineHeight > 0 ? lineHeight : double.NaN,
            letterSpacing: Css.GetLetterSpacing(this) * size,
            maxLines: clamp,
            fontFeatures: Css.GetTabular(this) ? _tabular : null);
    }

    internal TextLayout NaturalLayout => _natural ??= Build(Text, double.PositiveInfinity);

    private TextLayout For(double width)
    {
        var left = Css.GetTextAlign(this) is TextAlignment.Left or TextAlignment.Start;
        if (Fits(NaturalLayout, width) && (left || !double.IsFinite(width)))
            return NaturalLayout;

        if (_wrapped is null || _wrappedWidth != width)
        {
            _wrapped?.Dispose();
            _wrapped = Build(Text, width);
            _wrappedWidth = width;
        }

        return _wrapped;
    }

    private static bool Fits(TextLayout layout, double width) => Math.Ceiling(layout.WidthIncludingTrailingWhitespace) <= width + 0.01;

    public Size SizeFor(Size available)
    {
        if (Text.Length == 0)
            return default;

        if (Fits(NaturalLayout, available.Width))
            return new Size(Math.Ceiling(NaturalLayout.WidthIncludingTrailingWhitespace), NaturalLayout.Height);

        if (!_sizes.TryGetValue(available.Width, out var size))
        {
            var layout = For(available.Width);
            size = new Size(Math.Min(Math.Ceiling(layout.WidthIncludingTrailingWhitespace), available.Width), layout.Height);
            if (_sizes.Count >= Box.MaxCachedSizes)
                _sizes.Clear();

            _sizes[available.Width] = size;
        }

        return size;
    }

    double IContentSized.FirstBaseline => Text.Length == 0 ? double.NaN : NaturalLayout.Baseline + Lift(NaturalLayout);

    double IContentSized.MinContentWidth
    {
        get
        {
            if (double.IsNaN(_minWidth))
                _minWidth = Text.Length == 0 ? 0 : _wraps ? LongestWord() : Math.Ceiling(NaturalLayout.WidthIncludingTrailingWhitespace);

            return _minWidth;
        }
    }

    private double LongestWord()
    {
        var words = Text.Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (words.Length <= 1)
            return Math.Ceiling(NaturalLayout.WidthIncludingTrailingWhitespace);

        double widest = 0;
        foreach (var word in words.OrderByDescending(w => w.Length).Take(3))
        {
            using var layout = Build(word, double.PositiveInfinity);
            widest = Math.Max(widest, Math.Ceiling(layout.WidthIncludingTrailingWhitespace));
        }

        return widest;
    }

    protected override Size MeasureOverride(Size availableSize) => SizeFor(availableSize);

    public override void Render(DrawingContext context)
    {
        if (Text.Length > 0)
        {
            var layout = For(Bounds.Width);
            layout.Draw(context, new Point(0, Lift(layout)));
        }
    }

    /// <summary>
    /// Avalonia keeps the ascent when a line is lower than its font and cuts only the bottom, a browser cuts both sides evenly.
    /// </summary>
    private double Lift(TextLayout layout)
    {
        var size = GetValue(TextElement.FontSizeProperty);
        if (LineHeightFor(size) <= 0 || !FontManager.Current.TryGetGlyphTypeface(_typeface, out var face))
            return 0;

        var metrics = face.Metrics;
        var natural = (metrics.Descent - metrics.Ascent + metrics.LineGap) * size / metrics.DesignEmHeight;
        return Math.Min(0, (layout.TextLines[0].Height - natural) / 2);
    }
}
