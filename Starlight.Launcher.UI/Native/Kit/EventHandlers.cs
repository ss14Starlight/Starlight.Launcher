using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Native.Rendering;

namespace Starlight.Launcher.UI.Native.Kit;

/// <summary>Events in addition to the ones Blazor knows.</summary>
[EventHandler("ondismiss", typeof(EventArgs))]
[EventHandler("onviewport", typeof(ViewportEventArgs))]
[EventHandler("onresize", typeof(ViewportEventArgs))]
public static class EventHandlers;
