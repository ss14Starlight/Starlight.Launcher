using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Connector;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Atoms.Dialogs;

public partial class LaunchProfileDialog : LocalizedComponentBase
{
    [CascadingParameter] private IDialogInstance _dialogInstance { get; set; } = null!;
    [Inject] private IBridge _bridge { get; set; } = default!;

    [Parameter, EditorRequired] public string Address { get; set; } = "";
    [Parameter] public string? ServerName { get; set; }

    private LaunchProfile? _existing;
    private bool _accountMissing;

    private Guid? _accountId;
    private bool? _compatMode;
    private string _cvars = "";
    private string _arguments = "";

    public static async Task ShowAsync(IDialogService dialogs, string address, string? name)
    {
        var parameters = new DialogParameters<LaunchProfileDialog>
        {
            { x => x.Address, address },
            { x => x.ServerName, name },
        };

        _ = await dialogs.ShowAsync<LaunchProfileDialog>(null, parameters, new DialogOptions
        {
            MaxWidth = MaxWidth.Small,
            FullWidth = true,
            CloseOnEscapeKey = true,
        });
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();

        _existing = _bridge.GetLaunchProfile(Address);
        if (_existing is not { } profile)
            return;

        _accountId = profile.AccountId;
        _accountMissing = profile.AccountId is { } id && _bridge.GetLoginEntries().All(x => x.UserId != id);
        _compatMode = profile.CompatMode;
        _cvars = profile.CVars;
        _arguments = profile.Arguments;
    }

    private void Save()
    {
        _bridge.SetLaunchProfile(new LaunchProfile(Address)
        {
            AccountId = _accountId,
            CompatMode = _compatMode,
            CVars = _cvars.Trim(),
            Arguments = _arguments.Trim(),
        });
        _dialogInstance.Close(DialogResult.Ok(true));
    }

    private void Reset()
    {
        _bridge.SetLaunchProfile(new LaunchProfile(Address));
        _dialogInstance.Close(DialogResult.Ok(false));
    }

    private void Cancel() => _dialogInstance.Cancel();
}
