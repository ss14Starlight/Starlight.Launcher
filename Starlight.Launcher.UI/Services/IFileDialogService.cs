using Starlight.Launcher.UI.Models.Helpers;

namespace Starlight.Launcher.UI.Services;

public interface IFileDialogService
{
    Task<IFileResult?> PickFileAsync(string filter = "Content bundles / replays\0*.zip;*.rt\0All Files\0*.*\0\0", CancellationToken cancel = default);

    /// <summary>
    /// Asks where to save a file, the file itself is not written.
    /// </summary>
    Task<IFileResult?> PickSaveFileAsync(string suggestedName, string filter, CancellationToken cancel = default);

    Task<IFileResult?> PickFolderAsync(CancellationToken cancel = default);
}
