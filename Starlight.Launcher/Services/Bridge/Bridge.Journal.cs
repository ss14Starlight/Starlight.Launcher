using Robust.Launcher.Api.Models.ServerStatus;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Models.Journal;

namespace Starlight.Launcher.Services.Bridge;

public sealed partial class Bridge : IBridge
{
    public event Action? ServerNotesChanged
    {
        add => _journal.NotesChanged += value;
        remove => _journal.NotesChanged -= value;
    }

    public event Action? ServerWatchesChanged
    {
        add => _journal.WatchesChanged += value;
        remove => _journal.WatchesChanged -= value;
    }

    public event Action? ServerQueueChanged
    {
        add => _monitor.Queue.Changed += value;
        remove => _monitor.Queue.Changed -= value;
    }

    public event Action? ServerActivityChanged
    {
        add
        {
            _journal.ActivityChanged += value;
            _sharedActivity.Changed += value;
        }
        remove
        {
            _journal.ActivityChanged -= value;
            _sharedActivity.Changed -= value;
        }
    }

    public event Action? PlayHistoryChanged
    {
        add => _journal.HistoryChanged += value;
        remove => _journal.HistoryChanged -= value;
    }

    public event Action<LauncherNotification>? NotificationRaised
    {
        add => _monitor.NotificationRaised += value;
        remove => _monitor.NotificationRaised -= value;
    }

    public IReadOnlyDictionary<string, ServerNote> GetServerNotes() => _journal.GetNotes();

    public ServerNote? GetServerNote(string address) => _journal.GetNote(address);

    public void SetServerNote(ServerNote note) => _journal.SetNote(note);

    public ServerWatch? GetServerWatch(string address) => _journal.GetWatch(address);

    public List<ServerWatch> GetServerWatches() => _journal.GetWatches();

    public void SetServerWatch(ServerWatch watch) => _journal.SetWatch(watch);

    public ServerStatusData? FindServerStatus(string address) => _monitor.FindStatus(address);

    public ServerQueueEntry? GetServerQueueEntry(string address) => _monitor.Queue.Get(address);

    public void EnterServerQueue(ServerQueueEntry entry) => _monitor.Queue.Enter(entry);

    public void LeaveServerQueue(string address) => _ = _monitor.Queue.Leave(address);

    public ServerActivity? GetServerActivity(string address) => _sharedActivity.Choose(address, _journal.GetActivity(address));

    public List<PlaySession> GetPlaySessions() => _journal.GetSessions();

    public PlaySession? GetActivePlaySession() => _journal.ActiveSession;

    public void ClearPlayHistory() => _journal.ClearHistory();

    public event Action? JournalSyncChanged
    {
        add => _journalSync.Changed += value;
        remove => _journalSync.Changed -= value;
    }

    public JournalSyncState GetJournalSyncState() => _journalSync.GetState();

    public Task<JournalSyncResult> EnableJournalSyncAsync() => _journalSync.EnableAsync();

    public void DisableJournalSync() => _journalSync.Disable();

    public Task<JournalSyncResult> SyncJournalAsync() => _journalSync.SyncAsync();

    public Task<JournalSyncResult> ExportSyncedJournalAsync(string path) => _journalSync.ExportAsync(path);

    public Task<JournalSyncResult> DeleteSyncedJournalAsync() => _journalSync.DeleteAsync();
}
