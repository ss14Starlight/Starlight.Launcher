using System.Net;

namespace Starlight.Launcher.UI.Native.Rendering;

/// <summary>Turns the static markup Razor and Markdown produce into nodes. Expects well formed input.</summary>
internal static class MarkupParser
{
    private static readonly HashSet<string> _void = ["br", "hr", "img", "input"];

    public static void Parse(string markup, ContainerNode root, NativeHost host)
    {
        var stack = new Stack<ContainerNode>([root]);
        for (var i = 0; i < markup.Length;)
        {
            if (markup[i] != '<')
            {
                var next = markup.IndexOf('<', i);
                if (next < 0)
                    next = markup.Length;

                Append(stack.Peek(), new TextFrame(WebUtility.HtmlDecode(markup[i..next])));
                i = next;
                continue;
            }

            if (markup.AsSpan(i).StartsWith("<!--"))
            {
                var end = markup.IndexOf("-->", i, StringComparison.Ordinal);
                i = end < 0 ? markup.Length : end + 3;
                continue;
            }

            if (markup.AsSpan(i).StartsWith("</"))
            {
                var close = markup.IndexOf('>', i);
                if (stack.Count > 1)
                    _ = stack.Pop();

                i = close < 0 ? markup.Length : close + 1;
                continue;
            }

            i = ParseTag(markup, i + 1, host, out var element, out var closed);
            Append(stack.Peek(), element);
            if (element.Tag == "li")
                AppendMarker(element, stack.Peek() as ElementNode, host);

            if (!closed)
                stack.Push(element);
        }
    }

    private static void Append(ContainerNode parent, Node child) => parent.Insert(parent.Children.Count, child);

    private static void AppendMarker(ElementNode item, ElementNode? list, NativeHost host)
    {
        var number = list?.Children.Count(c => c is ElementNode { Tag: "li" });
        var marker = new ElementNode(host, "span");
        marker.SetAttribute("class", "sl-list-marker");
        Append(marker, new TextFrame(list?.Tag == "ol" ? $"{number}." : "\u2022"));
        Append(item, marker);
    }

    private static int ParseTag(string markup, int i, NativeHost host, out ElementNode element, out bool closed)
    {
        var start = i;
        while (i < markup.Length && (char.IsAsciiLetterOrDigit(markup[i]) || markup[i] == '-'))
            i++;

        element = new ElementNode(host, markup[start..i]);
        closed = _void.Contains(element.Tag);

        while (i < markup.Length)
        {
            if (markup[i] == '>')
                return i + 1;

            if (markup[i] == '/')
            {
                closed = true;
                i++;
                continue;
            }

            if (char.IsWhiteSpace(markup[i]))
            {
                i++;
                continue;
            }

            var nameStart = i;
            while (i < markup.Length && markup[i] is not ('=' or '>' or '/') && !char.IsWhiteSpace(markup[i]))
                i++;

            var name = markup[nameStart..i];
            var value = "";

            if (i < markup.Length && markup[i] == '=')
            {
                i++;
                var quote = markup[i] is '"' or '\'' ? markup[i++] : ' ';
                var end = quote == ' ' ? markup.IndexOfAny([' ', '>'], i) : markup.IndexOf(quote, i);
                if (end < 0)
                    end = markup.Length;

                value = WebUtility.HtmlDecode(markup[i..end]);
                i = quote == ' ' ? end : Math.Min(end + 1, markup.Length);
            }

            element.SetAttribute(name, value);
        }

        return i;
    }
}
