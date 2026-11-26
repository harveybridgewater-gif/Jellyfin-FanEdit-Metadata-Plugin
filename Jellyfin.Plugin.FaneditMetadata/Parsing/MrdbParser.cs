using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.FaneditMetadata.Parsing;

/// <summary>Reads MoviesRemastered (MRDb) pages.</summary>
public static partial class MrdbParser
{
    public const string BaseUrl = "https://www.moviesremastered.com/";

    private const string PosterHost = "https://moviesremastered.com/";

    public static string DetailUrl(string id) => $"{BaseUrl}movieinfo.php?id={Uri.EscapeDataString(id)}";

    /// <summary>Gets the usual poster file names for an id, for records stored before the page's
    /// own links were kept. Missing ones are skipped when measured.</summary>
    public static IEnumerable<string> StandardPosterUrls(string id) => new[]
    {
        $"{PosterHost}images/{id}-posterart.jpg",
        $"{PosterHost}images/{id}-hiresposterart.jpg",
        $"{PosterHost}images/mi/{id}-posterart.jpg",
    };

    public static string SearchUrl(string title, int page = 1) =>
        $"{BaseUrl}searchresults.php?searchtype=Title&searchterm={Uri.EscapeDataString(title)}" +
        (page > 1 ? $"&pagenum={page}" : string.Empty);

    public static bool IsDetailPage(HtmlElement doc) =>
        FindId(doc) is not null && doc.ByTag("b").Any(b => b.InlineText().StartsWith("Faneditor", StringComparison.OrdinalIgnoreCase));

    public static FaneditRecord? ParseDetail(string html, string? url = null) => ParseDetail(HtmlParser.Parse(html), url);

    public static FaneditRecord? ParseDetail(HtmlElement doc, string? url = null)
    {
        var id = FindId(doc) ?? (url is null ? null : IdFromUrl(url));
        if (id is null)
        {
            return null;
        }

        var fields = LabeledFields.Read(doc);
        if (!fields.ContainsKey("Faneditor"))
        {
            return null;
        }

        var r = new FaneditRecord
        {
            Source = FaneditSource.Mrdb,
            Id = id,
            Url = DetailUrl(id),
        };

        var ogTitle = Meta(doc, "og:title");
        r.Title = StripSiteName(ogTitle) ?? doc.ByTag("h2").FirstOrDefault()?.InlineText() ?? string.Empty;

        r.PosterUrl = Meta(doc, "og:image");
        if (r.PosterUrl is not null && !r.PosterUrl.Contains($"/{id}-", StringComparison.Ordinal))
        {
            // The hub's generic social image is not a poster.
            r.PosterUrl = null;
        }

        // The page links up to three files of very different sizes: "ID-posterart" (anything from
        // 200 px to the full original), "ID-hiresposterart" and "mi/ID-posterart" (a 286×430 copy).
        var pattern = new Regex(@"images/(?:mi/)?" + Regex.Escape(id) + @"-(?:hires)?posterart\.(?:jpe?g|png|webp)", RegexOptions.IgnoreCase);
        var links = doc.Descendants()
            .SelectMany(e => new[] { e.Attr("src"), e.Attr("href"), e.Attr("content") })
            .Where(v => !string.IsNullOrEmpty(v))
            .Select(v => pattern.Match(v!))
            .Where(m => m.Success)
            .Select(m => PosterHost + m.Value);
        foreach (var candidate in new[] { r.PosterUrl is null ? null : PosterHost + pattern.Match(r.PosterUrl).Value }.Concat(links))
        {
            if (!string.IsNullOrEmpty(candidate) && candidate != PosterHost && !r.PosterCandidates.Contains(candidate, StringComparer.OrdinalIgnoreCase))
            {
                r.PosterCandidates.Add(candidate);
            }
        }

        r.PosterUrl ??= r.PosterCandidates.FirstOrDefault();

        r.Faneditors.AddRange(fields.GetList("Faneditor"));
        r.FaneditType = fields.Get("Fanedit Type");
        r.ReleaseDate = ValueParsers.ParseDate(fields.Get("Fanedit Release Date"));
        r.RuntimeMinutes = ValueParsers.ParseMinutes(fields.Get("Fanedit Runtime"));
        r.TimeCutMinutes = ValueParsers.ParseMinutes(fields.Get("Time Cut"));
        r.TimeAddedMinutes = ValueParsers.ParseMinutes(fields.Get("Time Added"));
        r.Franchises.AddRange(fields.GetList("Franchise"));
        r.Genres.AddRange(fields.GetList("Genre"));
        r.Awards.AddRange(fields.GetList("Awards"));

        var original = fields.TryGetValue("Original Title", out var o) && o.LinkTexts.Count > 0 ? o.LinkTexts[0] : fields.Get("Original Title");
        if (!string.IsNullOrEmpty(original))
        {
            r.OriginalTitles.Add(original);
        }

        r.OriginalYear = ValueParsers.ParseYear(fields.Get("Original Release Date")) ?? ValueParsers.ParseYear(original);
        r.OriginalRuntimeMinutes = ValueParsers.ParseMinutes(fields.Get("Original Runtime"));
        r.Certificate = fields.Get("Certificate");
        r.Language = fields.Get("Language");

        r.Synopsis = Section(doc, "Synopsis") ?? NullIfEmpty(Meta(doc, "og:description"));
        r.Intention = Section(doc, "Intentions") ?? Section(doc, "Intention");
        r.Changes = Section(doc, "Change List");

        r.UserRating = ReadRating(doc);
        r.OriginalImdbId = doc.ByTag("a").Select(a => ValueParsers.ImdbId(a.Attr("href"))).FirstOrDefault(i => i is not null);
        return r;
    }

