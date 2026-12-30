using Serilog;
using Starlight.Launcher.UI.Models.LocalServer;

namespace Starlight.Launcher.Services.LocalServer;

public sealed partial class LocalServerManager
{
    private async Task BackUpBeforeUpdateAsync(ServerLaunch launch, CancellationToken cancel)
    {
        var settings = _settings.GetSettings();
        if (settings.LocalServerBackupBeforeUpdate)
        {
            try
            {
                if (await Task.Run(() => launch.Storage.NeedsBackup(launch.Source, launch.BuildHash), cancel))
                {
                    SetState(new LocalServerState(LocalServerPhase.BackingUp, launch.SourceName, launch.BuildHash, launch.BuildTime));

                    var path = await Task.Run(
                        () => launch.Storage.CreateBackupAsync(launch.Source, DateTime.UtcNow, settings.LocalServerBackupsToKeep, cancel),
                        cancel);

                    Log.Information("Backed up local server data to {Path}", path);
                    AppendLine($"[Starlight.Launcher] Server data backed up to {path}.", isError: false);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                throw new LocalServerBackupFailedException(e);
            }
        }

        launch.Storage.SetLastBuild(launch.Source, launch.BuildHash);
    }
}
