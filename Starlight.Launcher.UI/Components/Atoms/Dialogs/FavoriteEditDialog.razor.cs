using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Atoms.Dialogs;

public partial class FavoriteEditDialog : LocalizedComponentBase
{
    [CascadingParameter] private IDialogInstance _dialogInstance { get; set; } = null!;
    [Inject] private IBridge _bridge { get; set; } = default!;

    [Parameter, EditorRequired] public string Address { get; set; } = "";
    [Parameter] public string? ServerName { get; set; }

    private string _name = "";
    private string _address = "";
    private string? _error;

    public static Task ShowAsync(IDialogService dialogs, string address, string? serverName)
        => dialogs.ShowAsync<FavoriteEditDialog>(
            null,
            new DialogParameters<FavoriteEditDialog>
            {
                { x => x.Address, address },
                { x => x.ServerName, serverName },
            },
            new DialogOptions
            {
                MaxWidth = MaxWidth.ExtraSmall,
                FullWidth = true,
                CloseOnEscapeKey = true,
            });

    protected override void OnInitialized()
    {
        base.OnInitialized();

        _address = Address;
        _name = _bridge.GetFavorites().FirstOrDefault(x => x.Address == Address)?.CustomName ?? "";
    }

    private async Task Save()
    {
        var favorites = _bridge.GetFavorites();
        switch (FavoriteEditor.TryEdit(favorites, Address, _name, _address))
        {
            case FavoriteEditResult.InvalidAddress:
                _error = L["favorite-edit-dialog-invalid-address"];
                return;

            case FavoriteEditResult.Duplicate:
                _error = L["favorite-edit-dialog-duplicate"];
                return;

            case FavoriteEditResult.Changed:
                await _bridge.WriteFavoritesAsync(favorites);
                break;
        }

        _dialogInstance.Close(DialogResult.Ok(true));
    }

    private void Cancel() => _dialogInstance.Cancel();

    private async Task HandleKeyDown(KeyboardEventArgs e)
    {
        if (e.Key is "Enter" or "NumpadEnter" && !string.IsNullOrWhiteSpace(_address))
            await Save();
    }
}
