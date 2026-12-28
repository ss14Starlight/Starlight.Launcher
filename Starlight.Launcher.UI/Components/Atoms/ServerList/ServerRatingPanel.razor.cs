using Microsoft.AspNetCore.Components;
using Starlight.Launcher.UI.Bridge;
using Starlight.Launcher.UI.Localization;
using Starlight.Launcher.UI.Models.Ratings;
using Starlight.Launcher.UI.Native.Kit;

namespace Starlight.Launcher.UI.Components.Atoms.ServerList;

public partial class ServerRatingPanel : LocalizedComponentBase
{
    [Inject] private IBridge _bridge { get; set; } = default!;
    [Inject] private ISnackbar _snackbar { get; set; } = default!;

    [Parameter, EditorRequired] public string Address { get; set; } = "";

    private ServerRating? _rating;
    private int? _draft;
    private bool _draftChosen;
    private bool _busy;
    private string? _loadedFor;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        _bridge.ServerRatingsChanged += OnRatingsChanged;
        _bridge.LoginEntriesChanged += OnRatingsChanged;
    }

    protected override void OnParametersSet()
    {
        if (_loadedFor == Address)
            return;

        _loadedFor = Address;
        _draftChosen = false;
        Load();
    }

    private void Load()
    {
        _rating = _bridge.GetServerRating(Address);
        if (!_draftChosen)
            _draft = _rating?.OwnStars ?? _bridge.GetPersonalRating(Address);
    }

    private async void OnRatingsChanged()
    {
        try
        {
            await InvokeAsync(() =>
            {
                Load();
                StateHasChanged();
            });
        }
        catch (ObjectDisposedException) { }
    }

    private void Choose(int? stars)
    {
        _draft = stars;
        _draftChosen = true;
    }

    // SlRating reports zero when the selected star is clicked again. That clears the choice, zero stars has its own button.
    private void OnStarsChanged(int stars) => Choose(stars == 0 ? null : stars);

    private async Task SubmitAsync()
    {
        if (_draft is { } stars)
            await RunAsync(() => _bridge.SubmitServerVoteAsync(Address, stars), L["server-rating-submitted"]);
    }

    private Task WithdrawAsync()
        => RunAsync(() => _bridge.WithdrawServerVoteAsync(Address), L["server-rating-withdrawn"]);

    private async Task RunAsync(Func<Task<ServerVoteResult>> action, string success)
    {
        _busy = true;
        StateHasChanged();
        try
        {
            var result = await action();
            if (result.Status == ServerVoteStatus.Success)
            {
                _draftChosen = false;
                _ = _snackbar.Add(success, Severity.Success);
            }
            else
            {
                _ = _snackbar.Add(Describe(result), Severity.Error);
            }

            Load();
        }
        catch (OperationCanceledException) { }
        finally
        {
            _busy = false;
        }
    }

    private string Describe(ServerVoteResult result) => result.Status switch
    {
        ServerVoteStatus.NotLinked => L["server-rating-not-linked"],
        ServerVoteStatus.Unauthorized => L["journal-sync-error-unauthorized"],
        ServerVoteStatus.UnknownServer => L["server-rating-error-unknown-server"],
        ServerVoteStatus.Staff => L["server-rating-error-staff"],
        ServerVoteStatus.NotEnoughPlayTime => L.GetString(
            "server-rating-error-playtime",
            ("required", _rating?.MinPlayHours ?? 0),
            ("played", result.PlayedHours.ToString("0.0"))),
        ServerVoteStatus.Annulled => L["server-rating-annulled"],
        _ => L["journal-sync-error-unavailable"],
    };

    private void OpenPage(string page)
        => _bridge.OpenBrowser(new Uri(new Uri(_bridge.GetSettings().StarlightAPIUrl), page).AbsoluteUri);

    public override void Dispose()
    {
        base.Dispose();
        _bridge.ServerRatingsChanged -= OnRatingsChanged;
        _bridge.LoginEntriesChanged -= OnRatingsChanged;
        GC.SuppressFinalize(this);
    }
}
