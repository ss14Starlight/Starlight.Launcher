using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Components.Atoms.Dialogs;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Models.DiscordRichPresence;
using Starlight.Launcher.UI.Models.Journal;
using Starlight.Launcher.UI.Models.LauncherUpdater;
using Starlight.Launcher.UI.Models.Settings;
using Starlight.Launcher.UI.Native;
using Starlight.Launcher.UI.Native.Kit;
using Starlight.Launcher.UI.Native.Rendering;
using Starlight.Launcher.UI.Native.Styling;
using Starlight.Launcher.UI.Services;

namespace Starlight.Launcher.UI.Components.Layout;

public partial class MainLayout : LocalizedLayoutBase, IDisposable
{
    [Inject] private ViewportInfo _viewport { get; set; } = default!;
    [Inject] private IBridge _bridge { get; set; } = default!;
    [Inject] private NavigationManager _navigation { get; set; } = default!;
    [Inject] private ISnackbar _snackbar { get; set; } = default!;
    [Inject] private IDialogService _dialogService { get; set; } = default!;
    [Inject] private AppState _state { get; set; } = default!;
    [Inject] private ILogger<MainLayout> _logger { get; set; } = default!;

    private IDisposable? _locationChangingRegistration;

    private static bool s_shouldShowAppBar => OperatingSystem.IsWindows();

    private bool _isSmallScreen => _viewport.IsSmall;

    private bool _hasBottomBar => _elementPosition is ElementPosition.Bottom or ElementPosition.Top || _isSmallScreen;

    private bool _hasSideBar => !_hasBottomBar;

    private bool _animatedBackground = true;

    private bool _changelogLoading;

    private bool _suspiciousFilesOpen;

    private SnackbarMessage? _loginsUnsavedMessage;

    private string _scene => PathOf(_navigation.Uri) switch
    {
        "/servers" => "servers",
        "/hub" => "hub",
        "/local-server" => "local",
        "/settings" => "settings",
        "/development" => "development",
        "/journal" => "journal",
        "/friends" => "friends",
        "/auth" => "auth",
        _ => "home",
    };

    private static string PathOf(string url)
        => new Uri(url).AbsolutePath.TrimEnd('/') is { Length: > 0 } path ? path : "/";

    private static string ToDataTheme(AppTheme t, bool systemPrefersDark) => t switch
    {
        AppTheme.EmeraldLight => "emerald-light",
        AppTheme.EmeraldDark => "emerald-dark",
        AppTheme.AmberLight => "amber-light",
        AppTheme.AmberDark => "amber-dark",
        AppTheme.Midnight => "midnight",
        AppTheme.RoseLight => "rose-light",
        AppTheme.RoseDark => "rose-dark",
        AppTheme.VioletLight => "violet-light",
        AppTheme.VioletDark => "violet-dark",
        AppTheme.OceanLight => "ocean-light",
        AppTheme.OceanDark => "ocean-dark",
        AppTheme.CitrusLight => "citrus-light",
        AppTheme.CitrusDark => "citrus-dark",
        AppTheme.SlateLight => "slate-light",
        AppTheme.SlateDark => "slate-dark",
        AppTheme.System => systemPrefersDark ? "emerald-dark" : "emerald-light",
        _ => "emerald-light"
    };

    private (DateOnly Date, string? Theme)? _holidayTheme;

    private ErrorBoundary? _errorBoundary;
    private ElementPosition _elementPosition;

    protected override void OnParametersSet() => _errorBoundary?.Recover();

    protected override async Task OnInitializedAsync()
    {
        _bridge.NotificationRaised += OnNotificationRaised;

        var settings = await _bridge.GetSettingsAsync();
        _elementPosition = settings.Navigation;
        await ApplyThemeAsync();
        _viewport.Changed += Repaint;
        _bridge.WindowStateChanged += Repaint;
        _state.OnChange += AppCalledRepaint;
        _navigation.LocationChanged += OnLocationChanged;
        _bridge.LoginsUnrecoverable += OnLoginsUnrecover;
        _bridge.LoginsUnsavedChanged += OnLoginsUnsavedChanged;
        if (_bridge.AreLoginsUnsaved)
            ShowLoginsUnsaved();

        _bridge.ConfirmForeignEngine += OnConfirmForeignEngine;
        _bridge.ConfirmInsecureEngine += OnConfirmInsecureEngine;
        _bridge.SuspiciousFilesChanged += OnSuspiciousFilesChanged;

        if (settings.CollapseInTrayOnStart)
            _bridge.HideWindow(); // If layout is initialized - window exists, so we can hide it right away if the user wants that.

        _bridge.CleanupOldInstallers();
    }

