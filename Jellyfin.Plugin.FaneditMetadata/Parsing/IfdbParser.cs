using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.FaneditMetadata.Parsing;

/// <summary>Reads Internet Fanedit Database (fanedit.org, JReviews on WordPress) pages.</summary>
public static partial class IfdbParser
{
    public const string BaseUrl = "https://fanedit.org/";

    public static string DetailUrl(string id) => $"{BaseUrl}?p={Uri.EscapeDataString(id)}";

    public static string SearchUrl(string title, int page = 1) =>
        $"{BaseUrl}fanedit-search/search-results/?query=all&scope=title&keywords={Uri.EscapeDataString(title)}&order=alpha" +
        (page > 1 ? $"&pg={page}" : string.Empty);

    /// <summary>Gets a value indicating whether the page is an IFDB fanedit listing.</summary>
    public static bool IsDetailPage(HtmlElement doc) =>
        doc.FirstByClass("jrListingDetail") is not null;

    public static bool IsSearchPage(HtmlElement doc) =>
        doc.FirstByClass("jrResults") is not null || doc.FirstByClass("jrCategoriesSearch") is not null;

    public static FaneditRecord? ParseDetail(string html, string? url = null) => ParseDetail(HtmlParser.Parse(html), url);

    public static FaneditRecord? ParseDetail(HtmlElement doc, string? url = null)
    {
        var detail = doc.FirstByClass("jrListingDetail");
        if (detail is null)
        {
            return null;
        }

        var record = new FaneditRecord { Source = FaneditSource.Ifdb };

        record.Id = FindId(doc) ?? string.Empty;
        if (record.Id.Length == 0)
        {
            return null;
        }

        var canonical = doc.ByTag("link").FirstOrDefault(l => l.Attr("rel") == "canonical")?.Attr("href");
        record.Url = canonical ?? url ?? DetailUrl(record.Id);

        record.Title = detail.Descendants().FirstOrDefault(e => e.Attr("itemprop") == "headline")?.InlineText()
            ?? detail.ByTag("h1").FirstOrDefault()?.InlineText()
            ?? StripSiteName(doc.ByTag("title").FirstOrDefault()?.InlineText());

        record.PosterUrl = detail.ByTag("meta").FirstOrDefault(m => m.Attr("itemprop") == "image")?.Attr("content")
            ?? detail.FirstByClass("jrListingMainImage")?.ByTag("a").FirstOrDefault()?.Attr("href")
            ?? doc.ByTag("meta").FirstOrDefault(m => m.Attr("property") == "og:image")?.Attr("content");

        // Breadcrumb: Internet Fanedit Database > Fanedit Listings > FanFix > title.
        var crumbs = detail.FirstByClass("jrPathway")?.ByTag("li").Select(li => li.InlineText()).Where(t => t.Length > 0).ToList();
        if (crumbs is { Count: >= 2 })
        {
            record.Category = crumbs[^2];
        }

        ReadRatings(detail, record);
        ApplyFields(ReadFieldRows(detail), record);
        return record;
    }

    public static (List<FaneditSearchHit> Hits, int TotalPages) ParseSearch(string html) => ParseSearch(HtmlParser.Parse(html));

    public static (List<FaneditSearchHit> Hits, int TotalPages) ParseSearch(HtmlElement doc)
    {
        var hits = new List<FaneditSearchHit>();
        var results = doc.FirstByClass("jrResults");
        if (results is not null)
        {
            foreach (var row in results.ChildElements.Where(e => e.HasClass("jrRow") && !e.HasClass("jrDataListHeader")))
            {
                var titleLink = row.FirstByClass("jrListingTitle")?.ByTag("a").FirstOrDefault();
                if (titleLink is null)
                {
                    continue;
                }

                var check = row.ByTag("input").FirstOrDefault(i => i.HasClass("jrCheckListing"));
                var id = check?.Attr("value");
                if (string.IsNullOrEmpty(id))
                {
                    continue;
                }

                var fields = ReadFieldRows(row);
                var hit = new FaneditSearchHit
                {
                    Source = FaneditSource.Ifdb,
                    Id = id,
                    Url = titleLink.Attr("href") ?? DetailUrl(id),
                    Title = titleLink.InlineText(),
                    Category = row.FirstByClass("jrListingCategory")?.InlineText(),
                    ImageUrl = check?.Attr("data-thumburl") ?? FindImage(row),
                    Faneditor = First(fields, "faneditorname"),
                    OriginalTitle = First(fields, "originalmovietitle"),
                    ReleaseDate = ValueParsers.ParseDate(First(fields, "faneditreleasedate")),
                    Synopsis = First(fields, "briefsynopsis"),
                };
                hits.Add(hit);
            }
        }

        var total = 1;
        var counter = doc.FirstByClass("jrPagenavResultsText")?.InlineText();
        var pages = doc.ByClass("jr-pagenav-page").Select(a => a.Attr("title") ?? string.Empty)
            .Select(t => PageOfRegex().Match(t)).Where(m => m.Success)
            .Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).DefaultIfEmpty(1).Max();
        total = Math.Max(total, pages);
        if (counter is not null && hits.Count == 0 && counter.StartsWith('0'))
        {
            total = 0;
        }

