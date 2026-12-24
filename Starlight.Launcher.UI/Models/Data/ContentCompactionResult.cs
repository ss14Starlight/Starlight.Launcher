namespace Starlight.Launcher.UI.Models.Data;

public sealed record ContentCompactionResult(DataResetResult Status, long FreedBytes = 0, long RequiredBytes = 0);
