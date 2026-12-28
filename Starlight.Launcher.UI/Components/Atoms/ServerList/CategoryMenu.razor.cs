using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Atoms.ServerList;

public sealed partial class CategoryMenu : LocalizedComponentBase
{
    [Inject] private IBridge _bridge { get; set; } = default!;
    [Inject] private IDialogService _dialogService { get; set; } = default!;

    [Parameter, EditorRequired] public string Address { get; set; } = "";
    [Parameter] public string? ServerName { get; set; }
    [Parameter] public string? HubAddress { get; set; }

    private bool _open;
    private bool _saved;
    private FavoriteServer? _server;
    private List<ServerCategory> _categories = [];

    protected override void OnInitialized()
    {
        base.OnInitialized();
        _bridge.FavoritesChanged += OnFavoritesChanged;
    }

    protected override void OnParametersSet() => Load();

    public override void Dispose()
    {
        base.Dispose();
        _bridge.FavoritesChanged -= OnFavoritesChanged;
    }

    private void Load()
    {
        _saved = _bridge.GetFavoriteAddressesSnapshot().Contains(Address);
        if (!_open)
            return;

        var favorites = _bridge.GetFavorites();
        _server = CategoryEditor.Find(favorites, Address);
        _categories = CategoryEditor.Resolve(_bridge.GetSettings().ServerCategories, favorites);
    }

    private async void OnFavoritesChanged()
    {
        try
        {
            await InvokeAsync(() =>
            {
                Load();
                StateHasChanged();
            });
        }
        catch (ObjectDisposedException) { }
    }

    private void Toggle()
    {
        _open = !_open;
        Load();
    }

    private Task Select(ServerCategory category) => CategoryCommands.ToggleAsync(_bridge, GetServer(), category.Name);

    private Task Create()
    {
        _open = false;
        return CategoryCommands.CreateAsync(_dialogService, _bridge, GetServer());
    }

    private Task Delete(ServerCategory category)
    {
        _open = false;
        return CategoryCommands.DeleteAsync(_dialogService, _bridge, L, category.Name);
    }

    private FavoriteServer GetServer() => new(ServerName, Address, HubAddress ?? "");
}
