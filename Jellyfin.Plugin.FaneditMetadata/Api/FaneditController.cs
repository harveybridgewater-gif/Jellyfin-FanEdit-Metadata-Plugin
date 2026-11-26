using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Net.Http;
using System.Net.Mime;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.FaneditMetadata.Net;
using Jellyfin.Plugin.FaneditMetadata.Parsing;
using Jellyfin.Plugin.FaneditMetadata.Providers;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.FaneditMetadata.Api;

/// <summary>Endpoints for the plugin's settings and matcher pages. Administrators only.</summary>
[ApiController]
[Route("FaneditMetadata")]
[Authorize(Policy = "RequiresElevation")]
[Produces(MediaTypeNames.Application.Json)]
public class FaneditController : ControllerBase
{
    private const int MaxHtmlLength = 8 * 1024 * 1024;

    private readonly FaneditService _service;
    private readonly ILibraryManager _libraryManager;
    private readonly IProviderManager _providerManager;
    private readonly ILogger<FaneditController> _logger;

    public FaneditController(FaneditService service, ILibraryManager libraryManager, IProviderManager providerManager, ILogger<FaneditController> logger)
    {
        _service = service;
        _libraryManager = libraryManager;
        _providerManager = providerManager;
        _logger = logger;
    }

    /// <summary>Fetches one known page from the site, bypassing the cache, and reports what happened.</summary>
    [HttpGet("Test")]
    public async Task<ActionResult<TestResult>> Test([FromQuery, Required] FaneditSource source, CancellationToken cancellationToken)
    {
        var url = source == FaneditSource.Ifdb ? IfdbParser.DetailUrl("30273") : MrdbParser.DetailUrl("10568");
        try
        {
            var html = await _service.Client.GetPageAsync(url, false, cancellationToken).ConfigureAwait(false);
            var record = source == FaneditSource.Ifdb ? IfdbParser.ParseDetail(html, url) : MrdbParser.ParseDetail(html, url);
            return record is null
                ? new TestResult(false, $"The page loaded but could not be read. The site layout may have changed. ({url})")
                : new TestResult(true, $"OK – read \"{record.Title}\" by {string.Join(", ", record.Faneditors)}.");
        }
        catch (SiteBlockedException ex)
        {
            var hint = source == FaneditSource.Ifdb
                ? " Use the Fanedit Matcher page (Send to Jellyfin bookmark) or upload saved pages instead."
                : string.Empty;
            return new TestResult(false, ex.Message + "." + hint);
        }
        catch (HttpRequestException ex)
        {
            return new TestResult(false, $"Could not connect: {ex.Message}");
        }
    }

