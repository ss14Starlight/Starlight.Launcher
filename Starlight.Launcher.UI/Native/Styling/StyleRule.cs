using Avalonia;
using Avalonia.Styling;

namespace Starlight.Launcher.UI.Native.Styling;

/// <summary>An element styles are applied to.</summary>
internal interface IStyledNode
{
    Avalonia.Controls.Control Control { get; }

    IStyledNode? StyleParent { get; }

    IEnumerable<IStyledNode> StyleChildren { get; }

    /// <summary>Setters from the "style" attribute, they win over the style sheets.</summary>
    IReadOnlyList<KeyValuePair<AvaloniaProperty, object?>> InlineStyle { get; }

    AppliedStyle Applied { get; }
}

/// <summary>What the engine has set on a control, needed to take it back.</summary>
internal sealed class AppliedStyle
{
    public Dictionary<AvaloniaProperty, object?> Values { get; set; } = [];

    public Dictionary<AvaloniaProperty, IDisposable> Bindings { get; } = [];

    public CancellationTokenSource? Animation { get; set; }
}

/// <summary>One "Style" of a style sheet with its selector parsed into class names.</summary>
internal sealed class StyleRule
{
    /// <summary>Names that all have to be in the classes of one element, "!name" must be absent.</summary>
    private sealed record Compound(string[] Present, string[] Absent, bool DirectParent);

    // From the element itself up to the furthest ancestor.
    private readonly List<Compound> _compounds = [];

    public IReadOnlyList<KeyValuePair<AvaloniaProperty, object?>> Setters { get; }

    public long Weight { get; }

    public string Key => _compounds[0].Present.FirstOrDefault(p => p[0] != ':') ?? "";

    public IEnumerable<string> AncestorNames => _compounds.Skip(1).SelectMany(c => c.Present.Concat(c.Absent));

    public StyleRule(string selector, IEnumerable<Setter> setters, int layer, int order)
    {
        // Avalonia prints ":is(Control).a:pointerover > :is(Control).b".
        var direct = false;
        var names = 0;
        foreach (var part in selector.Split(' ', StringSplitOptions.RemoveEmptyEntries).Reverse())
        {
            if (part == ">")
            {
                direct = true;
                continue;
            }

            if (_compounds.Count > 0)
                _compounds[^1] = _compounds[^1] with { DirectParent = direct };

            direct = false;

            var compound = ParseCompound(part);
            names += compound.Present.Length + compound.Absent.Length;
            _compounds.Add(compound);
        }

        Weight = (layer * 1_000_000_000L) + (names * 100_000) + order;
        Setters = [.. setters.Select(s => new KeyValuePair<AvaloniaProperty, object?>(s.Property!, s.Value))];
    }

    private static Compound ParseCompound(string text)
    {
        List<string> present = [], absent = [];
        for (var i = 0; i < text.Length;)
        {
            if (text.AsSpan(i).StartsWith(":not("))
            {
                var close = text.IndexOf(')', i);
                absent.Add(Name(text[(i + 5)..close]));
                i = close + 1;
                continue;
            }

            if (text.AsSpan(i).StartsWith(":is("))
            {
                i = text.IndexOf(')', i) + 1;
                continue;
            }

            var end = text.IndexOfAny(['.', ':'], i + 1);
            if (end < 0)
                end = text.Length;

            if (text[i] is '.' or ':')
                present.Add(Name(text[i..end]));

            i = end;
        }

        return new Compound([.. present], [.. absent], false);
    }

    private static string Name(string token) => token[0] == '.' ? token[1..] : token;

    public bool Matches(IStyledNode node) => Matches(node, 0);

    /// <summary>Whether the rule could start or stop matching something inside of the node after its names have changed.</summary>
    public bool ReachesInto(IStyledNode node, IReadOnlyCollection<string> changed)
    {
        var classes = node.Control.Classes;
        for (var i = 1; i < _compounds.Count; i++)
        {
            var (present, absent, _) = _compounds[i];
            if ((present.Any(changed.Contains) || absent.Any(changed.Contains))
                && present.All(n => classes.Contains(n) || changed.Contains(n))
                && absent.All(n => !classes.Contains(n) || changed.Contains(n)))
            {
                return true;
            }
        }

        return false;
    }

    private bool Matches(IStyledNode node, int index)
    {
        var compound = _compounds[index];
        var classes = node.Control.Classes;
        foreach (var name in compound.Present)
        {
            if (!classes.Contains(name))
                return false;
        }

        foreach (var name in compound.Absent)
        {
            if (classes.Contains(name))
                return false;
        }

        if (index == _compounds.Count - 1)
            return true;

        for (var parent = node.StyleParent; parent is not null; parent = parent.StyleParent)
        {
            if (Matches(parent, index + 1))
                return true;

            if (compound.DirectParent)
                return false;
        }

        return false;
    }
}
