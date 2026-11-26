using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.FaneditMetadata.Configuration;

/// <summary>Plugin settings, edited on the plugin's settings page.</summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Gets or sets a value indicating whether to fetch IFDB pages from fanedit.org directly.
    /// Cloudflare usually blocks servers, so imported pages are the main IFDB path.</summary>
    public bool IfdbLiveFetch { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether to fetch MoviesRemastered pages directly.</summary>
    public bool MrdbLiveFetch { get; set; } = true;

    /// <summary>Gets or sets the minimum gap between two requests to the same site, in milliseconds.</summary>
    public int RequestDelayMs { get; set; } = 2000;

    /// <summary>Gets or sets how long fetched pages and records are reused before fetching again, in hours.</summary>
    public int CacheHours { get; set; } = 168;

    /// <summary>Gets or sets a value indicating whether IFDB's unapproved listings can be matched automatically.</summary>
    public bool IncludeUnapproved { get; set; } = true;

    /// <summary>Gets or sets how close a title must be (0–1) for an automatic match.</summary>
    public double MinimumTitleSimilarity { get; set; } = 0.85;

    /// <summary>Gets or sets a value indicating whether the faneditor intention is added to the overview.</summary>
    public bool OverviewIncludeIntention { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the change list is added to the overview.</summary>
    public bool OverviewIncludeChanges { get; set; }

    /// <summary>Gets or sets a value indicating whether runtime, time cut and time added are added to the overview.</summary>
    public bool OverviewIncludeStats { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether to set a tagline such as "FanFix by X · from Predator 2".</summary>
    public bool SetTagline { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether faneditors are credited as Director
    /// (shown on the item page) rather than Editor.</summary>
    public bool FaneditorAsDirector { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the year shown is the original film's
    /// rather than the fanedit's release year.</summary>
    public bool UseOriginalYear { get; set; }

    /// <summary>Gets or sets a value indicating whether fanedit type, franchise and awards become tags.</summary>
    public bool AddTags { get; set; } = true;
}
