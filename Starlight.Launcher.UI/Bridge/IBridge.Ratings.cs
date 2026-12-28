using Starlight.Launcher.UI.Models.Ratings;

namespace Starlight.Launcher.UI.Bridge;

public partial interface IBridge
{
    event Action? ServerRatingsChanged;

    ServerRating? GetServerRating(string address);

    int? GetPersonalRating(string address);

    Task<ServerVoteResult> SubmitServerVoteAsync(string address, int stars);

    Task<ServerVoteResult> WithdrawServerVoteAsync(string address);
}
