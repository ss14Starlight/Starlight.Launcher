using Serilog;
using Starlight.Launcher.UI.Models.Data;

namespace Starlight.Launcher.Services.EngineManager;

/// <summary>
///     Asks the player before running an engine build that is insecure or didn't come from the Starlight CDN.
/// </summary>
public sealed class EngineSourceGuard
{
    private readonly Lock _lock = new();
    private readonly HashSet<(string Version, string Cdn)> _accepted = [];
    private readonly HashSet<string> _acceptedInsecure = [];

    /// <summary>
    ///     Raised to ask the UI; resolves to true when the player wants to continue anyway.
    /// </summary>
    public event Func<ForeignEngineWarning, Task<bool>>? ConfirmForeignEngine;

    /// <summary>
    ///     Same as <see cref="ConfirmForeignEngine"/>, for an engine version with known vulnerabilities.
    /// </summary>
    public event Func<string, Task<bool>>? ConfirmInsecureEngine;

    public async Task<bool> ConfirmInsecureAsync(string version, CancellationToken cancel)
    {
        lock (_lock)
        {
            if (_acceptedInsecure.Contains(version))
                return true;
        }

        if (ConfirmInsecureEngine is not { } handler)
        {
            Log.Warning("No UI to confirm insecure engine {Version}; refusing", version);
            return false;
        }

        if (!await handler(version).WaitAsync(cancel))
            return false;

        lock (_lock)
        {
            _ = _acceptedInsecure.Add(version);
        }

        return true;
    }

    public async Task<bool> ConfirmAsync(ForeignEngineWarning warning, CancellationToken cancel)
    {
        var key = (warning.EngineVersion, warning.CdnName);

        lock (_lock)
        {
            // Only ask once per version and CDN for the lifetime of the launcher.
            if (_accepted.Contains(key))
                return true;
        }

        var handler = ConfirmForeignEngine;
        if (handler is null)
        {
            Log.Warning("No UI to confirm engine {Version} from {Cdn}; refusing", warning.EngineVersion, warning.CdnName);
            return false;
        }

        bool accepted;
        try
        {
            accepted = await handler(warning).WaitAsync(cancel);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Log.Warning(e, "Could not show the foreign engine warning; refusing");
            return false;
        }

        if (accepted)
        {
            lock (_lock)
            {
                _ = _accepted.Add(key);
            }
        }

        return accepted;
    }
}
