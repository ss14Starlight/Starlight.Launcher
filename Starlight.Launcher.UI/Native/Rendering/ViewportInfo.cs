using Avalonia;

namespace Starlight.Launcher.UI.Native.Rendering;

/// <summary>Size of the window. Styles see it as "max-720" classes on the "tag-body" element.</summary>
public sealed class ViewportInfo
{
    internal static readonly int[] Breakpoints = [560, 680, 720, 820, 900, 959, 1279];

    // Everything below the "md" breakpoint of Material.
    private const double SmallWidth = 960;

    public Size Size { get; private set; } = new(1280, 800);

    public bool IsSmall => Size.Width < SmallWidth;

    /// <summary>Raised when <see cref="IsSmall"/> has changed.</summary>
    public event Action? Changed;

    internal void Update(Size size)
    {
        var wasSmall = IsSmall;
        Size = size;
        if (wasSmall != IsSmall)
            Changed?.Invoke();
    }
}
