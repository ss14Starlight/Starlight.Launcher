using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Starlight.Launcher.UI.Native.Styling;

namespace Starlight.Launcher.UI.Native.Background;

internal sealed class SpriteLayer
{
    private readonly record struct Layer(double Share, double Scale, double Speed, double Opacity);

    private const double StepsPerSecond = 50;

    private static readonly Layer[] _layers = [new(0.45, 0.55, 0.45, 0.55), new(0.35, 1, 1, 0.85), new(0.20, 1.6, 1.7, 1)];

    private readonly Dictionary<string, Geometry> _shapes = [];
    private readonly Dictionary<Color, ImmutableRadialGradientBrush> _glows = [];

    public void Draw(DrawingContext context, LauncherTheme theme, SpriteField field, Size size, double time, double cameraX, double cameraZoom)
    {
        var frame = time * StepsPerSecond;
        var center = new Point(size.Width / 2, size.Height / 2);
        var pad = 80 * field.Size;
        var width = size.Width + (pad * 2);
        var height = size.Height + (pad * 2);
        var weights = field.Shapes.Sum(s => s.Weight);
        var index = 0;

        foreach (var layer in _layers)
        {
            var zoom = 1 + ((cameraZoom - 1) * layer.Speed);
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

                var x = Wrap(startX + (velocityX * frame) + (cameraX * layer.Speed), width) - pad;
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

    private static double Wrap(double value, double size) => ((value % size) + size) % size;
}
