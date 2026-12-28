namespace Starlight.Launcher.Services.Friends;

internal sealed class PresenceConsent
{
    private readonly Lock _lock = new();
    private Guid? _userId;
    private bool _share;
    private int _version;

    public int Version
    {
        get
        {
            lock (_lock)
                return _version;
        }
    }

    public bool? Get(Guid userId)
    {
        lock (_lock)
            return _userId == userId ? _share : null;
    }

    public void Set(Guid userId, bool share)
    {
        lock (_lock)
        {
            _version++;
            _userId = userId;
            _share = share;
        }
    }

    /// <summary>
    /// Stores a fetched value, unless user changed the setting after <paramref name="version"/> was taken.
    /// </summary>
    public void SetFetched(Guid userId, bool share, int version)
    {
        lock (_lock)
        {
            if (_version != version)
                return;

            _userId = userId;
            _share = share;
        }
    }
}
