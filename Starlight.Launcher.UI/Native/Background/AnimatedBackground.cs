using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.VisualTree;
using Starlight.Launcher.UI.Native.Rendering;
using Starlight.Launcher.UI.Native.Styling;

namespace Starlight.Launcher.UI.Native.Background;

/// <summary>Drifting points with links between close ones, sprites of the holiday themes and slow colour spots.</summary>
internal sealed class AnimatedBackground : Control, INativeElement
{
    /// <summary>Part of the field that lies at one depth, closer layers are bigger and faster.</summary>
    private readonly record struct Layer(double Share, double Scale, double Speed, double Opacity = 1);

    private readonly record struct Dot(double X, double Y, double Radius, double Twinkle);

    private const double FramesPerSecond = 20;

    private const double SpotsScale = 1 / 8d;
    private const double SpotsInterval = 0.5;

    // Units of the original animation: 60000 steps in 20 minutes.
    private const double StepsPerSecond = 50;

    // Steps of the brightness of links, each has its own pen.
    private const int LinkLevels = 12;

    private static readonly Layer[] _dotLayers = [new(0.55, 0.6, 0.5), new(0.30, 1, 1), new(0.15, 1.8, 1.8)];
    private static readonly Layer[] _spriteLayers = [new(0.45, 0.55, 0.45, 0.55), new(0.35, 1, 1, 0.85), new(0.20, 1.6, 1.7, 1)];
    private static readonly Easing _flight = new CubicEaseInOut();

    private readonly Dictionary<string, Geometry> _shapes = [];
    private readonly Dictionary<Color, ImmutableRadialGradientBrush> _glows = [];
    private readonly List<Dot> _dots = [];
    private StarScene _scene = StarScene.Default;
    private RenderTargetBitmap? _spots;
    private (LauncherTheme Theme, Size Size, double Time)? _spotsState;
    private bool _running;
    private double _lastFrame = double.NegativeInfinity;
    private double? _previous;

    // Starts away from zero, there all orbits are lined up.
    private double _time = 40;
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
                _scene = StarScene.For(value as string);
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
        _spots?.Dispose();
        _spots = null;
        _spotsState = null;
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
        if (_flightPath is null && seconds - _lastFrame < (1 / FramesPerSecond) - 0.002)
            return;