    public static (List<FaneditSearchHit> Hits, int TotalPages) ParseSearch(string html) => ParseSearch(HtmlParser.Parse(html));

    public static (List<FaneditSearchHit> Hits, int TotalPages) ParseSearch(HtmlElement doc)
    {
        var hits = new List<FaneditSearchHit>();
        foreach (var card in doc.ByClass("result-card"))
        {
            var link = card.ByTag("a")
                .Select(a => (a, id: IdFromUrl(a.Attr("href"))))
                .FirstOrDefault(x => x.id is not null && x.a.InlineText().Length > 0);
            if (link.id is null)
            {
                continue;
            }

            var fields = LabeledFields.Read(card);
            var img = card.ByTag("img").Select(i => i.Attr("src")).FirstOrDefault(s => s is not null && s.Contains("posterart", StringComparison.OrdinalIgnoreCase));
            hits.Add(new FaneditSearchHit
            {
                Source = FaneditSource.Mrdb,
                Id = link.id,
                Url = DetailUrl(link.id),
                Title = link.a.InlineText(),
                Faneditor = fields.GetList("Faneditor").FirstOrDefault(),
                OriginalTitle = fields.TryGetValue("Original Title", out var o) && o.LinkTexts.Count > 0 ? o.LinkTexts[0] : fields.Get("Original Title"),
                Category = fields.Get("Fanedit Type"),
                ReleaseDate = ValueParsers.ParseDate(fields.Get("Fanedit Release Date")),
                Synopsis = fields.Get("Synopsis"),
                ImageUrl = img is null ? null : StripCacheBuster(img),
            });
        }

        var total = 1;
        var pageText = doc.Descendants().Where(e => e.Tag == "center").Select(e => e.InlineText())
            .Select(t => PageOfRegex().Match(t)).FirstOrDefault(m => m.Success);
        if (pageText is not null)
        {
            total = int.Parse(pageText.Groups[1].Value, CultureInfo.InvariantCulture);
        }
        else if (hits.Count == 0)
        {
            total = 0;
        }

        return (hits, total);
    }

    public static string? IdFromUrl(string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return null;
        }

        var m = IdRegex().Match(url);
        return m.Success ? m.Groups[1].Value : null;
    }

    private static string? FindId(HtmlElement doc)
    {
        var canonical = doc.ByTag("link").FirstOrDefault(l => l.Attr("rel") == "canonical")?.Attr("href");
        return IdFromUrl(canonical) ?? IdFromUrl(Meta(doc, "og:url"))
            ?? IdFromUrl(doc.ByTag("input").FirstOrDefault(i => i.Attr("name") == "movieid")?.Attr("value") is { } v ? "?id=" + v : null);
    }

    /// <summary>Gets the text of a block headed by an &lt;h3&gt; such as "Synopsis:".</summary>
    private static string? Section(HtmlElement doc, string heading)
    {
        foreach (var h3 in doc.ByTag("h3"))
        {
            if (!string.Equals(h3.InlineText().TrimEnd(':').Trim(), heading, StringComparison.OrdinalIgnoreCase) || h3.Parent is null)
            {
                continue;
            }

            var parent = h3.Parent;
            var start = parent.Children.IndexOf(h3) + 1;
            var holder = new HtmlElement("div");
            for (var i = start; i < parent.Children.Count; i++)
            {
                if (parent.Children[i] is HtmlElement { Tag: "h3" or "hr" })
                {
                    break;
                }

                holder.Children.Add(parent.Children[i]);
            }

            var text = holder.Text();
            return text.Length > 0 ? text : null;
        }

        return null;
    }

    private static float? ReadRating(HtmlElement doc)
    {
        foreach (var item in doc.ByClass("stats-item"))
        {
            var label = item.ByTag("b").FirstOrDefault()?.InlineText();
            if (string.Equals(label, "MRDb Rating", StringComparison.OrdinalIgnoreCase))
            {
                var text = item.InlineText()[label!.Length..];
                var m = RatingRegex().Match(text);
                return m.Success ? ValueParsers.ParseRating(m.Groups[1].Value) : null;
            }
        }

        return null;
    }

    private static string? Meta(HtmlElement doc, string property) =>
        doc.ByTag("meta").FirstOrDefault(m => m.Attr("property") == property || m.Attr("name") == property)?.Attr("content");

    private static string? StripSiteName(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var i = title.LastIndexOf(" | MRDb", StringComparison.OrdinalIgnoreCase);
        return (i > 0 ? title[..i] : title).Trim();
    }

    private static string StripCacheBuster(string url)
    {
        var q = url.IndexOf("?cb=", StringComparison.Ordinal);
        return q > 0 ? url[..q] : url;
    }

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : HtmlTextUtil.Tidy(s);

    // Matches "movieinfo.php?id=123" (any position) and a bare "?id=123".
    [GeneratedRegex(@"(?:movieinfo\.php\?(?:[^""'\s>]*&)?|^\?)id=(\d+)")]
    private static partial Regex IdRegex();

    [GeneratedRegex(@"of\s+(\d+)")]
    private static partial Regex PageOfRegex();

    [GeneratedRegex(@"([\d.]+|N/A)\s*/\s*10")]
    private static partial Regex RatingRegex();
}
