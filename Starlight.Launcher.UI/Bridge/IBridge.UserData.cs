using Starlight.Launcher.UI.Models.Data;

namespace Starlight.Launcher.UI.Bridge;

public partial interface IBridge
{
    /// <summary>
    /// Writes settings, favorites and server notes to a file, without accounts and secrets.
    /// </summary>
    Task<bool> ExportUserDataAsync(string path);

    /// <summary>
    /// Compares the file with current data. Changes nothing.
    /// </summary>
    Task<UserDataImportPreview> PreviewUserDataImportAsync(string path);

    /// <summary>
    /// Replaces settings with the ones from the file, adds missing favorites and notes.
    /// Nothing changes if the file is invalid.
    /// </summary>
    /// <param name="path">File to import.</param>
    /// <param name="approval">
    /// Sections that are not approved keep their current values, and so does a list with a new CDN key
    /// or local server source that is not approved. Everything else is imported.
    /// </param>
    Task<UserDataImportResult> ImportUserDataAsync(string path, UserDataImportApproval approval);
}
