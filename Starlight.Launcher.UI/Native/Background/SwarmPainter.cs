using Avalonia;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;
using Starlight.Launcher.UI.Native.Styling;

namespace Starlight.Launcher.UI.Native.Background;

internal sealed class SwarmPainter
{
    private readonly record struct Colors(LauncherTheme Theme, SKColor[] Tints, SKColor[] Washes);

    private const int TintSteps = 32;
    private const double DotRadius = 1.35;
    private const double LineWidth = 1.1;

    private const double GlowScale = 4;

    private const int QuadsInMesh = 1024;

    private readonly SKPoint[] _points = new SKPoint[QuadsInMesh * 4];
    private readonly SKPoint[] _texture = new SKPoint[QuadsInMesh * 4];
    private readonly SKColor[] _colors = new SKColor[QuadsInMesh * 4];
    private readonly ushort[] _indices = new ushort[QuadsInMesh * 6];
    private readonly List<SKVertices> _meshes = [];
    private int _quads;
    private Colors? _current;

    public ICustomDrawOperation Paint(Swarm swarm, LauncherTheme theme, Size size, double time)
    {
        if (_current is not { } colors || colors.Theme != theme)
            _current = colors = ColorsOf(theme);

        var unit = size.Height / 2;
        var (centerX, centerY) = (size.Width / 2, unit);

        // Sizes follow big windows, but slower than the figures do.
        var dotScale = DotRadius * Math.Clamp(Math.Sqrt(size.Height / 800), 0.85, 1.5);
        var strength = theme.IsDark ? 0.8 : 0.9;
        var motes = swarm.Motes;

        foreach (var web in swarm.Webs)
        {
            var formation = web.Formation;
            foreach (var (first, second) in formation.Links)
            {
                var (a, b) = (motes[first], motes[second]);
                var (x, y) = (b.X - a.X, b.Y - a.Y);
                var length = Math.Sqrt((x * x) + (y * y));
                var hold = Math.Min(1, (1 - (length / formation.Reach)) * 3);
                var light = formation.LinkLight * web.Weight * strength * hold * Math.Min(web.Arrival[first], web.Arrival[second]);
                if (light < 0.004 || length < 1e-6)
                    continue;

                AddLine(
                    centerX + (a.X * unit),
                    centerY + (a.Y * unit),
                    centerX + (b.X * unit),
                    centerY + (b.Y * unit),
                    Tinted(colors, a.Tint, light * a.Light),
                    Tinted(colors, b.Tint, light * b.Light));
            }
        }

        foreach (var mote in motes)
        {
            if (mote.Light < 0.004)
                continue;

            AddDot(centerX + (mote.X * unit), centerY + (mote.Y * unit), mote.Size * dotScale * GlowScale, Tinted(colors, mote.Tint, mote.Light * strength));
        }

        FinishMesh();
        var operation = new Operation(new Rect(size), [.. _meshes], Spots(swarm, colors, size, time), theme.IsDark);
        _meshes.Clear();
        return operation;
    }

    private static Colors ColorsOf(LauncherTheme theme)
    {
        var roles = new[] { theme.Color("primary"), theme.Color("secondary"), theme.Color("tertiary") };
        var tints = new SKColor[TintSteps + 1];
        for (var i = 0; i <= TintSteps; i++)
        {
            var position = i * 2d / TintSteps;
            var index = Math.Min(1, (int)position);
            var (from, to, share) = (roles[index], roles[index + 1], position - index);
            tints[i] = new SKColor(Mix(from.R, to.R), Mix(from.G, to.G), Mix(from.B, to.B));

            byte Mix(byte a, byte b) => (byte)Math.Round(double.Lerp(a, b, share));
        }

        return new Colors(theme, tints, [Opaque(theme.Color("primary+10")), Opaque(theme.Color("secondary+12")), Opaque(theme.Color("tertiary+8"))]);

        static SKColor Opaque(Color color) => new(color.R, color.G, color.B);
    }

    private static SKColor Tinted(Colors colors, double tint, double light)
        => colors.Tints[(int)Math.Round(tint / 2 * TintSteps)].WithAlpha((byte)Math.Clamp(light * 255, 0, 255));

    private static Spot[] Spots(Swarm swarm, Colors colors, Size size, double time)
    {
        var spots = new Spot[swarm.Washes.Length];
        for (var i = 0; i < spots.Length; i++)
        {
            var wash = swarm.Washes[i];
            var x = wash.X + (0.035 * Math.Sin((time * 0.07) + (i * 2.1)));
            var y = wash.Y + (0.045 * Math.Cos((time * 0.053) + (i * 1.7)));
            var light = 0.13 * wash.Light * (0.9 + (0.1 * Math.Sin((time * 0.11) + i)));
            spots[i] = new Spot(
                new SKPoint((float)(x * size.Width), (float)(y * size.Height)),
                (float)(wash.Radius * Math.Max(size.Width, size.Height)),
                colors.Washes[i].WithAlpha((byte)(Math.Clamp(light, 0, 1) * 255)));
        }

        return spots;
    }

    private void AddDot(double x, double y, double radius, SKColor color)
    {
        const float Cell = Sprites.Cell;

        var (left, top, right, bottom) = ((float)(x - radius), (float)(y - radius), (float)(x + radius), (float)(y + radius));
        Add(
            new SKPoint(left, top), new SKPoint(right, top), new SKPoint(right, bottom), new SKPoint(left, bottom),
            new SKPoint(0, 0), new SKPoint(Cell, 0), new SKPoint(Cell, Cell), new SKPoint(0, Cell),
            color, color);
    }

