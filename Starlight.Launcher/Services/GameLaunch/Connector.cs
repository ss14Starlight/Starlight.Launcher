using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Threading;
using Robust.Launcher.Api.Models;
using Robust.Launcher.Api.Models.Data;
using Robust.Launcher.Api.Utility;
using Serilog;
using Starlight.Launcher.Models.Helpers;
using Starlight.Launcher.Models.Logging;
using Starlight.Launcher.Services.Auth;
using Starlight.Launcher.Services.Diagnostics;
using Starlight.Launcher.Services.Discord;
using Starlight.Launcher.Services.EngineManager;
using Starlight.Launcher.Services.GameData;
using Starlight.Launcher.Services.Journal;
using Starlight.Launcher.Services.Logging;
using Starlight.Launcher.Services.Network;
using Starlight.Launcher.Services.Replays;
using Starlight.Launcher.Services.ServerStatus;
using Starlight.Launcher.Services.Settings;
using Starlight.Launcher.Services.Tray;
using Starlight.Launcher.UI.Models.Auth;
using Starlight.Launcher.UI.Models.Connector;
using Starlight.Launcher.UI.Models.DiscordRichPresence;
using Starlight.Launcher.UI.Models.Helpers;
using Starlight.Launcher.UI.Models.Settings;
using static Starlight.Launcher.Services.Discord.DiscordRichPresence;

namespace Starlight.Launcher.Services.GameLaunch;

/// <summary>
/// Responsible for actually launching the game.
/// Either by connecting to a game server, or by launching a local content bundle.
/// </summary>
public class Connector(Updater updater, IEngineManager engineManager, HttpClient http, LoginManager login, SettingsService settings, INativeTray tray, DiscordRichPresence presence, ClientLogManager clientLogs, JournalService journal, TracyProfiler tracy, RenderDocInstaller renderDoc, ClientConsole console, NullLinkServers nullLink, GameDataGuard gameData, LaunchProfileService profiles, ProxyService proxy)
{
    private readonly Updater _updater = updater;
    private readonly LoginManager _loginManager = login;
    private readonly IEngineManager _engineManager = engineManager;
    private readonly SettingsService _settings = settings;
    private readonly HttpClient _http = http;
    private readonly ProxyService _proxy = proxy;
    private readonly INativeTray _tray = tray;
    private readonly DiscordRichPresence _presence = presence;
    private readonly ClientLogManager _clientLogs = clientLogs;
    private readonly JournalService _journal = journal;
    private readonly TracyProfiler _tracy = tracy;
    private readonly RenderDocInstaller _renderDoc = renderDoc;
    private readonly ClientConsole _console = console;
    private readonly NullLinkServers _nullLink = nullLink;
    private readonly GameDataGuard _gameData = gameData;
    private readonly LaunchProfileService _profiles = profiles;

    private static readonly TimeSpan _serverInfoTimeout = TimeSpan.FromSeconds(15);

    private int _activeLaunches;

    public int ActiveLaunches => _activeLaunches;

    private bool TryBeginLaunch()
    {
        var others = Interlocked.Increment(ref _activeLaunches) - 1;

        if (others > 0 && _settings.GetSettings().PreventMultipleClients)
        {
            _ = Interlocked.Decrement(ref _activeLaunches);
            return false;
        }

        return true;
    }

    private void EndLaunch() => Interlocked.Decrement(ref _activeLaunches);

    public ILaunchState Connect(string address, string? displayName, CancellationToken cancel = default)
    {
        var launch = new LaunchState();
        RunLaunch(launch, () => ConnectInternalAsync(launch, address, displayName, cancel), ConnectionStatus.ConnectionFailed);
        return launch;
    }

    public ILaunchState LaunchContentBundle(IFileResult file, CancellationToken cancel = default)
    {
        var launch = new LaunchState();
        RunLaunch(launch, () =>
        {
            Log.Information("Launching content bundle: {FileName}", file.FileName);
            return LaunchContentBundleInternal(launch, file, cancel);
        }, ConnectionStatus.UpdateError);
        return launch;
    }

    private async void RunLaunch(LaunchState launch, Func<Task> run, ConnectionStatus failureStatus)
    {
        if (!TryBeginLaunch())
        {
            Log.Information("Ignoring launch: a client is already launching/running");
            launch.Status = ConnectionStatus.AlreadyRunning;
            return;
        }

        try
        {
            await run();
        }
        catch (ConnectException e)
        {
            Log.Error(e, "Failed to launch: {status}", e.Status);
            launch.Status = e.Status;
        }
        catch (OperationCanceledException e) when (!NetworkTimeout.IsTimeout(e))
        {
            Log.Information(e, "Cancelled launch");
            launch.Status = ConnectionStatus.Cancelled;
        }
        catch (Exception e)
        {
            launch.Status = GetFailureStatus(e, failureStatus);
            Log.Error(e, "Unexpected error while launching: {status}", launch.Status);
        }
        finally
        {
            launch.Cleanup();
            EndLaunch();
        }
    }

    private async Task ConnectInternalAsync(LaunchState launch, string address, string? displayName, CancellationToken cancel)
    {
        launch.Status = ConnectionStatus.Connecting;
        launch.Target = (address, displayName);

        var profile = _profiles.Get(address);

        _ = ResolveAccount(profile);

        var (info, parsedAddr, infoAddr) = await GetServerInfoAsync(address, cancel);

        if (info.BuildInformation is not { } buildInfo)
        {
            Log.Error("Server {Address} did not provide build information", address);
            throw new ConnectException(ConnectionStatus.MissingBuildInfo);
        }

        using var session = _presence.BeginServerSession(
            UriHelper.GetServerStatusAddress(parsedAddr),
            displayName);

        await HandlePrivacyPolicyAsync(launch, info, cancel);

        // Run update.
        launch.Status = ConnectionStatus.Updating;
        session.SetState(PresenceState.DownloadingContent);

        var trust = await _nullLink.GetTrustAsync(address, cancel);
        var installation = await RunUpdateAsync(buildInfo, trust, cancel);

        var connectAddress = GetConnectAddress(info, infoAddr);

        await LaunchClientWrap(launch, session, installation, info, buildInfo, connectAddress, parsedAddr, false, profile, trust, cancel);
    }

