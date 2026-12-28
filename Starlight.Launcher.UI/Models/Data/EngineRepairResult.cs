namespace Starlight.Launcher.UI.Models.Data;

public sealed record EngineRepairResult(
    DataResetResult Status,
    int CheckedEngines = 0,
    int CheckedModules = 0,
    int RemovedEngines = 0,
    int RemovedModules = 0,
    int RemovedLeftovers = 0,
    int UnverifiedModules = 0)
{
    public bool FoundProblems => RemovedEngines > 0 || RemovedModules > 0 || RemovedLeftovers > 0;
}
