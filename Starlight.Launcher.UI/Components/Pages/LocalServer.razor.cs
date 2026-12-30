using System.Collections.Concurrent;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Components.Atoms.Dialogs;
using Starlight.Launcher.UI.Components.Atoms.Settings;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Helpers;
using Starlight.Launcher.UI.Models.LocalServer;
using Starlight.Launcher.UI.Models.Settings;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Pages;

public partial class LocalServer : LocalizedComponentBase, IDisposable
{
    private const int MaxConsoleLines = 5000;

    private static readonly TimeSpan _consoleFlushInterval = TimeSpan.FromMilliseconds(100);

    [Inject] private IBridge _bridge { get; set; } = default!;
    [Inject] private IDialogService _dialog { get; set; } = default!;
    [Inject] private NavigationManager _navigation { get; set; } = default!;
    [Inject] private ISnackbar _snackbar { get; set; } = default!;

    private List<LocalServerSourceConfig> _sources = [];
    private int _selectedIndex = -1;

    private LocalServerSourceConfig? _selectedSource
        => _selectedIndex >= 0 && _selectedIndex < _sources.Count ? _sources[_selectedIndex] : null;

    private LocalServerLatestBuildResult? _latestBuild;
    private bool _refreshing;
    private bool _clearing;

    private readonly Dictionary<string, string> _knownCVarValues = [];
    private List<ServerCVarValue> _customCVars = [];

    private LocalServerState _state = new(LocalServerPhase.Idle);
    private readonly RingBuffer<LocalServerLogLine> _console = new(MaxConsoleLines);

    private IReadOnlyList<LocalServerLogLine>? _pausedConsole;

    private IReadOnlyList<LocalServerLogLine> _visibleConsole => _pausedConsole ?? _console;

    private readonly ConcurrentQueue<LocalServerLogLine> _pendingOutput = new();
    private int _flushScheduled;
    private bool _disposed;
    private bool _autoScrollEnabled = true;
    private string _commandInput = "";

    private bool _policyChecked;
    private bool _policyAccepted;

    private const string LocalServerConnectAddress = "ss14://localhost";

    protected override async Task OnInitializedAsync()
    {
        await base.OnInitializedAsync();

        var settings = await _bridge.GetSettingsAsync();
        _policyAccepted = settings.LocalServerPolicyAccepted;

        _state = _bridge.GetLocalServerState();
        _console.AddRange(_bridge.GetLocalServerConsoleBuffer());

        _bridge.LocalServerStateChanged += OnStateChanged;
        _bridge.LocalServerOutput += OnOutput;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        await base.OnAfterRenderAsync(firstRender);

        if (!firstRender || _policyChecked)
            return;

        _policyChecked = true;
        if (_policyAccepted)
            return;

        await ShowPolicyDialogAsync();
    }

    private async Task ShowPolicyDialogAsync()
    {
        var options = new DialogOptions
        {
            CloseButton = false,
            MaxWidth = MaxWidth.Small,
            FullWidth = true,
            BackdropClick = false
        };

        var parameters = new DialogParameters<AlertDialog>
        {
            { x => x.DescriptionKey, "local-server-policy-alert-description" }
        };

        var dialog = await _dialog.ShowAsync<AlertDialog>(L["local-server-policy-alert-title"], parameters, options);
        if ((await dialog.Result).Canceled)
        {
            _navigation.NavigateTo("/");
            return;
        }

        _policyAccepted = true;
        var settings = await _bridge.GetSettingsAsync();
        await _bridge.WriteSettingsAsync(settings with { LocalServerPolicyAccepted = true });
        await InvokeAsync(StateHasChanged);
    }

    private async Task<List<LocalServerSourceConfig>?> FetchSources()
    {
        var settings = await _bridge.GetSettingsAsync();
        _sources = settings.LocalServerSources;
        if (_selectedIndex < 0 && _sources.Count > 0)
            _selectedIndex = _sources.FindIndex(s => s.Enabled);

        LoadCVarState();
        return _sources;
    }