    private async Task HandlePrivacyPolicyAsync(LaunchState launch, ServerInfo info, CancellationToken cancel)
    {
        if (info.PrivacyPolicy == null)
        {
            // Server has no privacy policy configured, nothing to do.
            return;
        }

        var identifier = info.PrivacyPolicy.Identifier;
        var version = info.PrivacyPolicy.Version;

        if (_settings.HasAcceptedPrivacyPolicy(identifier, out var acceptedVersion))
        {
            if (version == acceptedVersion)
            {
                Log.Debug(
                    "User has previously accepted privacy policy {Identifier} with version {Version}",
                    identifier,
                    acceptedVersion);

                // User has previously accepted privacy policy, update last connected time in DB at least.
                _settings.UpdateConnectedToPrivacyPolicy(identifier);
                return;
            }

            Log.Debug("User previously accepted privacy policy but version has changed!");

            launch.PrivacyPolicyDifferentVersion = true;
        }

        // Ask user for privacy policy acceptance by waiting here.
        Log.Debug("Prompting user for privacy policy acceptance: {Identifer} version {Version}", identifier, version);
        var result = await launch.WaitForPrivacyPolicyAsync(info.PrivacyPolicy, cancel);

        if (result == PrivacyPolicyAcceptResult.Accepted)
        {
            // Yippee they're ok with it.
            Log.Debug("User accepted privacy policy");
            _settings.AcceptPrivacyPolicy(identifier, version);
            return;
        }

        // They're not ok with it. Just throw cancellation so the code cleans up I guess.
        // We could just have the connection screen treat "deny" as a cancellation op directly,
        // but that would make the logs less clear.
        Log.Information("User denied privacy policy, cancelling connection attempt!");
        throw new OperationCanceledException();
    }

    private async Task LaunchContentBundleInternal(LaunchState launch, IFileResult file, CancellationToken cancel)
    {
        launch.Status = ConnectionStatus.Updating;

        file = await EnsureReadableArchiveAsync(file, cancel);

        ContentLaunchInfo installation;
        await using (var zipStream = await file.OpenReadAsync())
        {
            var zipHash = await Task.Run(() => Updater.HashFileSha256(zipStream), cancel);

            _ = zipStream.Seek(0, SeekOrigin.Begin);

            await using var zipFile = new ZipArchive(zipStream, ZipArchiveMode.Read);

            CheckBundleSizes(zipFile);

            var metadataJson = zipFile.GetEntry("rt_content_bundle.json");
            if (metadataJson == null)
            {
                Log.Error("Zip file did not contain rt_content_bundle.json");
                throw new ConnectException(ConnectionStatus.NotAContentBundle);
            }

            ContentBundleMetadata? metadata;
            try
            {
                await using var metadataStream = metadataJson.Open();
                metadata = JsonSerializer.Deserialize<ContentBundleMetadata>(metadataStream);
            }
            catch (InvalidDataException e)
            {
                throw new ConnectException(ConnectionStatus.CorruptArchive, e);
            }
            catch (JsonException e)
            {
                Log.Error(e, "rt_content_bundle.json is not valid JSON");
                throw new ConnectException(ConnectionStatus.NotAContentBundle, e);
            }

            if (metadata == null)
            {
                Log.Error("rt_content_bundle.json deserialized as null");
                throw new ConnectException(ConnectionStatus.NotAContentBundle);
            }

            Log.Debug("Loaded metadata for content bundle, continuing with launch");

            //
            // Big comment time
            //
            // Originally, I wanted to implement content bundles by not touching the Content DB at all.
            // (At least, if you're not using a base build)
            // The loader would open the zip file directly and provide the engine with both files simultaneously.
            //
            // That all kinda fell apart when I realized that manifest.yml has to be interpreted by the launcher.
            // And then also stuff like dependent engine versions have to be tracked and all that.
            // So, instead we merge the provided content bundle into the Content DB and start the game as normal.
            //
            // I don't like this solution much, as content bundles for SS14 replays will be quite bug (150+ MB).
            // It's a lot of data that needs to get uselessly shoved between the Content DB.
            //
            // In the future, a "hybrid" mode may be best:
            // The launcher will create a new version in the Content DB that contains just the manifest.yml.
            // (or base build data overlaid if necessary)
            // The loader would still be in charge of transparently merging in the zip file at runtime.

            //
            // EXCEPT!
            // SS14 replays, the biggest files, don't have a manifest.yml! So that above comment is all for naught!
            // We only ingest into the ContentDB if there isn't a manifest.yml and there *is* a base build.
            // Why this set of requirements? ...because it's the least intrusive to make SS14 replays better.
            // Also, we need to actually be able to access the zip as a path to give it to the launcher.
            //
            if (zipFile.GetEntry("manifest.yml") is null
                && metadata.BaseBuild is not null
                && file.FullPath is { } localPath)
            {
                installation = await RunUpdateAsync(metadata.GetBaseBuildInformation(), EngineLaunchTrust.AskPlayer, cancel);
                installation = installation with { OverlayZip = localPath };
            }
            else
            {
                installation = await InstallContentBundleAsync(zipFile, zipHash, metadata, cancel);
            }

            if (metadata.ServerGC == true)
                installation = installation with { ServerGC = true };
        }

        Log.Debug("Launching client");

        // I originally wanted to pass through build info,
        // but then realized I'd need to pipe the entries in the SQLite DB ("AnonymousContentBundle") up and ehhhhhhhhhhhhhhhhhhhhhhhhhhhhhhh.
        await LaunchClientWrap(launch, null, installation, null, null, null, null, true, null, cancel: cancel);
    }

    private static void CheckBundleSizes(ZipArchive archive)
    {
        try
        {
            Updater.CheckZipEntrySizes(archive);
        }
        catch (UpdateException e)
        {
            Log.Error(e, "Content bundle exceeds the unpacked size limits");
            throw new ConnectException(ConnectionStatus.UpdateError, e);
        }
        catch (InvalidDataException e)
        {
            throw new ConnectException(ConnectionStatus.CorruptArchive, e);
        }
    }

