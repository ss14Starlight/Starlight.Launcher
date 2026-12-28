namespace Starlight.Launcher.UI.Models.Journal;

public sealed record JournalSyncState
{
    public bool Linked { get; init; }

    public bool Enabled { get; init; }

    public bool Revoked { get; init; }

    public bool Syncing { get; init; }

    public bool Failed { get; init; }

    public DateTime? LastSyncUtc { get; init; }
}

public enum JournalSyncResult
{
    Success,
    NotLinked,
    Unauthorized,
    Unavailable,

    Revoked,

    FileError,
}
