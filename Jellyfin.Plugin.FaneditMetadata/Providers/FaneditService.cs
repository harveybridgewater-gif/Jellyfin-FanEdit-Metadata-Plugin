using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.FaneditMetadata.Net;
using Jellyfin.Plugin.FaneditMetadata.Parsing;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.FaneditMetadata.Providers;

/// <summary>A poster file and its measured size (0 × 0 when it couldn't be read).</summary>
public sealed record PosterOption(string Url, int Width, int Height);

/// <summary>Looks records up by id or title, from the store, sidecar pages or the sites.</summary>
public sealed partial class FaneditService
{
    public const string IfdbKey = "Ifdb";
    public const string MrdbKey = "Mrdb";

    private readonly SiteClient _client;
    private readonly FaneditStore _store;
    private readonly ILogger<FaneditService> _logger;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, (DateTime Checked, PosterOption? Option)> _posterSizes = new(StringComparer.OrdinalIgnoreCase);

    public FaneditService(SiteClient client, FaneditStore store, ILogger<FaneditService> logger)
    {
        _client = client;
        _store = store;
        _logger = logger;
    }

    public FaneditStore Store => _store;

    public SiteClient Client => _client;

    public static string ProviderKey(FaneditSource source) => source == FaneditSource.Ifdb ? IfdbKey : MrdbKey;

    public static string DetailUrl(FaneditSource source, string id) =>
        source == FaneditSource.Ifdb ? IfdbParser.DetailUrl(id) : MrdbParser.DetailUrl(id);

    public static bool LiveEnabled(FaneditSource source) =>
        source == FaneditSource.Ifdb ? Plugin.Config.IfdbLiveFetch : Plugin.Config.MrdbLiveFetch;

