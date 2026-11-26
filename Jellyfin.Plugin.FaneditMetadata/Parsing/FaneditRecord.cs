using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.FaneditMetadata.Parsing;

/// <summary>Which database a record came from.</summary>
public enum FaneditSource
{
    Ifdb,
    Mrdb,
}

/// <summary>Everything read from one fanedit's detail page, independent of Jellyfin.</summary>
public sealed class FaneditRecord
{
    public FaneditSource Source { get; set; }

    /// <summary>Gets or sets the site's own id (IFDB WordPress post id, MRDb movieinfo id).</summary>
    public string Id { get; set; } = string.Empty;

    public string Url { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public List<string> Faneditors { get; } = new();

    /// <summary>Gets the source films or shows the edit is made from.</summary>
    public List<string> OriginalTitles { get; } = new();

    public List<string> Genres { get; } = new();

    public List<string> Franchises { get; } = new();

    public string? FaneditType { get; set; }

    /// <summary>Gets or sets the listing category, e.g. "Unapproved Fanedits".</summary>
    public string? Category { get; set; }

    public List<string> Awards { get; } = new();

    public DateTime? ReleaseDate { get; set; }

    /// <summary>Gets or sets the release year of the original film or show.</summary>
    public int? OriginalYear { get; set; }

    public int? RuntimeMinutes { get; set; }

    public int? OriginalRuntimeMinutes { get; set; }

    public int? TimeCutMinutes { get; set; }

    public int? TimeAddedMinutes { get; set; }

    public string? Synopsis { get; set; }

    public string? Intention { get; set; }

    public string? Changes { get; set; }

    public string? Notes { get; set; }

    public string? PosterUrl { get; set; }

    /// <summary>Gets every poster file the page links to (MoviesRemastered has several sizes);
    /// the best one is chosen by measuring them.</summary>
    public List<string> PosterCandidates { get; } = new();

    /// <summary>Gets or sets the IMDb id of the original film, when the page links to it.</summary>
    public string? OriginalImdbId { get; set; }

    /// <summary>Gets or sets the community rating out of 10.</summary>
    public float? UserRating { get; set; }

    public int? UserRatingCount { get; set; }

    /// <summary>Gets or sets the IFDB "Trusted Reviewer" rating out of 10.</summary>
    public float? ReviewerRating { get; set; }

    /// <summary>Gets or sets the age certificate (MRDb only), e.g. "18".</summary>
    public string? Certificate { get; set; }

    public string? Language { get; set; }

    /// <summary>Gets a value indicating whether IFDB lists this as an unapproved fanedit.</summary>
    public bool IsUnapproved =>
        Category is not null && Category.Contains("Unapproved", StringComparison.OrdinalIgnoreCase);
}

/// <summary>One row of a search results page.</summary>
public sealed class FaneditSearchHit
{
    public FaneditSource Source { get; set; }

    public string Id { get; set; } = string.Empty;

    public string Url { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;

    public string? Faneditor { get; set; }

    public string? OriginalTitle { get; set; }

    public string? Category { get; set; }

    public DateTime? ReleaseDate { get; set; }

    public string? Synopsis { get; set; }

    public string? ImageUrl { get; set; }

    public bool IsUnapproved =>
        Category is not null && Category.Contains("Unapproved", StringComparison.OrdinalIgnoreCase);
}