        return (hits, total);
    }

    /// <summary>
    /// Reads every "jrFieldRow" outside the reviews into class-key → values. Keys are the
    /// lower-case class without the "jr" prefix and "unvetted" suffix, e.g. "faneditorname".
    /// The first occurrence wins (the page repeats the fields in a hidden tab).
    /// </summary>
    internal static Dictionary<string, List<string>> ReadFieldRows(HtmlElement scope)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in scope.ByClass("jrFieldRow"))
        {
            if (row.HasAncestorWithClass("jrReviewLayout") || row.HasAncestorWithId("reviewsTab"))
            {
                continue;
            }

            var keyClass = row.Classes.FirstOrDefault(c => c.StartsWith("jr", StringComparison.Ordinal) && c != "jrFieldRow");
            if (keyClass is null)
            {
                continue;
            }

            var key = keyClass[2..].ToLowerInvariant();
            if (key.EndsWith("unvetted", StringComparison.Ordinal))
            {
                key = key[..^"unvetted".Length];
            }

            if (result.ContainsKey(key))
            {
                continue;
            }

            var valueEl = row.ChildElements.FirstOrDefault(e => e.Classes.Any(c => c.StartsWith("jrFieldValue", StringComparison.Ordinal)));
            if (valueEl is null)
            {
                continue;
            }

            var list = valueEl.FirstByClass("jrFieldValueList");
            List<string> values;
            if (list is not null)
            {
                values = list.ByTag("li").Select(li => li.InlineText()).Where(t => t.Length > 0).ToList();
            }
            else if (key == "additionallinks")
            {
                values = valueEl.ByTag("a").Select(a => a.Attr("href") ?? string.Empty).Where(h => h.Length > 0).ToList();
            }
            else
            {
                var text = valueEl.Text();
                values = text.Length > 0 ? new List<string> { text } : new List<string>();
            }

            if (values.Count > 0)
            {
                result[key] = values;
            }
        }

        return result;
    }

    private static void ApplyFields(Dictionary<string, List<string>> f, FaneditRecord r)
    {
        r.Faneditors.AddRange(All(f, "faneditorname"));
        r.OriginalTitles.AddRange(All(f, "originalmovietitle"));
        r.Genres.AddRange(All(f, "genre"));
        r.Franchises.AddRange(All(f, "franchise"));
        r.Awards.AddRange(All(f, "award"));
        r.FaneditType = First(f, "fanedittype");
        r.ReleaseDate = ValueParsers.ParseDate(First(f, "faneditreleasedate"));
        r.OriginalYear = ValueParsers.ParseYear(First(f, "originalreleasedate"));
        r.RuntimeMinutes = ValueParsers.ParseMinutes(First(f, "faneditrunningtimemin"));
        r.OriginalRuntimeMinutes = ValueParsers.ParseMinutes(First(f, "originalrunningtime"));
        r.TimeCutMinutes = ValueParsers.ParseMinutes(First(f, "timecut"));
        r.TimeAddedMinutes = ValueParsers.ParseMinutes(First(f, "timeaddedmin"));
        r.Synopsis = First(f, "briefsynopsis");
        r.Intention = First(f, "intention");
        r.Changes = First(f, "cutlist");
        r.Notes = First(f, "general");
        r.OriginalImdbId = All(f, "additionallinks").Select(ValueParsers.ImdbId).FirstOrDefault(i => i is not null);
    }

    private static void ReadRatings(HtmlElement detail, FaneditRecord r)
    {
        var ratings = detail.FirstByClass("jrOverallRatings");
        if (ratings is null)
        {
            return;
        }

        var editor = ratings.FirstByClass("jrOverallEditor")?.FirstByClass("jrRatingValue");
        r.ReviewerRating = ValueParsers.ParseRating(editor?.ByTag("span").FirstOrDefault()?.InlineText() ?? editor?.InlineText());

        var user = ratings.FirstByClass("jrOverallUser")?.FirstByClass("jrRatingValue");
        r.UserRating = ValueParsers.ParseRating(user?.ByTag("span").FirstOrDefault()?.InlineText() ?? user?.InlineText());
        var count = user?.FirstByClass("count")?.InlineText();
        if (int.TryParse(count, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
        {
            r.UserRatingCount = n;
        }
    }

    private static string? FindId(HtmlElement doc)
    {
        var shortlink = doc.ByTag("link").FirstOrDefault(l => l.Attr("rel") == "shortlink")?.Attr("href");
        var m = shortlink is null ? null : PostIdRegex().Match(shortlink);
        if (m is { Success: true })
        {
            return m.Groups[1].Value;
        }

        var check = doc.ByTag("input").FirstOrDefault(i => i.HasClass("jrCheckListing"))?.Attr("value");
        if (!string.IsNullOrEmpty(check))
        {
            return check;
        }

        var postClass = doc.ByTag("body").FirstOrDefault()?.Classes.FirstOrDefault(c => c.StartsWith("postid-", StringComparison.Ordinal));
        return postClass?["postid-".Length..];
    }

    private static string? FindImage(HtmlElement row)
    {
        var img = row.FirstByClass("jrListingThumbnail")?.ByTag("img").FirstOrDefault();
        var src = img?.Attr("data-jr-src") ?? img?.Attr("src");
        return src is not null && src.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? src : null;
    }

    private static string StripSiteName(string? title)
    {
        if (string.IsNullOrEmpty(title))
        {
            return string.Empty;
        }

        var i = title.LastIndexOf(" - Fanedit.org", StringComparison.OrdinalIgnoreCase);
        return i > 0 ? title[..i] : title;
    }

    private static string? First(Dictionary<string, List<string>> f, string key) =>
        f.TryGetValue(key, out var v) && v.Count > 0 ? v[0] : null;

    private static IEnumerable<string> All(Dictionary<string, List<string>> f, string key) =>
        f.TryGetValue(key, out var v) ? v : Enumerable.Empty<string>();

    [GeneratedRegex(@"[?&]p=(\d+)")]
    private static partial Regex PostIdRegex();

    [GeneratedRegex(@"of (\d+)")]
    private static partial Regex PageOfRegex();
}
