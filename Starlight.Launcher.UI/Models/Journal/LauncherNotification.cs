namespace Starlight.Launcher.UI.Models.Journal;

public enum LauncherNotificationKind
{
    Info,
    Lobby,
    NewRound,
    Players,
    SlotFree,
    AutoConnect,
    QueueReady,
    FriendRequest,
    FriendPlaying,
    AccountRequired,
    GameRunning,
}

public sealed record LauncherNotification(LauncherNotificationKind Kind, string Title, string Message, string? Address = null);