    /// <summary>
    ///     Returns <paramref name="file"/> if it opens as a zip, otherwise a repaired copy of it.
    ///     Replays of rounds whose recording was cut off lack the zip's central directory.
    /// </summary>
    private async Task<IFileResult> EnsureReadableArchiveAsync(IFileResult file, CancellationToken cancel)
    {
        try
        {
            await using var stream = await file.OpenReadAsync();
            await using var _ = new ZipArchive(stream, ZipArchiveMode.Read);
            return file;
        }
        catch (InvalidDataException e)
        {
            Log.Warning(e, "Content bundle {FileName} is a damaged zip archive, trying to recover it", file.FileName);
        }

        if (string.IsNullOrEmpty(file.FullPath) || !File.Exists(file.FullPath))
            throw new ConnectException(ConnectionStatus.CorruptArchive);

        var repairedDir = Path.Combine(_settings.GetSettings().DirLauncherData, "replays", "repaired");
        var repairedPath = Path.Combine(repairedDir, Path.GetFileName(file.FullPath));

        // Opening a copy that is itself broken, nothing left to try.
        if (string.Equals(Path.GetFullPath(file.FullPath), Path.GetFullPath(repairedPath), StringComparison.OrdinalIgnoreCase))
            throw new ConnectException(ConnectionStatus.CorruptArchive);

        int recovered;
        try
        {
            recovered = await Task.Run(() =>
            {
                ClearRepairedCopies(repairedDir);
                return ZipRepair.TryRepair(file.FullPath, repairedPath);
            }, cancel);
        }
        catch (Exception e) when (e is IOException or InvalidDataException && !DataDirectoryAccess.IsAccessDenied(e))
        {
            Log.Error(e, "Failed to recover content bundle {FileName}", file.FileName);
            throw new ConnectException(ConnectionStatus.CorruptArchive, e);
        }

        if (recovered == 0)
        {
            Log.Error("No zip entries could be recovered from {FileName}", file.FileName);
            throw new ConnectException(ConnectionStatus.CorruptArchive);
        }

        Log.Information("Recovered {Count} entries of {FileName} into {Path}", recovered, file.FileName, repairedPath);
        return new FileResult(repairedPath);
    }

