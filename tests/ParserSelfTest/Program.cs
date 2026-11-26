using Jellyfin.Plugin.FaneditMetadata.Parsing;

// Parses the saved sample pages and checks the values against what the pages show.
// Run: dotnet run --project tests/ParserSelfTest -- <samples folder>
var samples = args.Length > 0 ? args[0] : Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "samples");
if (!File.Exists(Path.Combine(samples, "ifdb-detail-predator2.html")))
{
    // The sample pages are copies of third-party pages and are not kept in the repository.
    // Save the pages listed in samples/README.md into that folder to run these checks.
    Console.WriteLine($"Sample pages not found in {Path.GetFullPath(samples)}; see samples/README.md. Skipped.");
    return 0;
}

var failures = 0;
var checks = 0;

void Check(string what, object? actual, object? expected)
{
    checks++;
    var ok = Equals(actual, expected) || (actual is float f && expected is double d && Math.Abs(f - d) < 0.001);
    if (!ok)
    {
        failures++;
        Console.WriteLine($"  FAIL {what}: got <{actual}> expected <{expected}>");
    }
}

void CheckTrue(string what, bool condition, string detail = "")
{
    checks++;
    if (!condition)
    {
        failures++;
        Console.WriteLine($"  FAIL {what} {detail}");
    }
}

string Load(string name) => File.ReadAllText(Path.Combine(samples, name));

void Dump(FaneditRecord r)
{
    Console.WriteLine($"  [{r.Source} {r.Id}] {r.Title}");
    Console.WriteLine($"  editors={string.Join("|", r.Faneditors)} originals={string.Join("|", r.OriginalTitles)} type={r.FaneditType} category={r.Category}");
    Console.WriteLine($"  genres={string.Join("|", r.Genres)} franchises={string.Join("|", r.Franchises)} awards={string.Join("|", r.Awards)}");
    Console.WriteLine($"  released={r.ReleaseDate:yyyy-MM-dd} originalYear={r.OriginalYear} runtime={r.RuntimeMinutes} originalRuntime={r.OriginalRuntimeMinutes} cut={r.TimeCutMinutes} added={r.TimeAddedMinutes}");
    Console.WriteLine($"  user={r.UserRating}({r.UserRatingCount}) reviewer={r.ReviewerRating} cert={r.Certificate} lang={r.Language} imdb={r.OriginalImdbId}");
    Console.WriteLine($"  poster={r.PosterUrl}");
    Console.WriteLine($"  synopsis={Short(r.Synopsis)}");
    Console.WriteLine($"  intention={Short(r.Intention)}");
    Console.WriteLine($"  changes={Short(r.Changes)}");
}

static string Short(string? s) => s is null ? "<null>" : (s.Length > 110 ? s[..110].Replace("\n", "\\n") + "…" : s.Replace("\n", "\\n"));

// ---------- IFDB detail ----------
Console.WriteLine("IFDB detail: Predator 2 Refined");
var p2 = IfdbParser.ParseDetail(Load("ifdb-detail-predator2.html"));
CheckTrue("ifdb detail parsed", p2 is not null);
if (p2 is not null)
{
    Dump(p2);
    Check("id", p2.Id, "30273");
    Check("title", p2.Title, "Predator 2 Refined");
    Check("url", p2.Url, "https://fanedit.org/predator-2-refined/");
    Check("faneditor", string.Join("|", p2.Faneditors), "Nickshimmy23");
    Check("original", string.Join("|", p2.OriginalTitles), "Predator 2");
    Check("genres", string.Join("|", p2.Genres), "Action|Horror|Science Fiction");
    Check("franchise", string.Join("|", p2.Franchises), "Predator");
    Check("type", p2.FaneditType, "FanFix");
    Check("category", p2.Category, "FanFix");
    Check("released", p2.ReleaseDate, new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc));
    Check("original year", p2.OriginalYear, 1990);
    Check("runtime", p2.RuntimeMinutes, 105);
    Check("original runtime", p2.OriginalRuntimeMinutes, 108);
    Check("time cut", p2.TimeCutMinutes, 3);
    Check("time added", p2.TimeAddedMinutes, 0);
    Check("reviewer", p2.ReviewerRating, 9.7);
    Check("user", p2.UserRating, 10.0);
    Check("user count", p2.UserRatingCount, 2);
    Check("imdb", p2.OriginalImdbId, "tt0100403");
    Check("poster", p2.PosterUrl, "https://ifdbphoto.tor1.cdn.digitaloceanspaces.com/original/6c/8c/60/Poster-35-1788684672.jpg");
    Check("award", string.Join("|", p2.Awards), "Favorite Edit of the Month Winner");
    Check("synopsis", p2.Synopsis, "Updated aging visuals while reducing some of the more over the top story elements for a more immersive and tonally consistent viewing experience");
    CheckTrue("intention keeps paragraph break", p2.Intention?.Contains("identify.\nThe visual effects", StringComparison.Ordinal) == true, Short(p2.Intention));
    CheckTrue("changes keep lines", p2.Changes?.StartsWith("Narrative edits:\n-Added fan edit disclaimer\n-Removed Jerry", StringComparison.Ordinal) == true, Short(p2.Changes));
    CheckTrue("changes end", p2.Changes?.EndsWith("reduce transparency of foreground elements.", StringComparison.Ordinal) == true);
    CheckTrue("notes", p2.Notes?.StartsWith("There are 2 versions", StringComparison.Ordinal) == true);
    CheckTrue("not unapproved", !p2.IsUnapproved);
}

