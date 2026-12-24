using System.Collections.Concurrent;
using System.Globalization;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Starlight.Launcher.UI.Native.Controls;

/// <summary>Draws an icon given as the inner markup of a 24x24 SVG, in the colour of the text around it.</summary>
public sealed class IconView : Control, IContentSized
{
    private const double ViewBox = 24;

    private static readonly ConcurrentDictionary<string, IReadOnlyList<(Geometry Shape, double Opacity)>> _shapes = [];

    public static readonly StyledProperty<string?> DataProperty = AvaloniaProperty.Register<IconView, string?>(nameof(Data));

    static IconView() => AffectsRender<IconView>(DataProperty, TextElement.ForegroundProperty);

    public string? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public double MinContentWidth => SizeFor(default).Width;

    public double FirstBaseline => double.NaN;

    public Size SizeFor(Size available)
    {
        var width = Css.GetWidth(this).Resolve(double.NaN, 0);
        var height = Css.GetHeight(this).Resolve(double.NaN, 0);
        return new Size(double.IsNaN(width) ? ViewBox : width, double.IsNaN(height) ? ViewBox : height);
    }

    protected override Size MeasureOverride(Size availableSize) => SizeFor(availableSize);

    public override void Render(DrawingContext context)
    {
        if (string.IsNullOrEmpty(Data) || GetValue(TextElement.ForegroundProperty) is not { } brush)
            return;

        var scale = Math.Min(Bounds.Width, Bounds.Height) / ViewBox;
        var shift = new Vector((Bounds.Width - (scale * ViewBox)) / 2, (Bounds.Height - (scale * ViewBox)) / 2);
        using var transform = context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(shift));

        foreach (var (shape, opacity) in _shapes.GetOrAdd(Data, Parse))
        {
            using var faded = context.PushOpacity(opacity);
            context.DrawGeometry(brush, null, shape);
        }
    }

    private static List<(Geometry, double)> Parse(string data)
    {
        var shapes = new List<(Geometry, double)>();
        Collect(XElement.Parse($"<svg>{data}</svg>"), shapes);
        return shapes;
    }

    private static void Collect(XElement parent, List<(Geometry, double)> shapes)
    {
        foreach (var element in parent.Elements())
        {
            if ((string?)element.Attribute("fill") == "none")
                continue;

            var shape = element.Name.LocalName switch
            {
                "path" => Geometry.Parse((string?)element.Attribute("d") ?? ""),
                "circle" => new EllipseGeometry(new Rect(
                    Number(element, "cx") - Number(element, "r"), Number(element, "cy") - Number(element, "r"),
                    Number(element, "r") * 2, Number(element, "r") * 2)),
                "rect" => new RectangleGeometry(new Rect(
                    Number(element, "x"), Number(element, "y"), Number(element, "width"), Number(element, "height"))),
                "polygon" => Geometry.Parse($"M{(string?)element.Attribute("points")}Z"),
                _ => null,
            };

            if (shape is not null)
                shapes.Add((shape, element.Attribute("opacity") is null ? 1 : Number(element, "opacity")));
            else
                Collect(element, shapes);
        }
    }

    private static double Number(XElement element, string name)
        => double.Parse((string?)element.Attribute(name) ?? "0", CultureInfo.InvariantCulture);
}

/// <summary>An endlessly turning arc.</summary>
public sealed class Spinner : Control, IContentSized
{
    private const double Turn = 1.4;

    private bool _running;
    private double _time;

    static Spinner() => AffectsRender<Spinner>(TextElement.ForegroundProperty);

    public double MinContentWidth => SizeFor(default).Width;

    public double FirstBaseline => double.NaN;

    public Size SizeFor(Size available)
    {
        var width = Css.GetWidth(this).Resolve(double.NaN, 0);
        return new Size(double.IsNaN(width) ? 40 : width, double.IsNaN(width) ? 40 : width);
    }

    protected override Size MeasureOverride(Size availableSize) => SizeFor(availableSize);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_running)
            return;

        _running = true;
        TopLevel.GetTopLevel(this)?.RequestAnimationFrame(Tick);
    }

    private void Tick(TimeSpan time)
    {
        if (TopLevel.GetTopLevel(this) is not { } top)
        {
            _running = false;
            return;
        }

        _time = time.TotalSeconds;
        InvalidateVisual();
        top.RequestAnimationFrame(Tick);
    }

    public override void Render(DrawingContext context)
    {
        var size = Math.Min(Bounds.Width, Bounds.Height);
        var thickness = size * 0.07;
        var radius = (size - thickness) / 2;
        var center = new Point(Bounds.Width / 2, Bounds.Height / 2);

        // Material: the head runs ahead for half a cycle, then the tail catches up.
        var phase = _time / Turn % 1;
        var head = Ease(Math.Min(1, phase * 2));
        var tail = Ease(Math.Max(0, (phase * 2) - 1));
        var cycle = Math.Floor(_time / Turn);
        var start = (((cycle + tail) * 0.75) + (_time / 2)) * Math.Tau;
        var sweep = (0.04 + ((head - tail) * 0.75)) * Math.Tau;

        var geometry = new StreamGeometry();
        using (var figure = geometry.Open())
        {
            figure.BeginFigure(At(start), false);
            figure.ArcTo(At(start + sweep), new Size(radius, radius), 0, sweep > Math.PI, SweepDirection.Clockwise);
        }

        context.DrawGeometry(null, new Pen(GetValue(TextElement.ForegroundProperty), thickness, lineCap: PenLineCap.Round), geometry);

        Point At(double angle) => center + new Vector(Math.Sin(angle) * radius, -Math.Cos(angle) * radius);
    }

    private static double Ease(double t) => t * t * (3 - (2 * t));
}