    // Only the copy for the current launch is kept, the replays can be large.
    private static void ClearRepairedCopies(string directory)
    {
        if (!Directory.Exists(directory))
            return;

        foreach (var path in Directory.EnumerateFiles(directory))
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Still in use by a running client.
                Log.Debug(e, "Can't delete old repaired copy {Path}", path);
            }
        }
    }

    private async Task LaunchClientWrap(
        LaunchState launch,
        ServerSession? session,
        ContentLaunchInfo launchInfo,
        ServerInfo? info = null,
        ServerBuildInformation? buildInfo = null,
        Uri? connectAddress = null,
        Uri? parsedAddr = null,
        bool contentBundle = false,
        LaunchProfile? profile = null,
        EngineLaunchTrust trust = EngineLaunchTrust.Untrusted,
        CancellationToken cancel = default)
    {
        launch.Status = ConnectionStatus.StartingClient;
        session?.SetState(PresenceState.LaunchingGame);

        var account = ResolveAccount(profile);
        if (profile != null)
            Log.Information("Using the launch profile of {Address}, account: {Account}", profile.Address, account?.Username);

        // An update can take a long time, and access tokens are short-lived. Renew now so the game
        // starts with a token that will still be valid when it reaches the server.
        if (info != null && info.AuthInformation.Mode != AuthMode.Disabled)
            await EnsureAccountFreshForLaunchAsync(account, cancel);

        await using var gameDataWatch = await _gameData.BeginSessionAsync(launch.Target is { } server ? server.Name ?? server.Address : null);

        cancel.ThrowIfCancellationRequested();

        var clientProc = await ConnectLaunchClient(launchInfo, info, buildInfo, connectAddress, parsedAddr, contentBundle, account, profile, trust);

        if (clientProc != null)
        {
            // Wait 300ms, if the client exits with a bad error code before that it's probably fucked.
            var waitClient = clientProc.WaitForExitAsync(cancel);
            var waitDelay = Task.Delay(300, cancel);

            _ = await Task.WhenAny(waitDelay, waitClient);

            if (!clientProc.HasExited)
            {
                launch.Status = ConnectionStatus.ClientRunning;

                _ = Task.Run(() => _updater.TryCullEnginesAsync(launchInfo.ModuleInfo), CancellationToken.None);

                var settings = _settings.GetSettings();
                if (settings.CollapseInTrayAfterRun)
                    Dispatcher.UIThread.Post(_tray.HideWindow);

                session?.SetState(PresenceState.InGame);

                using (BeginJournalSession(launch, contentBundle, account?.UserId))
                    await waitClient;

                if (settings.UnCollapseFromTrayAfterEnd)
                    Dispatcher.UIThread.Post(_tray.ShowWindow);

                return;
            }

            launch.ClientExitedBadly = clientProc.ExitCode != 0;
        }
        else
        {
            launch.ClientExitedBadly = true;
        }

        launch.Status = ConnectionStatus.ClientExited;
    }

    private IDisposable? BeginJournalSession(LaunchState launch, bool contentBundle, Guid? accountId)
    {
        if (contentBundle || launch.Target is not { } target || !_settings.GetSettings().RecordPlayHistory)
            return null;

        try
        {
            return _journal.BeginSession(target.Address, target.Name, accountId);
        }
        catch (Exception e)
        {
            Log.Error(e, "Can't record the play session");
            return null;
        }
    }

    /// <summary>
    ///     Account of the profile, or the selected one when the profile doesn't set it.
    ///     A removed account is an error: joining under another one instead could expose the player.
    /// </summary>
    private LoggedInAccount? ResolveAccount(LaunchProfile? profile)
        => profile?.AccountId is { } id
            ? _loginManager.GetAccount(id) ?? throw new ConnectException(ConnectionStatus.ProfileAccountMissing)
            : _loginManager.ActiveAccount;

    private async Task EnsureAccountFreshForLaunchAsync(LoggedInAccount? account, CancellationToken cancel)
    {
        if (account is null)
            return;

        try
        {
            var status = await _loginManager.EnsureFreshAsync(account, cancel);

            if (status == AccountLoginStatus.Expired)
                Log.Warning("Launching for {Account} whose session the auth server rejected", account.Username);
        }
        catch (Exception e) when (e is not OperationCanceledException || NetworkTimeout.IsTimeout(e))
        {
            Log.Warning(e, "Could not renew tokens before launch; using the stored ones");
        }
    }

    private async Task<Process?> ConnectLaunchClient(ContentLaunchInfo launchInfo,
        ServerInfo? info,
        ServerBuildInformation? serverBuildInformation,
        Uri? connectAddress,
        Uri? parsedAddr,
        bool contentBundle,
        LoggedInAccount? account,
        LaunchProfile? profile,
        EngineLaunchTrust trust)
    {
        var settings = _settings.GetSettings();
        var cVars = new List<(string, string)>();

        if (info != null && info.AuthInformation.Mode != AuthMode.Disabled && account != null)
        {
            if (account.LoginInfo.Token != null && !string.IsNullOrWhiteSpace(account.LoginInfo.Token.Token))
                cVars.Add(("ROBUST_AUTH_TOKEN", account.LoginInfo.Token.Token));

            if (await CanReceiveStarlightTokensAsync(launchInfo, trust))
            {
                // Older clients always pick the Steam token over the Discord one when both are present, so a
                // dead Steam token would lock the player out even with a fresh Discord login. Don't hand those over.
                if (account.LoginInfo.DiscordToken is { } discord && !string.IsNullOrWhiteSpace(discord.Token) && !discord.IsTimeExpired())
                    cVars.Add(("STARLIGHT_AUTH_DISCORDTOKEN", discord.Token));

                if (account.LoginInfo.SteamToken is { } steam && !string.IsNullOrWhiteSpace(steam.Token) && !steam.IsTimeExpired())
                    cVars.Add(("STARLIGHT_AUTH_STEAMTOKEN", steam.Token));
            }

            cVars.Add(("ROBUST_AUTH_USERID", account.LoginInfo.UserId.ToString()));
            cVars.Add(("ROBUST_AUTH_PUBKEY", info.AuthInformation.PublicKey));
            if ((account.LoginInfo.AuthServerUrl ?? settings.SelectedAuthServer) is { } authServer)
                cVars.Add(("ROBUST_AUTH_SERVER", OfficialMirrors.For(authServer).GetPreferredUrl()));
        }

        try
        {
            // Turned on automatically by PipeOutput after the client fails to create its GL window.
            var compatMode = (profile?.CompatMode ?? _settings.GetSettings().CompatMode) && !OperatingSystem.IsMacOS();

            var args = new List<string>
            {
                // Pass username to launched client.
                // We don't load username from client_config.toml when launched via launcher.
                "--username", account?.Username ?? AppSettings.FallbackUsername,

                // GLES2 forcing or using default fallback
                "--cvar", $"display.compat={compatMode}",

                // Tell game we are launcher
                "--cvar", "launch.launcher=true"
            };

            if (contentBundle)
            {
                args.Add("--cvar");
                args.Add("launch.content_bundle=true");
            }

            if (connectAddress != null)
            {
                // We are using the launcher. Don't show main menu etc..
                // Note: --launcher also implied --connect.
                // For this reason, content bundles do not set --launcher.
                args.Add("--launcher");

                args.Add("--connect-address");
                args.Add(connectAddress.ToString());
            }

            if (parsedAddr != null)
            {
                args.Add("--ss14-address");
                args.Add(parsedAddr.ToString());
            }

            // Pass build info to client. Initally added for replays, it is now used for connecting on modern robust CDN versions.
            // If engine_version or manifest_hash is null, the client WILL fail to connect.
            // serverBuildInformation is only null in case of content bundles which shouldn't try to connect to live servers anyways

            BuildCVar("download_url", serverBuildInformation?.DownloadUrl);
            BuildCVar("manifest_url", serverBuildInformation?.ManifestUrl);
            BuildCVar("manifest_download_url", serverBuildInformation?.ManifestDownloadUrl);
            BuildCVar("version", serverBuildInformation?.Version);
            BuildCVar("fork_id", serverBuildInformation?.ForkId);
            BuildCVar("hash", serverBuildInformation?.Hash);
            BuildCVar("manifest_hash", serverBuildInformation?.ManifestHash);
            BuildCVar("engine_version", serverBuildInformation?.EngineVersion);

            void BuildCVar(string name, string? value)
            {
                if (value == null)
                    return;

                args.Add("--cvar");
                args.Add($"build.{name}={value}");
            }

            // Everything from the Development page only applies while developer mode is on.
            if (settings.DeveloperMode)
                await AddDevelopmentOptionsAsync(settings, args, cVars);

            // Audio options for the Starlight engine. Official engines just ignore unknown cvars passed this way.
            // Only pass non-defaults so the client's own value isn't overridden for nothing.
            if (!string.IsNullOrWhiteSpace(settings.AudioOutputMode))
            {
                args.Add("--cvar");
                args.Add($"audio.output_mode={settings.AudioOutputMode}");
            }

            if (!settings.AudioFollowDefaultDevice)
            {
                args.Add("--cvar");
                args.Add("audio.follow_default_device=false");
            }

            // User overrides go last so they win over everything above.
            foreach (var (name, value) in ParseCVarOverrides(settings.ClientCVarOverrides))
            {
                args.Add("--cvar");
                args.Add($"{name}={value}");
            }

            if (profile != null)
            {
                foreach (var (name, value) in ParseCVarOverrides(profile.CVars))
                {
                    args.Add("--cvar");
                    args.Add($"{name}={value}");
                }

                args.AddRange(LaunchProfileService.SplitArguments(profile.Arguments));
            }

            // Launch client.
            return await LaunchClient(launchInfo, args, cVars, compatMode, profile);
        }
        catch (Exception e) when (e is not ConnectException && !DataDirectoryAccess.IsAccessDenied(e))
        {
            // Access errors (e.g. an unwritable client logs folder) propagate so the user sees why the launch failed.
            Log.Error(e, "Exception while starting client");
            return null;
        }
    }

    private async Task<bool> CanReceiveStarlightTokensAsync(ContentLaunchInfo launchInfo, EngineLaunchTrust trust)
    {
        if (trust == EngineLaunchTrust.NullLink)
            return true;

        var engineVersion = launchInfo.ModuleInfo.Single(x => x.Module == "Robust").Version;
        if (await Task.Run(() => _engineManager.IsStarlightEngine(engineVersion)))
            return true;

        Log.Information("Engine {Version} is not a Starlight one, launching without Discord and Steam tokens", engineVersion);
        return false;
    }

    private async Task AddDevelopmentOptionsAsync(AppSettings settings, List<string> args, List<(string, string)> cVars)
    {
        if (settings.TracyEnabled && !TracyProfiler.ClientSupported)
        {
            // The loader has no TracyClient native here, the engine would die on its first profiling zone.
            Log.Warning("Tracy is not supported on {Os} {Arch}, launching without it", RuntimeInformation.OSDescription, RuntimeInformation.ProcessArchitecture);
        }
        else if (settings.TracyEnabled)
        {
            args.Add("--cvar");
            args.Add("prof.tracy.enabled=true");
            if (settings.TracyOnlyLocalhost)
                cVars.Add(("TRACY_ONLY_LOCALHOST", "1"));

            // TracyClient prefers IPv6, and localhost-only then binds just ::1, which the profiler dialling
            // 127.0.0.1 never reaches. IPv4 works for both the auto-opened profiler and LAN connections.
            cVars.Add(("TRACY_ONLY_IPV4", "1"));

            // Don't hold the game back on the first download, the profiler keeps retrying until the client listens.
            if (settings.TracyLaunchProfiler)
                _ = _tracy.LaunchForClientAsync(CancellationToken.None);
        }

        if (settings.CrashDumpsEnabled)
        {
            try
            {
                cVars.AddRange(CrashDumps.GetEnvironment(settings));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Warning(e, "Can't prepare the crash dump folder, launching without crash dumps");
            }
        }

        // Not a cvar: the client reads sawmill levels from its command line before the config is loaded.
        if (!string.IsNullOrWhiteSpace(settings.ClientLogLevel))
        {
            args.Add("--loglevel");
            args.Add($"root={settings.ClientLogLevel}");
        }

        if (settings.RenderDocEnabled && RenderDocInstaller.Supported)
        {
            try
            {
                await _renderDoc.EnsureInstalledAsync(CancellationToken.None);
                cVars.AddRange(_renderDoc.GetClientEnvironment());
                args.Add("--cvar");
                args.Add("display.renderdoc=true");
            }
            catch (Exception e)
            {
                Log.Error(e, "Can't set up RenderDoc, launching without it");
            }
        }
    }

    /// <summary>
    ///     Launch command for the log, without cvar values: they may be secrets.
    /// </summary>
    internal static string DescribeCommand(string fileName, IReadOnlyList<string> args)
    {
        var sb = new StringBuilder(fileName);
        for (var i = 0; i < args.Count; i++)
        {
            var arg = i > 0 && args[i - 1] == "--cvar" ? $"{args[i].Split('=', 2)[0]}=***" : args[i];
            _ = sb.Append(CultureInfo.InvariantCulture, $" [{i}] {arg}");
        }

        return sb.ToString();
    }

    internal static IEnumerable<(string Name, string Value)> ParseCVarOverrides(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            yield break;

        foreach (var entry in raw.Split([';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (entry.StartsWith('#'))
                continue;

            var pos = entry.IndexOf('=');
            if (pos <= 0)
            {
                // Logs end up in the diagnostics bundle, and the whole entry may be a secret here.
                Log.Warning("Ignoring malformed cvar override, expected name=value");
                continue;
            }

            var name = entry[..pos].Trim();
            var value = entry[(pos + 1)..].Trim();
            if (name.Length == 0 || name.Any(char.IsWhiteSpace))
            {
                Log.Warning("Ignoring cvar override with malformed name {Name}", name);
                continue;
            }

            yield return (name, value);
        }
    }

    private static Uri GetConnectAddress(ServerInfo info, Uri infoAddr)
    {
        if (string.IsNullOrEmpty(info.ConnectAddress))
        {
            // No connect address specified, use same address/port as base address.
            return new UriBuilder
            {
                Scheme = "udp",
                Host = infoAddr.Host,
                Port = infoAddr.Port
            }.Uri;
        }

        try
        {
            return new Uri(info.ConnectAddress);
        }
        catch (FormatException e)
        {
            Log.Error(e, "Failed to parse ConnectAddress");
            throw new ConnectException(ConnectionStatus.ConnectionFailed);
        }
    }

    private async Task<ContentLaunchInfo> RunUpdateAsync(ServerBuildInformation info, EngineLaunchTrust trust, CancellationToken cancel)
    {
        try
        {
            return await _updater.RunUpdateForLaunchAsync(info, trust, cancel);
        }
        catch (Exception e) when (e is not OperationCanceledException || NetworkTimeout.IsTimeout(e))
        {
            throw UpdateFailed(e);
        }
    }

    private static ConnectException UpdateFailed(Exception e) => e switch
    {
        _ when DataDirectoryAccess.IsAccessDenied(e) => new ConnectException(ConnectionStatus.AccessDenied, e),
        InsecureEngineException => new ConnectException(ConnectionStatus.InsecureEngine, e),
        NoEngineForPlatformException or NoModuleForPlatformException => new ConnectException(ConnectionStatus.UnsupportedPlatform, e),
        DownloadStalledException => new ConnectException(ConnectionStatus.DownloadStalled, e),
        _ when NetworkTimeout.IsTimeout(e) => new ConnectException(ConnectionStatus.DownloadStalled, e),
        _ => new ConnectException(ConnectionStatus.UpdateError, e),
    };

    private static ConnectionStatus GetFailureStatus(Exception e, ConnectionStatus fallback)
        => DataDirectoryAccess.IsAccessDenied(e) ? ConnectionStatus.AccessDenied : fallback;

    private async Task<ContentLaunchInfo> InstallContentBundleAsync(
        ZipArchive archive,
        byte[] zipHash,
        ContentBundleMetadata metadata,
        CancellationToken cancel)
    {
        try
        {
            return await _updater.InstallContentBundleForLaunchAsync(archive, zipHash, metadata, cancel);
        }
        catch (InvalidDataException e) when (e.Source == "System.IO.Compression")
        {
            // An entry's data is damaged (bad deflate stream or CRC), the central directory alone can't fix that.
            throw new ConnectException(ConnectionStatus.CorruptArchive, e);
        }
        catch (Exception e) when (e is not OperationCanceledException || NetworkTimeout.IsTimeout(e))
        {
            throw UpdateFailed(e);
        }
    }

    internal static async Task<ServerInfo?> FetchServerInfoAsync(HttpClient http, Uri address, TimeSpan timeout, CancellationToken cancel)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeoutSource.CancelAfter(timeout);

        try
        {
            return await ServerJson.GetAsync<ServerInfo>(http, address, timeoutSource.Token);
        }
        catch (OperationCanceledException e) when (!cancel.IsCancellationRequested)
        {
            throw new TimeoutException($"Server did not answer within {timeout}", e);
        }
    }

    internal async Task<(ServerInfo, Uri, Uri)> GetServerInfoAsync(string address, CancellationToken cancel)
    {
        if (!UriHelper.TryParseSs14Uri(address, out var parsedAddress))
        {
            Log.Error("Invalid URI in GetServerInfoAsync: {Uri}", address);
            throw new ConnectException(ConnectionStatus.ConnectionFailed);
        }

        // Fetch server connect info.
        var infoAddr = UriHelper.GetServerInfoAddress(parsedAddress);

        try
        {
            var info = await FetchServerInfoAsync(_http, infoAddr, _serverInfoTimeout, cancel) ?? throw new InvalidDataException();
            if (info.BuildInformation is { } buildInfo && (buildInfo.Acz || string.IsNullOrEmpty(buildInfo.DownloadUrl)))
            {
                var acz = info.BuildInformation.Acz;
                var apiAddress = UriHelper.GetServerApiAddress(parsedAddress);

                // Infer download URL to be self-hosted client address if not supplied
                // (The server may not know it's own address)
                info.BuildInformation.DownloadUrl = new Uri(apiAddress, "client.zip").ToString();

                if (acz)
                {
                    info.BuildInformation.ManifestUrl = new Uri(apiAddress, "manifest.txt").ToString();
                    info.BuildInformation.ManifestDownloadUrl = new Uri(apiAddress, "download").ToString();
                }
            }

            return (info, parsedAddress, infoAddr);
        }
        catch (Exception e) when (e is JsonException or HttpRequestException or InvalidDataException or TimeoutException)
        {
            throw new ConnectException(ConnectionStatus.ConnectionFailed, e);
        }
    }

    public InstalledEngineModule? GetInstalledModuleForEngineVersion(
        Version engineVersion,
        string moduleName)
        // Module versions are the minimum engine version they support,
        // so pick the newest installed one the engine is new enough for.
        => _settings.GetModules()
            .Where(m => m.Name == moduleName)
            .Select(m => (Module: m, Version: Version.TryParse(m.Version, out var v) ? v : null))
            .Where(m => m.Version != null && engineVersion >= m.Version)
            .OrderByDescending(m => m.Version)
            .FirstOrDefault()
            .Module;

    private async Task<Process?> LaunchClient(
        ContentLaunchInfo launchInfo,
        IEnumerable<string> extraArgs,
        List<(string, string)> env,
        bool compatMode,
        LaunchProfile? profile)
    {
        var settings = _settings.GetSettings();
        var engineVersion = launchInfo.ModuleInfo.Single(x => x.Module == "Robust").Version;
        var binPath = _engineManager.GetEnginePath(engineVersion);
        var sig = _engineManager.GetEngineSignature(engineVersion);
        var pubKey = await Task.Run(() => _engineManager.GetEnginePublicKeyPath(engineVersion));

        var startInfo = await GetLoaderStartInfo();

        // Usually means an antivirus removed it.
        if (!File.Exists(startInfo.FileName))
        {
            Log.Error("Game loader is missing: {Path}", startInfo.FileName);
            throw new ConnectException(ConnectionStatus.LauncherFilesMissing);
        }

        startInfo.ArgumentList.Add(binPath);
        startInfo.ArgumentList.Add(sig);
        startInfo.ArgumentList.Add(pubKey);

        foreach (var (k, v) in env)
        {
            startInfo.EnvironmentVariables[k] = v;
        }

        _proxy.ApplyTo(startInfo);

        EnvVar("SS14_LOADER_CONTENT_DB", settings.PathContentDb);
        EnvVar("SS14_LOADER_CONTENT_VERSION", launchInfo.Version.ToString());
        EnvVar("SS14_LOADER_OVERLAY_ZIP", launchInfo.OverlayZip);

        // Env vars for engine modules.
        {
            foreach (var (moduleName, moduleVersion) in launchInfo.ModuleInfo)
            {
                if (moduleName == "Robust")
                    continue;

                var modulePath = _engineManager.GetEngineModule(moduleName, moduleVersion);

                var envVar = $"ROBUST_MODULE_{moduleName.ToUpperInvariant().Replace('.', '_')}";
                EnvVar(envVar, modulePath);
            }
        }

        if (_settings.GetSettings().DisableSigning)
            EnvVar("SS14_DISABLE_SIGNING", "true");

        EnvVar("SS14_LAUNCHER_PATH", Environment.ProcessPath);

        // Performance tweaks
        EnvVar("DOTNET_TieredPGO", "1");
        EnvVar("DOTNET_ReadyToRun", settings.ClientReadyToRun ? "1" : "0");

        if (launchInfo.ServerGC)
            EnvVar("DOTNET_gcServer", "1");

        //ConfigureMultiWindow(launchInfo, startInfo); Needs to be implemented

        // DON'T ENABLE THIS THE LOADER USES THE LAUNCHER .NET VERSION ALWAYS SO ROLLFORWARD SHOULDN'T BE SPECIFIED.
        // DON'T KEEP FORGETTING THAT ABOVE LINE LIKE I DID.
        // EnvVar("DOTNET_ROLL_FORWARD", "Major");
        EnvVar("DOTNET_MULTILEVEL_LOOKUP", "0");

        // Input methods crash the client in SDL when X11 dead keys meet the Steam overlay.
        if (OperatingSystem.IsLinux())
            EnvVar("XMODIFIERS", "@im=none");

        startInfo.UseShellExecute = false;

        // ProcessStartInfo.ArgumentList is a Collection<string> which has no AddRange, so loop.
        foreach (var arg in extraArgs)
            startInfo.ArgumentList.Add(arg);

        Log.Debug("Launch command: {LaunchCommand}", DescribeCommand(startInfo.FileName, startInfo.ArgumentList));

        var logSession = await _clientLogs.BeginSessionAsync(new ClientLogContext(
            Target: launchInfo.OverlayZip ?? "content-db",
            EngineVersion: engineVersion));

        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;

        await Task.Run(GameDataExecuteBlock.Apply);

        Process? process;
        try
        {
            process = Process.Start(startInfo);
        }
        catch
        {
            await logSession.DisposeAsync();
            throw;
        }

        if (process == null)
        {
            await logSession.DisposeAsync();
            return null;
        }

        await logSession.WriteProcessStartedAsync(process.Id);
        Log.Debug("Setting up manual-pipe logging for new client with PID {pid}.", process.Id);
        PipeOutput(process, logSession, compatMode, profile);

        return process;

        void EnvVar(string envVar, string? value)
        {
            startInfo.EnvironmentVariables[envVar] = value;
            Log.Debug("Env: {EnvVar} = {Value}", envVar, value);
        }
    }

    /*
    private static void ConfigureMultiWindow(ContentLaunchInfo launchInfo, ProcessStartInfo startInfo)
    {
        // Implemented in private repo for Steam.
    }
    */

    private const string GlWindowFailureMarker = "Failed to create main game window";

    private async void PipeOutput(Process process, ClientLogSession session, bool compatMode, LaunchProfile? profile)
    {
        var glFailure = false;

        async Task DoPipe(StreamReader reader, Stream writer, ClientConsole.LineSplitter console)
        {
            var readStream = reader.BaseStream;
            var buf = new byte[4096];
            var carry = "";
            var writerFailed = false;
            while (true)
            {
                var read = await readStream.ReadAsync(buf);
                if (read == 0)
                {
                    Log.Debug("EOF, ending pipe logging for {pid}.", process.Id);
                    console.Flush();
                    return;
                }

                if (!writerFailed)
                {
                    try
                    {
                        await writer.WriteAsync(buf.AsMemory(0, read));
                    }
                    catch (Exception e)
                    {
                        writerFailed = true;
                        Log.Warning(e, "Failed to write client log for {pid}, continuing without file logging", process.Id);
                    }
                }

                console.Write(buf.AsSpan(0, read));

                if (compatMode || glFailure)
                    continue;

                var text = carry + Encoding.Latin1.GetString(buf, 0, read);
                if (text.Contains(GlWindowFailureMarker, StringComparison.Ordinal))
                    glFailure = true;

                carry = text[Math.Max(0, text.Length - GlWindowFailureMarker.Length)..];
            }
        }

        _console.AddLine($"=== Client started, PID {process.Id} ===", isError: false);

        try
        {
            await Task.WhenAll(
                DoPipe(process.StandardOutput, session.Stdout, _console.CreateSplitter(isError: false)),
                DoPipe(process.StandardError, session.Stderr, _console.CreateSplitter(isError: true)));
        }
        catch (Exception e)
        {
            Log.Warning(e, "Error while piping client output for {pid}", process.Id);
        }
        finally
        {
            int? exitCode = null;
            try
            {
                await process.WaitForExitAsync();
                exitCode = process.ExitCode;
            }
            catch (Exception e)
            {
                Log.Warning(e, "Failed to await client exit for {pid}", process.Id);
            }

            if (glFailure)
            {
                try
                {
                    ForceCompatMode(profile);
                }
                catch (Exception e)
                {
                    Log.Warning(e, "Failed to enable compatibility mode");
                }
            }

            var dumps = FindCrashDumps(process, exitCode);

            try
            {
                await session.WriteExitAsync(exitCode, dumps);
            }
            catch (Exception e)
            {
                Log.Warning(e, "Failed to write client log footer");
            }

            _console.AddLine($"=== Client exited, code {exitCode?.ToString() ?? "unknown"} ===", isError: exitCode is not 0);
            foreach (var dump in dumps)
                _console.AddLine($"Crash dump: {dump}", isError: true);

            if (dumps.Count == 0 && exitCode is not (null or 0) && _settings.GetSettings() is { DeveloperMode: true, CrashDumpsEnabled: true })
            {
                Log.Warning("Client exited with code {ExitCode} but no crash dump was written", exitCode);
                _console.AddLine("No crash dump was written. If the client crashed, the [createdump] lines above say why.", isError: true);
            }

            if (dumps.Count == 0 && OperatingSystem.IsLinux() && exitCode is > 128 and <= 192)
            {
                var signal = exitCode.Value - 128;
                if (signal is 9 or 15)
                {
                    var name = signal == 9 ? "SIGKILL" : "SIGTERM";
                    Log.Information("Client {Pid} was terminated by {SignalName}", process.Id, name);
                    _console.AddLine($"Client was terminated by {name}.", isError: false);
                }
                else if (CrashSignalName(signal) is { } name)
                {
                    Log.Warning("Client {Pid} was killed by signal {Signal} ({SignalName})", process.Id, signal, name);
                    _console.AddLine($"Client was killed by signal {signal} ({name}). Kernel core dump, if one was kept: coredumpctl info {process.Id}", isError: true);
                }
            }

            try
            {
                await session.DisposeAsync();
            }
            catch (Exception e)
            {
                Log.Warning(e, "Failed to close client log session for {pid}", process.Id);
            }
        }
    }

    private static string? CrashSignalName(int signal) => signal switch
    {
        4 => "SIGILL",
        5 => "SIGTRAP",
        6 => "SIGABRT",
        7 => "SIGBUS",
        8 => "SIGFPE",
        11 => "SIGSEGV",
        _ => null,
    };

    private List<string> FindCrashDumps(Process process, int? exitCode)
    {
        if (exitCode is null or 0 || _settings.GetSettings() is not { DeveloperMode: true, CrashDumpsEnabled: true })
            return [];

        try
        {
            var dumps = CrashDumps.FindForProcess(_settings.GetSettings(), process.Id).ToList();
            foreach (var dump in dumps)
                Log.Warning("Client crashed, dump written to {Dump}", dump);

            return dumps;
        }
        catch (Exception e)
        {
            Log.Warning(e, "Failed to look for client crash dumps");
            return [];
        }
    }

    private void ForceCompatMode(LaunchProfile? profile)
    {
        // Global switch wouldn't help while the profile turns the mode off.
        if (!OperatingSystem.IsMacOS() && profile != null && _profiles.Get(profile.Address) is { CompatMode: false } current)
        {
            Log.Warning("Client failed to create an OpenGL window, enabling compatibility mode in the launch profile of {Address}", current.Address);
            _profiles.Set(current with { CompatMode = true });
            return;
        }

        if (OperatingSystem.IsMacOS() || _settings.GetSettings().CompatMode)
            return;

        Log.Warning("Client failed to create an OpenGL window, enabling compatibility mode for the next launch");
        _settings.UpdateSettings(s => s with { CompatMode = true });
    }

    private static void PipeLogOutput(Process process)
    {
        Log.Debug("Piping output for process {pid} straight to logs", process.Id);

        async void DoPipe(TextReader reader)
        {
            try
            {
                while (true)
                {
                    var read = await reader.ReadLineAsync();

                    if (read == null)
                    {
                        Log.Debug("EOF, ending pipe logging for {pid}", process.Id);
                        return;
                    }

                    Log.Information("piped: {content}", read);
                }
            }
            catch (Exception e)
            {
                Log.Warning(e, "Error while piping client output for {pid}", process.Id);
            }
        }

        DoPipe(process.StandardError);
        DoPipe(process.StandardOutput);
    }

#pragma warning disable 162
    private async Task<ProcessStartInfo> GetLoaderStartInfo()
    {
        var settings = _settings.GetSettings();
        string basePath;

#if FULL_RELEASE
        const bool Release = true;
#else
        const bool Release = false;
#endif

        if (Release)
        {
            basePath = Path.Combine(settings.DirLauncherInstall, "loader");
        }
        else
        {
#if RELEASE
            const string BuildConfiguration = "Release";
#else
            const string BuildConfiguration = "Debug";
#endif
            basePath = Path.GetFullPath(Path.Combine(
                settings.DirLauncherInstall,
                "..", "..", "..", "..",
                "Robust.Loader", "bin", BuildConfiguration, "net10.0"));
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) || RuntimeInformation.IsOSPlatform(OSPlatform.FreeBSD))
        {
            return new ProcessStartInfo
            {
                FileName = Path.Combine(basePath, "Robust.Loader")
            };
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return new ProcessStartInfo
            {
                FileName = Path.Combine(basePath, "Robust.Loader.exe"),
            };
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            if (Release)
            {
                Log.Debug("Clearing quarantine on loader.");

                // Clear the quarantine attribute off the loader to avoid any funny business with failing to start it.
                // This seemed to ONLY BE A PROBLEM if the quarantined file in question
                // is inside a secured location like ~/Desktop is now on Catalina.
                // Fucking stupid since we can clearly just work around it like this...
                // Thank you, Blaisorblade on Ask Different
                // https://apple.stackexchange.com/questions/105155/denied-file-read-access-on-file-i-own-and-have-full-r-w-permissions-on
                await ClearQuarantineAsync(basePath);
            }

            return new ProcessStartInfo
            {
                FileName = Path.Combine(basePath, "Robust.Loader"),
            };
        }

        throw new NotSupportedException("Unsupported platform.");
    }
