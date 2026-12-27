using System.Text;
using Starlight.Launcher.UI.Models.LocalServer;

namespace Starlight.Launcher.Services.LocalServer;

internal sealed class TomlDocument
{
    private readonly List<Node> _nodes = [];
    private string _newLine = "\n";

    public static TomlDocument Parse(string text)
    {
        var doc = new TomlDocument { _newLine = text.Contains("\r\n") ? "\r\n" : "\n" };
        var group = "";

        for (var pos = 0; pos < text.Length;)
        {
            var node = ParseNode(text, pos, group);
            doc._nodes.Add(node);
            group = node.Group;
            pos += node.Length;
        }

        return doc;
    }

    public void Set(string group, string name, ServerCVarType type, string value)
        => SetRaw(group, name, EncodeLiteral(type, value));

    /// <summary>
    /// Value of a string, null if it's missing or is something else.
    /// </summary>
    public string? GetString(string group, string name)
    {
        var raw = Find(group, name)?.Value;
        if (string.IsNullOrEmpty(raw) || raw[0] is not ('"' or '\'') || SkipString(raw, 0) != raw.Length)
            return null;

        var multiline = IsTripleQuote(raw, 0);
        var content = multiline ? raw[3..^3] : raw[1..^1];

        // Newline right after the opening delimiter is not a part of the value.
        if (multiline && content.StartsWith("\r\n", StringComparison.Ordinal))
            content = content[2..];
        else if (multiline && content.StartsWith('\n'))
            content = content[1..];

        if (raw[0] == '\'')
            return content;

        var sb = new StringBuilder();
        for (var i = 0; i < content.Length; i++)
        {
            if (content[i] == '\\' && i + 1 < content.Length)
                i++;

            _ = sb.Append(content[i]);
        }

        return sb.ToString();
    }

    /// <summary>
    /// Adds options missing in this document. Options of <paramref name="replacedGroup"/> are all taken from the other document.
    /// </summary>
    public bool UpdateFrom(TomlDocument other, string replacedGroup)
    {
        var changed = _nodes.RemoveAll(n =>
            n.Key is not null && n.Group == replacedGroup && other.Find(n.Group, n.Key) is null) > 0;

        foreach (var node in other._nodes)
        {
            if (node.Key is null || node.Group.Length == 0)
                continue;

            var current = Find(node.Group, node.Key);
            if (current is not null && (node.Group != replacedGroup || current.Value == node.Value))
                continue;

            SetRaw(node.Group, node.Key, node.Value);
            changed = true;
        }

        return changed;
    }

    public string Serialize()
    {
        var sb = new StringBuilder();
        foreach (var node in _nodes)
            _ = sb.Append(node.Prefix).Append(node.Value).Append(node.Suffix);

        return sb.ToString();
    }

    private Node? Find(string group, string key) => _nodes.FindLast(n => n.Key == key && n.Group == group);

    private void SetRaw(string group, string key, string rawLiteral)
    {
        if (Find(group, key) is { } existing)
        {
            existing.Value = rawLiteral;
            return;
        }

        var index = _nodes.FindLastIndex(n => n.Group == group && (n.Key is not null || n.IsHeader));
        if (index < 0)
        {
            if (_nodes.Count > 0)
            {
                EndLine(_nodes[^1]);
                _nodes.Add(new Node { Group = _nodes[^1].Group, Suffix = _newLine });
            }

            _nodes.Add(new Node { Group = group, IsHeader = true, Prefix = $"[{group}]", Suffix = _newLine });
            index = _nodes.Count - 1;
        }

        EndLine(_nodes[index]);
        _nodes.Insert(index + 1, new Node
        {
            Group = group,
            Key = key,
            Prefix = $"{key} = ",
            Value = rawLiteral,
            Suffix = _newLine
        });
    }

    private void EndLine(Node node)
    {
        if (!node.Suffix.EndsWith('\n'))
            node.Suffix += _newLine;
    }

