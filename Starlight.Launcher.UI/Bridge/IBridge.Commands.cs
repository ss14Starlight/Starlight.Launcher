namespace Starlight.Launcher.UI.Bridge;

public partial interface IBridge
{
    event Func<string, bool, Task>? ConnectRequested;

    void RequestConnect(string address);
}