// ---------- IFDB search ----------
Console.WriteLine("IFDB search: Alien");
var (ifdbHits, ifdbPages) = IfdbParser.ParseSearch(Load("ifdb-search-alien.html"));
Console.WriteLine($"  {ifdbHits.Count} hits, {ifdbPages} pages; first: {ifdbHits.FirstOrDefault()?.Title}");
Check("ifdb hit count", ifdbHits.Count, 50);
Check("ifdb pages", ifdbPages, 5);
var first = ifdbHits[0];
Check("hit id", first.Id, "30264");
Check("hit title", first.Title, "SUPERGIRL: The Daxamite Invasion");
Check("hit url", first.Url, "https://fanedit.org/supergirl-the-daxamite-invasion/");
Check("hit editor", first.Faneditor, "BionicBob");
Check("hit original", first.OriginalTitle, "Supergirl (TV Show)");
Check("hit category", first.Category, "TV-to-Movie");
Check("hit released", first.ReleaseDate, new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc));
Check("hit image", first.ImageUrl, "https://ifdbphoto.tor1.cdn.digitaloceanspaces.com/thumbnail/640x640s/ec/e1/21/SUPERGIRL-Daxamite-Invasion-81-1788477028.jpg");
var unapproved = ifdbHits.First(h => h.Id == "30093");
Check("unapproved title", unapproved.Title, "Prometheus: 808s Edition");
Check("unapproved editor", unapproved.Faneditor, "808s");
CheckTrue("unapproved flag", unapproved.IsUnapproved);
var alien3 = ifdbHits.First(h => h.Id == "28733");
Check("alien3 title", alien3.Title, "Alien ³ - The Legacy Cut");
Check("alien3 normalized match", ValueParsers.TitleSimilarity(alien3.Title, "Alien 3 The Legacy Cut"), 1.0);
CheckTrue("every hit has title+id", ifdbHits.All(h => h.Title.Length > 0 && h.Id.Length > 0));

// ---------- MRDb detail (browser-saved and raw server copy) ----------
foreach (var file in new[] { "mrdb-detail-t2.html", "mrdb-detail-t2.raw.html" })
{
    if (!File.Exists(Path.Combine(samples, file)))
    {
        Console.WriteLine($"MRDb detail: {file} missing, skipped");
        continue;
    }

    Console.WriteLine($"MRDb detail: {file}");
    var t2 = MrdbParser.ParseDetail(Load(file));
    CheckTrue("mrdb detail parsed", t2 is not null);
    if (t2 is null)
    {
        continue;
    }

    Dump(t2);
    Check("id", t2.Id, "10568");
    Check("title", t2.Title, "Terminator 2: Dehanced Edition");
    Check("faneditor", string.Join("|", t2.Faneditors), "krausfadr");
    Check("type", t2.FaneditType, "FanMix");
    Check("released", t2.ReleaseDate, new DateTime(2024, 1, 15, 0, 0, 0, DateTimeKind.Utc));
    Check("runtime", t2.RuntimeMinutes, 107);
    Check("time cut", t2.TimeCutMinutes, 47);
    Check("time added", t2.TimeAddedMinutes, 2);
    Check("franchise", string.Join("|", t2.Franchises), "Terminator");
    Check("genres", string.Join("|", t2.Genres), "Action|Adventure|Sci-Fi|Thriller");
    Check("original", string.Join("|", t2.OriginalTitles), "Terminator 2: Judgement Day (1991)");
    Check("original year", t2.OriginalYear, 1991);
    Check("original runtime", t2.OriginalRuntimeMinutes, 137);
    Check("certificate", t2.Certificate, "18");
    Check("language", t2.Language, "English");
    Check("rating", t2.UserRating, 6.2);
    Check("imdb", t2.OriginalImdbId, "tt0103064");
    Check("poster", t2.PosterUrl, "https://moviesremastered.com/images/10568-posterart.jpg");
    Console.WriteLine("  poster candidates: " + string.Join(" | ", t2.PosterCandidates));
    CheckTrue("poster candidates include og:image", t2.PosterCandidates.Contains("https://moviesremastered.com/images/10568-posterart.jpg"));
    CheckTrue("poster candidates have no query strings", t2.PosterCandidates.All(u => !u.Contains('?', StringComparison.Ordinal)));
    CheckTrue("poster candidates are this id only", t2.PosterCandidates.All(u => u.Contains("/10568-", StringComparison.Ordinal)));
    CheckTrue("synopsis", t2.Synopsis?.StartsWith("What if Terminator 2 was a smaller scale", StringComparison.Ordinal) == true, Short(t2.Synopsis));
    CheckTrue("synopsis keeps line", t2.Synopsis?.Contains("like Terminator 1?\nThis edit", StringComparison.Ordinal) == true, Short(t2.Synopsis));
    Check("intention", t2.Intention, "Makes T2 into an 80's horror flick.");
    CheckTrue("changes", t2.Changes?.StartsWith("1. Used the longer ultimate edition", StringComparison.Ordinal) == true, Short(t2.Changes));
    CheckTrue("changes end", t2.Changes?.EndsWith("111. New end credits music.", StringComparison.Ordinal) == true, Short(t2.Changes?[^40..]));
}

