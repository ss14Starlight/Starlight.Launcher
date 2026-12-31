using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Robust.Launcher.Api.Api;
using Robust.Launcher.Api.Models.ServerStatus;
using Robust.Launcher.Api.Utility;
using Serilog;
using Starlight.Launcher.Models.EngineManager;
using Starlight.Launcher.Services;
using Starlight.Launcher.Services.Auth;
using Starlight.Launcher.Services.Bridge;
using Starlight.Launcher.Services.Diagnostics;
using Starlight.Launcher.Services.Discord;
using Starlight.Launcher.Services.EngineManager;
using Starlight.Launcher.Services.Friends;
using Starlight.Launcher.Services.Journal;
using Starlight.Launcher.Services.LocalServer;
using Starlight.Launcher.Services.Replays;
using Starlight.Launcher.Services.LocalServer.Dotnet;
using Starlight.Launcher.Services.Localization;
using Starlight.Launcher.Services.Logging;
using Starlight.Launcher.Services.ServerStatus;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.LocalServer;
using Starlight.Launcher.UI.Services;
using Starlight.Launcher.Platforms.Windows;
using Starlight.Launcher.Platforms.Windows.Services.Settings;
using Starlight.Launcher.Services.ContentManagement;
using Starlight.Launcher.Services.DeepLink;
using Starlight.Launcher.Services.GameData;
using Starlight.Launcher.Services.GameLaunch;
using Starlight.Launcher.Services.Network;
using Starlight.Launcher.Services.Ratings;
using Starlight.Launcher.Services.Tray;
using Starlight.Launcher.Services.UI;
using Starlight.Launcher.UI.Native;
using System.Net;

namespace Starlight.Launcher;

public class App : Application
{
    private static readonly TimeSpan _sessionEndTimeout = TimeSpan.FromSeconds(4);

    internal static LauncherMessaging? PendingMessaging { get; set; }

