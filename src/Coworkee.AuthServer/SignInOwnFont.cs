using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Coworkee.Contracts.Theming;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace Coworkee.AuthServer;

/// <summary>
/// A design's own font file (<see cref="SignInLook.FontUrl"/>) from another site, served under the auth server's own origin: browsers load a font of
/// another origin only with CORS, which public file links and the web app's static files do not send. Only the font address of a configured design is
/// fetched (default and named designs, no address a request brings), only over https, at most <see cref="MaxBytes"/>, only a woff2, woff, ttf or otf file
/// (checked by its first bytes), kept for an hour. One fetch per address at a time, bounded by <see cref="FetchTimeout"/> and not by the requests
/// waiting for it; a failure of any kind is logged once and kept for a minute. font-src of the pages stays 'self'.
/// </summary>
public sealed partial class SignInOwnFont(IHttpClientFactory http, IMemoryCache cache, AuthServerOptionsInForce options, ILogger<SignInOwnFont> logger)
{
    public const string HttpClientName = "Coworkee.SignInFont";

    /// <summary>Largest font file served.</summary>
    public const int MaxBytes = 10 * 1024 * 1024;

    private const string Prefix = AuthAssets.BasePath + "/fonts/own/";

    /// <summary>Longest fetch of a font file, the body included.</summary>
    internal TimeSpan FetchTimeout { get; init; } = TimeSpan.FromSeconds(15);

    // the fetches under way, so concurrent first requests share one
    private readonly ConcurrentDictionary<string, Lazy<Task<Font?>>> _fetching = new(StringComparer.Ordinal);

    /// <summary>The address on the auth server of the own font <paramref name="url"/> when a configured design names it, else null.</summary>
    public string? Address(string? url) => url is not null && Configured().Contains(url, StringComparer.Ordinal) ? Prefix + FileName(url) : null;

    // the file name stands for the address; its extension keeps the format visible
    internal static string FileName(string url) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..20] + Path.GetExtension(url.Split('?', '#')[0]).ToLowerInvariant();

    // the checked font addresses of the configured designs; a path is on the auth server already
    private IEnumerable<string> Configured()
    {
        var design = options.Current.Design;
        return design.Designs.Select(d => d.FontUrl).Prepend(design.FontUrl)
            .Select(AuthBrandingProvider.CheckedFontUrl).OfType<string>().Where(u => u.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
    }

    internal async Task<IResult> ServeAsync(string file, HttpContext context)
    {
        if (Configured().FirstOrDefault(u => FileName(u) == file) is not { } url)
        {
            return Results.NotFound();
        }

        var key = CacheKey(url);
        if (!cache.TryGetValue(key, out Font? font))
        {
            var fetch = _fetching.GetOrAdd(url, u => new Lazy<Task<Font?>>(() => FetchAsync(u)));
            // a request that goes away stops waiting; the fetch goes on for the others
            font = await fetch.Value.WaitAsync(context.RequestAborted);
        }

        if (font is null)
        {
            return Results.NotFound();
        }

        context.Response.Headers.CacheControl = "public, max-age=3600";
        return Results.Bytes(font.Bytes, font.ContentType);
    }

    private static string CacheKey(string url) => "coworkee:sign-in-font:" + url;

    private async Task<Font?> FetchAsync(string url)
    {
        try
        {
            // a fetch that ended just before this one started has filled the cache
            if (cache.TryGetValue(CacheKey(url), out Font? cached))
            {
                return cached;
            }

            using var timeout = new CancellationTokenSource(FetchTimeout);
            var font = await LoadAsync(url, timeout.Token);
            // a failure is tried again after a minute, not an hour
            cache.Set(CacheKey(url), font, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = font is null ? TimeSpan.FromMinutes(1) : TimeSpan.FromHours(1), Size = font?.Bytes.Length ?? 1,
            });
            return font;
        }
        finally
        {
            _fetching.TryRemove(url, out _);
        }
    }

    private async Task<Font?> LoadAsync(string url, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.CreateClient(HttpClientName).GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxBytes)
            {
                NotLoaded(url, $"answer {(int)response.StatusCode}, {response.Content.Headers.ContentLength} bytes");
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > MaxBytes)
                {
                    NotLoaded(url, $"larger than {MaxBytes} bytes");
                    return null;
                }
            }

            var bytes = buffer.ToArray();
            if (ContentType(bytes) is not { } type)
            {
                NotLoaded(url, "not a woff2, woff, ttf or otf file");
                return null;
            }

            return new Font(bytes, type);
        }
        catch (Exception exception)
        {
            // the network, the body, a timeout, a resilience handler of the app: the pages show the system font either way
            NotLoaded(url, cancellationToken.IsCancellationRequested ? $"no answer within {FetchTimeout.TotalSeconds:0} seconds" : exception.Message);
            return null;
        }
    }

    /// <summary>The media type of a font file by its first bytes, null for anything else.</summary>
    internal static string? ContentType(ReadOnlySpan<byte> bytes) => bytes switch
    {
        [(byte)'w', (byte)'O', (byte)'F', (byte)'2', ..] => "font/woff2",
        [(byte)'w', (byte)'O', (byte)'F', (byte)'F', ..] => "font/woff",
        [0, 1, 0, 0, ..] or [(byte)'t', (byte)'r', (byte)'u', (byte)'e', ..] => "font/ttf",
        [(byte)'O', (byte)'T', (byte)'T', (byte)'O', ..] => "font/otf",
        _ => null,
    };

    private sealed record Font(byte[] Bytes, string ContentType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The own font {Url} of a sign-in design could not be loaded ({Reason}); the pages show the system font.")]
    private partial void NotLoaded(string url, string reason);
}
