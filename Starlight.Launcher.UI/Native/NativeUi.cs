using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Platform;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Starlight.Launcher.UI.Native.Kit;
using Starlight.Launcher.UI.Native.Rendering;

namespace Starlight.Launcher.UI.Native;

public static class NativeUi
{
    public static IServiceCollection AddNativeUi(this IServiceCollection services)
        => services
            .AddSingleton<NativeNavigation>()
            .AddSingleton<NavigationManager>(s => s.GetRequiredService<NativeNavigation>())
            .AddSingleton<INavigationInterception>(s => s.GetRequiredService<NativeNavigation>())
            .AddSingleton<IScrollToLocationHash, NoHashScrolling>()
            .AddSingleton<IErrorBoundaryLogger, BoundaryLogger>()
            .AddSingleton<ViewportInfo>()
            .AddSingleton<IDialogService, DialogService>()
            .AddSingleton<ISnackbar, Snackbar>();

    private sealed class NoHashScrolling : IScrollToLocationHash
    {
        public Task RefreshScrollPositionForHash(string locationAbsolute) => Task.CompletedTask;
    }

    private sealed class BoundaryLogger(ILogger<ErrorBoundary> logger) : IErrorBoundaryLogger
    {
        public ValueTask LogErrorAsync(Exception exception)
        {
            logger.LogError(exception, "A page has failed");
            return ValueTask.CompletedTask;
        }
    }
}

public static class Desktop
{
    public static bool PrefersDark => Avalonia.Application.Current?.PlatformSettings?.GetColorValues().ThemeVariant == PlatformThemeVariant.Dark;

    public static async Task<bool> CopyAsync(string text)
    {
        var window = (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (TopLevel.GetTopLevel(window)?.Clipboard is not { } clipboard)
            return false;

        try
        {
            await clipboard.SetTextAsync(text);
            return true;
        }
        catch (Exception e) when (e is TimeoutException or InvalidOperationException or System.Runtime.InteropServices.ExternalException)
        {
            return false;
        }
    }
}
