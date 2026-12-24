using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Starlight.Launcher.UI.Native.Controls;

namespace Starlight.Launcher.UI.Native.Rendering;

/// <summary>
/// "sl-popup", shows its children over the page next to the parent element while "open" is set.
/// A click outside or Escape raises "ondismiss".
/// </summary>
internal sealed class PopupElement : Popup, INativeElement, IContentHost
{
    private readonly ElementNode _node;
    private bool _matchWidth;

    public Box Content { get; } = new();

    public PopupElement(ElementNode node)
    {
        _node = node;
        Child = Content;
        Avalonia.Media.TextOptions.SetTextRenderingMode(Content, Avalonia.Media.TextRenderingMode.Antialias);
        Content.SetValue(ElementNode.NodeProperty, node);
        ShouldUseOverlayLayer = true;
        IsLightDismissEnabled = true;
        Placement = PlacementMode.BottomEdgeAlignedLeft;
        PlacementConstraintAdjustment = Avalonia.Controls.Primitives.PopupPositioning.PopupPositionerConstraintAdjustment.All;
        Css.SetPosition(this, Position.Absolute);
        Css.SetWidth(this, Length.Zero);
        Css.SetHeight(this, Length.Zero);

        // Wheel events the list has no use for would go on to the page behind it.
        Content.PointerWheelChanged += (_, e) => e.Handled = true;

        Closed += (_, _) =>
        {
            if (_isWanted)
                _ = _node.Raise("ondismiss", EventArgs.Empty);
        };
    }

    private bool _isWanted { get; set; }

    public void SetAttribute(string name, object? value)
    {
        switch (name)
        {
            case "open":
                _isWanted = value is true;
                Avalonia.Threading.Dispatcher.UIThread.Post(Sync);
                break;
            case "placement":
                Placement = Enum.Parse<PlacementMode>((string?)value ?? nameof(PlacementMode.BottomEdgeAlignedLeft));
                break;
            case "match-width":
                _matchWidth = value is true or "" or "true";
                break;
        }
    }

    private void Sync()
    {
        if (IsOpen == _isWanted)
            return;

        if (_isWanted)
        {
            PlacementTarget = this.GetVisualParent() as Control;
            // The layer catching clicks outside would hide the pointer from the owner, which has to light up on hover.
            OverlayInputPassThroughElement = PlacementTarget;
            if (_matchWidth && PlacementTarget is { } target)
                Content.MinWidth = target.Bounds.Width;
        }

        IsOpen = _isWanted;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _isWanted = false;
        IsOpen = false;
        base.OnDetachedFromVisualTree(e);
    }
}
