using Robust.Launcher.Api.Models.ServerStatus;
using Starlight.Launcher.UI.Models.Journal;

namespace Starlight.Launcher.UI.Bridge;

public partial interface IBridge
{
    event Action? ServerNotesChanged;
    event Action? ServerWatchesChanged;
    event Action? ServerQueueChanged;
    event Action? ServerActivityChanged;
    event Action? PlayHistoryChanged;
    event Action<LauncherNotification>? NotificationRaised;

    IReadOnlyDictionary<string, ServerNote> GetServerNotes();
    ServerNote? GetServerNote(string address);
    void SetServerNote(ServerNote note);

    ServerWatch? GetServerWatch(string address);
    List<ServerWatch> GetServerWatches();
    void SetServerWatch(ServerWatch watch);

    ServerStatusData? FindServerStatus(string address);
    ServerQueueEntry? GetServerQueueEntry(string address);
    void EnterServerQueue(ServerQueueEntry entry);
    void LeaveServerQueue(string address);

    ServerActivity? GetServerActivity(string address);

    List<PlaySession> GetPlaySessions();
    PlaySession? GetActivePlaySession();
    void ClearPlayHistory();

    event Action? JournalSyncChanged;

    JournalSyncState GetJournalSyncState();
    Task<JournalSyncResult> EnableJournalSyncAsync();
    void DisableJournalSync();
    Task<JournalSyncResult> SyncJournalAsync();

    Task<JournalSyncResult> ExportSyncedJournalAsync(string path);

    Task<JournalSyncResult> DeleteSyncedJournalAsync();
}
