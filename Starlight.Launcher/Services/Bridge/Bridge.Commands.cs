using Starlight.Launcher.Services.DeepLink;
using Starlight.Launcher.UI.Bridge;

namespace Starlight.Launcher.Services.Bridge;

public sealed partial class Bridge : IBridge
{
    public event Func<string, bool, Task>? ConnectRequested
    {
        add => _commands.ConnectRequested += value;
        remove => _commands.ConnectRequested -= value;
    }

    public void RequestConnect(string address)
        => _commands.TryQueueMessage(new LauncherActivationMessage(LauncherActivationKind.Connect, address));
}
