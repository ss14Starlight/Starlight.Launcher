using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Components.Atoms.ServerList;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Atoms.Dialogs;

public partial class CategoryNameDialog : LocalizedComponentBase
{
    public const int MaxNameLength = 50;

    [CascadingParameter] private IDialogInstance _dialogInstance { get; set; } = null!;
    [Inject] private IBridge _bridge { get; set; } = default!;

    [Parameter] public string? CurrentName { get; set; }

    private string _name = "";
    private List<string> _taken = [];

    private bool _duplicate => _taken.Contains(_name.Trim(), CategoryEditor.NameComparer);

    public static async Task<string?> ShowAsync(IDialogService dialogs, string? currentName = null)
    {
        var dialog = await dialogs.ShowAsync<CategoryNameDialog>(
            null,
            new DialogParameters<CategoryNameDialog> { { x => x.CurrentName, currentName } },
            new DialogOptions
            {
                MaxWidth = MaxWidth.ExtraSmall,
                FullWidth = true,
                CloseOnEscapeKey = true,
            });
        var result = await dialog.Result;
        return result.Canceled ? null : result.Data as string;
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();

        _name = CurrentName ?? "";
        _taken = [.. CategoryEditor.Resolve(_bridge.GetSettings().ServerCategories, _bridge.GetFavorites())
            .Select(x => CategoryCommands.GetLabel(L, x.Name))
            .Where(x => x != CurrentName)];
    }

    private void Save() => _dialogInstance.Close(DialogResult.Ok(_name.Trim()));

    private void Cancel() => _dialogInstance.Cancel();

    private void HandleKeyDown(KeyboardEventArgs e)
    {
        if (e.Key is "Enter" or "NumpadEnter" && !string.IsNullOrWhiteSpace(_name) && !_duplicate)
            Save();
    }
}