    private void AddLine(double x1, double y1, double x2, double y2, SKColor from, SKColor to)
    {
        const float Start = Sprites.LineStart + (Sprites.Cell * 0.25f);
        const float End = Sprites.LineStart + (Sprites.Cell * 0.75f);
        const float Cell = Sprites.Cell;

        var (dx, dy) = (x2 - x1, y2 - y1);
        var scale = LineWidth / Math.Sqrt((dx * dx) + (dy * dy));
        var (sideX, sideY) = (-dy * scale, dx * scale);
        Add(
            new SKPoint((float)(x1 + sideX), (float)(y1 + sideY)), new SKPoint((float)(x2 + sideX), (float)(y2 + sideY)),
            new SKPoint((float)(x2 - sideX), (float)(y2 - sideY)), new SKPoint((float)(x1 - sideX), (float)(y1 - sideY)),
            new SKPoint(Start, 0), new SKPoint(End, 0), new SKPoint(End, Cell), new SKPoint(Start, Cell),
            from, to);
    }

    private void Add(
        SKPoint a, SKPoint b, SKPoint c, SKPoint d,
        SKPoint textureA, SKPoint textureB, SKPoint textureC, SKPoint textureD,
        SKColor left, SKColor right)
    {
        if (_quads == QuadsInMesh)
            FinishMesh();

        var start = _quads * 4;
        (_points[start], _points[start + 1], _points[start + 2], _points[start + 3]) = (a, b, c, d);
        (_texture[start], _texture[start + 1], _texture[start + 2], _texture[start + 3]) = (textureA, textureB, textureC, textureD);
        (_colors[start], _colors[start + 1], _colors[start + 2], _colors[start + 3]) = (left, right, right, left);

        var index = _quads * 6;
        (_indices[index], _indices[index + 1], _indices[index + 2]) = ((ushort)start, (ushort)(start + 1), (ushort)(start + 2));
        (_indices[index + 3], _indices[index + 4], _indices[index + 5]) = ((ushort)start, (ushort)(start + 2), (ushort)(start + 3));
        _quads++;
    }

    private void FinishMesh()
    {
        if (_quads == 0)
            return;

        Array.Clear(_indices, _quads * 6, _indices.Length - (_quads * 6));
        _meshes.Add(SKVertices.CreateCopy(SKVertexMode.Triangles, _points, _texture, _colors, _indices));
        _quads = 0;
    }

    private readonly record struct Spot(SKPoint Center, float Radius, SKColor Color);

    private static class Sprites
    {
        public const int Cell = 32;

        public const int LineStart = Cell + 4;

        private const int Width = LineStart + Cell;

        public static readonly SKImage Image = Create();

        private static SKImage Create()
        {
            var pixels = new byte[Width * Cell * 4];
            for (var y = 0; y < Cell; y++)
            {
                for (var x = 0; x < Width; x++)
                {
                    var across = Math.Abs(((y + 0.5) / Cell * 2) - 1);
                    var value = x < LineStart ? Dot(Math.Sqrt(Math.Pow(((x + 0.5) / Cell * 2) - 1, 2) + (across * across))) : 1 - across;

                    pixels.AsSpan(((y * Width) + x) * 4, 4).Fill((byte)Math.Round(value * 255));
                }
            }

            return SKImage.FromPixelCopy(new SKImageInfo(Width, Cell, SKColorType.Rgba8888, SKAlphaType.Premul), pixels);
        }

        private static double Dot(double distance)
        {
            var core = Math.Clamp(((1 / GlowScale) + 0.05 - distance) / 0.1, 0, 1);
            var glow = Math.Pow(Math.Max(0, 1 - distance), 2.4) * 0.42;
            return Math.Max(core, glow);
        }
    }

    private sealed class Operation(Rect bounds, SKVertices[] meshes, Spot[] spots, bool isDark) : ICustomDrawOperation
    {
        private static readonly (float Position, float Share)[] _fade = [(0, 1), (0.25f, 0.8f), (0.5f, 0.42f), (0.75f, 0.12f), (1, 0)];

        public Rect Bounds => bounds;

        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);

        public bool HitTest(Point p) => false;

        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature)
                return;

            using var lease = feature.Lease();
            var canvas = lease.SkCanvas;
            foreach (var spot in spots)
                DrawSpot(canvas, spot);

            using var shader = Sprites.Image.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear));
            using var paint = new SKPaint { Shader = shader, BlendMode = isDark ? SKBlendMode.Screen : SKBlendMode.SrcOver };
            foreach (var mesh in meshes)
                canvas.DrawVertices(mesh, SKBlendMode.Modulate, paint);
        }

        private void DrawSpot(SKCanvas canvas, Spot spot)
        {
            using var shader = SKShader.CreateRadialGradient(
                spot.Center,
                spot.Radius,
                [.. _fade.Select(f => spot.Color.WithAlpha((byte)(spot.Color.Alpha * f.Share)))],
                [.. _fade.Select(f => f.Position)],
                SKShaderTileMode.Clamp);
            using var paint = new SKPaint { Shader = shader, IsDither = true };
            canvas.DrawRect(bounds.ToSKRect(), paint);
        }

        public void Dispose()
        {
            foreach (var mesh in meshes)
                mesh.Dispose();
        }
    }
}