#pragma warning restore 162

    private static async Task ClearQuarantineAsync(string path)
    {
        try
        {
            var xattr = Process.Start(new ProcessStartInfo
            {
                FileName = "xattr",
                ArgumentList = { "-d", "-r", "com.apple.quarantine", path },
                RedirectStandardError = true,
                RedirectStandardOutput = true
            });

            if (xattr == null)
                return;

            PipeLogOutput(xattr);
            await xattr.WaitForExitAsync();

            if (xattr.ExitCode != 0)
                Log.Warning("xattr exited with code {ExitCode}, the loader may still be quarantined", xattr.ExitCode);
        }
        catch (Win32Exception e)
        {
            Log.Warning(e, "Can't run xattr to clear quarantine on the loader");
        }
    }

    private sealed class ConnectException : Exception
    {
        public ConnectionStatus Status { get; }

        public ConnectException(ConnectionStatus status) => Status = status;

        public ConnectException(ConnectionStatus status, Exception inner)
            : base($"Failed to connect: {status}", inner) => Status = status;

        public ConnectException() { }

        public ConnectException(string? message) : base(message) { }

        public ConnectException(string? message, Exception? innerException) : base(message, innerException) { }
    }
}

public sealed record ContentBundleMetadata(
    [property: JsonPropertyName("server_gc")]
    bool? ServerGC,
    [property: JsonPropertyName("engine_version")]
    string EngineVersion,
    [property: JsonPropertyName("base_build")]
    ContentBundleBaseBuild? BaseBuild
)
{
    public ServerBuildInformation GetBaseBuildInformation()
        => BaseBuild == null
            ? throw new InvalidOperationException("Metadata must have base build!")
            : new ServerBuildInformation
            {
                DownloadUrl = BaseBuild.DownloadUrl,
                ManifestUrl = BaseBuild.ManifestUrl,
                ManifestDownloadUrl = BaseBuild.ManifestDownloadUrl,
                EngineVersion = EngineVersion,
                Version = BaseBuild.Version,
                ForkId = BaseBuild.ForkId,
                Hash = BaseBuild.Hash,
                ManifestHash = BaseBuild.ManifestHash,
                Acz = false
            };
}

public sealed record ContentBundleBaseBuild(
    [property: JsonPropertyName("fork_id")] string ForkId,
    [property: JsonPropertyName("version")] string Version,
    // Old zip-download system.
    [property: JsonPropertyName("download_url")] string? DownloadUrl,
    [property: JsonPropertyName("hash")] string? Hash,
    // Newer manifest download system.
    [property: JsonPropertyName("manifest_download_url")] string? ManifestDownloadUrl,
    [property: JsonPropertyName("manifest_url")] string? ManifestUrl,
    [property: JsonPropertyName("manifest_hash")] string? ManifestHash
);
