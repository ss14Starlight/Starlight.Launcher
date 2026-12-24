using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Components;
using Serilog;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Diagnostics;
using Starlight.Launcher.UI.Native;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Atoms.Settings;

public partial class ConnectionCheckOption : LocalizedComponentBase
{
    [Inject] private IBridge _bridge { get; set; } = default!;
    [Inject] private ISnackbar _snackbar { get; set; } = default!;

    private readonly CancellationTokenSource _cts = new();
    private ConnectionReport? _report;
    private bool _running;

    internal static string VerdictKey(ConnectionVerdict verdict) => "connection-check-verdict-" + verdict.ToString().ToLowerInvariant();

    internal static string AdviceKey(ConnectionVerdict verdict) => "connection-check-advice-" + verdict.ToString().ToLowerInvariant();

    internal static string ProblemKey(ConnectionProblem problem) => "connection-check-problem-" + problem.ToString().ToLowerInvariant();

    internal static string KindKey(ConnectionCheckKind kind) => "connection-check-kind-" + kind.ToString().ToLowerInvariant();

    private async Task CheckAsync()
    {
        if (_running)
            return;

        _running = true;
        _report = null;
        try
        {
            _report = await _bridge.CheckConnectionAsync(_cts.Token);
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested)
        {
        }
        catch (Exception e)
        {
            Log.Error(e, "Connection check failed");
            _ = _snackbar.Add(L["connection-check-error"], Severity.Error);
        }
        finally
        {
            _running = false;
        }
    }

    private async Task CopyAsync(ConnectionReport report)
    {
        var text = new StringBuilder()
            .AppendLine(VerdictText(report.Verdict))
            .AppendLine();

        foreach (var item in report.Items)
        {
            var shared = item.Kind == ConnectionCheckKind.Proxy ? item with { Target = "" } : item;
            _ = text.Append(TitleOf(shared)).Append(": ").Append(StatusOf(shared));
            if (item.Elapsed is { } elapsed)
                _ = text.Append(", ").Append(ElapsedText(elapsed));

            _ = text.AppendLine();
        }

        _ = await Desktop.CopyAsync(text.ToString())
            ? _snackbar.Add(L["connection-check-copied"], Severity.Success)
            : _snackbar.Add(L["connection-check-copy-failed"], Severity.Error);
    }

    private string VerdictText(ConnectionVerdict verdict) => L[VerdictKey(verdict)];

    private string AdviceText(ConnectionVerdict verdict) => L[AdviceKey(verdict)];

    private string TitleOf(ConnectionCheckItem item)
        => item.Kind == ConnectionCheckKind.Dns || item.Target.Length == 0
            ? L[KindKey(item.Kind)]
            : $"{L[KindKey(item.Kind)]} - {item.Target}";

    private string StatusOf(ConnectionCheckItem item) => (item.State, item.Kind) switch
    {
        (ConnectionCheckState.Ok, _) => L["connection-check-state-ok"],
        (ConnectionCheckState.Skipped, ConnectionCheckKind.Dns) => L["connection-check-state-dns-skipped"],
        (ConnectionCheckState.Skipped, _) => L["connection-check-state-proxy-unused"],
        (ConnectionCheckState.Degraded, ConnectionCheckKind.Dns) => L.GetString("connection-check-state-dns-partial", ("hosts", item.Target)),
        (ConnectionCheckState.Degraded, _) => L["connection-check-state-fallback"],
        (_, ConnectionCheckKind.Dns) => L["connection-check-state-dns-failed"],
        _ => L.GetString(ProblemKey(item.Problem), ("code", item.StatusCode?.ToString(CultureInfo.InvariantCulture) ?? "")),
    };

    private string? EffectOf(ConnectionCheckItem item) => (item.State, item.Kind) switch
    {
        (ConnectionCheckState.Failed, ConnectionCheckKind.Hub) => L["connection-check-effect-hub"],
        (ConnectionCheckState.Failed, ConnectionCheckKind.Auth) => L["connection-check-effect-auth"],
        (ConnectionCheckState.Failed, ConnectionCheckKind.Cdn) => L["connection-check-effect-cdn"],
        _ => null,
    };

    private string ElapsedText(TimeSpan elapsed)
        => L.GetString("connection-check-elapsed", ("ms", ((int)elapsed.TotalMilliseconds).ToString(CultureInfo.InvariantCulture)));

    private static Severity SeverityOf(ConnectionVerdict verdict) => verdict switch
    {
        ConnectionVerdict.Ok or ConnectionVerdict.OkDegraded => Severity.Success,
        ConnectionVerdict.Partial => Severity.Warning,
        _ => Severity.Error,
    };

    private static (string Icon, Color Color) Mark(ConnectionCheckState state) => state switch
    {
        ConnectionCheckState.Ok => (Icons.Material.Filled.CheckCircle, Color.Success),
        ConnectionCheckState.Degraded => (Icons.Material.Outlined.ReportProblem, Color.Warning),
        ConnectionCheckState.Failed => (Icons.Material.Filled.Error, Color.Error),
        _ => (Icons.Material.Filled.RadioButtonUnchecked, Color.Default),
    };

    public override void Dispose()
    {
        base.Dispose();
        _cts.Cancel();
        _cts.Dispose();
        GC.SuppressFinalize(this);
    }
}