    private async Task OnSourcesChanged(List<LocalServerSourceConfig> sources)
    {
        _sources = sources;
        if (_selectedIndex >= _sources.Count)
            _selectedIndex = _sources.Count > 0 ? 0 : -1;

        var settings = await _bridge.GetSettingsAsync();
        await _bridge.WriteSettingsAsync(settings with { LocalServerSources = sources });
        LoadCVarState();
        await InvokeAsync(StateHasChanged);
    }

    private async Task SaveSettings(Func<AppSettings, AppSettings> change)
        => await _bridge.WriteSettingsAsync(change(await _bridge.GetSettingsAsync()));

    private Task OnSourceIndexSelected(int index)
    {
        _selectedIndex = index;
        _latestBuild = null;
        LoadCVarState();
        return Task.CompletedTask;
    }

    private static IEnumerable<IGrouping<string, ServerCVarDefinition>> s_groupedKnownCVars
        => ServerCVarCatalog.KnownCVars.GroupBy(d => d.Group);

    private void LoadCVarState()
    {
        _knownCVarValues.Clear();
        _customCVars = [];

        if (_selectedSource is not { } source)
            return;

        var overrides = ServerCVarValue.WithoutRepeats(source.CVarOverrides);
        var overridesByKey = overrides.ToDictionary(v => v.Key);

        foreach (var def in ServerCVarCatalog.KnownCVars)
            _knownCVarValues[def.Key] = overridesByKey.TryGetValue(def.Key, out var v) ? v.Value : def.DefaultValue;

        var knownKeys = ServerCVarCatalog.KnownCVars.Select(d => d.Key).ToHashSet();
        _customCVars = [.. overrides.Where(v => !knownKeys.Contains(v.Key))];
    }

    private string GetKnownValue(ServerCVarDefinition def)
        => _knownCVarValues.TryGetValue(def.Key, out var v) ? v : def.DefaultValue;

    private void SetKnownValue(string key, string value) => _knownCVarValues[key] = value;

    private bool GetKnownBool(string key) => _knownCVarValues.TryGetValue(key, out var v) && v == "true";

    private void SetKnownBool(string key, bool value) => _knownCVarValues[key] = value ? "true" : "false";

    private void AddCustomCVar() => _customCVars.Add(new ServerCVarValue("", "", ServerCVarType.String, ""));

    private void RemoveCustomCVar(int index) => _customCVars.RemoveAt(index);

    private void SetCustomCVarGroup(int index, string value) => _customCVars[index] = _customCVars[index] with { Group = value };

    private void SetCustomCVarName(int index, string value) => _customCVars[index] = _customCVars[index] with { Name = value };

    private void SetCustomCVarType(int index, ServerCVarType value) => _customCVars[index] = _customCVars[index] with { Type = value };

    private void SetCustomCVarValue(int index, string value) => _customCVars[index] = _customCVars[index] with { Value = value };

    private void SetCustomCVarBool(int index, bool value) => _customCVars[index] = _customCVars[index] with { Value = value ? "true" : "false" };

    private bool GetCustomCVarBool(int index) => _customCVars[index].Value == "true";

    private async Task SaveServerConfig()
    {
        if (_selectedSource is not { } source)
            return;

        var overrides = new List<ServerCVarValue>();
        foreach (var def in ServerCVarCatalog.KnownCVars)
            overrides.Add(new ServerCVarValue(def.Group, def.Name, def.Type, GetKnownValue(def)));

        var unfinished = new List<ServerCVarValue>();
        foreach (var cvar in _customCVars)
        {
            if (!string.IsNullOrWhiteSpace(cvar.Group) && !string.IsNullOrWhiteSpace(cvar.Name))
                overrides.Add(cvar);
            else
                unfinished.Add(cvar);
        }

        _sources[_selectedIndex] = source with { CVarOverrides = ServerCVarValue.WithoutRepeats(overrides) };

        LoadCVarState();
        _customCVars.AddRange(unfinished);

        var settings = await _bridge.GetSettingsAsync();
        await _bridge.WriteSettingsAsync(settings with { LocalServerSources = _sources });

        _ = _snackbar.Add(L["local-server-config-saved"], Severity.Success);
    }

