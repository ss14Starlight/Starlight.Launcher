using Starlight.Launcher.UI.Models.Data;

namespace Starlight.Launcher.UI.Bridge;

/// <summary>
/// Bridged parts from EngineSourceGuard.cs
/// </summary>
public partial interface IBridge
{
    event Func<ForeignEngineWarning, Task<bool>>? ConfirmForeignEngine;

    event Func<string, Task<bool>>? ConfirmInsecureEngine;
}
