using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Models.LauncherUpdater;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Atoms.Dialogs;

public partial class ChangelogDialog
{
    [CascadingParameter] private IDialogInstance _dialogInstance { get; set; } = default!;

    [Parameter] public IReadOnlyList<ChangelogEntry> Entries { get; set; } = [];

    private void Close() => _dialogInstance.Close();
}