    public static IServiceProvider Services { get; private set; } = default!;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override async void OnFrameworkInitializationCompleted()
    {
        GlobalExceptionHandlers.InstallDispatcher();

        SubscribeToUriActivation();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = new ServiceCollection();
            RegisterServices(services);
            Services = services.BuildServiceProvider();

            await Services.GetRequiredService<ProxyService>().InitializeAsync();
            await Services.GetRequiredService<ILocalizationManager>().Initialize();
            Services.GetRequiredService<DiscordRichPresence>().Initialize();

            var settings = Services.GetRequiredService<SettingsService>();
            if (OperatingSystem.IsWindows())
                _ = settings.Subscribe(s => s.ClaimGameLinks, ProtocolRegistration.RegisterWindows, fireImmediately: true);

            DownloadThrottle.LimitProvider = () => Math.Max(0, settings.GetSettings().DownloadSpeedLimitKb) * 1024L;
            DownloadThrottle.BackgroundLimitProvider = () => Math.Max(0, settings.GetSettings().PreloadSpeedLimitKb) * 1024L;
            // Off the UI thread and not awaited: decrypting logins (DPAPI / keyring) and the first token
            // refresh must not hold back the window. Both log their own failures.
            _ = Task.Run(settings.InitializeLoginsAsync);

            Services.GetRequiredService<HubServerFetcher>().RequestInitialUpdate();
            _ = Task.Run(Services.GetRequiredService<LoginManager>().InitializeAsync);
            Services.GetRequiredService<ContentManager>().StartInitialization();

            Services.GetRequiredService<TrayCoordinator>().Initialize();

            Services.GetRequiredService<ServerMonitor>().Start();
            Services.GetRequiredService<FriendsService>().Start();
            Services.GetRequiredService<JournalSyncService>().Start();
            Services.GetRequiredService<SharedActivityService>().Start();
            Services.GetRequiredService<ServerRatingsService>().Start();
            Services.GetRequiredService<ContentPreloader>().Start();
            Services.GetRequiredService<GameDataGuard>().Start();

            var commands = Services.GetRequiredService<LauncherCommands>();
            var messaging = Services.GetRequiredService<LauncherMessaging>();
            commands.RunCommandTask();

            // Never while something would be lost with this instance.
            messaging.CanYieldTo = version => LauncherUpdater.IsNewer(version, LauncherUpdater.GetVersion())
                && !commands.IsGameRunning
                && Services.GetRequiredService<LocalServerManager>().CurrentState.Phase
                    is LocalServerPhase.Idle or LocalServerPhase.Stopped or LocalServerPhase.Error;
            messaging.YieldRequested += () => Avalonia.Threading.Dispatcher.UIThread.Post(() => desktop.TryShutdown());
            messaging.StartServerTask(commands);
            AttachUriActivationTarget(commands);

            var window = new MainWindow(Services) { Title = "Starlight.Launcher" };

            var flushing = false;

            desktop.ShutdownRequested += async (_, e) =>
            {
                if (OperatingSystem.IsWindows() && WindowsSession.IsEndRequested())
                {
                    SaveBeforeSessionEnd();
                    return;
                }

                // Keep cancelling while the flush below is running, otherwise repeated close requests
                // tear the app down underneath it.
                e.Cancel = true;
                if (flushing) return;
                flushing = true;

                var sw = System.Diagnostics.Stopwatch.StartNew();
                Log.Information("Shutdown: starting");

                async Task Step(string name, Func<Task> action, TimeSpan timeout)
                {
                    try
                    {
                        await action().WaitAsync(timeout);
                        Log.Information("Shutdown: {Step} done at {Elapsed}", name, sw.Elapsed);
                    }
                    catch (TimeoutException)
                    {
                        Log.Warning("Shutdown: {Step} timed out after {Timeout}, skipping", name, timeout);
                    }
                    catch (Exception ex)
                    {
                        Log.Error(ex, "Shutdown: {Step} failed", name);
                    }
                }

                try
                {
                    await Step("local server stop",
                        () => Services.GetRequiredService<LocalServerManager>().StopAndWaitAsync(),
                        TimeSpan.FromSeconds(20));

                    await Step("diagnostic tools stop", () =>
                    {
                        // dotnet-monitor would otherwise keep listening after the launcher is gone.
                        Services.GetRequiredService<DotnetTools>().StopAll();
                        return Task.CompletedTask;
                    }, TimeSpan.FromSeconds(5));

                    await Step(".NET runtime updates stop",
                        () => Services.GetRequiredService<DotnetRuntimeManager>().StopBackgroundUpdatesAsync(),
                        TimeSpan.FromSeconds(5));

                    await Step("commands stop", () =>
                    {
                        commands.Shutdown();
                        return Task.CompletedTask;
                    }, TimeSpan.FromSeconds(2));

                    await Step("IPC messaging stop", () => Task.Run(messaging.StopAndWait), TimeSpan.FromSeconds(3));

                    await Step("UI dispose", window.CloseUiAsync, TimeSpan.FromSeconds(5));

                    await Step("account logouts",
                        () => Services.GetRequiredService<LoginManager>().WaitForLogoutsAsync(),
                        TimeSpan.FromSeconds(5));

                    await Step("journal flush", () =>
                    {
                        Services.GetRequiredService<ServerMonitor>().Stop();
                        Services.GetRequiredService<FriendsService>().Stop();
                        Services.GetRequiredService<ContentPreloader>().Stop();
                        var sync = Services.GetRequiredService<JournalSyncService>();
                        sync.Stop();
                        var activity = Services.GetRequiredService<SharedActivityService>();
                        activity.Stop();
                        var ratings = Services.GetRequiredService<ServerRatingsService>();
                        ratings.Stop();
                        return Task.WhenAll(Services.GetRequiredService<JournalService>().FlushAsync(), sync.FlushAsync(), activity.FlushAsync(), ratings.FlushAsync());
                    }, TimeSpan.FromSeconds(5));

                    await Step("trusted files flush", Services.GetRequiredService<GameDataGuard>().FlushAsync, TimeSpan.FromSeconds(5));

                    await Step("launch profiles flush", Services.GetRequiredService<LaunchProfileService>().FlushAsync, TimeSpan.FromSeconds(5));

                    await Step("settings flush", settings.FlushPendingSavesAsync, TimeSpan.FromSeconds(5));
                }
                finally
                {
                    desktop.Shutdown();
                    Log.Information("Shutdown: complete at {Elapsed}", sw.Elapsed);
                }
            };

            window.Closing += (_, e) =>
            {
                if (e.CloseReason == WindowCloseReason.WindowClosing && settings.GetSettings().CollapseInTrayOnClose)
                {
                    e.Cancel = true;
                    Avalonia.Threading.Dispatcher.UIThread.Post(Services.GetRequiredService<INativeTray>().HideWindow);
                }
            };

            var previousState = window.WindowState;

            window.PropertyChanged += (_, e) =>
            {
                if (e.Property != Window.WindowStateProperty)
                    return;

                var current = window.WindowState;

                if (previousState != WindowState.Minimized
                    && current == WindowState.Minimized
                    && settings.GetSettings().CollapseInTrayOnMinimize)
                {
                    Services.GetRequiredService<INativeTray>().HideWindow();
                }

                previousState = current;
            };

            desktop.MainWindow = window;

            Services.GetRequiredService<IBridge>().InitializeWindow();

            window.Show();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void SaveBeforeSessionEnd()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Log.Information("Session end: saving data");

        (string Name, Func<Task> Action)[] steps =
        [
            ("local server stop", () => Services.GetRequiredService<LocalServerManager>().StopAndWaitAsync()),
            ("settings", () => Services.GetRequiredService<SettingsService>().FlushPendingSavesAsync()),
            ("journal", () => Services.GetRequiredService<JournalService>().FlushAsync()),
            ("journal sync", () => Services.GetRequiredService<JournalSyncService>().FlushAsync()),
            ("shared activity", () => Services.GetRequiredService<SharedActivityService>().FlushAsync()),
            ("server ratings", () => Services.GetRequiredService<ServerRatingsService>().FlushAsync()),
            ("trusted files", () => Services.GetRequiredService<GameDataGuard>().FlushAsync()),
            ("launch profiles", () => Services.GetRequiredService<LaunchProfileService>().FlushAsync()),
        ];

        var tasks = Array.ConvertAll(steps, step => Task.Run(async () =>
        {
            try
            {
                await step.Action();
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Session end: {Step} failed", step.Name);
            }
        }));

        if (!Task.WaitAll(tasks, _sessionEndTimeout))
            Log.Warning("Session end: not finished in time: {Steps}", steps.Where((_, i) => !tasks[i].IsCompleted).Select(s => s.Name));

        Log.Information("Session end: done at {Elapsed}", sw.Elapsed);
    }