    /// <summary>
    /// Gets the record's poster files, largest first. When a page offers several (MoviesRemastered
    /// does, and which one is biggest varies by fanedit) each is downloaded once and measured;
    /// sizes are remembered for a day. Files that don't exist are left out.
    /// </summary>
    public async Task<IReadOnlyList<PosterOption>> GetPosterOptionsAsync(FaneditRecord record, CancellationToken cancellationToken)
    {
        var candidates = new List<string>();
        void Add(string? url)
        {
            if (!string.IsNullOrWhiteSpace(url) && !candidates.Contains(url, StringComparer.OrdinalIgnoreCase))
            {
                candidates.Add(url);
            }
        }

        record.PosterCandidates.ForEach(Add);
        Add(record.PosterUrl);
        if (record.Source == FaneditSource.Mrdb)
        {
            foreach (var url in MrdbParser.StandardPosterUrls(record.Id))
            {
                Add(url);
            }
        }

        if (candidates.Count <= 1)
        {
            return candidates.Select(u => new PosterOption(u, 0, 0)).ToList();
        }

        var options = new List<PosterOption>();
        foreach (var url in candidates)
        {
            var option = await MeasureAsync(url, cancellationToken).ConfigureAwait(false);
            if (option is not null)
            {
                options.Add(option);
            }
        }

        return options
            .OrderByDescending(o => (long)o.Width * o.Height)
            .ThenBy(o => o.Url.Contains("/mi/", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
            .ToList();
    }

    private async Task<PosterOption?> MeasureAsync(string url, CancellationToken cancellationToken)
    {
        if (_posterSizes.TryGetValue(url, out var cached) && DateTime.UtcNow - cached.Checked < TimeSpan.FromDays(1))
        {
            return cached.Option;
        }

        PosterOption? option = null;
        try
        {
            using var response = await _client.GetImageAsync(url, cancellationToken).ConfigureAwait(false);
            var type = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
            if (response.IsSuccessStatusCode && type.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                option = ImageSize.TryRead(bytes, out var w, out var h) ? new PosterOption(url, w, h) : new PosterOption(url, 0, 0);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogDebug(ex, "Fanedit Metadata: could not measure poster {Url}", url);
            return null;
        }

        _posterSizes[url] = (DateTime.UtcNow, option);
        return option;
    }

    /// <summary>
    /// Works out which site a page is from and parses it. Used for pages imported from the
    /// user's browser and for sidecar files next to the video.
    /// </summary>
    public static FaneditRecord? ParseAnyDetail(string html, string? url = null)
    {
        var doc = HtmlParser.Parse(html);
        if (IfdbParser.IsDetailPage(doc))
        {
            return IfdbParser.ParseDetail(doc, url);
        }

        return MrdbParser.IsDetailPage(doc) ? MrdbParser.ParseDetail(doc, url) : null;
    }

    /// <summary>Gets a record by id: stored copy if fresh or imported, else a live fetch, else a stale copy.</summary>
    public async Task<FaneditRecord?> GetRecordAsync(FaneditSource source, string id, CancellationToken cancellationToken)
    {
        var stored = _store.Get(source, id);
        var maxAge = TimeSpan.FromHours(Math.Max(1, Plugin.Config.CacheHours));
        if (stored is not null && (stored.Imported || DateTime.UtcNow - stored.SavedUtc < maxAge))
        {
            return stored.Record;
        }

        if (!LiveEnabled(source))
        {
            return stored?.Record;
        }

        try
        {
            var url = DetailUrl(source, id);
            var html = await _client.GetPageAsync(url, true, cancellationToken).ConfigureAwait(false);
            var record = source == FaneditSource.Ifdb ? IfdbParser.ParseDetail(html, url) : MrdbParser.ParseDetail(html, url);
            if (record is null)
            {
                _logger.LogWarning("Fanedit Metadata: could not read the {Source} page for id {Id}", source, id);
                return stored?.Record;
            }

            _store.Save(record, imported: false);
            return record;
        }
        catch (Exception ex) when (ex is SiteBlockedException or HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            _logger.LogInformation("Fanedit Metadata: {Source} {Id} not fetched ({Message}); {Fallback}", source, id, ex.Message, stored is null ? "no stored copy" : "using stored copy");
            return stored?.Record;
        }
    }

    /// <summary>Searches stored records and, when enabled, the site. Best matches first.</summary>
    public async Task<List<FaneditSearchHit>> SearchAsync(FaneditSource source, string title, CancellationToken cancellationToken)
    {
        var hits = new List<FaneditSearchHit>();
        foreach (var (stored, _) in _store.Search(source, title, 0.5))
        {
            var r = stored.Record;
            hits.Add(new FaneditSearchHit
            {
                Source = r.Source,
                Id = r.Id,
                Url = r.Url,
                Title = r.Title,
                Faneditor = r.Faneditors.FirstOrDefault(),
                OriginalTitle = r.OriginalTitles.FirstOrDefault(),
                Category = r.Category ?? r.FaneditType,
                ReleaseDate = r.ReleaseDate,
                Synopsis = r.Synopsis,
                ImageUrl = r.PosterUrl,
            });
        }

        if (LiveEnabled(source) && !string.IsNullOrWhiteSpace(title))
        {
            try
            {
                var url = source == FaneditSource.Ifdb ? IfdbParser.SearchUrl(title) : MrdbParser.SearchUrl(title);
                var html = await _client.GetPageAsync(url, true, cancellationToken).ConfigureAwait(false);
                var (live, _) = source == FaneditSource.Ifdb ? IfdbParser.ParseSearch(html) : MrdbParser.ParseSearch(html);
                hits.AddRange(live.Where(l => hits.All(h => h.Id != l.Id)));
            }
            catch (Exception ex) when (ex is SiteBlockedException or HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
            {
                _logger.LogInformation("Fanedit Metadata: {Source} search for \"{Title}\" not available ({Message})", source, title, ex.Message);
            }
        }

        return hits
            .OrderByDescending(h => ValueParsers.TitleSimilarity(h.Title, title))
            .ToList();
    }

    /// <summary>
    /// Finds the id for a library item: provider id, then an id written in the path such as
    /// "[ifdbid-30273]", then a sidecar page, then the closest title above the threshold.
    /// </summary>
    public async Task<string?> ResolveIdAsync(FaneditSource source, string? existingId, string? path, string? name, int? year, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(existingId))
        {
            return existingId.Trim();
        }

        var fromPath = IdFromPath(source, path);
        if (fromPath is not null)
        {
            return fromPath;
        }

        var fromSidecar = await ImportSidecarAsync(source, path, cancellationToken).ConfigureAwait(false);
        if (fromSidecar is not null)
        {
            return fromSidecar;
        }

        var title = ValueParsers.CleanSearchTitle(name, out var nameYear);
        if (title.Length == 0)
        {
            return null;
        }

        year ??= nameYear;

        // The full title first; if nothing is close enough, the part before a colon or " - "
        // (sites differ in punctuation, and the match is still scored against the full title).
        var queries = new List<string> { title };
        var cut = title.IndexOfAny(new[] { ':', '–', '—' });
        var dash = title.IndexOf(" - ", StringComparison.Ordinal);
        if (dash > 0 && (cut < 0 || dash < cut))
        {
            cut = dash;
        }

        if (cut > 3)
        {
            queries.Add(title[..cut].Trim());
        }

        foreach (var query in queries)
        {
            var hits = await SearchAsync(source, query, cancellationToken).ConfigureAwait(false);
            var best = hits
                .Where(h => Plugin.Config.IncludeUnapproved || !h.IsUnapproved)
                .Select(h => (hit: h, score: Score(h, title, year)))
                .Where(x => x.score >= Plugin.Config.MinimumTitleSimilarity)
                .OrderByDescending(x => x.score)
                .FirstOrDefault();
            if (best.hit is not null)
            {
                return best.hit.Id;
            }
        }

        return null;
    }

    public static string? IdFromPath(FaneditSource source, string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        var key = source == FaneditSource.Ifdb ? "ifdb" : "mrdb";
        foreach (Match m in PathIdRegex().Matches(path))
        {
            if (string.Equals(m.Groups["key"].Value, key, StringComparison.OrdinalIgnoreCase))
            {
                return m.Groups["id"].Value;
            }
        }

        return null;
    }

    private static double Score(FaneditSearchHit hit, string name, int? year)
    {
        var score = ValueParsers.TitleSimilarity(hit.Title, name);
        if (year is not null && hit.ReleaseDate is not null && Math.Abs(hit.ReleaseDate.Value.Year - year.Value) <= 1)
        {
            score += 0.02;
        }

        return score;
    }

    /// <summary>
    /// Reads a page saved next to the video ("Movie.ifdb.html", "ifdb.html", "fanedit.html",
    /// "Movie.mrdb.html" or "mrdb.html") and stores it as an import.
    /// </summary>
    private async Task<string?> ImportSidecarAsync(FaneditSource source, string? path, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        var dir = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
        if (dir is null || !Directory.Exists(dir))
        {
            return null;
        }

        var tag = source == FaneditSource.Ifdb ? "ifdb" : "mrdb";
        var candidates = new List<string> { Path.Combine(dir, tag + ".html"), Path.Combine(dir, "fanedit.html") };
        if (File.Exists(path))
        {
            candidates.Insert(0, Path.ChangeExtension(path, "." + tag + ".html"));
        }

        foreach (var file in candidates.Where(File.Exists))
        {
            try
            {
                var html = await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false);
                var record = ParseAnyDetail(html);
                if (record is not null && record.Source == source)
                {
                    _store.Save(record, imported: true);
                    _logger.LogInformation("Fanedit Metadata: read {Source} page {File} for \"{Title}\"", source, file, record.Title);
                    return record.Id;
                }
            }
            catch (IOException ex)
            {
                _logger.LogWarning(ex, "Fanedit Metadata: could not read {File}", file);
            }
        }

        return null;
    }

    // "[ifdbid-30273]", "[ifdb-30273]", "{mrdb=10568}" and similar.
    [GeneratedRegex(@"[\[\{](?<key>ifdb|mrdb)(?:id)?[-=_ ](?<id>\d+)[\]\}]", RegexOptions.IgnoreCase)]
    private static partial Regex PathIdRegex();
}
