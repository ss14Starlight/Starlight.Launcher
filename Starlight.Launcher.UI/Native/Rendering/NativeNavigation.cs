using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.Logging;
using Starlight.Launcher.UI.Bridge;

namespace Starlight.Launcher.UI.Native.Rendering;

/// <summary>Navigation between pages, there is no history as the launcher has no back button.</summary>
internal sealed class NativeNavigation : NavigationManager, INavigationInterception
{
    private const string Base = "app://launcher/";

    private readonly IBridge _bridge;
    private readonly ILogger<NativeNavigation> _logger;

    public NativeNavigation(IBridge bridge, ILogger<NativeNavigation> logger)
    {
        _bridge = bridge;
        _logger = logger;
        Initialize(Base, Base);
    }

    /// <summary>Opens a link: pages of the launcher in place, everything else in the browser.</summary>
    public void Follow(string href)
    {
        if (System.Uri.TryCreate(href, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "mailto")
            _bridge.OpenBrowser(href);
        else
            NavigateTo(href);
    }

    protected override void NavigateToCore(string uri, NavigationOptions options) => _ = NavigateAsync(uri, options);

    protected override void HandleLocationChangingHandlerException(Exception ex, LocationChangingContext context)
        => _logger.LogError(ex, "Navigation to {Location} was interrupted", context.TargetLocation);

    private async Task NavigateAsync(string uri, NavigationOptions options)
    {
        var target = ToAbsoluteUri(uri).ToString();
        if (target == Uri || !await NotifyLocationChangingAsync(target, options.HistoryEntryState, false))
            return;

        Uri = target;
        NotifyLocationChanged(false);
    }

    // Location changing handlers work without a lock, all navigation goes through NavigateAsync.
    protected override void SetNavigationLockState(bool value)
    {
    }

    Task INavigationInterception.EnableNavigationInterceptionAsync() => Task.CompletedTask;
}
