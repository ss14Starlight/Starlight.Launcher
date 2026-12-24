using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Atoms.Dialogs;

public partial class EpilepsyWarningDialog : LocalizedComponentBase
{
    [CascadingParameter] private IDialogInstance _dialogInstance { get; set; } = null!;

    private readonly CancellationTokenSource _cts = new();
    private int _secondsLeft = 5;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        _ = CountDownAsync(_cts.Token);
    }

    private async Task CountDownAsync(CancellationToken cancel)
    {
        try
        {
            while (_secondsLeft > 0)
            {
                await Task.Delay(TimeSpan.FromSeconds(1), cancel);
                _secondsLeft--;
                await InvokeAsync(StateHasChanged);
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
    }

    private void Accept() => _dialogInstance.Close(DialogResult.Ok(true));

    public override void Dispose()
    {
        base.Dispose();
        _cts.Cancel();
        _cts.Dispose();
        GC.SuppressFinalize(this);
    }
}
