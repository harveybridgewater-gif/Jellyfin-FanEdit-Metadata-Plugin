using System;
using System.Collections.Generic;
using System.Linq;

namespace Jellyfin.Plugin.FaneditMetadata.Parsing;

/// <summary>One "&lt;b&gt;Label:&lt;/b&gt; value&lt;br&gt;" pair.</summary>
public sealed class LabeledField
{
    public LabeledField(string label, string value, IReadOnlyList<string> linkTexts)
    {
        Label = label;
        Value = value;
        LinkTexts = linkTexts;
    }

    public string Label { get; }

    public string Value { get; }

    /// <summary>Gets the texts of the links in the value, which is how list values are written.</summary>
    public IReadOnlyList<string> LinkTexts { get; }
}

/// <summary>
/// Reads pages that write fields as a bold label followed by the value up to the next
/// line break, as MoviesRemastered does on detail pages and in search results.
/// </summary>
public static class LabeledFields
{
    public static Dictionary<string, LabeledField> Read(HtmlElement scope)
    {
        var fields = new Dictionary<string, LabeledField>(StringComparer.OrdinalIgnoreCase);
        foreach (var b in scope.ByTag("b"))
        {
            var raw = b.InlineText();
            if (!raw.EndsWith(':') || raw.Length < 2 || b.Parent is null)
            {
                continue;
            }

            var label = raw.TrimEnd(':').Trim();
            if (fields.ContainsKey(label))
            {
                continue;
            }

            var siblings = b.Parent.Children;
            var start = siblings.IndexOf(b) + 1;
            var parts = new List<string>();
            var links = new List<string>();
            for (var i = start; i < siblings.Count; i++)
            {
                var node = siblings[i];
                if (node is HtmlElement e)
                {
                    if (e.Tag is "br" or "b" or "hr" or "div" or "h1" or "h2" or "h3" or "p" or "table")
                    {
                        break;
                    }

                    var t = e.InlineText();
                    if (t.Length > 0)
                    {
                        parts.Add(t);
                        if (e.Tag == "a")
                        {
                            links.Add(t);
                        }

                        links.AddRange(e.ByTag("a").Select(a => a.InlineText()).Where(x => x.Length > 0));
                    }
                }
                else if (node is HtmlText text)
                {
                    parts.Add(text.Text);
                }
            }

            var value = HtmlTextUtil.Collapse(string.Join(" ", parts));
            fields[label] = new LabeledField(label, value, links);
        }

        return fields;
    }

    public static string? Get(this Dictionary<string, LabeledField> fields, string label) =>
        fields.TryGetValue(label, out var f) && f.Value.Length > 0 ? f.Value : null;

    /// <summary>Gets a list value from the links in it, or by splitting on "•", "," or "/".</summary>
    public static List<string> GetList(this Dictionary<string, LabeledField> fields, string label)
    {
        if (!fields.TryGetValue(label, out var f))
        {
            return new List<string>();
        }

        if (f.LinkTexts.Count > 0)
        {
            return f.LinkTexts.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        return f.Value.Split(new[] { '•', ',', '/' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(x => x.Length > 0)
            .ToList();
    }
}
