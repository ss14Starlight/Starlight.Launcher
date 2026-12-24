using System.ComponentModel;
using System.Globalization;

namespace Starlight.Launcher.UI.Native.Controls;

/// <summary>A layout length: pixels, a share of the parent, a share of the window, or their sum.</summary>
[TypeConverter(typeof(LengthConverter))]
public readonly record struct Length(double Pixels, double Percent = 0, double ViewportHeight = 0, bool IsAuto = false)
{
    public static readonly Length Auto = new(0, IsAuto: true);
    public static readonly Length Zero = new(0);

    public bool DependsOnParent => Percent != 0;

    /// <summary>Returns NaN when the length is automatic or depends on a size that is not known.</summary>
    public double Resolve(double parent, double viewportHeight)
    {
        if (IsAuto || (Percent != 0 && !double.IsFinite(parent)))
            return double.NaN;

        var value = Pixels + (ViewportHeight / 100 * viewportHeight);
        return Percent != 0 ? value + (Percent / 100 * parent) : value;
    }

    public static Length Parse(string text)
        => TryParse(text, out var length) ? length : throw new FormatException($"'{text}' is not a length");

    public static bool TryParse(string? text, out Length length)
    {
        length = Auto;
        var span = text.AsSpan().Trim();
        if (span is "" or "auto" or "none")
            return text is not null;

        if (span.StartsWith("calc(") && span[^1] == ')')
            span = span[5..^1].Trim();

        double pixels = 0, percent = 0, viewport = 0;
        var sign = 1;

        foreach (var range in span.Split(' '))
        {
            var part = span[range];
            switch (part)
            {
                case "":
                    continue;
                case "+":
                    sign = 1;
                    continue;
                case "-":
                    sign = -1;
                    continue;
            }

            if (part.EndsWith("%") && TryNumber(part[..^1], out var number))
                percent += sign * number;
            else if (part.EndsWith("vh") && TryNumber(part[..^2], out number))
                viewport += sign * number;
            else if (part.EndsWith("px") && TryNumber(part[..^2], out number))
                pixels += sign * number;
            else if (part.EndsWith("rem") && TryNumber(part[..^3], out number))
                pixels += sign * number * 16;
            else if (TryNumber(part, out number))
                pixels += sign * number;
            else
                return false;
        }

        length = new Length(pixels, percent, viewport);
        return true;
    }

    private static bool TryNumber(ReadOnlySpan<char> text, out double number)
        => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
}

public sealed class LengthConverter : TypeConverter
{
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) => sourceType == typeof(string);

    public override object ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
        => Length.Parse((string)value);
}

/// <summary>Columns of a grid, for example "200 1fr minmax(120,2fr)", "repeat(4,1fr)" or "fill(220)".</summary>
[TypeConverter(typeof(GridColumnsConverter))]
public sealed class GridColumns
{
    private readonly record struct Track(double Min, double Fraction);

    private readonly List<Track> _tracks = [];
    private double _autoMin;
    private bool _collapseEmpty;

    public static GridColumns Parse(string text)
    {
        var result = new GridColumns();
        foreach (var token in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.StartsWith("fill(", StringComparison.Ordinal) || token.StartsWith("fit(", StringComparison.Ordinal))
            {
                result._collapseEmpty = token[1] == 'i' && token[2] == 't';
                result._autoMin = Number(token[(token.IndexOf('(') + 1)..^1]);
            }
            else if (token.StartsWith("repeat(", StringComparison.Ordinal))
            {
                var comma = token.IndexOf(',');
                var track = ParseTrack(token[(comma + 1)..^1]);
                for (var i = 0; i < (int)Number(token[7..comma]); i++)
                    result._tracks.Add(track);
            }
            else
            {
                result._tracks.Add(ParseTrack(token));
            }
        }

        return result;
    }

    private static Track ParseTrack(string text)
    {
        if (text.StartsWith("minmax(", StringComparison.Ordinal))
        {
            var parts = text[7..^1].Split(',');
            return parts[1].EndsWith("fr", StringComparison.Ordinal)
                ? new Track(Number(parts[0]), Number(parts[1][..^2]))
                : new Track(Number(parts[1]), 0);
        }

        return text.EndsWith("fr", StringComparison.Ordinal) ? new Track(0, Number(text[..^2])) : new Track(Number(text), 0);
    }

    private static double Number(string text)
        => double.Parse(text.Replace("px", "", StringComparison.Ordinal), CultureInfo.InvariantCulture);

    internal double[] Resolve(double width, double gap, int itemCount)
    {
        if (_autoMin > 0)
        {
            var count = double.IsFinite(width) ? Math.Max(1, (int)((width + gap) / (_autoMin + gap))) : Math.Max(1, itemCount);
            if (_collapseEmpty)
                count = Math.Clamp(itemCount, 1, count);

            var size = double.IsFinite(width) ? (width - (gap * (count - 1))) / count : _autoMin;
            return [.. Enumerable.Repeat(Math.Max(0, size), count)];
        }

        var sizes = _tracks.ConvertAll(t => t.Min).ToArray();
        if (!double.IsFinite(width))
            return sizes;

        // Tracks whose minimum exceeds their share are frozen at the minimum, the rest divide what is left.
        var flexible = Enumerable.Range(0, _tracks.Count).Where(i => _tracks[i].Fraction > 0).ToList();
        while (flexible.Count > 0)
        {
            var taken = (gap * (_tracks.Count - 1)) + Enumerable.Range(0, sizes.Length).Except(flexible).Sum(i => sizes[i]);
            var unit = Math.Max(0, width - taken) / flexible.Sum(i => _tracks[i].Fraction);
            var frozen = flexible.FindAll(i => _tracks[i].Min > unit * _tracks[i].Fraction);
            if (frozen.Count == 0)
            {
                foreach (var i in flexible)
                    sizes[i] = unit * _tracks[i].Fraction;

                break;
            }

            _ = flexible.RemoveAll(frozen.Contains);
        }

        return sizes;
    }
}

public sealed class GridColumnsConverter : TypeConverter
{
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) => sourceType == typeof(string);

    public override object ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
        => GridColumns.Parse((string)value);
}
