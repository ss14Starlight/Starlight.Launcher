using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Starlight.Launcher.UI.Native.Controls;

namespace Starlight.Launcher.UI.Native.Styling;

internal static class TransitionParser
{
    private sealed class LengthTransition : InterpolatingTransitionBase<Length>
    {
        protected override Length Interpolate(double progress, Length from, Length to) => from.IsAuto || to.IsAuto
                ? to
                : new Length(
                from.Pixels + ((to.Pixels - from.Pixels) * progress),
                from.Percent + ((to.Percent - from.Percent) * progress),
                from.ViewportHeight + ((to.ViewportHeight - from.ViewportHeight) * progress));
    }

    /// <summary>Parses "Background 150ms ease, Opacity 0.2s linear 70ms".</summary>
    public static Transitions? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text == "none")
            return null;

        var transitions = new Transitions();
        foreach (var part in text.Split(',', StringSplitOptions.TrimEntries))
        {
            var words = part.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var transition = Create(words[0]);
            transition.Duration = Time(words[1]);
            if (words.Length > 2)
                transition.Easing = Ease(words[2]);

            if (words.Length > 3)
                transition.Delay = Time(words[3]);

            transitions.Add(transition);
        }

        return transitions;
    }

    private static TransitionBase Create(string property) => property switch
    {
        "Background" => new BrushTransition { Property = Border.BackgroundProperty },
        "BorderBrush" => new BrushTransition { Property = Border.BorderBrushProperty },
        "Foreground" => new BrushTransition { Property = TextElement.ForegroundProperty },
        "BoxShadow" => new BoxShadowsTransition { Property = Border.BoxShadowProperty },
        "Opacity" => new DoubleTransition { Property = Visual.OpacityProperty },
        "RenderTransform" => new TransformOperationsTransition { Property = Visual.RenderTransformProperty },
        "Width" => new LengthTransition { Property = Css.WidthProperty },
        "Height" => new LengthTransition { Property = Css.HeightProperty },
        "Left" => new LengthTransition { Property = Css.LeftProperty },
        "Top" => new LengthTransition { Property = Css.TopProperty },
        _ => throw new FormatException($"Property '{property}' has no transition"),
    };

    internal static TimeSpan Time(string text) => text.EndsWith("ms", StringComparison.Ordinal)
        ? TimeSpan.FromMilliseconds(double.Parse(text[..^2], CultureInfo.InvariantCulture))
        : TimeSpan.FromSeconds(double.Parse(text[..^1], CultureInfo.InvariantCulture));

    /// <summary>Names as in CSS, or the four numbers of a spline separated by ";".</summary>
    internal static Easing Ease(string text) => text switch
    {
        "linear" => new LinearEasing(),
        "ease" => new SplineEasing(0.25, 0.1, 0.25, 1),
        "ease-in" => new SplineEasing(0.42, 0, 1, 1),
        "ease-out" => new SplineEasing(0, 0, 0.58, 1),
        "ease-in-out" => new SplineEasing(0.42, 0, 0.58, 1),
        _ when text.Split(';') is { Length: 4 } p => new SplineEasing(Number(p[0]), Number(p[1]), Number(p[2]), Number(p[3])),
        _ => throw new FormatException($"Unknown easing '{text}'"),
    };

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);
}