// ---------- MRDb search ----------
var searchFile = Path.Combine(samples, "mrdb-search-terminator.raw.html");
if (File.Exists(searchFile))
{
    Console.WriteLine("MRDb search: Terminator");
    var (mrdbHits, mrdbPages) = MrdbParser.ParseSearch(File.ReadAllText(searchFile));
    Console.WriteLine($"  {mrdbHits.Count} hits, {mrdbPages} pages");
    foreach (var h in mrdbHits.Take(3))
    {
        Console.WriteLine($"  [{h.Id}] {h.Title} by {h.Faneditor} from {h.OriginalTitle} ({h.Category}, {h.ReleaseDate:yyyy-MM-dd}) {h.ImageUrl}");
    }

    CheckTrue("mrdb hits", mrdbHits.Count >= 10, mrdbHits.Count.ToString());
    Check("mrdb pages", mrdbPages, 4);
    var m0 = mrdbHits[0];
    Check("mrdb hit id", m0.Id, "15");
    Check("mrdb hit title", m0.Title, "Terminator: The Resistance Cut");
    Check("mrdb hit editor", m0.Faneditor, "skyblue");
    Check("mrdb hit original", m0.OriginalTitle, "The Terminator (1984)");
    Check("mrdb hit type", m0.Category, "Extended Edition");
    Check("mrdb hit date", m0.ReleaseDate, new DateTime(2023, 3, 1, 0, 0, 0, DateTimeKind.Utc));
    Check("mrdb hit image", m0.ImageUrl, "https://moviesremastered.com/images/15-posterart.jpg");
    CheckTrue("mrdb hit synopsis", m0.Synopsis?.StartsWith("There are changes", StringComparison.Ordinal) == true);
}

// ---------- page kind detection ----------
Console.WriteLine("Page kind detection");
CheckTrue("ifdb detail detected", IfdbParser.IsDetailPage(HtmlParser.Parse(Load("ifdb-detail-predator2.html"))));
CheckTrue("ifdb search not detail", !IfdbParser.IsDetailPage(HtmlParser.Parse(Load("ifdb-search-alien.html"))));
CheckTrue("mrdb detail detected", MrdbParser.IsDetailPage(HtmlParser.Parse(Load("mrdb-detail-t2.html"))));
CheckTrue("mrdb hub not detail", !MrdbParser.IsDetailPage(HtmlParser.Parse(Load("mrdb-hub.html"))));
Check("mrdb hub detail parse", MrdbParser.ParseDetail(Load("mrdb-hub.html")), null);

