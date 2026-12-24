using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Models.GameData;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Atoms.Dialogs;

public partial class SuspiciousFilesDialog
{
    [CascadingParameter] private IDialogInstance _dialogInstance { get; set; } = default!;
    [Inject] private IBridge _bridge { get; set; } = default!;

    private IReadOnlyList<SuspiciousFile> _files = [];

    private bool _canTrust => _files.Any(f => f.Size is not null);

    protected override void OnInitialized()
    {
        base.OnInitialized();
        _bridge.SuspiciousFilesChanged += OnFilesChanged;
        _files = _bridge.GetSuspiciousFiles();
    }

    private void OnFilesChanged() => _ = InvokeAsync(() =>
    {
        _files = _bridge.GetSuspiciousFiles();
        StateHasChanged();
    });

    private string Describe(SuspiciousFile file)
    {
        var reason = file.Reason == SuspiciousFileReason.Signature
            ? L.GetString("suspicious-files-dialog-reason-signature", ("format", file.Detail))
            : L.GetString("suspicious-files-dialog-reason-extension", ("extension", file.Detail));

        return File.Exists(file.Path) ? reason : $"{reason} {L["suspicious-files-dialog-gone"]}";
    }

    private string Origin(SuspiciousFile file) => file.Server is null
        ? L["suspicious-files-dialog-origin-unknown"]
        : L.GetString("suspicious-files-dialog-origin", ("server", file.Server));

    private void OpenFolder() => _bridge.OpenPath(_bridge.GameDataDirectory);

    private void Trust()
    {
        _bridge.TrustSuspiciousFiles(_files);
        _dialogInstance.Close(DialogResult.Ok(true));
    }

    private void Close()
    {
        _bridge.DismissSuspiciousFiles(_files);
        _dialogInstance.Cancel();
    }

    public override void Dispose()
    {
        _bridge.SuspiciousFilesChanged -= OnFilesChanged;
        base.Dispose();
        GC.SuppressFinalize(this);
    }
}
