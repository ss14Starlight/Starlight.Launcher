using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace Starlight.Launcher.UI.Native.Controls;

/// <summary>Blurs everything already drawn under a box and draws the fill and the border of the box over it.</summary>
internal sealed class BackdropBlur : Control
{
    private readonly Layer _layer;

    public BackdropBlur(Box owner)
    {
        IsHitTestVisible = false;
        _layer = new Layer(owner);
        Surface = new Border
        {
            [!Border.CornerRadiusProperty] = owner[!Border.CornerRadiusProperty],
            [!Border.BorderThicknessProperty] = owner[!Border.BorderThicknessProperty],
        };
        VisualChildren.Add(_layer);
        VisualChildren.Add(Surface);
    }

    public Border Surface { get; }

    public double Radius
    {
        set
        {
            _layer.Radius = value;
            _layer.InvalidateVisual();
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _layer.Arrange(new Rect(finalSize));
        Surface.Arrange(new Rect(finalSize));
        return finalSize;
    }

    private sealed class Layer(Box owner) : Control
    {
        public double Radius { get; set; }

        public override void Render(DrawingContext context)
            => context.Custom(new Operation(new Rect(Bounds.Size), owner.CornerRadius, (float)Radius));
    }

    private sealed record Operation(Rect Bounds, CornerRadius Corners, float Radius) : ICustomDrawOperation
    {
        private const int Shrink = 4;

        private static readonly SKSamplingOptions _linear = new(SKFilterMode.Linear);

        public bool Equals(ICustomDrawOperation? other) => other is Operation operation && Equals(operation);

        public bool HitTest(Point p) => false;

        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature)
                return;

            using var lease = feature.Lease();
            var canvas = lease.SkCanvas;
            var bounds = Bounds.ToSKRect();
            using var shape = new SKRoundRect();
            shape.SetRectRadii(bounds, [
                Corner(Corners.TopLeft), Corner(Corners.TopRight), Corner(Corners.BottomRight), Corner(Corners.BottomLeft)]);

            _ = canvas.Save();
            canvas.ClipRoundRect(shape, antialias: true);
            if (lease.SkSurface is { } surface)
                DrawBlurred(canvas, surface, lease.GrContext, bounds);
            else
                DrawBlurredLayer(canvas, bounds);

            canvas.Restore();
        }

        private void DrawBlurred(SKCanvas canvas, SKSurface surface, GRContext? gpu, SKRect bounds)
        {
            var matrix = canvas.TotalMatrix;
            var sigma = Radius * matrix.MapRadius(1);
            var margin = (int)MathF.Ceiling(sigma * 3);

            var visible = SKRectI.Ceiling(matrix.MapRect(bounds));
            if (!visible.IntersectsWith(canvas.DeviceClipBounds))
                return;

            visible.Intersect(canvas.DeviceClipBounds);
            visible.Inflate(margin, margin);

            var area = new SKRectI(
                Math.Max(0, visible.Left) / Shrink * Shrink,
                Math.Max(0, visible.Top) / Shrink * Shrink,
                (visible.Right + Shrink - 1) / Shrink * Shrink,
                (visible.Bottom + Shrink - 1) / Shrink * Shrink);

            using var half = CreateSurface(gpu, area.Width / 2, area.Height / 2);
            using var small = CreateSurface(gpu, area.Width / Shrink, area.Height / Shrink);
            if (half is null || small is null)
            {
                DrawBlurredLayer(canvas, bounds);
                return;
            }

            // Two steps of two: linear sampling reads only the nearest pixels and would skip some at once.
            var origin = gpu is null ? SKPointI.Empty : area.Location;
            using (var source = gpu is null ? surface.Snapshot() : surface.Snapshot(area))
            using (var pixels = source.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, _linear, SKMatrix.CreateTranslation(origin.X - area.Left, origin.Y - area.Top)))
            using (var paint = new SKPaint { Shader = pixels })
            {
                half.Canvas.Scale(0.5f);
                half.Canvas.DrawPaint(paint);
            }

            using (var source = half.Snapshot())
            using (var blur = SKImageFilter.CreateBlur(sigma / 2, sigma / 2, SKShaderTileMode.Clamp))
            using (var paint = new SKPaint { ImageFilter = blur })
            {
                small.Canvas.Scale(0.5f);
                small.Canvas.DrawImage(source, 0, 0, _linear, paint);
            }

            using var blurred = small.Snapshot();
            canvas.SetMatrix(SKMatrix.Identity);
            canvas.DrawImage(blurred, SKRect.Create(area.Left, area.Top, area.Width, area.Height), _linear);
        }

        private void DrawBlurredLayer(SKCanvas canvas, SKRect bounds)
        {
            using var blur = SKImageFilter.CreateBlur(Radius, Radius, SKShaderTileMode.Clamp);
            _ = canvas.SaveLayer(new SKCanvasSaveLayerRec { Bounds = bounds, Backdrop = blur });
            canvas.Restore();
        }

        private static SKSurface? CreateSurface(GRContext? gpu, int width, int height)
        {
            var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
            return gpu is null ? SKSurface.Create(info) : SKSurface.Create(gpu, true, info);
        }

        public void Dispose()
        {
        }

        private static SKPoint Corner(double radius) => new((float)radius, (float)radius);
    }
}
