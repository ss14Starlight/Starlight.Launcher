using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Atoms.Dialogs;

public partial class DirectConnectDialog : LocalizedComponentBase
{
    [CascadingParameter] private IDialogInstance _dialogInstance { get; set; } = null!;

    private string _address { get; set; } = "";
    private bool _addToFavorites { get; set; }

    private void Submit()
        => _dialogInstance.Close(DialogResult.Ok(
            new DirectConnectResult(_address.Trim(), _addToFavorites)));

    private void Cancel() => _dialogInstance.Cancel();

    private void HandleKeyDown(KeyboardEventArgs e)
    {
        if (e.Key is "Enter" or "NumpadEnter" && !string.IsNullOrWhiteSpace(_address))
            Submit();
    }
}

public sealed record DirectConnectResult(string Address, bool AddToFavorites);
