using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Jellyfin.Data.Enums;
using Jellyfin.Plugin.FaneditMetadata.Configuration;
using Jellyfin.Plugin.FaneditMetadata.Parsing;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.FaneditMetadata.Providers;

/// <summary>Turns a fanedit record into Jellyfin movie fields.</summary>
public static class MetadataMapper
{
    /// <summary>Copies the record onto a movie (new or existing) and returns the people to credit.</summary>
    public static List<PersonInfo> Apply(FaneditRecord r, BaseItem movie, PluginConfiguration config)
    {
        movie.Name = r.Title;
        if (r.OriginalTitles.Count > 0)
        {
            movie.OriginalTitle = string.Join(" / ", r.OriginalTitles);
        }

        movie.Overview = BuildOverview(r, config);

        if (config.SetTagline)
        {
            movie.Tagline = BuildTagline(r);
        }

        if (r.Genres.Count > 0)
        {
            movie.Genres = r.Genres.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        if (config.AddTags)
        {
            var tags = new List<string> { "Fanedit" };
            if (!string.IsNullOrWhiteSpace(r.FaneditType))
            {
                tags.Add(r.FaneditType);
            }

            tags.AddRange(r.Franchises);
            tags.AddRange(r.Awards);
            if (r.IsUnapproved)
            {
                tags.Add("Unapproved fanedit");
            }

            movie.Tags = movie.Tags.Concat(tags).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        var year = config.UseOriginalYear && r.OriginalYear is not null ? r.OriginalYear : r.ReleaseDate?.Year;
        if (config.UseOriginalYear && r.OriginalYear is not null)
        {
            movie.PremiereDate = new DateTime(r.OriginalYear.Value, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        }
        else if (r.ReleaseDate is not null)
        {
            movie.PremiereDate = r.ReleaseDate;
        }

        if (year is not null)
        {
            movie.ProductionYear = year;
        }

        if (r.UserRating is not null)
        {
            movie.CommunityRating = r.UserRating;
        }

        if (r.ReviewerRating is not null)
        {
            movie.CriticRating = r.ReviewerRating * 10;
        }

        if (!string.IsNullOrWhiteSpace(r.Certificate))
        {
            movie.OfficialRating = r.Certificate;
        }

        if (r.RuntimeMinutes is > 0 && movie.RunTimeTicks is null or 0)
        {
            movie.RunTimeTicks = TimeSpan.FromMinutes(r.RuntimeMinutes.Value).Ticks;
        }

        movie.SetProviderId(FaneditService.ProviderKey(r.Source), r.Id);

        var kind = config.FaneditorAsDirector ? PersonKind.Director : PersonKind.Editor;
        return r.Faneditors
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(n => new PersonInfo { Name = n.Trim(), Type = kind, Role = "Faneditor" })
            .ToList();
    }

    public static Movie ToMovie(FaneditRecord r, PluginConfiguration config, out List<PersonInfo> people)
    {
        var movie = new Movie();
        people = Apply(r, movie, config);
        return movie;
    }

    public static string BuildTagline(FaneditRecord r)
    {
        var sb = new StringBuilder();
        sb.Append(string.IsNullOrWhiteSpace(r.FaneditType) ? "Fanedit" : r.FaneditType);
        if (r.Faneditors.Count > 0)
        {
            sb.Append(" by ").Append(string.Join(" & ", r.Faneditors));
        }

        if (r.OriginalTitles.Count > 0)
        {
            sb.Append(" · from ").Append(string.Join(" / ", r.OriginalTitles));
            if (r.OriginalYear is not null && !r.OriginalTitles[0].Contains(r.OriginalYear.Value.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
            {
                sb.Append(" (").Append(r.OriginalYear.Value.ToString(CultureInfo.InvariantCulture)).Append(')');
            }
        }

        return sb.ToString();
    }

    public static string BuildOverview(FaneditRecord r, PluginConfiguration config)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(r.Synopsis))
        {
            parts.Add(r.Synopsis.Trim());
        }

        if (config.OverviewIncludeIntention && !string.IsNullOrWhiteSpace(r.Intention) &&
            !string.Equals(r.Intention.Trim(), r.Synopsis?.Trim(), StringComparison.Ordinal))
        {
            parts.Add("Intention:\n" + r.Intention.Trim());
        }

        if (config.OverviewIncludeStats)
        {
            var stats = new List<string>();
            if (r.RuntimeMinutes is > 0)
            {
                stats.Add($"Runtime {r.RuntimeMinutes} min");
            }

            if (r.OriginalRuntimeMinutes is > 0)
            {
                stats.Add($"original {r.OriginalRuntimeMinutes} min");
            }

            if (r.TimeCutMinutes is > 0)
            {
                stats.Add($"{r.TimeCutMinutes} min cut");
            }

            if (r.TimeAddedMinutes is > 0)
            {
                stats.Add($"{r.TimeAddedMinutes} min added");
            }

            if (stats.Count > 0)
            {
                parts.Add(string.Join(" · ", stats));
            }
        }

        if (config.OverviewIncludeChanges && !string.IsNullOrWhiteSpace(r.Changes))
        {
            parts.Add("Changes:\n" + r.Changes.Trim());
        }

        parts.Add(r.Source == FaneditSource.Ifdb ? $"Source: IFDB – {r.Url}" : $"Source: MoviesRemastered – {r.Url}");
        return string.Join("\n\n", parts);
    }
}