    private static Node ParseNode(string text, int start, string group)
    {
        var lineEnd = FindLineEnd(text, start);
        var contentStart = SkipSpaces(text, start);

        if (contentStart < lineEnd && text[contentStart] == '[')
        {
            var headerEnd = FindValueEnd(text, contentStart);
            if (headerEnd <= lineEnd && text[headerEnd - 1] == ']')
            {
                return new Node
                {
                    Group = text[(contentStart + 1)..(headerEnd - 1)].Trim(),
                    IsHeader = true,
                    Prefix = text[start..headerEnd],
                    Suffix = TakeRestOfLine(text, headerEnd)
                };
            }
        }

        var eq = FindEquals(text, contentStart, lineEnd);
        if (eq < 0)
            return new Node { Group = group, Suffix = TakeRestOfLine(text, start) };

        var valueStart = SkipSpaces(text, eq + 1);
        var valueEnd = FindValueEnd(text, valueStart);
        return new Node
        {
            Group = group,
            Key = text[contentStart..eq].Trim(),
            Prefix = text[start..valueStart],
            Value = text[valueStart..valueEnd],
            Suffix = TakeRestOfLine(text, valueEnd)
        };
    }

    private static int FindEquals(string text, int start, int lineEnd)
    {
        for (var i = start; i < lineEnd;)
        {
            switch (text[i])
            {
                case '=':
                    return i;
                case '#':
                    return -1;
                case '"' or '\'':
                    i = SkipString(text, i);
                    if (i < 0)
                        return -1;

                    break;
                default:
                    i++;
                    break;
            }
        }

        return -1;
    }

    private static int FindValueEnd(string text, int start)
    {
        var depth = 0;
        var end = start;

        for (var i = start; i < text.Length;)
        {
            var c = text[i];
            if (depth <= 0 && c is '\n' or '#')
                return end;

            if (c == '#')
            {
                i = FindLineEnd(text, i);
                continue;
            }

            if (c is '"' or '\'')
            {
                i = SkipString(text, i);
                if (i < 0)
                    return FindTrimmedLineEnd(text, start);

                end = i;
                continue;
            }

            if (c is '[' or '{')
                depth++;
            else if (c is ']' or '}')
                depth--;

            i++;
            if (!char.IsWhiteSpace(c))
                end = i;
        }

        return depth > 0 ? FindTrimmedLineEnd(text, start) : end;
    }

    // An unclosed value must not swallow the rest of the file.
    private static int FindTrimmedLineEnd(string text, int start)
        => start + text[start..FindLineEnd(text, start)].TrimEnd().Length;

    /// <summary>
    /// Position after the string starting at <paramref name="start"/>, -1 if it's not closed.
    /// </summary>
    private static int SkipString(string text, int start)
    {
        var quote = text[start];
        var multiline = IsTripleQuote(text, start);

        for (var i = start + (multiline ? 3 : 1); i < text.Length; i++)
        {
            if (!multiline && text[i] == '\n')
                return -1;

            if (quote == '"' && text[i] == '\\')
            {
                i++;
                continue;
            }

            if (text[i] != quote)
                continue;

            if (!multiline)
                return i + 1;

            if (!IsTripleQuote(text, i))
                continue;

            // Up to two quotes are allowed right before the closing delimiter.
            var end = i + 3;
            while (end < text.Length && end < i + 5 && text[end] == quote)
                end++;

            return end;
        }

        return -1;
    }

    private static bool IsTripleQuote(string text, int pos)
        => pos + 2 < text.Length && text[pos + 1] == text[pos] && text[pos + 2] == text[pos];

    private static int SkipSpaces(string text, int pos)
    {
        while (pos < text.Length && text[pos] is ' ' or '\t')
            pos++;

        return pos;
    }

    private static int FindLineEnd(string text, int start)
    {
        var end = text.IndexOf('\n', start);
        return end < 0 ? text.Length : end;
    }

    private static string TakeRestOfLine(string text, int start)
        => text[start..Math.Min(FindLineEnd(text, start) + 1, text.Length)];

    private static string EncodeLiteral(ServerCVarType type, string value) => type switch
    {
        ServerCVarType.String => $"\"{value.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"",
        ServerCVarType.Bool => string.Equals(value, "true", StringComparison.OrdinalIgnoreCase) ? "true" : "false",
        _ => value
    };

    /// <summary>
    /// Group header, option (which can take several lines) or any other line.
    /// </summary>
    private sealed class Node
    {
        public required string Group { get; init; }
        public bool IsHeader { get; init; }
        public string? Key { get; init; }
        public string Prefix { get; init; } = "";
        public string Value { get; set; } = "";
        public string Suffix { get; set; } = "";

        public int Length => Prefix.Length + Value.Length + Suffix.Length;
    }
}
