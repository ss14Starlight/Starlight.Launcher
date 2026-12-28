namespace Starlight.Launcher.UI.Models.Journal;

public sealed class PlaySession
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid? AccountId { get; set; }

    /// <summary>
    /// Whether synced journal of the account has this session.
    /// </summary>
    public bool Synced { get; set; }

    public string Address { get; set; } = "";

    public string? ServerName { get; set; }

    public DateTime StartUtc { get; set; }

    public DateTime? EndUtc { get; set; }

    public List<PlayedRound> Rounds { get; set; } = [];

    public TimeSpan Duration => (EndUtc ?? DateTime.UtcNow) - StartUtc;
}

public sealed record PlayedRound(int? RoundId, string? Map, string? Preset, DateTime SeenUtc);