    private async Task RefreshLatestBuild()
    {
        if (_selectedSource is not { } source)
            return;

        _refreshing = true;
        try
        {
            _latestBuild = await _bridge.FetchLocalServerLatestBuildAsync(source.Url);
        }
        catch (Exception e)
        {
            _ = _snackbar.Add(e.Message, Severity.Error);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private async Task StartServer()
    {
        if (_selectedSource is not { } source)
            return;

        try
        {
            await _bridge.StartLocalServerAsync(source.Name, source.Url, source.CVarOverrides);
        }
        catch (LocalServerRuntimeUnavailableException e)
        {
            _ = _snackbar.Add(L.GetString("local-server-error-runtime-unavailable", ("version", e.RuntimeVersion)), Severity.Error);
        }
        catch (LocalServerBackupFailedException e)
        {
            _ = _snackbar.Add(L.GetString("local-server-error-backup-failed", ("reason", e.Reason)), Severity.Error);
        }
        catch (Exception e)
        {
            _ = _snackbar.Add(e.Message, Severity.Error);
        }
    }

    private void StopServer() => _bridge.StopLocalServer();

    private bool CanConnect() => _state.Phase == LocalServerPhase.Running;

    private async Task ConnectToServer()
    {
        var options = new DialogOptions
        {
            CloseOnEscapeKey = false,
            BackdropClick = false,
            CloseButton = false
        };

        var parameters = new DialogParameters<ConnectingDialog>
        {
            { x => x.Address, LocalServerConnectAddress },
            { x => x.Title, null }
        };

        _ = await _dialog.ShowAsync<ConnectingDialog>(L["local-server-connecting-title"], parameters, options);
    }

    private bool CanClearInstalledServers() => !_clearing && !CanStop();

    private async Task ClearInstalledServers()
    {
        var confirmed = await _dialog.ShowMessageBoxAsync(
            L["local-server-clear-confirm-title"],
            L["local-server-clear-confirm-text"],
            yesText: L["local-server-clear-confirm-yes"],
            cancelText: L["local-server-clear-confirm-cancel"]);

        if (confirmed != true)
            return;

        _clearing = true;
        try
        {
            await _bridge.ClearLocalServerInstallsAsync();
            _latestBuild = null;
            _ = _snackbar.Add(L["local-server-clear-done"], Severity.Success);
        }
        catch (Exception e)
        {
            _ = _snackbar.Add(e.Message, Severity.Error);
        }
        finally
        {
            _state = _bridge.GetLocalServerState();
            _clearing = false;
        }
    }

    private void ToggleAutoScroll()
    {
        _autoScrollEnabled = !_autoScrollEnabled;
        _pausedConsole = _autoScrollEnabled ? null : [.. _console];
    }

    private bool CanSendCommand() => _state.Phase == LocalServerPhase.Running;

    private void SendCommand()
    {
        if (string.IsNullOrWhiteSpace(_commandInput))
            return;

        if (!_bridge.SendLocalServerCommand(_commandInput))
            _ = _snackbar.Add(L["local-server-console-send-failed"], Severity.Warning);

        _commandInput = "";
    }

    private void OnCommandKeyDown(KeyboardEventArgs e)
    {
        if (e.Key is "Enter" or "NumpadEnter")
            SendCommand();
    }

    private void ClearConsole()
    {
        _console.Clear();
        if (_pausedConsole is not null)
            _pausedConsole = [];
    }

    private void OnStateChanged(LocalServerState state)
    {
        _state = state;
        _ = InvokeAsync(StateHasChanged);
    }

    // Called from the stdout/stderr reader threads: only enqueue here, _console is touched on the renderer thread.
    private void OnOutput(LocalServerLogLine line)
    {
        _pendingOutput.Enqueue(line);

        if (Interlocked.Exchange(ref _flushScheduled, 1) == 0)
            _ = FlushOutputAsync();
    }

    private async Task FlushOutputAsync()
    {
        await Task.Delay(_consoleFlushInterval);

        await InvokeAsync(() =>
        {
            Volatile.Write(ref _flushScheduled, 0);
            if (_disposed)
                return;

            var added = false;
            while (_pendingOutput.TryDequeue(out var line))
            {
                _console.Add(line);
                added = true;
            }

            if (!added)
                return;

            if (_autoScrollEnabled)
                StateHasChanged();
        });
    }

    private bool CanStart() => _selectedSource is not null
        && _state.Phase is LocalServerPhase.Idle or LocalServerPhase.Stopped or LocalServerPhase.Error;

    private bool CanStop() => _state.Phase is LocalServerPhase.FetchingManifest or LocalServerPhase.Downloading
        or LocalServerPhase.Extracting or LocalServerPhase.DownloadingRuntime or LocalServerPhase.InstallingRuntime
        or LocalServerPhase.BackingUp or LocalServerPhase.Starting or LocalServerPhase.Running or LocalServerPhase.Restarting;

    private Color GetStatusColor() => _state.Phase switch
    {
        LocalServerPhase.Running => Color.Success,
        LocalServerPhase.Error => Color.Error,
        LocalServerPhase.Restarting => Color.Warning,
        LocalServerPhase.Idle or LocalServerPhase.Stopped => Color.Default,
        _ => Color.Info
    };

    private string GetStatusText() => _state.Phase switch
    {
        LocalServerPhase.Idle => L["local-server-status-idle"],
        LocalServerPhase.FetchingManifest => L["local-server-status-fetching"],
        LocalServerPhase.Downloading => L.GetString("local-server-status-downloading", ("percent", FormatPercent())),
        LocalServerPhase.Extracting => L["local-server-status-extracting"],
        LocalServerPhase.DownloadingRuntime => L.GetString("local-server-status-downloading-runtime",
            ("version", _state.RuntimeVersion ?? ""), ("percent", FormatPercent())),
        LocalServerPhase.InstallingRuntime => L.GetString("local-server-status-installing-runtime", ("version", _state.RuntimeVersion ?? "")),
        LocalServerPhase.BackingUp => L["local-server-status-backing-up"],
        LocalServerPhase.Starting => L["local-server-status-starting"],
        LocalServerPhase.Running => L["local-server-status-running"],
        LocalServerPhase.Restarting => L.GetString("local-server-status-restarting",
            ("attempt", _state.RestartAttempt ?? 0), ("max", _state.MaxRestartAttempts ?? 0)),
        LocalServerPhase.Stopping => L["local-server-status-stopping"],
        LocalServerPhase.Stopped => L["local-server-status-stopped"],
        LocalServerPhase.Error => L["local-server-status-error"],
        _ => ""
    };

    private string FormatPercent()
        => _state is { TotalBytes: > 0, DownloadedBytes: not null }
            ? $"{(int)(_state.DownloadedBytes.Value * 100 / _state.TotalBytes.Value)}%"
            : "";

    private static string ShortHash(string? hash)
        => string.IsNullOrEmpty(hash) ? "" : hash[..Math.Min(hash.Length, 10)];

    private static string FormatSize(long? bytes)
    {
        if (bytes is null)
            return "?";

        double size = bytes.Value;
        string[] units = ["B", "KB", "MB", "GB"];
        var unit = 0;
        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }

        return $"{size:0.#} {units[unit]}";
    }

    public override void Dispose()
    {
        _disposed = true;
        _bridge.LocalServerStateChanged -= OnStateChanged;
        _bridge.LocalServerOutput -= OnOutput;
        base.Dispose();
        GC.SuppressFinalize(this);
    }
}