// ---------- value parsers ----------
Console.WriteLine("Value parsers");
Check("date Sep", ValueParsers.ParseDate("Sep 2024"), new DateTime(2024, 9, 1, 0, 0, 0, DateTimeKind.Utc));
Check("date june", ValueParsers.ParseDate("june 2025"), new DateTime(2025, 6, 1, 0, 0, 0, DateTimeKind.Utc));
Check("date Dec", ValueParsers.ParseDate("Dec 2026"), new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));
Check("date 1st", ValueParsers.ParseDate("1st March 2023"), new DateTime(2023, 3, 1, 0, 0, 0, DateTimeKind.Utc));
Check("date 22nd", ValueParsers.ParseDate("22nd February 2020"), new DateTime(2020, 2, 22, 0, 0, 0, DateTimeKind.Utc));
Check("date year", ValueParsers.ParseDate("1990"), new DateTime(1990, 1, 1, 0, 0, 0, DateTimeKind.Utc));
Check("date junk", ValueParsers.ParseDate("soon"), null);
Check("min plain", ValueParsers.ParseMinutes("116"), 116);
Check("min words", ValueParsers.ParseMinutes("253 minutes"), 253);
Check("min hms", ValueParsers.ParseMinutes("2h:17m:0s"), 137);
Check("min hm", ValueParsers.ParseMinutes("0h:2m:0s"), 2);
Check("min secs round", ValueParsers.ParseMinutes("1h:30m:45s"), 91);
Check("rating zero is none", ValueParsers.ParseRating("0.0"), null);
Check("rating na", ValueParsers.ParseRating("N/A"), null);
Check("norm amp", ValueParsers.NormalizeTitle("Bill & Ted's  Excellent—Adventure"), "bill and teds excellent adventure");
CheckTrue("similar near", ValueParsers.TitleSimilarity("Predator 2 Refined", "Predator 2 - Refined") > 0.99);
CheckTrue("similar far", ValueParsers.TitleSimilarity("Predator 2 Refined", "Predator III") < 0.6);

Check("clean year", ValueParsers.CleanSearchTitle("Terminator 2 Dehanced Edition (2024)", out var y1), "Terminator 2 Dehanced Edition");
Check("clean year value", y1, 2024);
Check("clean id tag", ValueParsers.CleanSearchTitle("Predator 2 Refined [ifdbid-30273]", out _), "Predator 2 Refined");
Check("clean dots", ValueParsers.CleanSearchTitle("Alien.3.The.Legacy.Cut.(2025)", out var y2), "Alien 3 The Legacy Cut");
Check("clean dots year", y2, 2025);
Check("clean keeps colon", ValueParsers.CleanSearchTitle("Star Wars: Sands of Time", out _), "Star Wars: Sands of Time");

// ---------- image header sizes ----------
Console.WriteLine("Image sizes");
byte[] png = new byte[33];
new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0x0A, 0x00, 0, 0, 0x0F, 0x18 }.CopyTo(png, 0);
CheckTrue("png size", ImageSize.TryRead(png, out var pw, out var ph) && pw == 2560 && ph == 3864, $"{pw}x{ph}");

// JPEG: SOI, an APP0 segment, then SOF2 (progressive) with height 430, width 286.
byte[] jpg =
{
    0xFF, 0xD8,
    0xFF, 0xE0, 0x00, 0x10, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, 0, 0, 1, 0, 1, 0, 0,
    0xFF, 0xC2, 0x00, 0x11, 0x08, 0x01, 0xAE, 0x01, 0x1E, 0x03, 1, 0x22, 0, 2, 0x11, 1, 3, 0x11, 1,
    0xFF, 0xD9,
};
CheckTrue("jpeg size", ImageSize.TryRead(jpg, out var jw, out var jh) && jw == 286 && jh == 430, $"{jw}x{jh}");
CheckTrue("junk is not an image", !ImageSize.TryRead(System.Text.Encoding.ASCII.GetBytes("<!DOCTYPE html><html><body>404</body></html>"), out _, out _));

// Live poster check against real files (opt-in: set FANEDIT_LIVE=1).
if (Environment.GetEnvironmentVariable("FANEDIT_LIVE") == "1")
{
    Console.WriteLine("Live poster sizes (moviesremastered.com)");
    using var http = new HttpClient();
    http.DefaultRequestHeaders.UserAgent.ParseAdd("JellyfinFaneditMetadata/selftest");
    var expected = new Dictionary<string, string>
    {
        ["https://moviesremastered.com/images/12362-posterart.jpg"] = "2560x3864",
        ["https://moviesremastered.com/images/mi/816-posterart.jpg"] = "286x430",
        ["https://moviesremastered.com/images/816-posterart.jpg"] = "200x276",
    };
    foreach (var (url, size) in expected)
    {
        var bytes = await http.GetByteArrayAsync(url);
        var ok = ImageSize.TryRead(bytes, out var w, out var h);
        Console.WriteLine($"  {w}x{h} {url}");
        CheckTrue("live " + url, ok && $"{w}x{h}" == size, $"got {w}x{h}, expected {size}");
        await Task.Delay(1500);
    }
}

Console.WriteLine(failures == 0 ? $"PASS ({checks} checks)" : $"FAILED {failures} of {checks} checks");
return failures == 0 ? 0 : 1;
