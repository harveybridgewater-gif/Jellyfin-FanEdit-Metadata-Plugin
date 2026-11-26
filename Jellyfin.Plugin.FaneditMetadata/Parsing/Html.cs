using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;

namespace Jellyfin.Plugin.FaneditMetadata.Parsing;

/// <summary>
/// A small, forgiving HTML reader. It builds a tree that is good enough for pulling
/// fields out of server-rendered pages: it never throws on bad markup, closes unclosed
/// tags sensibly and treats script/style contents as raw text.
/// </summary>
public abstract class HtmlNode
{
    public HtmlElement? Parent { get; internal set; }
}

public sealed class HtmlText : HtmlNode
{
    public HtmlText(string text) => Text = text;

    /// <summary>Gets the decoded text.</summary>
    public string Text { get; }
}

public sealed class HtmlElement : HtmlNode
{
    private static readonly char[] ClassSeparators = { ' ', '\t', '\n', '\r', '\f' };

    public HtmlElement(string tag) => Tag = tag;

    public string Tag { get; }

    public Dictionary<string, string> Attributes { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<HtmlNode> Children { get; } = new();

    public string? Attr(string name) => Attributes.TryGetValue(name, out var v) ? v : null;

    public string Id => Attr("id") ?? string.Empty;

    public bool HasClass(string cls)
    {
        var value = Attr("class");
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        foreach (var token in value.Split(ClassSeparators, StringSplitOptions.RemoveEmptyEntries))
        {
            if (string.Equals(token, cls, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public IEnumerable<string> Classes =>
        (Attr("class") ?? string.Empty).Split(ClassSeparators, StringSplitOptions.RemoveEmptyEntries);

    public IEnumerable<HtmlElement> ChildElements => Children.OfType<HtmlElement>();

    public IEnumerable<HtmlElement> Descendants()
    {
        var stack = new Stack<HtmlElement>();
        for (var i = Children.Count - 1; i >= 0; i--)
        {
            if (Children[i] is HtmlElement e)
            {
                stack.Push(e);
            }
        }

        while (stack.Count > 0)
        {
            var e = stack.Pop();
            yield return e;
            for (var i = e.Children.Count - 1; i >= 0; i--)
            {
                if (e.Children[i] is HtmlElement c)
                {
                    stack.Push(c);
                }
            }
        }
    }

    public IEnumerable<HtmlElement> ByTag(string tag) =>
        Descendants().Where(e => string.Equals(e.Tag, tag, StringComparison.OrdinalIgnoreCase));

    public IEnumerable<HtmlElement> ByClass(string cls) => Descendants().Where(e => e.HasClass(cls));

    public HtmlElement? FirstByClass(string cls) => ByClass(cls).FirstOrDefault();

    public HtmlElement? FirstById(string id) => Descendants().FirstOrDefault(e => e.Id == id);

    public bool HasAncestorWithClass(string cls)
    {
        for (var p = Parent; p is not null; p = p.Parent)
        {
            if (p.HasClass(cls))
            {
                return true;
            }
        }

        return false;
    }

    public bool HasAncestorWithId(string id)
    {
        for (var p = Parent; p is not null; p = p.Parent)
        {
            if (p.Id == id)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets the readable text of the element. Line breaks from &lt;br&gt;, block elements and
    /// newlines in the source are kept (both sites use pre-wrap text), runs of spaces are
    /// collapsed, every line is trimmed and blank lines are limited to one in a row.
    /// </summary>
    public string Text()
    {
        var sb = new StringBuilder();
        AppendText(this, sb);
        return HtmlTextUtil.Tidy(sb.ToString());
    }

    /// <summary>Gets the text on one line, with all whitespace collapsed.</summary>
    public string InlineText() => HtmlTextUtil.Collapse(Text());

    private static void AppendText(HtmlElement element, StringBuilder sb)
    {
        HtmlNode? previous = null;
        foreach (var child in element.Children)
        {
            var afterBreak = previous is HtmlElement { Tag: "br" };
            previous = child;
            switch (child)
            {
                case HtmlText t:
                    // "<br>" then a source newline is one line break, not two.
                    var s = t.Text;
                    if (afterBreak)
                    {
                        if (s.StartsWith("\r\n", StringComparison.Ordinal))
                        {
                            s = s[2..];
                        }
                        else if (s.StartsWith('\n'))
                        {
                            s = s[1..];
                        }
                    }

                    sb.Append(s);
                    break;
                case HtmlElement e when e.Tag is "script" or "style" or "noscript" or "template":
                    break;
                case HtmlElement e when e.Tag == "br":
                    sb.Append('\n');
                    break;
                case HtmlElement e:
                    var block = HtmlParser.IsBlock(e.Tag);
                    if (block)
                    {
                        sb.Append('\n');
                    }

                    AppendText(e, sb);
                    if (block)
                    {
                        sb.Append('\n');
                    }

                    break;
            }
        }
    }
}

public static class HtmlTextUtil
{
    public static string Tidy(string raw)
    {
        var lines = raw.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var sb = new StringBuilder();
        var blank = 0;
        foreach (var line in lines)
        {
            var clean = Collapse(line);
            if (clean.Length == 0)
            {
                blank++;
                continue;
            }

            if (sb.Length > 0)
            {
                sb.Append(blank > 0 ? "\n\n" : "\n");
            }

            sb.Append(clean);
            blank = 0;
        }

        return sb.ToString();
    }

    public static string Collapse(string s)
    {
        var sb = new StringBuilder(s.Length);
        var space = false;
        foreach (var ch in s)
        {
            if (char.IsWhiteSpace(ch) || ch == ' ')
            {
                space = sb.Length > 0;
                continue;
            }

            if (space)
            {
                sb.Append(' ');
                space = false;
            }

            sb.Append(ch);
        }

        return sb.ToString();
    }
}

public static class HtmlParser
{
    private static readonly HashSet<string> VoidTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr",
    };

    private static readonly HashSet<string> RawTextTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "style", "textarea", "title", "noscript", "xmp",
    };

    private static readonly HashSet<string> BlockTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "address", "article", "aside", "blockquote", "dd", "div", "dl", "dt", "fieldset", "figcaption", "figure",
        "footer", "form", "h1", "h2", "h3", "h4", "h5", "h6", "header", "hr", "li", "main", "nav", "ol", "p",
        "pre", "section", "table", "tbody", "thead", "tfoot", "tr", "td", "th", "ul",
    };

    // A start tag of the key closes an open element of any listed tag (nearest first),
    // as long as no element from the "stop" set lies between them.
    private static readonly Dictionary<string, string[]> ImpliedClose = new(StringComparer.OrdinalIgnoreCase)
    {
        ["li"] = new[] { "li" },
        ["option"] = new[] { "option" },
        ["dt"] = new[] { "dt", "dd" },
        ["dd"] = new[] { "dt", "dd" },
        ["tr"] = new[] { "tr", "td", "th" },
        ["td"] = new[] { "td", "th" },
        ["th"] = new[] { "td", "th" },
    };

    private static readonly HashSet<string> ScopeStops = new(StringComparer.OrdinalIgnoreCase)
    {
        "ul", "ol", "table", "select", "dl", "div",
    };

    internal static bool IsBlock(string tag) => BlockTags.Contains(tag);

    public static HtmlElement Parse(string html)
    {
        var root = new HtmlElement("#document");
        var stack = new List<HtmlElement> { root };
        var pos = 0;
        var len = html.Length;
        var text = new StringBuilder();

        void FlushText()
        {
            if (text.Length == 0)
            {
                return;
            }

            var current = stack[^1];
            var node = new HtmlText(WebUtility.HtmlDecode(text.ToString())) { Parent = current };
            current.Children.Add(node);
            text.Clear();
        }

        while (pos < len)
        {
            var c = html[pos];
            if (c != '<' || pos + 1 >= len)
            {
                text.Append(c);
                pos++;
                continue;
            }

            var next = html[pos + 1];
            if (next == '!')
            {
                FlushText();
                if (string.CompareOrdinal(html, pos, "<!--", 0, 4) == 0)
                {
                    var end = html.IndexOf("-->", pos + 4, StringComparison.Ordinal);
                    pos = end < 0 ? len : end + 3;
                }
                else
                {
                    var end = html.IndexOf('>', pos + 2);
                    pos = end < 0 ? len : end + 1;
                }

                continue;
            }

            if (next == '/')
            {
                var nameStart = pos + 2;
                var nameEnd = nameStart;
                while (nameEnd < len && IsNameChar(html[nameEnd]))
                {
                    nameEnd++;
                }

                if (nameEnd == nameStart)
                {
                    text.Append(c);
                    pos++;
                    continue;
                }

                FlushText();
                var name = html.Substring(nameStart, nameEnd - nameStart).ToLowerInvariant();
                var close = html.IndexOf('>', nameEnd);
                pos = close < 0 ? len : close + 1;
                CloseTag(stack, name);
                continue;
            }

            if (!char.IsLetter(next))
            {
                text.Append(c);
                pos++;
                continue;
            }

            FlushText();
            pos = ReadStartTag(html, pos + 1, out var element, out var selfClosing);
            OpenImplied(stack, element.Tag);
            element.Parent = stack[^1];
            stack[^1].Children.Add(element);

            if (VoidTags.Contains(element.Tag) || selfClosing)
            {
                continue;
            }

            if (RawTextTags.Contains(element.Tag))
            {
                var endTag = "</" + element.Tag;
                var end = html.IndexOf(endTag, pos, StringComparison.OrdinalIgnoreCase);
                var body = end < 0 ? html[pos..] : html[pos..end];
                if (body.Length > 0)
                {
                    var decoded = element.Tag is "title" or "textarea" ? WebUtility.HtmlDecode(body) : body;
                    element.Children.Add(new HtmlText(decoded) { Parent = element });
                }

                if (end < 0)
                {
                    pos = len;
                }
                else
                {
                    var close = html.IndexOf('>', end);
                    pos = close < 0 ? len : close + 1;
                }

                continue;
            }

            stack.Add(element);
        }

        FlushText();
        return root;
    }

    private static bool IsNameChar(char ch) => char.IsLetterOrDigit(ch) || ch is '-' or ':' or '_';

    private static void OpenImplied(List<HtmlElement> stack, string tag)
    {
        if (string.Equals(tag, "p", StringComparison.OrdinalIgnoreCase) || BlockTags.Contains(tag))
        {
            // A block start closes an open <p>.
            for (var i = stack.Count - 1; i > 0; i--)
            {
                var t = stack[i].Tag;
                if (t == "p")
                {
                    stack.RemoveRange(i, stack.Count - i);
                    break;
                }

                if (ScopeStops.Contains(t) || t is "td" or "th" or "li")
                {
                    break;
                }
            }
        }

        if (!ImpliedClose.TryGetValue(tag, out var closes))
        {
            return;
        }

        for (var i = stack.Count - 1; i > 0; i--)
        {
            var t = stack[i].Tag;
            if (Array.IndexOf(closes, t) >= 0)
            {
                stack.RemoveRange(i, stack.Count - i);
                return;
            }

            if (ScopeStops.Contains(t))
            {
                return;
            }
        }
    }

    private static void CloseTag(List<HtmlElement> stack, string name)
    {
        for (var i = stack.Count - 1; i > 0; i--)
        {
            if (stack[i].Tag == name)
            {
                stack.RemoveRange(i, stack.Count - i);
                return;
            }
        }

        // No matching open element: ignore the stray end tag.
    }

    private static int ReadStartTag(string html, int pos, out HtmlElement element, out bool selfClosing)
    {
        var len = html.Length;
        var nameStart = pos;
        while (pos < len && IsNameChar(html[pos]))
        {
            pos++;
        }

        element = new HtmlElement(html.Substring(nameStart, pos - nameStart).ToLowerInvariant());
        selfClosing = false;

        while (pos < len)
        {
            while (pos < len && char.IsWhiteSpace(html[pos]))
            {
                pos++;
            }

            if (pos >= len)
            {
                break;
            }

            var ch = html[pos];
            if (ch == '>')
            {
                return pos + 1;
            }

            if (ch == '/')
            {
                pos++;
                if (pos < len && html[pos] == '>')
                {
                    selfClosing = true;
                    return pos + 1;
                }

                continue;
            }

            var attrStart = pos;
            while (pos < len && !char.IsWhiteSpace(html[pos]) && html[pos] != '=' && html[pos] != '>' &&
                   !(html[pos] == '/' && pos + 1 < len && html[pos + 1] == '>'))
            {
                pos++;
            }

            var attrName = html.Substring(attrStart, pos - attrStart);
            if (attrName.Length == 0)
            {
                pos++;
                continue;
            }

            while (pos < len && char.IsWhiteSpace(html[pos]))
            {
                pos++;
            }

            var value = string.Empty;
            if (pos < len && html[pos] == '=')
            {
                pos++;
                while (pos < len && char.IsWhiteSpace(html[pos]))
                {
                    pos++;
                }

                if (pos < len && (html[pos] == '"' || html[pos] == '\''))
                {
                    var quote = html[pos];
                    var end = html.IndexOf(quote, pos + 1);
                    if (end < 0)
                    {
                        end = len;
                    }

                    value = html.Substring(pos + 1, end - pos - 1);
                    pos = Math.Min(len, end + 1);
                }
                else
                {
                    var vStart = pos;
                    while (pos < len && !char.IsWhiteSpace(html[pos]) && html[pos] != '>')
                    {
                        pos++;
                    }

                    value = html.Substring(vStart, pos - vStart);
                }
            }

            element.Attributes.TryAdd(attrName, WebUtility.HtmlDecode(value));
        }

        return len;
    }
}
