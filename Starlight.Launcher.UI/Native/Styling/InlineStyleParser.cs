using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Starlight.Launcher.UI.Native.Controls;

namespace Starlight.Launcher.UI.Native.Styling;

/// <summary>
/// Understands the few properties components set through the "style" attribute, mostly sizes computed at run time.
/// Colours are written as in <see cref="LauncherTheme"/>.
/// </summary>
internal static class InlineStyleParser
{
    public static IReadOnlyList<KeyValuePair<AvaloniaProperty, object?>> Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [];

        var result = new List<KeyValuePair<AvaloniaProperty, object?>>();
        foreach (var declaration in text.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = declaration.IndexOf(':', StringComparison.Ordinal);
            var (name, value) = (declaration[..colon].TrimEnd(), declaration[(colon + 1)..].TrimStart());
            var (property, parsed) = Convert(name, value);
            result.Add(new(property, parsed));
        }

        return result;
    }

    private static (AvaloniaProperty, object?) Convert(string name, string value) => name switch
    {
        "width" => (Css.WidthProperty, Length.Parse(value)),
        "height" => (Css.HeightProperty, Length.Parse(value)),
        "min-width" => (Css.MinWidthProperty, Length.Parse(value)),
        "max-width" => (Css.MaxWidthProperty, Length.Parse(value)),
        "min-height" => (Css.MinHeightProperty, Length.Parse(value)),
        "max-height" => (Css.MaxHeightProperty, Length.Parse(value)),
        "left" => (Css.LeftProperty, Length.Parse(value)),
        "top" => (Css.TopProperty, Length.Parse(value)),
        "margin" => (Layoutable.MarginProperty, Sides(value)),
        "padding" => (Decorator.PaddingProperty, Sides(value)),
        "background" => (Border.BackgroundProperty, new Paint(value)),
        "border-style" => (Css.BorderDashedProperty, value == "dashed"),
        "color" => (TextElement.ForegroundProperty, new Paint(value)),
        "box-shadow" => (Border.BoxShadowProperty, new Shadow(value)),
        "border-radius" => (Border.CornerRadiusProperty, new CornerRadius(Number(value))),
        "opacity" => (Visual.OpacityProperty, Number(value)),
        "font-size" => (TextElement.FontSizeProperty, Number(value)),
        "white-space" => (Css.WhiteSpaceProperty, value == "pre-wrap" ? WhiteSpace.PreWrap : WhiteSpace.NoWrap),
        "font-variant-numeric" => (Css.TabularProperty, value == "tabular-nums"),
        "text-align" => (Css.TextAlignProperty, value == "right" ? TextAlignment.Right : TextAlignment.Center),
        "transform" => (Visual.RenderTransformProperty, Avalonia.Media.Transformation.TransformOperations.Parse(value)),
        _ => throw new FormatException($"Unsupported inline style '{name}: {value}'"),
    };

    private static Thickness Sides(string value)
    {
        var parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Number).ToArray();
        return parts.Length switch
        {
            1 => new Thickness(parts[0]),
            2 => new Thickness(parts[1], parts[0]),
            3 => new Thickness(parts[1], parts[0], parts[1], parts[2]),
            _ => new Thickness(parts[3], parts[0], parts[1], parts[2]),
        };
    }

    private static double Number(string text)
        => double.Parse(text.Replace("px", "", StringComparison.Ordinal), CultureInfo.InvariantCulture);
}
