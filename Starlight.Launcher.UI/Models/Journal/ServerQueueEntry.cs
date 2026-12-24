namespace Starlight.Launcher.UI.Models.Journal;

public enum ServerQueueMode
{
    /// <summary>Notify the player when a slot opens.</summary>
    Call,

    /// <summary>Connect on its own when a slot opens.</summary>
    Join,
}

public sealed record ServerQueueEntry(string Address, ServerQueueMode Mode)
{
    public string? Name { get; init; }
}
