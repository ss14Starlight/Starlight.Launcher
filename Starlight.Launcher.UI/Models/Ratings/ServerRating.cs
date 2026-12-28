namespace Starlight.Launcher.UI.Models.Ratings;

public sealed record ServerRating
{
    public const int MaxStars = 5;

    public required string Id { get; init; }

    public bool Managed { get; init; }

    public int Votes { get; init; }

    public double? Average { get; init; }

    public double MinPlayHours { get; init; }

    public int MinVotes { get; init; }

    public bool CanVote { get; init; }

    public int? OwnStars { get; init; }

    public bool OwnAnnulled { get; init; }

    public static double? CalculateAverage(int[]? stars, int minVotes)
    {
        if (stars?.Length != MaxStars + 1 || stars.Any(x => x < 0))
            return null;

        var votes = stars.Sum(x => (long)x);
        return votes == 0 || votes < minVotes
            ? null
            : (double)stars.Select((count, value) => (long)count * value).Sum() / votes;
    }
}

public enum ServerVoteStatus
{
    Success,
    NotLinked,
    Unauthorized,
    Unavailable,
    UnknownServer,
    Staff,
    NotEnoughPlayTime,
    Annulled,
}

public sealed record ServerVoteResult(ServerVoteStatus Status, double PlayedHours = 0);
