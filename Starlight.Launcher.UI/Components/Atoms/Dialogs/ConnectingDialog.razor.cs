using System.ComponentModel;
using System.Globalization;
using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Connector;
using Starlight.Launcher.UI.Models.Helpers;
using Starlight.Launcher.UI.Models.Updater;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Atoms.Dialogs;

public sealed partial class ConnectingDialog : LocalizedComponentBase, IDisposable
{
    [Inject] private IBridge _bridge { get; set; } = default!;
    [CascadingParameter] private IDialogInstance _dialogInstance { get; set; } = default!;

    [Parameter] public string Address { get; set; } = "";

    [Parameter] public IFileResult? ContentBundle { get; set; }

    [Parameter] public string? Title { get; set; }

    private readonly CancellationTokenSource _cts = new();
    private Timer? _pollTimer;

    private ILaunchState _launch = default!;

    // Speed measurement, derived from the SAME downloaded counter we display.
    private long _lastDownloaded;
    private DateTime _lastSampleUtc;
    private double _smoothedBytesPerSec;
    private bool _haveSpeed;
    private UpdateStatus _lastUpdateStatus;

    private string _titleIcon => ContentBundle is not null
        ? Icons.Material.Filled.Inventory2
        : Icons.Material.Filled.Dns;

    private double _percent
        => _bridge.GetUpdateProgress() is { total: > 0 } p ? (double)p.downloaded / p.total * 100.0 : 0;

    private string _percentCss => _percent.ToString("0.##", CultureInfo.InvariantCulture);

    private bool _hasDeterminateProgress
        => _launch.Status == ConnectionStatus.Updating && _bridge.GetUpdateProgress() is { total: > 0 };

    private bool _isByteProgress
        => _launch.Status == ConnectionStatus.Updating
            && _bridge.GetUpdateStatus() is
                UpdateStatus.DownloadingEngineVersion
                or UpdateStatus.DownloadingEngineModules
                or UpdateStatus.DownloadingClientUpdate;

    private string? _eta
    {
        get
        {
            if (!_haveSpeed || _smoothedBytesPerSec <= 1) return null;
            if (_bridge.GetUpdateProgress() is not { total: > 0 } p) return null;

            var remaining = p.total - p.downloaded;
            if (remaining <= 0) return null;

            var secs = remaining / _smoothedBytesPerSec;
            if (double.IsNaN(secs) || double.IsInfinity(secs) || secs > 86_400) return null;

            var ts = TimeSpan.FromSeconds(secs);
            return ts.TotalMinutes >= 1
                ? $"{(int)ts.TotalMinutes}m {ts.Seconds:00}s"
                : $"{Math.Max(1, (int)Math.Ceiling(ts.TotalSeconds))}s";
        }
    }

    private bool _isTerminal => _launch.Status is
        ConnectionStatus.ConnectionFailed
        or ConnectionStatus.UpdateError
        or ConnectionStatus.AccessDenied
        or ConnectionStatus.DownloadStalled
        or ConnectionStatus.NotAContentBundle
        or ConnectionStatus.CorruptArchive
        or ConnectionStatus.Cancelled
        or ConnectionStatus.ClientExited
        or ConnectionStatus.AlreadyRunning
        or ConnectionStatus.InsecureEngine
        or ConnectionStatus.ProfileAccountMissing
        or ConnectionStatus.UnsupportedPlatform
        or ConnectionStatus.LauncherFilesMissing
        or ConnectionStatus.MissingBuildInfo;

