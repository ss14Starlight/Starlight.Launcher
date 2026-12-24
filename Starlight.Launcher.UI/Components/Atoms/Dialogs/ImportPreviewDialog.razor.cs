using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Models.Data;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Atoms.Dialogs;

/// <summary>
/// Shows what an import would change. Result data is <see cref="UserDataImportSections"/> to import.
/// </summary>
public partial class ImportPreviewDialog
{
    [CascadingParameter] private IDialogInstance _dialogInstance { get; set; } = default!;

    [Parameter, EditorRequired] public string FileName { get; set; } = "";
    [Parameter, EditorRequired] public UserDataImportPreview Preview { get; set; } = default!;

    private sealed class Group(UserDataImportSections section, string labelKey, IReadOnlyList<UserDataImportChange> changes)
    {
        public UserDataImportSections Section { get; } = section;
        public string LabelKey { get; } = labelKey;
        public IReadOnlyList<UserDataImportChange> Changes { get; } = changes;
        public bool Open { get; set; }
    }

    private List<Group> _groups = [];
    private UserDataImportSections _sections;

    private bool _hasAnything => _groups.Exists(g => g.Changes.Count > 0 && IsImported(g))
        || Preview.NewFavorites.Count + Preview.NewNotes + Preview.ReplacedNotes > 0;

    protected override void OnInitialized()
    {
        base.OnInitialized();

        _groups =
        [
            CreateGroup(UserDataImportSections.Cdns, "settings-cdns-option"),
            CreateGroup(UserDataImportSections.Proxy, "settings-menu-proxy-option"),
            CreateGroup(UserDataImportSections.AuthServers, "settings-menu-auth-list-option"),
        ];

        foreach (var group in _groups.Where(g => g.Changes.Count > 0))
            _sections |= group.Section;

        var other = CreateGroup(UserDataImportSections.None, "import-preview-dialog-other");
        if (other.Changes.Count > 0)
            _groups.Add(other);
    }

    private Group CreateGroup(UserDataImportSections section, string labelKey)
        => new(section, labelKey, [.. Preview.Changes.Where(c => c.Section == section)]);

    // Always true for None, these settings are not optional.
    private bool IsImported(Group group) => _sections.HasFlag(group.Section);

    private void SetImported(Group group, bool value)
        => _sections = value ? _sections | group.Section : _sections & ~group.Section;

    private void Import() => _dialogInstance.Close(DialogResult.Ok(_sections));

    private void Cancel() => _dialogInstance.Cancel();
}
