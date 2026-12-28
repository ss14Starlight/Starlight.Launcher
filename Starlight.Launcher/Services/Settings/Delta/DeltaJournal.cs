using System.Text.Json;

namespace Starlight.Launcher.Services.Settings.Delta;

internal sealed record DeltaJournal(IReadOnlyList<string> Changed, IReadOnlyList<string> Removed)
{
    public byte[] Serialize() => JsonSerializer.SerializeToUtf8Bytes(this);

    public static DeltaJournal Parse(ReadOnlySpan<byte> json)
    {
        DeltaJournal? journal;
        try
        {
            journal = JsonSerializer.Deserialize<DeltaJournal>(json);
        }
        catch (JsonException e)
        {
            throw new InvalidDataException("Malformed delta journal.", e);
        }

        return journal is { Changed: not null, Removed: not null } && journal.Changed.Concat(journal.Removed).All(DeltaManifest.IsSafePath)
            ? journal
            : throw new InvalidDataException("Bad path in the delta journal.");
    }
}
