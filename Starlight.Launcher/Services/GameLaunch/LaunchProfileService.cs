using System.Text;
using Starlight.Launcher.Services.Auth;
using Starlight.Launcher.Services.DeepLink;
using Starlight.Launcher.Services.Journal;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.UI.Models.Connector;

namespace Starlight.Launcher.Services.GameLaunch;

/// <summary>
/// Stores per-server launch profiles.
/// </summary>
public sealed class LaunchProfileService
{
    private readonly JsonFileStore<ProfilesDocument> _store;

    public event Action? Changed;

    public LaunchProfileService(SettingsService settings, LoginManager logins)
        : this(Path.Combine(settings.GetSettings().DirLauncherData, "launch-profiles.json"))
        => logins.LoginReplaced += ReplaceAccount;

    internal LaunchProfileService(string path) => _store = new JsonFileStore<ProfilesDocument>(path);

    public Task FlushAsync() => _store.FlushAsync();

    public LaunchProfile? Get(string address)
    {
        var key = GetKey(address);
        return _store.Read(doc => doc.Profiles.GetValueOrDefault(key));
    }

    public void Set(LaunchProfile profile)
    {
        var key = GetKey(profile.Address);
        _store.Update(doc =>
        {
            if (profile.IsEmpty)
                _ = doc.Profiles.Remove(key);
            else
                doc.Profiles[key] = profile;
        });

        Changed?.Invoke();
    }

    internal void ReplaceAccount(Guid oldId, Guid newId)
    {
        _store.Update(doc =>
        {
            foreach (var (key, profile) in doc.Profiles.ToList())
            {
                if (profile.AccountId == oldId)
                    doc.Profiles[key] = profile with { AccountId = newId };
            }
        });

        Changed?.Invoke();
    }

    // Same server is written differently by hubs, favorites and links.
    private static string GetKey(string address) => LauncherCommands.GetServerKey(address) ?? address.Trim();

    /// <summary>
    /// Splits a command line on whitespace, keeping double quoted parts together.
    /// Backslashes are literal, so Windows paths need no escaping.
    /// </summary>
    internal static List<string> SplitArguments(string? raw)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        var started = false;

        foreach (var c in raw ?? "")
        {
            if (c == '"')
            {
                quoted = !quoted;
                started = true;
            }
            else if (char.IsWhiteSpace(c) && !quoted)
            {
                if (started)
                    result.Add(current.ToString());

                _ = current.Clear();
                started = false;
            }
            else
            {
                _ = current.Append(c);
                started = true;
            }
        }

        if (started)
            result.Add(current.ToString());

        return result;
    }

    private sealed class ProfilesDocument
    {
        public Dictionary<string, LaunchProfile> Profiles { get; set; } = [];
    }
}
