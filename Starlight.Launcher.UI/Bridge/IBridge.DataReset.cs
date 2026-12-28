using Starlight.Launcher.UI.Models.Data;

namespace Starlight.Launcher.UI.Bridge;

public partial interface IBridge
{
    Task<DataResetResult> ClearEnginesAsync();

    Task<DataResetResult> ClearContentAsync();

    Task<ContentRepairResult> VerifyContentAsync(CancellationToken cancel = default);

    Task<EngineRepairResult> VerifyEnginesAsync(CancellationToken cancel = default);

    Task<ContentCompactionResult> CompactContentAsync(CancellationToken cancel = default);

    Task<StorageUsage> GetStorageUsageAsync();
}
