using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Starlight.Launcher.UI.Native.Controls;

namespace Starlight.Launcher.UI.Native.Rendering;

/// <summary>"sl-icon", its "icon" attribute is one of the icon constants.</summary>
internal sealed class IconElement : Decorator, INativeElement, IContentSized
{
    private readonly IconView _view = new();

    public IconElement() => Child = _view;

    public void SetAttribute(string name, object? value)
    {
        if (name == "icon")
            _view.Data = value as string;
    }

    public double MinContentWidth => SizeFor(default).Width;

    public double FirstBaseline => double.NaN;

    /// <summary>As with icon fonts, the size is the size of the text unless given explicitly.</summary>
    public Size SizeFor(Size available)
    {
        var text = GetValue(Avalonia.Controls.Documents.TextElement.FontSizeProperty);
        var width = Css.GetWidth(this).Resolve(double.NaN, 0);
        var height = Css.GetHeight(this).Resolve(double.NaN, 0);
        return new Size(double.IsNaN(width) ? text : width, double.IsNaN(height) ? text : height);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = SizeFor(availableSize);
        _view.Measure(size);
        return size;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == Avalonia.Controls.Documents.TextElement.FontSizeProperty)
        {
            InvalidateMeasure();
            Box.ContentChanged(this);
        }
    }
}

/// <summary>"img", fills its box and is cropped to keep the proportions.</summary>
internal sealed class ImageElement : Control, INativeElement
{
    private static readonly HttpClient _http = new();
    private Bitmap? _bitmap;
    private string? _source;

    public void SetAttribute(string name, object? value)
    {
        if (name == "src")
            _ = LoadAsync(value as string);
    }

    private async Task LoadAsync(string? source)
    {
        _source = source;
        _bitmap = null;
        InvalidateVisual();
        if (string.IsNullOrEmpty(source))
            return;

#pragma warning disable RCS1075
        try
        {
            var data = await _http.GetByteArrayAsync(source);
            if (_source != source)
                return;

            _bitmap = Bitmap.DecodeToWidth(new MemoryStream(data), 256);
            InvalidateVisual();
        }
        catch (Exception)
        {
            // Without the picture its place stays empty, as in a browser.
        }
#pragma warning restore RCS1075
    }

    public override void Render(DrawingContext context)
    {
        if (_bitmap is null)
            return;

        var area = new Rect(Bounds.Size);
        var scale = Math.Max(area.Width / _bitmap.Size.Width, area.Height / _bitmap.Size.Height);
        var source = new Rect(_bitmap.Size).CenterRect(new Rect(area.Size / scale));
        context.DrawImage(_bitmap, source, area);
    }
}