    private readonly Lock _uriActivationLock = new();
    private readonly List<LauncherActivationMessage> _pendingUriActivations = [];
    private LauncherCommands? _uriActivationTarget;

    private void SubscribeToUriActivation()
    {
        if (this.TryGetFeature<IActivatableLifetime>() is not { } activatable)
            return;

        activatable.Activated += (_, e) =>
        {
            if (e is not ProtocolActivatedEventArgs { Kind: ActivationKind.OpenUri, Uri: { } uri })
                return;

            if (!ProtocolRegistration.IsHandledScheme(uri.Scheme))
            {
                Log.Warning("Ignoring activation with foreign URI scheme {Scheme}", uri.Scheme);
                return;
            }

            var message = LauncherUriRouter.Classify(uri);
            Log.Information("Protocol activation {Uri} classified as {Kind}", uri.GetLeftPart(UriPartial.Path), message.Kind);

            LauncherCommands? target;
            lock (_uriActivationLock)
            {
                target = _uriActivationTarget;
                if (target == null)
                {
                    _pendingUriActivations.Add(message);
                    return;
                }
            }

            target.TryQueueMessage(message);
        };
    }

    private void AttachUriActivationTarget(LauncherCommands commands)
    {
        LauncherActivationMessage[] pending;
        lock (_uriActivationLock)
        {
            _uriActivationTarget = commands;
            pending = [.. _pendingUriActivations];
            _pendingUriActivations.Clear();
        }

        foreach (var message in pending)
            commands.TryQueueMessage(message);
    }

