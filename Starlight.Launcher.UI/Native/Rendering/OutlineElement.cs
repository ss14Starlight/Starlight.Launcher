using Avalonia;
using Avalonia.Media;
using Avalonia.VisualTree;
using Starlight.Launcher.UI.Native.Controls;

namespace Starlight.Launcher.UI.Native.Rendering;

/// <summary>"sl-outline", the frame of a field with a gap for the label raised onto it.</summary>
internal sealed class OutlineElement : Box, INativeElement
{
    private const double Reach = 24;
    private const double RaisedScale = 0.75;

    private bool _notch;

    public void SetAttribute(string name, object? value)
    {
        if (name != "notch")
            return;

        _notch = value is true;
        InvalidateArrange();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var size = base.ArrangeOverride(finalSize);
        var label = _notch && this.GetVisualParent() is { } parent && parent.Classes.Contains("sl-shrink")
            ? parent.GetVisualChildren().OfType<Box>().FirstOrDefault(b => b.Classes.Contains("sl-input-label"))
            : null;

        // Everything around the frame stays visible, the focus ring is drawn there.
        Clip = label is null ? null : new CombinedGeometry(
            GeometryCombineMode.Exclude,
            new RectangleGeometry(new Rect(size).Inflate(Reach)),
            new RectangleGeometry(new Rect(label.Bounds.X - 4, -Reach, (label.Bounds.Width * RaisedScale) + 8, Reach + 4)));
        return size;
    }
}
