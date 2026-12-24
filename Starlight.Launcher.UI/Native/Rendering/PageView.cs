using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Starlight.Launcher.UI.Native.Background;
using Starlight.Launcher.UI.Native.Controls;

namespace Starlight.Launcher.UI.Native.Rendering;

/// <summary>"sl-page-view", shows the current page and animates the change to the next one.</summary>
internal sealed class PageView : Panel, IContentHost
{
    /// <summary>State of a page at one end of the animation: offset in page widths, scale and opacity.</summary>
    private readonly record struct Pose(double Offset, double Scale, double Opacity);

    /// <summary>How one of the two pages moves. Delay and length are shares of the whole duration.</summary>
    private sealed record Motion(Pose From, Pose To, double Delay, double Length, Easing Easing);

    private const double CameraStep = 0.55;
    private const double Slide = 0.14;
    private const double AuthZoom = 2.4;

    // Pages next to each other on the navigation bar, the first and the last one are neighbours too.
    private static readonly string[] _pages = ["/", "/servers", "/hub", "/local-server", "/settings"];

    private static readonly TimeSpan _fade = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan _step = TimeSpan.FromMilliseconds(420);
    private static readonly TimeSpan _extraStep = TimeSpan.FromMilliseconds(160);
    private static readonly TimeSpan _zoom = TimeSpan.FromMilliseconds(700);

    private static readonly Pose _rest = new(0, 1, 1);
    private static readonly Easing _slideEasing = new SplineEasing(0.65, 0, 0.35, 1);
    private static readonly Easing _leaveEasing = new SplineEasing(0.4, 0, 1, 1);
    private static readonly Easing _enterEasing = new SplineEasing(0, 0, 0.2, 1);

    private readonly Image _snapshot = new() { IsHitTestVisible = false, IsVisible = false, Stretch = Stretch.Fill };
    private RenderTargetBitmap? _picture;
    private int _run;

    public static PageView? Current { get; private set; }

    public Box Content { get; } = new() { Element = "page" };

    public PageView()
    {
        ClipToBounds = true;
        Css.SetDisplay(Content, Display.Flex);
        Css.SetDirection(Content, Direction.Column);
        Children.Add(_snapshot);
        Children.Add(Content);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Current = this;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _run++;
        Finish();
        if (Current == this)
            Current = null;
    }

    /// <summary>Takes a picture of the page that is about to be replaced and starts the animation.</summary>
    public void Leave(string from, string to)
    {
        var top = TopLevel.GetTopLevel(this);
        if (from == to || top is null || Bounds.Width < 1 || Bounds.Height < 1)
            return;

        _run++;
        Finish();

        var scaling = top.RenderScaling;
        _picture = new RenderTargetBitmap(
            PixelSize.FromSize(Content.Bounds.Size, scaling),
            new Vector(96 * scaling, 96 * scaling));
        _picture.Render(Content);
        _snapshot.Source = _picture;
        _snapshot.IsVisible = true;

        var background = AnimatedBackground.Current;
        var moves = background is { IsAnimated: true };
        var steps = Steps(from, to);
        var (zoomFrom, zoomTo) = (ZoomOf(from), ZoomOf(to));

        Motion leave, enter;
        TimeSpan duration;
        if (moves && zoomFrom != zoomTo)
        {
            var inwards = zoomTo > zoomFrom;
            duration = _zoom;
            leave = new(_rest, new(0, inwards ? 1.35 : 0.85, 0), 0, inwards ? 0.55 : 0.5, _leaveEasing);
            enter = new(new(0, inwards ? 0.82 : 1.2, 0), _rest, 0.4, 0.6, _enterEasing);
        }
        else if (moves && steps != 0)
        {
            var side = Math.Sign(steps) * Slide;
            duration = _step + (_extraStep * (Math.Abs(steps) - 1));
            leave = new(_rest, new(-side, 1, 0), 0, 1, _slideEasing);
            enter = new(new(side, 1, 0), _rest, 0, 1, _slideEasing);
        }
        else
        {
            duration = _fade;
            leave = new(_rest, new(0, 1, 0), 0, 1, _slideEasing);
            enter = new(new(0, 1, 0), _rest, 0, 1, _slideEasing);
        }

        background?.Fly(-steps * CameraStep, zoomTo, duration);
        Play(top, leave, enter, duration);
    }

    private static double ZoomOf(string path) => path == "/auth" ? AuthZoom : 1;

    private static int Steps(string from, string to)
    {
        var (a, b) = (Array.IndexOf(_pages, from), Array.IndexOf(_pages, to));
        if (a < 0 || b < 0)
            return 0;

        var distance = b - a;
        return Math.Abs(distance) == _pages.Length - 1 ? -Math.Sign(distance) : distance;
    }

    private void Play(TopLevel top, Motion leave, Motion enter, TimeSpan duration)
    {
        var run = _run;
        TimeSpan? start = null;
        Show(_snapshot, leave, 0);
        Show(Content, enter, 0);
        top.RequestAnimationFrame(Tick);

        void Tick(TimeSpan now)
        {
            if (run != _run)
                return;

            start ??= now;
            var progress = (now - start.Value) / duration;
            if (progress >= 1)
            {
                Finish();
                return;
            }

            Show(_snapshot, leave, progress);
            Show(Content, enter, progress);
            top.RequestAnimationFrame(Tick);
        }
    }

    private void Show(Control control, Motion motion, double progress)
    {
        var t = motion.Easing.Ease(Math.Clamp((progress - motion.Delay) / motion.Length, 0, 1));
        var offset = double.Lerp(motion.From.Offset, motion.To.Offset, t) * Bounds.Width;
        var scale = double.Lerp(motion.From.Scale, motion.To.Scale, t);
        control.Opacity = double.Lerp(motion.From.Opacity, motion.To.Opacity, t);
        control.RenderTransform = new MatrixTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(offset, 0));
    }

    private void Finish()
    {
        _snapshot.IsVisible = false;
        _snapshot.Source = null;
        _picture?.Dispose();
        _picture = null;
        Content.ClearValue(OpacityProperty);
        Content.ClearValue(RenderTransformProperty);
    }
}
