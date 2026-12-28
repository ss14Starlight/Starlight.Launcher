using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Components.Atoms.Dialogs;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Atoms.ServerList;

internal static class CategoryCommands
{
    public static string GetLabel(ILocalizationManager localization, string category)
        => ServerCategory.Favorites.Equals(category, StringComparison.Ordinal) ? localization["home-category-favorites"] : category;

    public static async Task ToggleAsync(IBridge bridge, FavoriteServer server, string category)
    {
        var favorites = bridge.GetFavorites();

        UpdateCategories(bridge, x => x);
        CategoryEditor.Toggle(favorites, server, category);
        await bridge.WriteFavoritesAsync(favorites);
    }

    public static async Task CreateAsync(IDialogService dialogs, IBridge bridge, FavoriteServer? server = null)
    {
        if (await CategoryNameDialog.ShowAsync(dialogs) is not { } name)
            return;

        UpdateCategories(bridge, x => x.Append(new ServerCategory(name)));

        var favorites = bridge.GetFavorites();
        if (server is not null)
            CategoryEditor.Toggle(favorites, server, name);

        await bridge.WriteFavoritesAsync(favorites);
    }

    public static async Task RenameAsync(IDialogService dialogs, IBridge bridge, string category)
    {
        if (await CategoryNameDialog.ShowAsync(dialogs, category) is not { } name || name == category)
            return;

        UpdateCategories(bridge, x => x.Select(c => c.Name == category ? c with { Name = name } : c));

        var favorites = bridge.GetFavorites();
        CategoryEditor.Rename(favorites, category, name);
        await bridge.WriteFavoritesAsync(favorites);
    }

    public static async Task DeleteAsync(IDialogService dialogs, IBridge bridge, ILocalizationManager localization, string category)
    {
        if (bridge.GetFavorites().Exists(x => CategoryEditor.IsIn(x, category)))
        {
            var confirmed = await dialogs.ShowMessageBoxAsync(
                localization["home-category-delete"],
                localization.GetString("home-category-delete-confirm", ("name", category)),
                localization["home-category-delete"],
                cancelText: localization["general-cancel"]);
            if (confirmed != true)
                return;
        }

        UpdateCategories(bridge, x => x.Where(c => c.Name != category));

        var favorites = bridge.GetFavorites();
        CategoryEditor.Delete(favorites, category);
        await bridge.WriteFavoritesAsync(favorites);
    }

    public static void UpdateCategories(IBridge bridge, Func<List<ServerCategory>, IEnumerable<ServerCategory>> update)
    {
        var favorites = bridge.GetFavorites();
        bridge.UpdateSettings(s => s with
        {
            ServerCategories = [.. update(CategoryEditor.Resolve(s.ServerCategories, favorites))],
        });
    }
}
