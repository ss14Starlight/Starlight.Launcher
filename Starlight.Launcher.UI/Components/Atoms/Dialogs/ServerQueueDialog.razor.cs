using Microsoft.AspNetCore.Components;
using Robust.Launcher.Api.Models.ServerStatus;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Journal;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Atoms.Dialogs;

public partial class ServerQueueDialog : LocalizedComponentBase
{
    [CascadingParameter] private IDialogInstance _dialogInstance { get; set; } = null!;
    [Inject] private IBridge _bridge { get; set; } = default!;

    [Parameter, EditorRequired] public string Address { get; set; } = "";
    [Parameter] public string? ServerName { get; set; }

    private ServerStatusData? _status;
    private ServerQueueEntry? _entry;
    private bool _full;

    public static async Task<bool> ConfirmConnectAsync(IDialogService dialogs, IBridge bridge, string address, string? name)
    {
        var status = bridge.FindServerStatus(address);
        if (!IsFull(status) && bridge.GetServerQueueEntry(address) is null)
            return true;

        var parameters = new DialogParameters<ServerQueueDialog>
        {
            { x => x.Address, address },
            { x => x.ServerName, name ?? status?.Name },
        };

        var dialog = await dialogs.ShowAsync<ServerQueueDialog>(null, parameters, new DialogOptions
        {
            MaxWidth = MaxWidth.ExtraSmall,
            FullWidth = true,
            CloseOnEscapeKey = true,
        });

        return await dialog.Result is { Canceled: false };
    }

    private static bool IsFull(ServerStatusData? status)
        => status is { IsFull: true } && status.Status != ServerStatusCode.Offline;

    protected override void OnInitialized()
    {
        base.OnInitialized();

        _status = _bridge.FindServerStatus(Address);
        _entry = _bridge.GetServerQueueEntry(Address);
        _full = IsFull(_status);
    }

    private void Enter(ServerQueueMode mode)
    {
        _bridge.EnterServerQueue(new ServerQueueEntry(Address, mode) { Name = ServerName });
        _dialogInstance.Cancel();
    }

    private void Leave()
    {
        _bridge.LeaveServerQueue(Address);
        _dialogInstance.Cancel();
    }

    private void ConnectNow()
    {
        _bridge.LeaveServerQueue(Address);
        _dialogInstance.Close(DialogResult.Ok(true));
    }

    private void Cancel() => _dialogInstance.Cancel();
}
