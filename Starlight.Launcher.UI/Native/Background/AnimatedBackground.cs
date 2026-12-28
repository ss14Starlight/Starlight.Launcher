using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Starlight.Launcher.UI.Native.Rendering;
using Starlight.Launcher.UI.Native.Styling;

namespace Starlight.Launcher.UI.Native.Background;

/// <summary>Swarm of particles that takes a different figure on every page, slow colour spots and sprites of the holiday themes.</summary>
internal sealed class AnimatedBackground : Control, INativeElement
{
    private const double FramesPerSecond = 20;

    private const double SidePush = 0.55;
    private const double ZoomPush = 0.8;

    private static readonly Easing _flight = new CubicEaseInOut();

    private readonly Swarm _swarm = new(Formations.For(null));
    private readonly SwarmPainter _painter = new();
    private readonly SpriteLayer _sprites = new();
    private bool _running;
    private double _lastFrame = double.NegativeInfinity;
    private double? _previous;
    private double _time = 40;

    private double _passed;

    private double _cameraX;
    private double _zoom = 1;
    private (double FromX, double ToX, double FromZoom, double ToZoom, double Duration, double Elapsed)? _flightPath;

    /// <summary>The background of the window, moved by page transitions.</summary>
    public static AnimatedBackground? Current { get; private set; }

    /// <summary>Whether the user wants the background to move.</summary>
    public bool IsAnimated
    {
        get;
        set
        {
            field = value;
            if (!value)
                _swarm.Settle();

            InvalidateVisual();
            Run();
        }
    }

    /// <summary>Set while nobody can see the window.</summary>
    public bool IsPaused
    {
        get;
        set
        {
            field = value;
            Run();
        }
    }

    public void SetAttribute(string name, object? value)
    {
        switch (name)
        {
            case "scene":
                _swarm.Form(Formations.For(value as string));
                if (!IsAnimated || IsPaused)
                    _swarm.Settle();

                InvalidateVisual();
                break;
            case "animated":
                IsAnimated = value is true;
                break;
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Current = this;
        IsPaused = this.FindAncestorOfType<NativeHost>() is { IsPaused: true };
        LauncherTheme.Changed += InvalidateVisual;
        Run();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        LauncherTheme.Changed -= InvalidateVisual;
        if (Current == this)
            Current = null;
    }

    /// <summary>Moves the camera by the given number of page widths and to another zoom.</summary>
    public void Fly(double pages, double zoom, TimeSpan duration)
    {
        if (!IsAnimated)
        {
            _zoom = zoom;
            InvalidateVisual();
            return;
        }

        _swarm.Push(Math.Clamp(pages, -1.2, 1.2) * SidePush, Math.Sign(zoom - _zoom) * ZoomPush);
        _flightPath = (_cameraX, _cameraX + (pages * Bounds.Width), _zoom, zoom, duration.TotalSeconds, 0);
        Run();
    }

    private void Run()
    {
        if (_running || !IsAnimated || IsPaused || TopLevel.GetTopLevel(this) is not { } top)
            return;

        _running = true;
        _previous = null;
        top.RequestAnimationFrame(Tick);
    }

    private void Tick(TimeSpan now)
    {
        if (!IsAnimated || IsPaused || TopLevel.GetTopLevel(this) is not { } top)
        {
            _running = false;
            return;
        }

        top.RequestAnimationFrame(Tick);
        var seconds = now.TotalSeconds;
        if (_flightPath is null && !_swarm.IsMoving && seconds - _lastFrame < (1 / FramesPerSecond) - 0.002)
            return;

        var passed = Math.Min(0.1, seconds - (_previous ?? seconds));
        _previous = _lastFrame = seconds;
        _time += passed;
        _passed += passed;

        if (_flightPath is { } flight)
        {
            flight.Elapsed += passed;
            var progress = Math.Min(1, flight.Elapsed / flight.Duration);
            var eased = _flight.Ease(progress);
            _cameraX = flight.FromX + ((flight.ToX - flight.FromX) * eased);
            _zoom = flight.FromZoom + ((flight.ToZoom - flight.FromZoom) * eased);
            _flightPath = progress >= 1 ? null : flight;
        }

        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var area = new Rect(Bounds.Size);
        if (area.Width <= 0 || area.Height <= 0)
            return;

        var theme = LauncherTheme.Current;
        using var clip = context.PushClip(area);
        context.FillRectangle(theme.Brush("bg-1.5"), area);

        _swarm.Advance(_time, _passed, area.Width / area.Height);
        _passed = 0;
        context.Custom(_painter.Paint(_swarm, theme, area.Size, _time));

        if (HolidaySprites.All.TryGetValue(theme.Name, out var field))
            _sprites.Draw(context, theme, field, area.Size, _time, _cameraX, _zoom);
    }
}
