using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.HubServerFetcher;
using Starlight.Launcher.UI.Models.ServerStatus;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Atoms.ServerList;

public partial class SearchBar : LocalizedComponentBase
{
    [Parameter, EditorRequired] public ServerListFilters Filters { get; set; } = null!;
    [Parameter] public int TotalCount { get; set; }
    [Parameter] public int FilteredCount { get; set; }
    [Parameter] public RefreshListStatus Status { get; set; }
    [Parameter] public EventCallback OnRefresh { get; set; }
    [Parameter] public bool TagsExpandButton { get; set; } = true;

    private bool _hasActiveTagFilters
        => Filters.SelectedRP.Count > 0
            || Filters.SelectedLang.Count > 0
            || Filters.SelectedRegion.Count > 0;

    private void ToggleTagsExpanded()
    {
        Filters.TagsExpanded = !Filters.TagsExpanded;
        Filters.NotifyChanged();
    }

    private bool _isRefreshing => Status == RefreshListStatus.UpdatingMaster;

    private void OnSearchChanged(string value)
    {
        Filters.SearchQuery = value ?? "";
        Filters.NotifyChanged();
    }

    private void OnSortChanged(ServerSortMode mode)
    {
        Filters.SortBy = mode;
        Filters.NotifyChanged();
    }

    private void ToggleHideEmpty()
    {
        Filters.HideEmpty = !Filters.HideEmpty;
        Filters.NotifyChanged();
    }

    private void ToggleHideFull()
    {
        Filters.HideFull = !Filters.HideFull;
        Filters.NotifyChanged();
    }

    private void ToggleHideAdult()
    {
        Filters.HideAdult = !Filters.HideAdult;
        if (Filters.HideAdult)
            Filters.OnlyAdult = false;

        Filters.NotifyChanged();
    }

    private void ToggleOnlyAdult()
    {
        Filters.OnlyAdult = !Filters.OnlyAdult;
        if (Filters.OnlyAdult)
            Filters.HideAdult = false;

        Filters.NotifyChanged();
    }

    private void ToggleHideWhitelisted()
    {
        Filters.HideWhitelisted = !Filters.HideWhitelisted;
        if (Filters.HideWhitelisted)
            Filters.OnlyWhitelisted = false;

        Filters.NotifyChanged();
    }

    private void ToggleOnlyWhitelisted()
    {
        Filters.OnlyWhitelisted = !Filters.OnlyWhitelisted;
        if (Filters.OnlyWhitelisted)
            Filters.HideWhitelisted = false;

        Filters.NotifyChanged();
    }

    private (string Text, Color Color) GetStatusDisplay() => Status switch
    {
        RefreshListStatus.NotUpdated => ("Idle", Color.Default),
        RefreshListStatus.UpdatingMaster => ("Updating...", Color.Info),
        RefreshListStatus.Updated => ("Up to date", Color.Success),
        RefreshListStatus.PartialError => ("Some hubs failed", Color.Warning),
        RefreshListStatus.Error => ("Error", Color.Error),
        _ => ("", Color.Default),
    };
}
