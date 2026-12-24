using Avalonia;
using Avalonia.Animation;
using Avalonia.Media;
using Avalonia.Media.Transformation;
using Avalonia.Styling;

namespace Starlight.Launcher.UI.Native.Styling;

/// <summary>Key frame animations that styles refer to by name.</summary>
public static class Animations
{
    // Avalonia itself animates only the parts of a transform, not "RenderTransform" as a whole.
    private sealed class TransformAnimator : InterpolatingAnimator<ITransform?>
    {
        public override ITransform? Interpolate(double progress, ITransform? oldValue, ITransform? newValue)
            => TransformOperations.Interpolate(oldValue as TransformOperations ?? TransformOperations.Identity, newValue as TransformOperations ?? TransformOperations.Identity, progress);
    }

    private sealed class LengthAnimator : InterpolatingAnimator<Controls.Length>
    {
        public override Controls.Length Interpolate(double progress, Controls.Length oldValue, Controls.Length newValue)
            => new(double.Lerp(oldValue.Pixels, newValue.Pixels, progress), double.Lerp(oldValue.Percent, newValue.Percent, progress));
    }

    static Animations()
    {
        Animation.RegisterCustomAnimator<ITransform?, TransformAnimator>();
        Animation.RegisterCustomAnimator<Controls.Length, LengthAnimator>();
    }

    /// <summary>Creates an animation from its name, optionally followed by another duration: "spin 0.8s".</summary>
    public static Animation Create(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var animation = words[0] switch
        {
            "spin" => Loop(800, "linear", false, At(0, null, "rotate(0deg)"), At(1, null, "rotate(360deg)")),
            "pulse" => Loop(1600, "ease-in-out", false, At(0, 0.4), At(0.5, 1), At(1, 0.4)),
            "skeleton" => Loop(1500, "ease-in-out", false, At(0, 1), At(0.5, 0.4), At(1, 1)),
            "sweep" => Loop(1300, "ease-in-out", false, Left(0, -40), Left(1, 100)),
            "twinkle" => Loop(5000, "ease-in-out", true, At(0, 0.55), At(1, 0.95)),
            "nebula" => Loop(42000, "ease-in-out", true,
                At(0, null, "translate(-28px,-11px) scale(1)"),
                At(0.5, null, "translate(28px,22px) scale(1.06)"),
                At(1, null, "translate(-14px,22px) scale(1)")),
            "fade-up" => Once(250, "ease", At(0, 0, "translateY(8px)"), At(1, 1, "translateY(0px)")),
            "fade-in" => Once(200, "ease", At(0, 0), At(1, 1)),
            "pop" => Once(300, "ease", At(0, 0, "translateY(6px) scale(0.98)"), At(1, 1, "translateY(0px) scale(1)")),
            "rise" => Once(500, "0.16;1;0.3;1", At(0, 0, "translateY(18px) scale(0.98)"), At(1, 1, "translateY(0px) scale(1)")),
            "dialog" => Once(225, "0;0;0.2;1", At(0, 0, "scale(0.9)"), At(1, 1, "scale(1)")),
            "popover" => Once(150, "0;0;0.2;1", At(0, 0, "translateY(-4px)"), At(1, 1, "translateY(0px)")),
            _ => throw new FormatException($"Unknown animation '{words[0]}'"),
        };

        if (words.Length > 1)
            animation.Duration = TransitionParser.Time(words[1]);

        return animation;
    }

    private static Animation Once(double milliseconds, string easing, params KeyFrame[] frames)
        => Fill(new Animation { Duration = TimeSpan.FromMilliseconds(milliseconds), Easing = TransitionParser.Ease(easing) }, frames);

    private static Animation Loop(double milliseconds, string easing, bool alternate, params KeyFrame[] frames)
    {
        var animation = Once(milliseconds, easing, frames);
        animation.IterationCount = new IterationCount(ulong.MaxValue);
        animation.PlaybackDirection = alternate ? PlaybackDirection.Alternate : PlaybackDirection.Normal;
        return animation;
    }

    private static Animation Fill(Animation animation, KeyFrame[] frames)
    {
        foreach (var frame in frames)
            animation.Children.Add(frame);

        return animation;
    }

    private static KeyFrame At(double cue, double? opacity, string? transform = null)
    {
        var frame = new KeyFrame { Cue = new Cue(cue) };
        if (opacity is { } value)
            frame.Setters.Add(new Setter(Visual.OpacityProperty, value));

        if (transform is not null)
            frame.Setters.Add(new Setter(Visual.RenderTransformProperty, TransformOperations.Parse(transform)));

        return frame;
    }

    private static KeyFrame Left(double cue, double percent)
        => new() { Cue = new Cue(cue), Setters = { new Setter(Controls.Css.LeftProperty, new Controls.Length(0, percent)) } };
}