    private static void RegisterServices(IServiceCollection services)
    {
        _ = services.AddLogging(b => b.ClearProviders()
            .AddSerilog(Log.Logger)
            .AddFilter("Microsoft.AspNetCore", LogLevel.Warning));

        _ = OperatingSystem.IsWindows()
            ? services.AddSingleton<ILoginKeyProvider, DpapiKeyProvider>()
            : services.AddSingleton<FileKeyProvider>().AddSingleton<ILoginKeyProvider, SecretStoreKeyProvider>();

        _ = services.AddNativeUi();
        _ = services.AddSingleton<INativeTray, AvaloniaTray>();
        _ = services.AddSingleton<IFileDialogService, AvaloniaFileDialogService>();

        _ = services.AddSingleton<SettingsService>();
        _ = services.AddSingleton<DiscordRichPresence>();
        _ = services.AddSingleton<TrayCoordinator>();
        _ = services.AddSingleton(PendingMessaging ?? new LauncherMessaging());
        _ = services.AddSingleton<LauncherCommands>();

        var proxy = new LauncherProxy(HttpClient.DefaultProxy);
        HttpClient.DefaultProxy = proxy;
        _ = services.AddSingleton(proxy);
        _ = services.AddSingleton<IWebProxy>(proxy);
        _ = services.AddSingleton<ProxyService>();

        var httpClient = HappyEyeballsHttp.CreateHttpClient(proxy: proxy);
        _ = services.AddSingleton(httpClient);
        _ = services.AddSingleton<ILocalizationManager, LocalizationManager>();
        _ = services.AddSingleton<HubApi>();
        _ = services.AddSingleton<AuthApi>();
        _ = services.AddSingleton<HubServerFetcher>();
        _ = services.AddSingleton(sp =>
        {
            var fetcher = sp.GetRequiredService<HubServerFetcher>();
            return new ServerInfoLoader(fetcher.UpdateInfoForAsync);
        });
        _ = services.AddSingleton<ServerStatusCache>();
        _ = services.AddSingleton<ContentManager>();
        _ = services.AddSingleton<ICdnRegistry, CdnRegistry>();
        _ = services.AddSingleton<EngineSourceGuard>();
        _ = services.AddSingleton<NullLinkServers>();
        _ = services.AddSingleton<IEngineManager, EngineManagerDynamic>();
        _ = services.AddSingleton<Updater>();
        _ = services.AddSingleton<LoginManager>();
        _ = services.AddSingleton<StarlightAuthApi>();
        _ = services.AddSingleton<StarlightBackend>();
        _ = services.AddSingleton<AccountSessionsService>();
        _ = services.AddSingleton<SteamAuthService>();
        _ = services.AddSingleton<DiscordAuthService>();
        _ = services.AddSingleton<ClientLogManager>();
        _ = services.AddSingleton<DotnetRuntimeManager>();
        _ = services.AddSingleton<LocalServerManager>();
        _ = services.AddSingleton<JournalService>();
        _ = services.AddSingleton<TracyProfiler>();
        _ = services.AddSingleton<ClientDiagnostics>();
        _ = services.AddSingleton<DiagnosticsBundle>();
        _ = services.AddSingleton<ClientConsole>();
        _ = services.AddSingleton<DotnetTools>();
        _ = services.AddSingleton<RenderDocInstaller>();
        _ = services.AddSingleton<ServerMonitor>();
        _ = services.AddSingleton<FriendsService>();
        _ = services.AddSingleton<JournalSyncService>();
        _ = services.AddSingleton<SharedActivityService>();
        _ = services.AddSingleton<ServerRatingsService>();
        _ = services.AddSingleton<MeteredConnection>();
        _ = services.AddSingleton<ContentPreloader>();
        _ = services.AddSingleton<ReplaysService>();
        _ = services.AddSingleton<ConnectionChecker>();
        _ = services.AddSingleton<GameDataGuard>();
        _ = services.AddSingleton<LaunchProfileService>();
        _ = services.AddSingleton<Connector>();
        _ = services.AddSingleton<UiActivity>();
        _ = services.AddSingleton<UiTicker>();
        _ = services.AddSingleton<LauncherUpdater>();
        _ = services.AddSingleton<IBridge, Bridge>();
        _ = services.AddSingleton<AppState>(); // Service for UI refresh.
    }
}
