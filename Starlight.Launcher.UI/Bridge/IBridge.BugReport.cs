using Starlight.Launcher.UI.Models.BugReport;

namespace Starlight.Launcher.UI.Bridge;

public partial interface IBridge
{
    Task<BugReportTargets?> GetBugReportTargetsAsync(CancellationToken cancel = default);

    Task<BugReportResult> SendBugReportAsync(BugReportDraft draft, CancellationToken cancel = default);
}
