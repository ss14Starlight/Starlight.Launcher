using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Models.Data;

namespace Starlight.Launcher.Services.Bridge;

public sealed partial class Bridge : IBridge
{
    public event Func<ForeignEngineWarning, Task<bool>>? ConfirmForeignEngine
    {
        add => _engineSourceGuard.ConfirmForeignEngine += value;
        remove => _engineSourceGuard.ConfirmForeignEngine -= value;
    }

    public event Func<string, Task<bool>>? ConfirmInsecureEngine
    {
        add => _engineSourceGuard.ConfirmInsecureEngine += value;
        remove => _engineSourceGuard.ConfirmInsecureEngine -= value;
    }
}
