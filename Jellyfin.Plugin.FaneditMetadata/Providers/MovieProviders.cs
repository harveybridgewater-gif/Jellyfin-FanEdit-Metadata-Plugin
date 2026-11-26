using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.FaneditMetadata.Parsing;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;

namespace Jellyfin.Plugin.FaneditMetadata.Providers;

/// <summary>Shared metadata provider for both fanedit databases.</summary>
public abstract class FaneditMovieProvider : IRemoteMetadataProvider<Movie, MovieInfo>, IHasOrder
{
    private readonly FaneditService _service;

    protected FaneditMovieProvider(FaneditService service) => _service = service;

    public abstract string Name { get; }

    public int Order => 0;

    protected abstract FaneditSource Source { get; }

    private string Key => FaneditService.ProviderKey(Source);

    public async Task<IEnumerable<RemoteSearchResult>> GetSearchResults(MovieInfo searchInfo, CancellationToken cancellationToken)
    {
        searchInfo.ProviderIds.TryGetValue(Key, out var id);
        id ??= FaneditService.IdFromPath(Source, searchInfo.Path);
        if (!string.IsNullOrWhiteSpace(id))
        {
            var record = await _service.GetRecordAsync(Source, id, cancellationToken).ConfigureAwait(false);
            return record is null ? Enumerable.Empty<RemoteSearchResult>() : new[] { ToResult(record) };
        }

        var query = ValueParsers.CleanSearchTitle(searchInfo.Name, out _);
        var hits = await _service.SearchAsync(Source, query, cancellationToken).ConfigureAwait(false);
        return hits.Select(h =>
        {
            var result = new RemoteSearchResult
            {
                Name = h.Title,
                ProductionYear = h.ReleaseDate?.Year,
                PremiereDate = h.ReleaseDate,
                ImageUrl = h.ImageUrl,
                Overview = BuildHitOverview(h),
                SearchProviderName = Name,
            };
            result.SetProviderId(Key, h.Id);
            return result;
        }).ToList();
    }

    public async Task<MetadataResult<Movie>> GetMetadata(MovieInfo info, CancellationToken cancellationToken)
    {
        var result = new MetadataResult<Movie>();
        info.ProviderIds.TryGetValue(Key, out var existing);
        var id = await _service.ResolveIdAsync(Source, existing, info.Path, info.Name, info.Year, cancellationToken).ConfigureAwait(false);
        if (id is null)
        {
            return result;
        }

        var record = await _service.GetRecordAsync(Source, id, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return result;
        }

        result.Item = MetadataMapper.ToMovie(record, Plugin.Config, out var people);
        foreach (var person in people)
        {
            result.AddPerson(person);
        }

        result.HasMetadata = true;
        result.QueriedById = existing is not null;
        result.Provider = Name;
        return result;
    }

    public Task<HttpResponseMessage> GetImageResponse(string url, CancellationToken cancellationToken) =>
        _service.Client.GetImageAsync(url, cancellationToken);

    private RemoteSearchResult ToResult(FaneditRecord record)
    {
        var result = new RemoteSearchResult
        {
            Name = record.Title,
            ProductionYear = record.ReleaseDate?.Year,
            PremiereDate = record.ReleaseDate,
            ImageUrl = record.PosterUrl,
            Overview = record.Synopsis,
            SearchProviderName = Name,
        };
        result.SetProviderId(Key, record.Id);
        return result;
    }

    private static string BuildHitOverview(FaneditSearchHit h)
    {
        var head = string.Join(" · ", new[]
        {
            h.Category,
            h.Faneditor is null ? null : "by " + h.Faneditor,
            h.OriginalTitle is null ? null : "from " + h.OriginalTitle,
        }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return string.IsNullOrWhiteSpace(h.Synopsis) ? head : $"{head}\n{h.Synopsis}";
    }
}

/// <summary>Internet Fanedit Database (fanedit.org).</summary>
public sealed class IfdbMovieProvider : FaneditMovieProvider
{
    public IfdbMovieProvider(FaneditService service)
        : base(service)
    {
    }

    public override string Name => "IFDB (fanedit.org)";

    protected override FaneditSource Source => FaneditSource.Ifdb;
}

/// <summary>MoviesRemastered (MRDb).</summary>
public sealed class MrdbMovieProvider : FaneditMovieProvider
{
    public MrdbMovieProvider(FaneditService service)
        : base(service)
    {
    }

    public override string Name => "MoviesRemastered";

    protected override FaneditSource Source => FaneditSource.Mrdb;
}