        var passed = Math.Min(0.1, seconds - (_previous ?? seconds));
        _previous = _lastFrame = seconds;
        _time += passed;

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
        var spots = Spots(theme, area);
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.LowQuality }))
            context.DrawImage(spots, new Rect(spots.Size), area);

        DrawDots(context, theme, area.Size);
        if (HolidaySprites.All.TryGetValue(theme.Name, out var field))
            DrawSprites(context, theme, field, area.Size);
    }

    private RenderTargetBitmap Spots(LauncherTheme theme, Rect area)
    {
        if (_spots is { } current
            && _spotsState is { } state
            && state.Theme == theme
            && state.Size == area.Size
            && _time - state.Time < SpotsInterval)
        {
            return current;
        }

        var pixels = PixelSize.FromSize(area.Size, SpotsScale);
        var picture = new RenderTargetBitmap(new PixelSize(Math.Max(1, pixels.Width), Math.Max(1, pixels.Height)));
        using (var context = picture.CreateDrawingContext())
        using (context.PushTransform(Matrix.CreateScale(picture.Size.Width / area.Width, picture.Size.Height / area.Height)))
        {
            context.FillRectangle(theme.Brush("bg-1.5"), area);
            DrawSpots(context, theme, area);
            DrawShimmer(context, theme, area);
        }

        _spots?.Dispose();
        _spots = picture;
        _spotsState = (theme, area.Size, _time);
        return picture;
    }

    private void DrawSpots(DrawingContext context, LauncherTheme theme, Rect area)
    {
        var phase = _time / 90 % 1 * 3;
        ReadOnlySpan<(double X, double Y, double Scale)> path = [(0, 0, 1), (-0.03, 0.02, 1.04), (0.02, -0.02, 1.08), (0, 0, 1)];
        var (x, y, scale) = path[(int)phase];
        var (targetX, targetY, targetScale) = path[(int)phase + 1];
        var t = phase % 1;

        var calculatedScale = 1.2 * (scale + ((targetScale - scale) * t));
        var size = new Size(area.Width * calculatedScale, area.Height * calculatedScale);
        var origin = new Point(
            ((area.Width - size.Width) / 2) + ((x + ((targetX - x) * t)) * size.Width),
            ((area.Height - size.Height) / 2) + ((y + ((targetY - y) * t)) * size.Height));

        Spot(0.2, 0.2, 1000, 700, "primary+10/12");
        Spot(0.8, 0.8, 900, 600, "secondary+12/10");
        Spot(0.6, 0.3, 700, 500, "tertiary+8/8");

        void Spot(double x, double y, double radiusX, double radiusY, string color)
            => DrawSpot(context, theme, origin + new Vector(size.Width * x, size.Height * y), radiusX, radiusY, color);
    }

    private void DrawShimmer(DrawingContext context, LauncherTheme theme, Rect area)
    {
        var slide = _time / 71 % 1;
        var scale = 1 + (0.04 * slide);
        var origin = new Point((-0.02 + (0.04 * slide) + ((1 - scale) / 2)) * area.Width, (1 - scale) / 2 * area.Height);

        using var fade = context.PushOpacity(0.35 + (0.3 * (_time / 113 % 1)));
        Spot(0.25, 0.20, 0.60, 0.50, "primary+12/10");
        Spot(0.80, 0.85, 0.55, 0.45, "secondary+12/8");

        void Spot(double x, double y, double radiusX, double radiusY, string color)
            => DrawSpot(
                context,
                theme,
                origin + new Vector(area.Width * scale * x, area.Height * scale * y),
                area.Width * scale * radiusX,
                area.Height * scale * radiusY,
                color);
    }

    private static void DrawSpot(DrawingContext context, LauncherTheme theme, Point center, double radiusX, double radiusY, string color)
        => context.DrawEllipse(theme.Brush($"radial(50,50,50,50,{color}@0,transparent@100)"), null, center, radiusX * 0.7, radiusY * 0.7);

    private void DrawDots(DrawingContext context, LauncherTheme theme, Size size)
    {
        var scene = _scene;
        var frame = _time * StepsPerSecond * scene.Speed;
        var center = new Point(size.Width / 2, size.Height / 2);
        var color = theme.Color(scene.DotColor);
        var index = 0;
        _dots.Clear();

        foreach (var layer in _dotLayers)
        {
            var zoom = 1 + ((_zoom - 1) * layer.Speed);
            var count = (int)Math.Round(scene.Points * layer.Share);
            for (var i = 0; i < count; i++)
            {
                var random = new SeededRandom(scene.Seed, index++);
                var startX = random.Next() * size.Width;
                var startY = random.Next() * size.Height;
                var directionX = (random.Next() * 2) - 1 + scene.DriftX;
                var directionY = (random.Next() * 2) - 1 + scene.DriftY;
                var radius = scene.DotSize * layer.Scale * (0.6 + (random.Next() * 0.8)) * Math.Sqrt(zoom);

                double x, y;
                if (scene.Orbit)
                {
                    var orbit = new Vector(center.X - startX, center.Y - startY).Length;
                    var angle = (random.Next() * Math.Tau)
                        + (frame * (0.5 + random.Next()) * layer.Speed * 0.02)
                        + (_cameraX / size.Width * Math.PI * layer.Speed);
                    x = center.X + (orbit * Math.Cos(angle));
                    y = center.Y + (orbit * Math.Sin(angle));
                }
                else
                {
                    x = Wrap(startX + (directionX * frame * layer.Speed) + (_cameraX * layer.Speed), size.Width);
                    y = Wrap(startY + (directionY * frame * layer.Speed), size.Height);
                }

                x = center.X + ((x - center.X) * zoom);
                y = center.Y + ((y - center.Y) * zoom);

                var phase = random.Next() * Math.Tau;
                var rate = 0.045 * scene.TwinkleSpeed * (0.6 + (random.Next() * 0.9));
                var twinkle = 1 - scene.Twinkle + (scene.Twinkle * (0.5 + (0.5 * Math.Sin((frame * rate) + phase))));
                _dots.Add(new Dot(x, y, radius, twinkle));

                var point = new Point(x, y);
                if (layer.Scale >= 1)
                    DrawGlow(context, color, point, radius + (scene.Glow * radius * 4 * twinkle), twinkle * 0.5);

                var shown = radius * (0.9 + (0.1 * twinkle));
                context.DrawEllipse(Faded(color, twinkle), null, point, shown, shown);
            }
        }

        DrawLinks(context, theme.Color(scene.LineColor), scene.LineOpacity, scene.LinkDistance * _zoom);
    }

    private void DrawLinks(DrawingContext context, Color color, double opacity, double distance)
    {
        // Separate lines, one shape with all of them would be rasterized on the processor.
        var pens = new ImmutablePen?[LinkLevels];

        for (var i = 0; i < _dots.Count; i++)
        {
            var a = _dots[i];
            for (var j = i + 1; j < _dots.Count; j++)
            {
                var b = _dots[j];
                var dx = a.X - b.X;
                var dy = a.Y - b.Y;
                var squared = (dx * dx) + (dy * dy);
                if (squared >= distance * distance)
                    continue;

                var level = Math.Min(LinkLevels - 1, (int)((1 - (Math.Sqrt(squared) / distance)) * LinkLevels));
                context.DrawLine(pens[level] ??= PenFor(level), new Point(a.X, a.Y), new Point(b.X, b.Y));
            }
        }

        ImmutablePen PenFor(int level)
        {
            var closeness = (level + 0.5) / LinkLevels;
            return new ImmutablePen(Faded(color, opacity * (0.35 + (0.65 * closeness)) * 0.88), Math.Max(0.75, closeness * 2));
        }
    }

    private void DrawSprites(DrawingContext context, LauncherTheme theme, SpriteField field, Size size)
    {
        var frame = _time * StepsPerSecond;
        var center = new Point(size.Width / 2, size.Height / 2);
        var pad = 80 * field.Size;
        var width = size.Width + (pad * 2);
        var height = size.Height + (pad * 2);
        var weights = field.Shapes.Sum(s => s.Weight);
        var index = 0;

        foreach (var layer in _spriteLayers)
        {
            var zoom = 1 + ((_zoom - 1) * layer.Speed);
            var count = (int)Math.Round(field.Count * layer.Share);
            for (var i = 0; i < count; i++)
            {
                var random = new SeededRandom(field.Seed, index++);
                var shape = Pick(field.Shapes, random.Next() * weights);
                var startX = random.Next() * width;
                var startY = random.Next() * height;
                var scale = field.Size * layer.Scale * (1 - (field.SizeVariation / 2) + (random.Next() * field.SizeVariation)) * Math.Sqrt(zoom);
                var velocityX = (field.VelocityX + ((random.Next() - 0.5) * 0.25)) * layer.Speed;
                var velocityY = (field.VelocityY + ((random.Next() - 0.5) * 0.25)) * layer.Speed;

                var x = Wrap(startX + (velocityX * frame) + (_cameraX * layer.Speed), width) - pad;
                var y = Wrap(startY + (velocityY * frame), height) - pad;
                x = center.X + ((x - center.X) * zoom);
                y = center.Y + ((y - center.Y) * zoom);
                x += Math.Sin((frame * 0.02 * field.SwaySpeed) + (random.Next() * Math.Tau)) * field.Sway * scale;

                var rotation = (random.Next() * Math.Tau) + (frame * 0.004 * field.Spin * (random.Next() < 0.5 ? -1 : 1));
                var phase = random.Next() * Math.Tau;
                var rate = 0.04 * field.TwinkleSpeed * (0.6 + (random.Next() * 0.8));
                var twinkle = 1 - field.Twinkle + (field.Twinkle * (0.5 + (0.5 * Math.Sin((frame * rate) + phase))));

                using var fade = context.PushOpacity(field.Opacity * layer.Opacity * twinkle);
                using var transform = context.PushTransform(
                    Matrix.CreateScale(scale, scale) * Matrix.CreateRotation(rotation) * Matrix.CreateTranslation(x, y));

                if (field.Glow > 0)
                    DrawGlow(context, theme.Color(shape.Fill), default, 16 + (field.Glow * 12 * twinkle), 0.5);

                var fill = theme.Brush(shape.Fill);
                if (shape.StrokeWidth > 0)
                    context.DrawGeometry(null, new Pen(fill, shape.StrokeWidth, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), Shape(shape.Path));
                else
                    context.DrawGeometry(fill, null, Shape(shape.Path));

                if (shape is { Detail: { } detail, DetailFill: { } detailFill })
                    context.DrawGeometry(theme.Brush(detailFill), null, Shape(detail));
            }
        }
    }

    private static SpriteShape Pick(IReadOnlyList<SpriteShape> shapes, double position)
    {
        foreach (var shape in shapes)
        {
            position -= shape.Weight;
            if (position <= 0)
                return shape;
        }

        return shapes[^1];
    }

    private Geometry Shape(string path)
    {
        if (!_shapes.TryGetValue(path, out var geometry))
            _shapes[path] = geometry = Geometry.Parse("F1 " + path);

        return geometry;
    }

    private void DrawGlow(DrawingContext context, Color color, Point center, double radius, double opacity)
        => context.DrawEllipse(Glow(Alpha(color, opacity)), null, center, radius, radius);

    private ImmutableRadialGradientBrush Glow(Color color)
    {
        if (!_glows.TryGetValue(color, out var brush))
        {
            _glows[color] = brush = new ImmutableRadialGradientBrush(
                [new ImmutableGradientStop(0, color), new ImmutableGradientStop(1, Alpha(color, 0))],
                radiusX: new RelativeScalar(0.5, RelativeUnit.Relative),
                radiusY: new RelativeScalar(0.5, RelativeUnit.Relative));
        }

        return brush;
    }

    private static Color Alpha(Color color, double opacity) => new((byte)(color.A * opacity), color.R, color.G, color.B);

    private static ImmutableSolidColorBrush Faded(Color color, double opacity) => new(Alpha(color, opacity));

    private static double Wrap(double value, double size) => ((value % size) + size) % size;

    /// <summary>The generator of the original scripts, the fields have to stay the same.</summary>
    private struct SeededRandom(int seed, int index)
    {
        private int _state = unchecked((int)((seed * 2654435761L) + (index * 40503L) + 1));

        public double Next()
        {
            unchecked
            {
                _state += 0x6D2B79F5;
                var t = (_state ^ (int)((uint)_state >> 15)) * (1 | _state);
                t = (t + ((t ^ (int)((uint)t >> 7)) * (61 | t))) ^ t;
                return (uint)(t ^ (int)((uint)t >> 14)) / 4294967296d;
            }
        }
    }
}
