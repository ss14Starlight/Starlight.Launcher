using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Starlight.Launcher.UI.Native.Styling;

/// <summary>
/// Colours of the current theme. A colour is written as a name with an optional lightness shift and opacity,
/// both in percent: "primary", "primary/12", "bg+3/55". Also "#rrggbb/40", "mix(warning,white,55)" and "over(text/8,surface/82)".
/// </summary>
public sealed partial class LauncherTheme
{
    private readonly Dictionary<string, (Oklch Color, double Alpha)> _named;
    private readonly Dictionary<string, Color> _colors = [];
    private readonly Dictionary<string, IBrush> _brushes = [];

    public static LauncherTheme Current { get; private set; } = new(ThemePalettes.DefaultDark, ThemePalettes.All[ThemePalettes.DefaultDark]);

    public static event Action? Changed;

    public string Name { get; }

    public bool IsDark { get; }

    public static void Use(string name)
    {
        if (Current.Name == name)
            return;

        Current = new LauncherTheme(name, ThemePalettes.All[name]);
        Changed?.Invoke();
    }

    private LauncherTheme(string name, ThemePalette p)
    {
        Name = name;
        IsDark = p.IsDark;
        _named = new Dictionary<string, (Oklch, double)>
        {
            ["bg"] = (p.Background, 1),
            ["surface"] = (p.Surface, 1),
            ["text"] = (p.Text, 1),
            ["canvas-text"] = (p.IsDark ? new Oklch(1, 0, 0) : new Oklch(0, 0, 0), 1),
            ["text-primary"] = (p.Text, 0.95),
            ["text-secondary"] = (p.Text, 0.70),
            ["text-disabled"] = (p.Text, 0.38),
            ["drawer-background"] = (p.Background, 0.85),
            ["drawer-icon"] = (p.Text, 0.75),
            ["appbar-background"] = (p.Background, 0.75),
            ["divider"] = (p.Text, 0.12),
            ["lines-default"] = (p.Text, 0.20),
            ["lines-inputs"] = (p.Text, 0.30),
            ["action-default"] = (p.Text, 0.85),
            ["action-default-hover"] = (p.Text, 0.08),
            ["action-selected"] = (p.Text, 0.12),
            ["action-disabled"] = (p.Text, 0.26),
            ["action-disabled-background"] = (p.Text, 0.08),
            ["overlay-dark"] = (new Oklch(0.15, 0.01, 240), 0.5),
            ["primary-text"] = (p.PrimaryText, 1),
            ["secondary-text"] = (p.SecondaryText, 1),
            ["tertiary-text"] = (p.TertiaryText, 1),
            ["success-text"] = (new Oklch(0.98, 0, 0), 1),
            ["warning-text"] = (new Oklch(0.18, 0.02, 60), 1),
            ["error-text"] = (new Oklch(0.98, 0, 0), 1),
            ["info-text"] = (new Oklch(0.98, 0, 0), 1),
            ["primary"] = (p.Primary, 1),
            ["secondary"] = (p.Secondary, 1),
            ["tertiary"] = (p.Tertiary, 1),
            ["success"] = (p.Success, 1),
            ["warning"] = (p.Warning, 1),
            ["error"] = (p.Error, 1),
            ["info"] = (p.Info, 1),
            ["white"] = (new Oklch(1, 0, 0), 1),
            ["black"] = (new Oklch(0, 0, 0), 1),
        };
    }

    public Color Color(string expression)
    {
        if (!_colors.TryGetValue(expression, out var color))
            _colors[expression] = color = ParseColor(expression.Trim());

        return color;
    }

    /// <summary>
    /// A solid colour or a gradient: "linear(90,primary,secondary/50@60)" with an angle in degrees and stops in percent,
    /// "radial(35,30,60,60,primary/35,transparent@75)" with the centre and radii in percent.
    /// </summary>
    public IBrush Brush(string expression)
    {
        if (!_brushes.TryGetValue(expression, out var brush))
            _brushes[expression] = brush = ParseBrush(expression.Trim());

        return brush;
    }

    /// <summary>Shadows in the usual order "[inset] x y blur spread colour", separated by ";".</summary>
    public BoxShadows Shadows(string expression)
    {
        var shadows = expression.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(text =>
            {
                var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var inset = parts[0] == "inset";
                var values = inset ? parts[1..] : parts;
                return new BoxShadow
                {
                    IsInset = inset,
                    OffsetX = Number(values[0]),
                    OffsetY = Number(values[1]),
                    Blur = Number(values[2]),
                    Spread = Number(values[3]),
                    Color = Color(values[4]),
                };
            })
            .ToArray();
        return shadows.Length == 0 ? default : new BoxShadows(shadows[0], shadows[1..]);
    }