    private void OnNotificationRaised(LauncherNotification notification) => _ = InvokeAsync(() =>
    {
        var severity = notification.Kind switch
        {
            LauncherNotificationKind.AutoConnect or LauncherNotificationKind.SlotFree or LauncherNotificationKind.QueueReady => Severity.Success,
            LauncherNotificationKind.AccountRequired or LauncherNotificationKind.GameRunning => Severity.Warning,
            LauncherNotificationKind.Info => Severity.Normal,
            _ => Severity.Info,
        };

        _ = _snackbar.Add(
            $"{notification.Title}: {notification.Message}",
            severity,
            config =>
            {
                if (notification.Kind == LauncherNotificationKind.FriendRequest)
                {
                    config.Action = L["main-layout-notification-open-friends"];
                    config.ActionColor = Color.Primary;
                    config.OnClick = __ =>
                    {
                        _navigation.NavigateTo("/friends");
                        return Task.CompletedTask;
                    };
                }
                else if (notification.Kind == LauncherNotificationKind.AccountRequired)
                {
                    config.RequireInteraction = true;
                    config.Action = L["main-layout-notification-sign-in"];
                    config.ActionColor = Color.Primary;
                    config.OnClick = __ =>
                    {
                        _navigation.NavigateTo("/auth");
                        return Task.CompletedTask;
                    };
                }
                else if (notification is { Kind: LauncherNotificationKind.GameRunning, Address: { } rejectedAddress })
                {
                    config.RequireInteraction = true;
                    config.Action = L["main-layout-notification-connect"];
                    config.ActionColor = Color.Primary;
                    config.OnClick = __ =>
                    {
                        _bridge.RequestConnect(rejectedAddress);
                        return Task.CompletedTask;
                    };
                }
                else if (notification.Address is { } address && notification.Kind != LauncherNotificationKind.AutoConnect)
                {
                    config.RequireInteraction = notification.Kind == LauncherNotificationKind.QueueReady;
                    config.Action = notification.Kind == LauncherNotificationKind.FriendPlaying
                        ? L["main-layout-notification-join-friend"]
                        : L["main-layout-notification-connect"];
                    config.ActionColor = Color.Primary;
                    config.OnClick = __ => ShowConnecting(address);
                }
            });
    });

    private async Task ShowConnecting(string address)
    {
        if (!await ServerQueueDialog.ConfirmConnectAsync(_dialogService, _bridge, address, null))
            return;

        var parameters = new DialogParameters<ConnectingDialog>
        {
            { x => x.Address, address },
            { x => x.Title, null }
        };

        _ = await _dialogService.ShowAsync<ConnectingDialog>(null, parameters, new DialogOptions
        {
            BackdropClick = false,
            CloseOnEscapeKey = false,
            CloseButton = false,
            MaxWidth = MaxWidth.ExtraSmall,
            FullWidth = true
        });
    }

    private void OnLoginsUnrecover()
        => _snackbar.Add(
            L["settings-logins-unrecoverable"],
            Severity.Error,
            config =>
            {
                config.Action = L["settings-logins-unrecoverable-action"];
                config.ActionColor = Color.Primary;
                config.OnClick = __ =>
                {
                    _ = _dialogService.ShowAsync<LoginsUnrecoverableDialog>(
                        null,
                        new DialogParameters<LoginsUnrecoverableDialog>
                        {
                            { nameof(LoginsUnrecoverableDialog.Logins), _bridge.GetLogins() }
                        },
                        new DialogOptions
                        {
                            CloseOnEscapeKey = false,
                            BackdropClick = false,
                            CloseButton = false
                        });
                    return Task.CompletedTask;
                };
            });

