using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Starlight.Launcher.Platforms.Windows;

[SupportedOSPlatform("windows")]
internal static partial class WindowsSession
{
    public static bool IsEndRequested() => InSendMessage();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool InSendMessage();
}
