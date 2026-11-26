using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.FaneditMetadata.Parsing;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;

namespace Jellyfin.Plugin.FaneditMetadata.Providers;

/// <summary>Poster from the fanedit's page.</summary>
public abstract class FaneditImageProvider : IRemoteImageProvider, IHasOrder
{
    private readonly FaneditService _service;

    protected FaneditImageProvider(FaneditService service) => _service = service;

    public abstract string Name { get; }

    public int Order => 0;

    protected abstract FaneditSource Source { get; }

    public bool Supports(BaseItem item) => item is Movie;

    public IEnumerable<ImageType> GetSupportedImages(BaseItem item) => new[] { ImageType.Primary };

    public async Task<IEnumerable<RemoteImageInfo>> GetImages(BaseItem item, CancellationToken cancellationToken)
    {
        var id = item.GetProviderId(FaneditService.ProviderKey(Source));
        if (string.IsNullOrWhiteSpace(id))
        {
            return Enumerable.Empty<RemoteImageInfo>();
        }

        var record = await _service.GetRecordAsync(Source, id, cancellationToken).ConfigureAwait(false);
        if (record is null)
        {
            return Enumerable.Empty<RemoteImageInfo>();
        }

        // Largest first, so automatic refreshes take the sharpest poster.
        var options = await _service.GetPosterOptionsAsync(record, cancellationToken).ConfigureAwait(false);
        return options.Select(o => new RemoteImageInfo
        {
            ProviderName = Name,
            Url = o.Url,
            Type = ImageType.Primary,
            Language = "en",
            Width = o.Width > 0 ? o.Width : null,
            Height = o.Height > 0 ? o.Height : null,
        }).ToList();
    }

    public Task<HttpResponseMessage> GetImageResponse(string url, CancellationToken cancellationToken) =>
        _service.Client.GetImageAsync(url, cancellationToken);
}

public sealed class IfdbImageProvider : FaneditImageProvider
{
    public IfdbImageProvider(FaneditService service)
        : base(service)
    {
    }

    public override string Name => "IFDB (fanedit.org)";

    protected override FaneditSource Source => FaneditSource.Ifdb;
}

public sealed class MrdbImageProvider : FaneditImageProvider
{
    public MrdbImageProvider(FaneditService service)
        : base(service)
    {
    }

    public override string Name => "MoviesRemastered";

    protected override FaneditSource Source => FaneditSource.Mrdb;
}

/// <summary>Adds an "IFDB" id field to the movie's Identify and Edit Metadata dialogs.</summary>
public sealed class IfdbExternalId : IExternalId
{
    public string ProviderName => "IFDB";

    public string Key => FaneditService.IfdbKey;

    public ExternalIdMediaType? Type => ExternalIdMediaType.Movie;

    public bool Supports(IHasProviderIds item) => item is Movie;
}

/// <summary>Adds a "MoviesRemastered" id field to the movie's dialogs.</summary>
public sealed class MrdbExternalId : IExternalId
{
    public string ProviderName => "MoviesRemastered";

    public string Key => FaneditService.MrdbKey;

    public ExternalIdMediaType? Type => ExternalIdMediaType.Movie;

    public bool Supports(IHasProviderIds item) => item is Movie;
}

/// <summary>Link to the IFDB page on the movie's detail page.</summary>
public sealed class IfdbExternalUrlProvider : IExternalUrlProvider
{
    public string Name => "IFDB";

    public IEnumerable<string> GetExternalUrls(BaseItem item)
    {
        var id = item.GetProviderId(FaneditService.IfdbKey);
        if (item is Movie && !string.IsNullOrWhiteSpace(id))
        {
            yield return IfdbParser.DetailUrl(id);
        }
    }
}

/// <summary>Link to the MoviesRemastered page on the movie's detail page.</summary>
public sealed class MrdbExternalUrlProvider : IExternalUrlProvider
{
    public string Name => "MoviesRemastered";

    public IEnumerable<string> GetExternalUrls(BaseItem item)
    {
        var id = item.GetProviderId(FaneditService.MrdbKey);
        if (item is Movie && !string.IsNullOrWhiteSpace(id))
        {
            yield return MrdbParser.DetailUrl(id);
        }
    }
}