    private void OnLoginsUnsavedChanged() => _ = InvokeAsync(() =>
    {
        if (_bridge.AreLoginsUnsaved)
        {
            ShowLoginsUnsaved();
            return;
        }

        if (_loginsUnsavedMessage is { } shown)
            _snackbar.Remove(shown);

        _loginsUnsavedMessage = null;
        _ = _snackbar.Add(L["main-layout-logins-saved"], Severity.Success);
    });

    private void ShowLoginsUnsaved()
    {
        var added = _snackbar.Add(
            L["main-layout-logins-unsaved"],
            Severity.Error,
            config =>
            {
                config.RequireInteraction = true;
                config.Action = L["main-layout-logins-unsaved-action"];
                config.ActionColor = Color.Primary;
                config.OnClick = __ => _bridge.RetryLoginsAsync();
            });

        _loginsUnsavedMessage = added ?? _loginsUnsavedMessage;
    }

    // Raised from the updater thread while the connecting dialog is open; the answer decides whether the launch goes on.
    private Task<bool> OnConfirmForeignEngine(ForeignEngineWarning warning)
        => ConfirmEngineAsync("foreign-engine-dialog-title",
            new DialogParameters<ForeignEngineWarningDialog> { { x => x.Warning, warning } });

    private Task<bool> OnConfirmInsecureEngine(string version)
        => ConfirmEngineAsync("insecure-engine-dialog-title",
            new DialogParameters<InsecureEngineWarningDialog> { { x => x.EngineVersion, version } });

    private Task<bool> ConfirmEngineAsync<TDialog>(string titleKey, DialogParameters<TDialog> parameters)
        where TDialog : IComponent
    {
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        _ = InvokeAsync(async () =>
        {
            try
            {
                var dialog = await _dialogService.ShowAsync<TDialog>(
                    L[titleKey],
                    parameters,
                    new DialogOptions
                    {
                        BackdropClick = false,
                        CloseOnEscapeKey = true,
                        MaxWidth = MaxWidth.Small,
                        FullWidth = true
                    });

                var result = await dialog.Result;
                _ = answer.TrySetResult(result is { Canceled: false });
            }
            catch (Exception e)
            {
                _ = answer.TrySetException(e);
            }
        });

        return answer.Task;
    }

    private void OnSuspiciousFilesChanged() => _ = InvokeAsync(async () =>
    {
        try
        {
            await ShowSuspiciousFilesAsync();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Can't show the suspicious files warning");
        }
    });

    private async Task ShowSuspiciousFilesAsync()
    {
        if (_suspiciousFilesOpen)
            return;

        _suspiciousFilesOpen = true;
        try
        {
            while (_bridge.GetSuspiciousFiles().Count > 0)
            {
                var dialog = await _dialogService.ShowAsync<SuspiciousFilesDialog>(
                    null,
                    [],
                    new DialogOptions
                    {
                        BackdropClick = false,
                        CloseOnEscapeKey = false,
                        MaxWidth = MaxWidth.Medium,
                        FullWidth = true
                    });

                _ = await dialog.Result;
            }
        }
        finally
        {
            _suspiciousFilesOpen = false;
        }
    }

    private async Task CheckDataFolderAccess()
    {
        var path = (await _bridge.GetSettingsAsync()).DirLauncherData;
        if (await _bridge.IsDirectoryWritableAsync(path))
            return;

        _ = _snackbar.Add(
            L.GetString("main-layout-data-folder-no-access", ("path", path)),
            Severity.Error,
            config =>
            {
                config.RequireInteraction = true;
                config.Action = L["main-layout-data-folder-no-access-action"];
                config.ActionColor = Color.Primary;
                config.OnClick = __ =>
                {
                    _navigation.NavigateTo("/settings");
                    return Task.CompletedTask;
                };
            });
    }

    private void CheckUnreadableSettingsFiles()
    {
        var files = _bridge.GetUnreadableSettingsFiles();
        if (files.Count == 0)
            return;

        _ = _snackbar.Add(
            L.GetString("main-layout-settings-unreadable", ("files", string.Join(", ", files.Select(Path.GetFileName)))),
            Severity.Warning,
            config =>
            {
                config.RequireInteraction = true;
                config.Action = L["main-layout-settings-unreadable-action"];
                config.ActionColor = Color.Primary;
                config.OnClick = __ =>
                {
                    if (Path.GetDirectoryName(files[0]) is { } dir)
                        _bridge.OpenPath(dir);

                    return Task.CompletedTask;
                };
            });
    }