    /// <summary>Lists movies for the matcher, optionally filtered by name.</summary>
    [HttpGet("Items")]
    public ActionResult<IEnumerable<ItemSummary>> Items([FromQuery] string? search, [FromQuery] bool unmatchedOnly = false, [FromQuery] int limit = 60)
    {
        var query = new InternalItemsQuery
        {
            IncludeItemTypes = new[] { BaseItemKind.Movie },
            Recursive = true,
            SearchTerm = string.IsNullOrWhiteSpace(search) ? null : search.Trim(),
            Limit = unmatchedOnly ? null : Math.Clamp(limit, 1, 500),
            IsVirtualItem = false,
        };

        var items = _libraryManager.GetItemList(query)
            .Select(i => new ItemSummary(
                i.Id,
                i.Name,
                i.ProductionYear,
                i.Path,
                i.GetProviderId(FaneditService.IfdbKey),
                i.GetProviderId(FaneditService.MrdbKey),
                i.HasImage(ImageType.Primary)))
            .Where(i => !unmatchedOnly || (i.Ifdb is null && i.Mrdb is null))
            .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Clamp(limit, 1, 500))
            .ToList();
        return items;
    }

    /// <summary>Parses a page sent from the user's browser without saving it.</summary>
    [HttpPost("Preview")]
    [Consumes(MediaTypeNames.Application.Json)]
    public ActionResult<FaneditRecord> Preview([FromBody, Required] PageRequest request)
    {
        if (!TryParse(request, out var record, out var error))
        {
            return BadRequest(new { error });
        }

        return record!;
    }

    /// <summary>
    /// Saves a page sent from the user's browser and, when an item is given, applies it to that
    /// movie straight away (fields, faneditor, poster and the provider id).
    /// </summary>
    [HttpPost("Import")]
    [Consumes(MediaTypeNames.Application.Json)]
    public async Task<ActionResult<ImportResult>> Import([FromBody, Required] PageRequest request, CancellationToken cancellationToken)
    {
        if (!TryParse(request, out var record, out var error))
        {
            return BadRequest(new { error });
        }

        _service.Store.Save(record!, imported: true);
        if (request.ItemId is null || request.ItemId == Guid.Empty)
        {
            return new ImportResult(record!, null, "Saved. Films with this title or id will use it on their next metadata refresh.");
        }

        if (_libraryManager.GetItemById(request.ItemId.Value) is not Movie movie)
        {
            return NotFound(new { error = "That library item was not found or is not a movie." });
        }

        var message = await ApplyAsync(record!, movie, cancellationToken).ConfigureAwait(false);
        return new ImportResult(record!, movie.Id, message);
    }

    /// <summary>Applies an already stored record to a movie (used by "Use this" in search results).</summary>
    [HttpPost("Apply")]
    public async Task<ActionResult<ImportResult>> Apply([FromQuery, Required] FaneditSource source, [FromQuery, Required] string id, [FromQuery, Required] Guid itemId, CancellationToken cancellationToken)
    {
        var record = await _service.GetRecordAsync(source, id, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return NotFound(new { error = $"No {source} record {id} is stored and it could not be fetched." });
        }

        if (_libraryManager.GetItemById(itemId) is not Movie movie)
        {
            return NotFound(new { error = "That library item was not found or is not a movie." });
        }

        var message = await ApplyAsync(record, movie, cancellationToken).ConfigureAwait(false);
        return new ImportResult(record, movie.Id, message);
    }

    /// <summary>Searches stored records and, where the site allows it, the site itself.</summary>
    [HttpGet("Search")]
    public async Task<ActionResult<IEnumerable<FaneditSearchHit>>> Search([FromQuery, Required] FaneditSource source, [FromQuery, Required] string title, CancellationToken cancellationToken)
    {
        var hits = await _service.SearchAsync(source, title, cancellationToken).ConfigureAwait(false);
        return hits.Take(30).ToList();
    }

    /// <summary>Lists stored records.</summary>
    [HttpGet("Records")]
    public ActionResult<IEnumerable<RecordSummary>> Records() =>
        _service.Store.All()
            .Select(s => new RecordSummary(s.Record.Source, s.Record.Id, s.Record.Title, s.Record.Faneditors.FirstOrDefault(), s.Record.Url, s.Imported, s.SavedUtc))
            .ToList();

    [HttpDelete("Records/{source}/{id}")]
    public ActionResult DeleteRecord([FromRoute] FaneditSource source, [FromRoute] string id) =>
        _service.Store.Delete(source, id) ? NoContent() : NotFound();

    private static bool TryParse(PageRequest request, out FaneditRecord? record, out string error)
    {
        record = null;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(request.Html))
        {
            error = "No page was received.";
            return false;
        }

        if (request.Html.Length > MaxHtmlLength)
        {
            error = "The page is too large.";
            return false;
        }

        record = FaneditService.ParseAnyDetail(request.Html, request.Url);
        if (record is null)
        {
            error = "This doesn't look like a fanedit page from IFDB or MoviesRemastered. Open the fanedit's own page (not a search or list page) and send it again.";
            return false;
        }

        return true;
    }

    private async Task<string> ApplyAsync(FaneditRecord record, Movie movie, CancellationToken cancellationToken)
    {
        var people = MetadataMapper.Apply(record, movie, Plugin.Config);
        await movie.UpdateToRepositoryAsync(ItemUpdateType.MetadataEdit, cancellationToken).ConfigureAwait(false);

        // Keep cast credits from other sources and replace only the faneditor credits.
        var existing = _libraryManager.GetPeople(movie)
            .Where(p => !string.Equals(p.Role, "Faneditor", StringComparison.OrdinalIgnoreCase))
            .ToList();
        existing.AddRange(people);
        await _libraryManager.UpdatePeopleAsync(movie, existing, cancellationToken).ConfigureAwait(false);

        var message = $"Applied \"{record.Title}\" to {movie.Name}.";
        var poster = (await _service.GetPosterOptionsAsync(record, cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (poster is not null)
        {
            try
            {
                await _providerManager.SaveImage(movie, poster.Url, ImageType.Primary, null, cancellationToken).ConfigureAwait(false);
                await movie.UpdateToRepositoryAsync(ItemUpdateType.ImageUpdate, cancellationToken).ConfigureAwait(false);
                message += poster.Width > 0 ? $" Poster updated ({poster.Width}×{poster.Height})." : " Poster updated.";
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or System.IO.IOException)
            {
                _logger.LogWarning(ex, "Fanedit Metadata: poster download failed for {Url}", poster.Url);
                message += " The poster could not be downloaded.";
            }
        }

        return message;
    }
}

public sealed class PageRequest
{
    public string Html { get; set; } = string.Empty;

    public string? Url { get; set; }

    public Guid? ItemId { get; set; }
}

public sealed record TestResult(bool Ok, string Message);

public sealed record ItemSummary(Guid Id, string Name, int? Year, string? Path, string? Ifdb, string? Mrdb, bool HasPoster);

public sealed record ImportResult(FaneditRecord Record, Guid? ItemId, string Message);

public sealed record RecordSummary(FaneditSource Source, string Id, string Title, string? Faneditor, string Url, bool Imported, DateTime SavedUtc);