    private string _statusText => _launch.Status switch
    {
        ConnectionStatus.Connecting => L["connecting-dialog-status-connecting"],
        ConnectionStatus.Updating => _bridge.GetUpdateStatus() switch
        {
            UpdateStatus.DownloadingEngineVersion => L["connecting-dialog-status-downloading-engine"],
            UpdateStatus.DownloadingEngineModules => L["connecting-dialog-status-downloading-modules"],
            UpdateStatus.DownloadingClientUpdate => L["connecting-dialog-status-downloading-client"],
            UpdateStatus.LoadingIntoDb => L["connecting-dialog-status-installing"],
            UpdateStatus.LoadingContentBundle => L["connecting-dialog-status-loading-bundle"],
            UpdateStatus.Verifying => L["connecting-dialog-status-verifying"],
            UpdateStatus.CommittingDownload => L["connecting-dialog-status-committing"],
            UpdateStatus.RetryingDownload when _bridge.GetUpdateRetry() is { } r =>
                L.GetString("connecting-dialog-retrying", ("attempt", r.attempt), ("max", r.max)),
            _ => L["connecting-dialog-status-checking-updates"]
        },
        ConnectionStatus.StartingClient => L["connecting-dialog-status-starting-client"],
        ConnectionStatus.ClientRunning => L["connecting-dialog-status-client-running"],
        ConnectionStatus.ConnectionFailed => L["connecting-dialog-status-connection-failed"],
        ConnectionStatus.UpdateError => L["connecting-dialog-status-update-error"],
        ConnectionStatus.AccessDenied => L.GetString("connecting-dialog-access-denied", ("path", _bridge.GetSettings().DirLauncherData)),
        ConnectionStatus.DownloadStalled => L["connecting-dialog-download-stalled"],
        ConnectionStatus.NotAContentBundle => L["connecting-dialog-status-not-a-bundle"],
        ConnectionStatus.CorruptArchive => L["connecting-dialog-status-corrupt-archive"],
        ConnectionStatus.Cancelled => L["connecting-dialog-status-cancelled"],
        ConnectionStatus.AlreadyRunning => L["connecting-dialog-status-already-running"],
        ConnectionStatus.InsecureEngine => L["connecting-dialog-insecure-engine"],
        ConnectionStatus.ProfileAccountMissing => L["connecting-dialog-profile-account-missing"],
        ConnectionStatus.UnsupportedPlatform => L["connecting-dialog-unsupported-platform"],
        ConnectionStatus.LauncherFilesMissing => L["connecting-dialog-launcher-files-missing"],
        ConnectionStatus.MissingBuildInfo => L["connecting-dialog-missing-build-info"],
        _ => L["connecting-dialog-status-starting"]
    };

    protected override void OnInitialized()
    {
        _launch = ContentBundle is { } bundle
            ? _bridge.LaunchContentBundle(bundle, _cts.Token)
            : _bridge.Connect(Address, Title, _cts.Token);

        _launch.PropertyChanged += OnConnectorChanged;

        _pollTimer = new Timer(_ =>
        {
            SampleSpeed();
            _ = InvokeAsync(StateHasChanged);
        }, null, TimeSpan.Zero, TimeSpan.FromMilliseconds(250));
    }

    // Recompute speed from the displayed counter so the two can never disagree.
    private void SampleSpeed()
    {
        if (!_isByteProgress || _bridge.GetUpdateProgress() is not { total: > 0 } p)
        {
            _haveSpeed = false;
            _smoothedBytesPerSec = 0;
            _lastDownloaded = 0;
            return;
        }

        var now = DateTime.UtcNow;

        // Reset on phase change or when the counter restarts (new download).
        if (_bridge.GetUpdateStatus() != _lastUpdateStatus || p.downloaded < _lastDownloaded)
        {
            _lastUpdateStatus = _bridge.GetUpdateStatus();
            _lastDownloaded = p.downloaded;
            _lastSampleUtc = now;
            _haveSpeed = false;
            _smoothedBytesPerSec = 0;
            return;
        }

        var dt = (now - _lastSampleUtc).TotalSeconds;
        if (dt >= 0.2) // ignore tiny intervals that produce spikes
        {
            var instant = (p.downloaded - _lastDownloaded) / dt;
            const double Alpha = 0.25; // EMA smoothing
            _smoothedBytesPerSec = _haveSpeed
                ? (Alpha * instant) + ((1 - Alpha) * _smoothedBytesPerSec)
                : instant;

            _haveSpeed = true;
            _lastDownloaded = p.downloaded;
            _lastSampleUtc = now;
        }
    }

    private void OnConnectorChanged(object? sender, PropertyChangedEventArgs e)
        => InvokeAsync(() =>
        {
            if (_launch.Status == ConnectionStatus.ClientRunning)
                _dialogInstance.Close();

            StateHasChanged();
        });

    private void Decide(PrivacyPolicyAcceptResult result) => _launch.ConfirmPrivacyPolicy(result);

    private void Cancel()
    {
        _cts.Cancel();
        _dialogInstance.Cancel();
    }

    private void Close() => _dialogInstance.Close();

    private static string Format(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB"];
        double v = bytes;
        var i = 0;
        while (v >= 1024 && i < units.Length - 1)
        {
            v /= 1024;
            i++;
        }

        return $"{v:0.#} {units[i]}";
    }

    public override void Dispose()
    {
        base.Dispose();

        _launch.PropertyChanged -= OnConnectorChanged;
        _pollTimer?.Dispose();

        if (_launch.Status != ConnectionStatus.ClientRunning)
        {
            if (!_cts.IsCancellationRequested)
                _cts.Cancel();

            _cts.Dispose();
        }
    }
}