    private async Task ShowEpilepsyWarningIfNeeded()
    {
        if ((await _bridge.GetSettingsAsync()).EpilepsyWarningAccepted)
            return;

        var dialog = await _dialogService.ShowAsync<EpilepsyWarningDialog>(
            null,
            [],
            new DialogOptions
            {
                BackdropClick = false,
                CloseOnEscapeKey = false,
                CloseButton = false,
                MaxWidth = MaxWidth.Small,
                FullWidth = true
            });

        if (await dialog.Result is { Canceled: false })
            _bridge.UpdateSettings(s => s with { EpilepsyWarningAccepted = true });
    }

    private async Task ShowDefaultsChangedIfNeeded()
    {
        var changes = _bridge.GetPendingDefaultChanges();
        if (changes.Count == 0)
            return;

        var dialog = await _dialogService.ShowAsync<DefaultsChangedDialog>(
            null,
            new DialogParameters<DefaultsChangedDialog> { { x => x.Changes, changes } },
            new DialogOptions
            {
                CloseOnEscapeKey = true,
                BackdropClick = false,
                MaxWidth = MaxWidth.Medium,
                FullWidth = true
            });

        _ = await dialog.Result;
    }

    private async Task ShowChangelogIfNeeded()
    {
        if (!_bridge.ShouldShowChangelog())
            return;

        IReadOnlyList<ChangelogEntry> entries;
        try
        {
            entries = await _bridge.GetChangelogsToShow();
        }
        catch
        {
            return;
        }

        if (entries.Count == 0)
            return;

        var parameters = new DialogParameters<ChangelogDialog>
        {
            { x => x.Entries, entries }
        };

        var dialog = await _dialogService.ShowAsync<ChangelogDialog>(
            null,
            parameters,
            new DialogOptions
            {
                CloseOnEscapeKey = true,
                BackdropClick = true,
                MaxWidth = MaxWidth.Medium,
                FullWidth = true
            });

        _ = await dialog.Result;

        _bridge.MarkChangelogSeen();
    }

    private async Task CheckUpdate()
    {
        if (_bridge.TakeFailedUpdateReport() is { } report)
        {
            _ = await _dialogService.ShowMessageBoxAsync(
                L["update-failed-title"],
                (MarkupString)$"<p>{System.Net.WebUtility.HtmlEncode(L["update-failed-text"])}</p><pre style=\"white-space:pre-wrap;font-size:12px;opacity:.8\">{System.Net.WebUtility.HtmlEncode(report)}</pre>",
                yesText: L["general-close"]);
        }

        try
        {
            var info = await _bridge.IsUpdateAvailable();

            if (!info.IsUpdateAvailable)
                return;

            _ = _snackbar.Add(
                L.GetString("settings-menu-update-found", ("latest", info.LatestVersion)),
                Severity.Warning,
                config =>
                {
                    config.Action = L["settings-menu-update-download"];
                    config.ActionColor = Color.Info;
                    config.OnClick = __ =>
                    {
                        if (info.Asset is { } asset)
                        {
                            var parameters = new DialogParameters<LauncherUpdateDialog>
                            {
                        { x => x.Asset, asset }
                            };
                            _ = _dialogService.ShowAsync<LauncherUpdateDialog>(
                                null,
                                parameters,
                                new DialogOptions
                                {
                                    CloseOnEscapeKey = false,
                                    BackdropClick = false,
                                    CloseButton = false
                                });
                        }
                        else
                        {
                            _bridge.OpenBrowser(info.ReleasePageUrl);
                        }

                        return Task.CompletedTask;
                    };
                });
        }
        catch
        {
        }
    }