    private IBrush ParseBrush(string text)
    {
        if (TryCall(text, "linear", out var arguments))
        {
            var (start, end) = Number(arguments[0]) switch
            {
                90 => (new Point(0, 0), new Point(1, 0)),
                135 => (new Point(0, 0), new Point(1, 1)),
                180 => (new Point(0, 0), new Point(0, 1)),
                var angle => throw new FormatException($"Unsupported gradient angle {angle}"),
            };
            return new LinearGradientBrush
            {
                StartPoint = new RelativePoint(start, RelativeUnit.Relative),
                EndPoint = new RelativePoint(end, RelativeUnit.Relative),
                GradientStops = Stops(arguments[1..]),
            }
                .ToImmutable();
        }

        if (TryCall(text, "radial", out arguments))
        {
            var center = new RelativePoint(Number(arguments[0]) / 100, Number(arguments[1]) / 100, RelativeUnit.Relative);
            return new RadialGradientBrush
            {
                Center = center,
                GradientOrigin = center,
                RadiusX = new RelativeScalar(Number(arguments[2]) / 100, RelativeUnit.Relative),
                RadiusY = new RelativeScalar(Number(arguments[3]) / 100, RelativeUnit.Relative),
                GradientStops = Stops(arguments[4..]),
            }
                .ToImmutable();
        }

        return new ImmutableSolidColorBrush(Color(text));
    }

    private GradientStops Stops(string[] arguments)
    {
        var stops = new GradientStops();
        for (var i = 0; i < arguments.Length; i++)
        {
            var at = arguments[i].LastIndexOf('@');
            var name = at < 0 ? arguments[i] : arguments[i][..at];
            var offset = at < 0 ? (double)i / (arguments.Length - 1) : Number(arguments[i][(at + 1)..]) / 100;

            // Fade to the neighbour's colour, plain transparent is black and would leave a grey band.
            var color = name == "transparent"
                ? WithAlpha(Color(Neighbour(arguments, i)), 0)
                : Color(name);
            stops.Add(new GradientStop(color, offset));
        }

        return stops;
    }

    private static string Neighbour(string[] arguments, int index)
    {
        var text = arguments[index > 0 ? index - 1 : index + 1];
        var at = text.LastIndexOf('@');
        return at < 0 ? text : text[..at];
    }

    private Color ParseColor(string text)
    {
        if (text is "transparent" or "none")
            return default;

        if (TryCall(text, "mix", out var arguments))
        {
            var (first, second, share) = (Color(arguments[0]), Color(arguments[1]), Number(arguments[2]) / 100);
            return new Color(
                Blend(first.A, second.A), Blend(first.R, second.R), Blend(first.G, second.G), Blend(first.B, second.B));

            byte Blend(byte a, byte b) => (byte)Math.Round((a * share) + (b * (1 - share)));
        }

        if (TryCall(text, "over", out arguments))
        {
            var (top, bottom) = (Color(arguments[0]), Color(arguments[1]));
            var alpha = (top.A / 255d) + (bottom.A / 255d * (1 - (top.A / 255d)));
            return new Color((byte)Math.Round(alpha * 255), Over(top.R, bottom.R), Over(top.G, bottom.G), Over(top.B, bottom.B));

            byte Over(byte a, byte b)
                => (byte)Math.Round(((a * top.A / 255d) + (b * bottom.A / 255d * (1 - (top.A / 255d)))) / alpha);
        }

        var match = ColorPattern.Match(text);
        if (!match.Success)
            throw new FormatException($"'{text}' is not a colour");

        var opacity = match.Groups["alpha"].Success ? Number(match.Groups["alpha"].Value) / 100 : 1;
        var name = match.Groups["name"].Value;
        if (name[0] == '#')
        {
            var parsed = Avalonia.Media.Color.Parse(name);
            return WithAlpha(parsed, parsed.A / 255d * opacity);
        }

        if (!_named.TryGetValue(name, out var named))
            throw new FormatException($"Unknown colour '{name}' in '{text}'");

        var shift = match.Groups["shift"].Success ? Number(match.Groups["shift"].Value) / 100 : 0;
        return (named.Color with { Lightness = Math.Clamp(named.Color.Lightness + shift, 0, 1) }).ToColor(named.Alpha * opacity);
    }

    private static Color WithAlpha(Color color, double alpha) => new((byte)Math.Round(alpha * 255), color.R, color.G, color.B);

    private static bool TryCall(string text, string name, out string[] arguments)
    {
        arguments = [];
        if (!text.StartsWith(name + "(", StringComparison.Ordinal) || text[^1] != ')')
            return false;

        var result = new List<string>();
        var depth = 0;
        var start = name.Length + 1;
        for (var i = start; i < text.Length; i++)
        {
            if (text[i] == '(')
            {
                depth++;
            }
            else if (text[i] == ')' && i < text.Length - 1)
            {
                depth--;
            }
            else if (i == text.Length - 1 || (text[i] == ',' && depth == 0))
            {
                result.Add(text[start..i].Trim());
                start = i + 1;
            }
        }

        arguments = [.. result];
        return true;
    }

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^(?<name>#[0-9a-fA-F]{3,8}|[a-z][a-z-]*?)(?<shift>[+-][\d.]+)?(?:/(?<alpha>[\d.]+))?$")]
    private static partial Regex ColorPattern { get; }
}
