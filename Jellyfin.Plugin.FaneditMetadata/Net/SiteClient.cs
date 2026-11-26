using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Net;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.FaneditMetadata.Net;

/// <summary>Thrown when a site answers with a bot challenge or refuses the request.</summary>
public sealed class SiteBlockedException : Exception
{
    public SiteBlockedException(string host, int status, string reason)
        : base($"{host} refused the request ({status}): {reason}")
    {
        Host = host;
        Status = status;
    }

    public string Host { get; }

    public int Status { get; }
}

/// <summary>
/// Polite HTTP access to the two sites: one request at a time per site with a minimum gap,
/// an honest user agent, a page cache on disk, and clear detection of Cloudflare challenges
/// (which are reported, never worked around).
/// </summary>
public sealed class SiteClient
{
    private static readonly string UserAgent =
        $"JellyfinFaneditMetadata/{typeof(SiteClient).Assembly.GetName().Version?.ToString(3)} (Jellyfin plugin; personal library metadata)";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<SiteClient> _logger;
    private readonly string _cacheDir;
    private readonly ConcurrentDictionary<string, HostGate> _gates = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTime> _blockedUntil = new(StringComparer.OrdinalIgnoreCase);

    public SiteClient(IHttpClientFactory httpClientFactory, IApplicationPaths paths, ILogger<SiteClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _cacheDir = Path.Combine(paths.CachePath, "fanedit-metadata", "pages");
    }

    /// <summary>Gets a page's HTML, from the disk cache when it is fresh enough.</summary>
    public async Task<string> GetPageAsync(string url, bool allowCache, CancellationToken cancellationToken)
    {
        var cacheFile = Path.Combine(_cacheDir, Hash(url) + ".html");
        var maxAge = TimeSpan.FromHours(Math.Max(0, Plugin.Config.CacheHours));
        if (allowCache && File.Exists(cacheFile) && DateTime.UtcNow - File.GetLastWriteTimeUtc(cacheFile) < maxAge)
        {
            return await File.ReadAllTextAsync(cacheFile, cancellationToken).ConfigureAwait(false);
        }

        var uri = new Uri(url);

        // After a challenge, don't keep knocking for a while: it never helps and is impolite.
        if (allowCache && _blockedUntil.TryGetValue(uri.Host, out var until) && DateTime.UtcNow < until)
        {
            throw new SiteBlockedException(uri.Host, 403, "blocked earlier; waiting before trying again");
        }

        using var response = await SendAsync(uri, "text/html,application/xhtml+xml", cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var reason = BlockReason(response, body);
        if (reason is not null)
        {
            _blockedUntil[uri.Host] = DateTime.UtcNow.AddMinutes(30);
            _logger.LogWarning("Fanedit Metadata: {Host} refused {Url} ({Status}): {Reason}", uri.Host, url, (int)response.StatusCode, reason);
            throw new SiteBlockedException(uri.Host, (int)response.StatusCode, reason);
        }

        response.EnsureSuccessStatusCode();
        _blockedUntil.TryRemove(uri.Host, out _);

        Directory.CreateDirectory(_cacheDir);
        await File.WriteAllTextAsync(cacheFile, body, cancellationToken).ConfigureAwait(false);
        return body;
    }

    /// <summary>Gets an image response for Jellyfin to download.</summary>
    public Task<HttpResponseMessage> GetImageAsync(string url, CancellationToken cancellationToken) =>
        SendAsync(new Uri(url), "image/avif,image/webp,image/*,*/*;q=0.8", cancellationToken);

    private async Task<HttpResponseMessage> SendAsync(Uri uri, string accept, CancellationToken cancellationToken)
    {
        var gate = _gates.GetOrAdd(uri.Host, _ => new HostGate());
        await gate.Lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var wait = gate.LastRequest + TimeSpan.FromMilliseconds(Math.Max(0, Plugin.Config.RequestDelayMs)) - DateTime.UtcNow;
            if (wait > TimeSpan.Zero)
            {
                await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.Clear();
            request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            request.Headers.Accept.Clear();
            request.Headers.Accept.ParseAdd(accept);
            request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue("en"));

            var client = _httpClientFactory.CreateClient(NamedClient.Default);
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            return response;
        }
        finally
        {
            gate.LastRequest = DateTime.UtcNow;
            gate.Lock.Release();
        }
    }

    private static string? BlockReason(HttpResponseMessage response, string body)
    {
        if (response.Headers.TryGetValues("cf-mitigated", out var mitigated))
        {
            return "Cloudflare challenge (" + string.Join(",", mitigated) + ")";
        }

        var head = body.Length > 4000 ? body[..4000] : body;
        if (head.Contains("challenge-platform", StringComparison.OrdinalIgnoreCase) ||
            head.Contains("<title>Just a moment", StringComparison.OrdinalIgnoreCase) ||
            head.Contains("cf-browser-verification", StringComparison.OrdinalIgnoreCase))
        {
            return "Cloudflare challenge page";
        }

        return response.StatusCode switch
        {
            HttpStatusCode.Forbidden => "forbidden",
            HttpStatusCode.TooManyRequests => "too many requests",
            HttpStatusCode.ServiceUnavailable => "service unavailable",
            _ => null,
        };
    }

    private static string Hash(string s) =>
        Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(s))).ToLowerInvariant();

    private sealed class HostGate
    {
        public SemaphoreSlim Lock { get; } = new(1, 1);

        public DateTime LastRequest { get; set; } = DateTime.MinValue;
    }
}