    private async Task ShowAllChangelogs()
    {
        if (_changelogLoading)
            return;

        _changelogLoading = true;

        IReadOnlyList<ChangelogEntry> entries;
        try
        {
            entries = await _bridge.GetAllChangelogs();
        }
        catch
        {
            _ = _snackbar.Add(L["changelog-fetch-failed"], Severity.Error);
            return;
        }
        finally
        {
            _changelogLoading = false;
            StateHasChanged();
        }

        if (entries.Count == 0)
        {
            _ = _snackbar.Add(L["changelog-empty"], Severity.Info);
            return;
        }

        _ = await _dialogService.ShowAsync<ChangelogDialog>(
            null,
            new DialogParameters<ChangelogDialog> { { x => x.Entries, entries } },
            new DialogOptions
            {
                CloseOnEscapeKey = true,
                BackdropClick = true,
                MaxWidth = MaxWidth.Medium,
                FullWidth = true
            });
    }

    private ValueTask OnLocationChanging(LocationChangingContext context)
    {
        PageView.Current?.Leave(PathOf(_navigation.Uri), PathOf(_navigation.ToAbsoluteUri(context.TargetLocation).AbsoluteUri));
        return ValueTask.CompletedTask;
    }

    private void Repaint() => _ = InvokeAsync(StateHasChanged);

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e)
    {
        var uri = new Uri(e.Location);
        _bridge.Presence.SetNavigation(uri.AbsolutePath switch
        {
            "/" or "/hub" or "/servers" => PresenceState.SearchingServers,
            "/settings" or "/development" => PresenceState.SettingUp,
            "/auth" => PresenceState.ManagesLogins,
            _ => PresenceState.Idle
        });
    }

    private async Task ApplyThemeAsync()
    {
        try
        {
            var settings = await _bridge.GetSettingsAsync();
            _animatedBackground = settings.AnimatedBackground;
            var themeName = ToDataTheme(settings.Theme, Desktop.PrefersDark);

            var today = DateOnly.FromDateTime(DateTime.Today);

            if (_holidayTheme?.Date != today)
            {
                var themes = HolidayThemes.For(today);
                _holidayTheme = (today, themes.Count > 0 ? themes[Random.Shared.Next(themes.Count)] : null);
            }

            if (settings.HolidayThemes && _holidayTheme.Value.Theme is { } holidayTheme)
                themeName = holidayTheme;

            LauncherTheme.Use(themeName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Can't apply the theme!");
        }
    }

    private void AppCalledRepaint() => _ = InvokeAsync(async () =>
    {
        var settings = await _bridge.GetSettingsAsync();
        await ApplyThemeAsync();
        _elementPosition = settings.Navigation;
        StateHasChanged();
    });

    public override void Dispose()
    {
        base.Dispose();
        GC.SuppressFinalize(this);
        _viewport.Changed -= Repaint;
        _bridge.WindowStateChanged -= Repaint;
        _state.OnChange -= AppCalledRepaint;
        _navigation.LocationChanged -= OnLocationChanged;
        _locationChangingRegistration?.Dispose();
        _bridge.LoginsUnrecoverable -= OnLoginsUnrecover;
        _bridge.LoginsUnsavedChanged -= OnLoginsUnsavedChanged;
        _bridge.ConfirmForeignEngine -= OnConfirmForeignEngine;
        _bridge.ConfirmInsecureEngine -= OnConfirmInsecureEngine;
        _bridge.SuspiciousFilesChanged -= OnSuspiciousFilesChanged;
        _bridge.NotificationRaised -= OnNotificationRaised;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (firstRender)
        {
            try
            {
                _locationChangingRegistration = _navigation.RegisterLocationChangingHandler(OnLocationChanging);

                await ShowSuspiciousFilesAsync();
                await ShowEpilepsyWarningIfNeeded();
                await CheckDataFolderAccess();
                CheckUnreadableSettingsFiles();
                await ShowDefaultsChangedIfNeeded();
                await ShowChangelogIfNeeded();
                await CheckUpdate();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Startup checks of the layout have failed");
            }
        }

        await base.OnAfterRenderAsync(firstRender);
    }

    private void OnTitleBarPressed(MouseEventArgs e)
    {
        if (!s_shouldShowAppBar)
            return;

        if (e.Detail == 2)
            _bridge.ToggleMaximizeWindow();
        else
            _bridge.BeginWindowDrag();
    }
}
