using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Models.Settings;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Atoms.Dialogs;

public partial class DefaultsChangedDialog
{
    [CascadingParameter] private IDialogInstance _dialogInstance { get; set; } = default!;
    [Inject] private IBridge _bridge { get; set; } = default!;

    [Parameter, EditorRequired] public IReadOnlyList<DefaultSettingChange> Changes { get; set; } = [];

    private enum ItemState
    {
        Pending,
        Accepted,
        Kept,
    }

    private sealed class Item(DefaultSettingChange change)
    {
        public DefaultSettingChange Change { get; } = change;
        public ItemState State { get; set; }
        public bool DiffOpen { get; set; }
    }

    private List<Item> _items = [];

    private bool _hasPending => _items.Any(i => i.State == ItemState.Pending);

    protected override void OnParametersSet()
    {
        _items = [.. Changes.Select(c => new Item(c))];
        if (_items.Count == 1)
            _items[0].DiffOpen = true;
    }

    private void Accept(Item item)
    {
        _bridge.AcceptDefaultChanges([item.Change.Key]);
        item.State = ItemState.Accepted;
        CloseIfDone();
    }

    private void Keep(Item item)
    {
        _bridge.KeepCurrentSettings([item.Change.Key]);
        item.State = ItemState.Kept;
        CloseIfDone();
    }

    private void AcceptAll() => ResolveAll(ItemState.Accepted, _bridge.AcceptDefaultChanges);

    private void KeepAll() => ResolveAll(ItemState.Kept, _bridge.KeepCurrentSettings);

    private void ResolveAll(ItemState state, Action<IReadOnlyCollection<string>> resolve)
    {
        var pending = _items.Where(i => i.State == ItemState.Pending).ToList();
        resolve([.. pending.Select(i => i.Change.Key)]);
        foreach (var item in pending)
            item.State = state;

        _dialogInstance.Close(DialogResult.Ok(true));
    }

    private void CloseIfDone()
    {
        if (!_hasPending)
            _dialogInstance.Close(DialogResult.Ok(true));
    }

    private void Later() => _dialogInstance.Cancel();
}
