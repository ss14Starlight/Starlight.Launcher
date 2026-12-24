using Microsoft.AspNetCore.Components;

namespace Starlight.Launcher.UI.Components.Atoms.Settings;

/// <summary>
/// Line by line difference between two values of a setting.
/// </summary>
public partial class SettingDiff
{
    private const long MaxComparedPairs = 4_000_000;

    [Parameter, EditorRequired] public string From { get; set; } = "";
    [Parameter, EditorRequired] public string To { get; set; } = "";
    [Parameter, EditorRequired] public string FromLabel { get; set; } = "";
    [Parameter, EditorRequired] public string ToLabel { get; set; } = "";

    private enum DiffKind
    {
        Same,
        Removed,
        Added,
    }

    private sealed record DiffLine(DiffKind Kind, string Text);

    private List<DiffLine> _lines = [];
    private (string From, string To)? _compared;

    protected override void OnParametersSet()
    {
        if (_compared == (From, To))
            return;

        _compared = (From, To);
        _lines = LineDiff(From, To);
    }

    private static List<DiffLine> LineDiff(string from, string to)
    {
        var a = from.ReplaceLineEndings("\n").Split('\n');
        var b = to.ReplaceLineEndings("\n").Split('\n');

        if ((long)a.Length * b.Length > MaxComparedPairs)
            return [.. a.Select(l => new DiffLine(DiffKind.Removed, l)), .. b.Select(l => new DiffLine(DiffKind.Added, l))];

        var lcs = new int[a.Length + 1, b.Length + 1];
        for (var i = a.Length - 1; i >= 0; i--)
        {
            for (var j = b.Length - 1; j >= 0; j--)
                lcs[i, j] = a[i] == b[j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
        }

        var result = new List<DiffLine>(a.Length + b.Length);
        int x = 0, y = 0;
        while (x < a.Length && y < b.Length)
        {
            if (a[x] == b[y])
            {
                result.Add(new(DiffKind.Same, a[x++]));
                y++;
            }
            else if (lcs[x + 1, y] >= lcs[x, y + 1])
            {
                result.Add(new(DiffKind.Removed, a[x++]));
            }
            else
            {
                result.Add(new(DiffKind.Added, b[y++]));
            }
        }

        while (x < a.Length)
            result.Add(new(DiffKind.Removed, a[x++]));

        while (y < b.Length)
            result.Add(new(DiffKind.Added, b[y++]));

        return result;
    }
}
