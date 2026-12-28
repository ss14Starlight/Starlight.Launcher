using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Models.Ratings;

namespace Starlight.Launcher.Services.Bridge;

public sealed partial class Bridge : IBridge
{
    public event Action? ServerRatingsChanged
    {
        add => _ratings.Changed += value;
        remove => _ratings.Changed -= value;
    }

    public ServerRating? GetServerRating(string address) => _ratings.Get(address);

    public int? GetPersonalRating(string address)
        => _journal.GetNote(address)?.Rating is > 0 and var stars ? stars : _ratings.Get(address)?.OwnStars;

    public Task<ServerVoteResult> SubmitServerVoteAsync(string address, int stars) => _ratings.SubmitAsync(address, stars);

    public Task<ServerVoteResult> WithdrawServerVoteAsync(string address) => _ratings.WithdrawAsync(address);
}
