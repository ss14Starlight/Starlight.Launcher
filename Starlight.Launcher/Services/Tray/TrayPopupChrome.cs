using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Starlight.Launcher.Models.Tray;

namespace Starlight.Launcher.Services.Tray;

internal static partial class TrayPopupChrome
{
    private const string PopupNamePrefix = "AvaloniaTrayPopupRoot_";

    private const uint DwmwaWindowCornerPreference = 33;
    private const uint DwmwaBorderColor = 34;
    private const uint DwmwcpRound = 2;

    private static TrayPalette? s_palette;
    private static bool s_attached;

    public static void Apply(TrayPalette palette)
    {
        if (!OperatingSystem.IsWindows())
            return;

        s_palette = palette;

        if (HasDwmChrome() && Application.Current is { } app)
            app.Resources["MenuFlyoutPresenterBorderThemeThickness"] = new Thickness(0);

        if (s_attached)
            return;

        s_attached = true;
        _ = Window.WindowOpenedEvent.AddClassHandler<Window>(OnWindowOpened);
    }

    private static bool HasDwmChrome() => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    private static void OnWindowOpened(Window window, RoutedEventArgs args)
    {
        if (s_palette is not { } palette || window.Name?.StartsWith(PopupNamePrefix, StringComparison.Ordinal) != true)
            return;

        window.Background = new SolidColorBrush(palette.Background);

        if (!HasDwmChrome() || window.TryGetPlatformHandle() is not { } handle)
            return;

        var corners = DwmwcpRound;
        _ = DwmSetWindowAttribute(handle.Handle, DwmwaWindowCornerPreference, in corners, sizeof(uint));

        var border = ToColorRef(palette.Border, palette.Background);
        _ = DwmSetWindowAttribute(handle.Handle, DwmwaBorderColor, in border, sizeof(uint));
    }

    private static uint ToColorRef(Color color, Color background)
    {
        var alpha = color.A / 255.0;
        return Blend(color.R, background.R) | (Blend(color.G, background.G) << 8) | (Blend(color.B, background.B) << 16);

        uint Blend(byte over, byte under) => (uint)Math.Round((over * alpha) + (under * (1 - alpha)));
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint hwnd, uint attribute, in uint value, int size);
}
