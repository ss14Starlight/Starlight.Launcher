using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Starlight.Launcher.Services.UI;
using Starlight.Launcher.UI.Components;
using Starlight.Launcher.UI.Native.Rendering;
using Starlight.Launcher.UI.Services;

namespace Starlight.Launcher;

public partial class MainWindow : Window
{
    private const double TitleBarHeight = 64;

    private readonly NativeHost? _host;
    private WindowActivity? _activity;

    // Needed by the XAML loader.
    public MainWindow() => InitializeComponent();

    public MainWindow(IServiceProvider services) : this()
    {
        if (OperatingSystem.IsWindows())
        {
            WindowDecorations = WindowDecorations.BorderOnly;
            ExtendClientAreaToDecorationsHint = true;
            ExtendClientAreaTitleBarHeightHint = TitleBarHeight;
        }

        _host = new NativeHost(services, typeof(Routes));
        Content = _host;

        Activated += (_, _) => _host.IsPaused = false;
        Deactivated += (_, _) => _host.IsPaused = true;
        Opened += (_, _) => _activity ??= new WindowActivity(this, services.GetRequiredService<UiActivity>());
        Closed += (_, _) =>
        {
            _activity?.Dispose();
            _activity = null;
        };
    }

    /// <summary>Disposes all components of the UI.</summary>
    public Task CloseUiAsync() => _host?.CloseAsync() ?? Task.CompletedTask;
}
