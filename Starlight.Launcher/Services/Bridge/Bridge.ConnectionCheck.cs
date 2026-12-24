using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Models.Diagnostics;

namespace Starlight.Launcher.Services.Bridge;

public sealed partial class Bridge : IBridge
{
    public Task<ConnectionReport> CheckConnectionAsync(CancellationToken cancel = default)
        => _connectionChecker.CheckAsync(cancel);
}
