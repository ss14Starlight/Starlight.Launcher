using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Journal;
using Starlight.Launcher.UI.Native.Kit;
using Starlight.Launcher.UI.Services;

namespace Starlight.Launcher.UI.Components.Atoms.Journal;

public partial class JournalSyncPanel : LocalizedComponentBase, IDisposable
{
    [Inject] private IBridge _bridge { get; set; } = default!;
    [Inject] private IDialogService _dialogService { get; set; } = default!;
    [Inject] private IFileDialogService _fileDialog { get; set; } = default!;
    [Inject] private ISnackbar _snackbar { get; set; } = default!;

    private JournalSyncState _state = new();
    private bool _busy;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        _bridge.JournalSyncChanged += OnSyncChanged;
        _bridge.LoginEntriesChanged += OnSyncChanged;
        _state = _bridge.GetJournalSyncState();
    }

    private async void OnSyncChanged()
    {
        try
        {
            await InvokeAsync(() =>
            {
                _state = _bridge.GetJournalSyncState();
                StateHasChanged();
            });
        }
        catch (ObjectDisposedException) { }
    }

    private async Task OnToggleAsync(bool enable)
    {
        if (!enable)
        {
            _bridge.DisableJournalSync();
            return;
        }

        var confirmed = await _dialogService.ShowMessageBoxAsync(
            L["journal-sync-enable-title"],
            L["journal-sync-enable-confirm"],
            yesText: L["journal-sync-enable"],
            cancelText: L["general-cancel"]);

        if (confirmed == true)
            _ = await RunAsync(_bridge.EnableJournalSyncAsync);
    }

    private Task<bool> SyncAsync() => RunAsync(_bridge.SyncJournalAsync);

    private async Task ExportAsync()
    {
        var file = await _fileDialog.PickSaveFileAsync(
            $"starlight-journal-{DateTime.Now:yyyy-MM-dd}.json",
            $"{L["journal-sync-export-file-type"]}\0*.json\0\0");

        if (file is not null && await RunAsync(() => _bridge.ExportSyncedJournalAsync(file.FullPath)))
            _ = _snackbar.Add(L.GetString("journal-sync-export-success", ("path", file.FullPath)), Severity.Success);
    }

    private async Task DeleteAsync()
    {
        var confirmed = await _dialogService.ShowMessageBoxAsync(
            L["journal-sync-delete"],
            L["journal-sync-delete-confirm"],
            yesText: L["journal-sync-delete"],
            cancelText: L["general-cancel"]);

        if (confirmed == true && await RunAsync(_bridge.DeleteSyncedJournalAsync))
            _ = _snackbar.Add(L["journal-sync-delete-success"], Severity.Success);
    }

    private void OpenPrivacyPolicy()
        => _bridge.OpenBrowser(new Uri(new Uri(_bridge.GetSettings().StarlightAPIUrl), "privacy").AbsoluteUri);

    private async Task<bool> RunAsync(Func<Task<JournalSyncResult>> action)
    {
        _busy = true;
        StateHasChanged();
        try
        {
            var result = await action();
            var error = result switch
            {
                JournalSyncResult.Success => null,
                JournalSyncResult.NotLinked => L["journal-sync-not-linked"],
                JournalSyncResult.Unauthorized => L["journal-sync-error-unauthorized"],
                JournalSyncResult.Revoked => L["journal-sync-revoked"],
                JournalSyncResult.FileError => L["journal-sync-error-file"],
                _ => L["journal-sync-error-unavailable"],
            };

            if (error is not null)
                _ = _snackbar.Add(error, Severity.Error);

            return error is null;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        finally
        {
            _busy = false;
        }
    }

    public override void Dispose()
    {
        base.Dispose();
        _bridge.JournalSyncChanged -= OnSyncChanged;
        _bridge.LoginEntriesChanged -= OnSyncChanged;
        GC.SuppressFinalize(this);
    }
}
