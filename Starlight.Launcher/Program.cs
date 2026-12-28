using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Logging;
using Serilog;
#if DEBUG
using Starlight.Launcher.Helpers;
#endif
using Starlight.Launcher.Services.DeepLink;
using Starlight.Launcher.Services.Logging;
using Starlight.Launcher.Services.Settings;

namespace Starlight.Launcher;

internal static class Program
{
    private const long SkiaCacheBytes = 256 * 1024 * 1024;

#if DEBUG
    private const Serilog.Events.LogEventLevel MinimumLogLevel = Serilog.Events.LogEventLevel.Debug;
#else
    private const Serilog.Events.LogEventLevel MinimumLogLevel = Serilog.Events.LogEventLevel.Information;
#endif

    [STAThread]
    public static int Main(string[] args)
    {
        if (args is [LauncherUpdater.RecoverDeltaArgument])
            return LauncherUpdater.RunRecoverDelta();

        return args is not [LauncherUpdater.ApplyDeltaArgument or LauncherUpdater.RunInstallerArgument, _] && LauncherUpdater.RecoverInterruptedDelta(args)
            ? 0
            : Run(args);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Run(string[] args)
    {
        PinBundledLibsodium();

        if (args is [LauncherUpdater.ApplyDeltaArgument, var deltaDir])
            return LauncherUpdater.RunApplyDelta(deltaDir);

        if (args is [LauncherUpdater.RunInstallerArgument, var installerPath])
            return LauncherUpdater.RunVerifiedInstaller(installerPath);

        PinBundledSkia();

        try
        {
#if DEBUG
            if (OperatingSystem.IsWindows())
                ConsoleHelper.CreateConsole();
#endif

            var logger = new LoggerConfiguration()
                .MinimumLevel
                .Is(MinimumLogLevel)
                .WriteTo
                .Sink(new NonBlockingSink(new LoggerConfiguration().MinimumLevel.Is(MinimumLogLevel).WriteTo.Console().CreateLogger()))
                .WriteTo
                .File(Path.Combine(AppPaths.AppDataDirectory, "launcher-logs", "log-.log"), rollingInterval: RollingInterval.Day)
                .CreateLogger();
            Log.Logger = logger;
            GlobalExceptionHandlers.Install();

#if DEBUG
            logger.Information($"argv: [{string.Join(", ", args.Select(a => $"\"{a}\""))}]");
#endif

            var messaging = new LauncherMessaging();
            var messages = new[] { LauncherActivationMessage.Ping() };
            var sendAnyway = false;

            if (LauncherCommandLine.Parse(args) is { } commands)
            {
                messages = commands;
                sendAnyway = true;
            }
            else if (args.Length == 1)
            {
                if (Uri.TryCreate(args[0], UriKind.Absolute, out var uri))
                {
                    var classified = LauncherUriRouter.Classify(uri);
                    logger.Information("Classified activation URI {uri} as {kind}", uri.GetLeftPart(UriPartial.Path), classified.Kind);
                    messages = [classified];
                    sendAnyway = true;
                }
                else
                {
                    logger.Warning("Got exactly one argv entry but it didn't parse as a URI: {arg}", args[0]);
                }
            }

            logger.Information("IPC: sending/claiming with {Kinds}", messages.Select(m => m.Kind));

            if (messaging.SendMessagesOrClaim(messages, logger, sendAnyway))
                return 0;

            if (OperatingSystem.IsLinux())
                ProtocolRegistration.RegisterLinux();

            App.PendingMessaging = messaging;

            return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            var text = ex.ToString();
            System.Diagnostics.Debug.WriteLine(text);
            try
            {
                File.WriteAllText(Path.Combine(AppPaths.AppDataDirectory, "startup-crash.txt"), text);
            }
            catch
            {
                /* best effort - don't let logging failure mask the real crash */
            }

            Log.Fatal(ex, "Launcher crashed");
            throw;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }

    // NSec checks the exact libsodium version, so a foreign libsodium found via PATH
    // (e.g. one shipped with PHP) breaks it. Force our bundled copy for every assembly that P/Invokes it.
    internal static void PinBundledLibsodium()
        => PinBundledNativeLibrary("libsodium", "NSec.Cryptography", "SpaceWizards.Sodium.Interop");

    private static void PinBundledSkia()
    {
        PinBundledNativeLibrary("libSkiaSharp", "SkiaSharp");
        PinBundledNativeLibrary("libHarfBuzzSharp", "HarfBuzzSharp");
    }

    private static void PinBundledNativeLibrary(string libName, params string[] assemblies)
    {
        var extension = GetNativeLibraryExtension();

        var fileName = libName + extension;

        var baseDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(baseDir, fileName),
            Path.Combine(baseDir, "runtimes", RuntimeInformation.RuntimeIdentifier, "native", fileName),
            Path.Combine(baseDir, "runtimes", GetPortableRid(), "native", fileName),
        };

        var path = candidates.FirstOrDefault(File.Exists);
        if (path == null || !NativeLibrary.TryLoad(path, out var handle))
            return;

        nint Resolver(string name, Assembly _1, DllImportSearchPath? _2)
            => name == libName || name == libName + ".dll" || name == libName + ".so" || name == libName + ".dylib"
                ? handle
                : IntPtr.Zero;

        foreach (var asmName in assemblies)
        {
            try
            {
                NativeLibrary.SetDllImportResolver(Assembly.Load(asmName), Resolver);
            }
            catch (Exception e) when (e is FileNotFoundException or InvalidOperationException)
            {
                // Assembly absent or resolver already set.
            }
        }
    }

    private static string GetOsName()
        => OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsMacOS() ? "osx" : "linux";

    private static string GetNativeLibraryExtension()
        => OperatingSystem.IsWindows() ? ".dll" : OperatingSystem.IsMacOS() ? ".dylib" : ".so";

    private static string GetPortableRid()
    {
        var os = GetOsName();

        var arch = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        return $"{os}-{arch}";
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new SkiaOptions { MaxGpuResourceSizeBytes = SkiaCacheBytes })
            .With(new Win32PlatformOptions
            {
                CompositionMode =
                [
                    Win32CompositionMode.LowLatencyDxgiSwapChain,
                    Win32CompositionMode.WinUIComposition,
                    Win32CompositionMode.DirectComposition,
                    Win32CompositionMode.RedirectionSurface,
                ],
                OverlayPopups = true,
            })
            .WithInterFont()
            .LogToTrace(LogEventLevel.Debug, LogArea.Control, LogArea.Visual);
}

internal static class AppPaths
{
    public static string AppDataDirectory
    {
        get
        {
            var baseDir = OperatingSystem.IsMacOS()
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Library", "Application Support")
                : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            var dir = Path.Combine(baseDir, "Starlight.Launcher");
            _ = Directory.CreateDirectory(dir);
            return dir;
        }
    }
}
