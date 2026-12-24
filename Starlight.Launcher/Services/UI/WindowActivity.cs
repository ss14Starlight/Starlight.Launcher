using System.Runtime;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Serilog;
using Starlight.Launcher.UI.Services;

namespace Starlight.Launcher.Services.UI;

/// <summary>
///     Tells the UI to stop its own background work (<see cref="UiActivity" />) while the window is minimized
///     or hidden in the tray and then gives unused memory back, so a hidden launcher costs next to nothing.
/// </summary>
public sealed partial class WindowActivity : IDisposable
{
    private static readonly TimeSpan _trimDelay = TimeSpan.FromSeconds(30);

    private readonly Window _window;
    private readonly UiActivity _activity;
    private readonly DispatcherTimer _trimTimer;
    private bool _trimmed;
    private bool _disposed;

    public WindowActivity(Window window, UiActivity activity)
    {
        _window = window;
        _activity = activity;

        _trimTimer = new DispatcherTimer { Interval = _trimDelay };
        _trimTimer.Tick += (_, _) =>
        {
            _trimTimer.Stop();
            TrimMemory();
        };

        _window.PropertyChanged += OnWindowPropertyChanged;
        Update();
    }

    private bool _shouldBeActive
        => _window.IsVisible && _window.WindowState != WindowState.Minimized;

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty || e.Property == Visual.IsVisibleProperty)
            Update();
    }

    private void Update()
    {
        if (_disposed)
            return;

        _activity.SetActive(_shouldBeActive);
        if (_shouldBeActive)
        {
            _trimTimer.Stop();
            _trimmed = false;
        }
        else if (!_trimTimer.IsEnabled && !_trimmed)
        {
            _trimTimer.Start();
        }
    }

    private void TrimMemory()
    {
        if (_disposed || _shouldBeActive || _trimmed)
            return;

        _trimmed = true;

        _ = Task.Run(() =>
        {
            try
            {
                var before = Environment.WorkingSet;

                GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();

                if (OperatingSystem.IsWindows())
                    _ = EmptyWorkingSet(GetCurrentProcess());
                else if (OperatingSystem.IsLinux())
                    TryMallocTrim();

                Log.Information("Trimmed memory while hidden: working set {Before} MB -> {After} MB",
                    before / (1024 * 1024), Environment.WorkingSet / (1024 * 1024));
            }
            catch (Exception e)
            {
                Log.Debug(e, "Memory trim failed");
            }
        });
    }

    private static void TryMallocTrim()
    {
        try
        {
            _ = malloc_trim(0);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
        }
    }

    [LibraryImport("kernel32.dll")]
    private static partial IntPtr GetCurrentProcess();

    [LibraryImport("kernel32.dll", EntryPoint = "K32EmptyWorkingSet")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EmptyWorkingSet(IntPtr process);

    [LibraryImport("libc", EntryPoint = "malloc_trim")]
    private static partial int malloc_trim(nuint pad);

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _trimTimer.Stop();
        _window.PropertyChanged -= OnWindowPropertyChanged;
        _activity.SetActive(true);
    }
}
