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
/// (checked by its first bytes), kept for an hour. font-src of the pages stays 'self'.
/// </summary>
public sealed partial class SignInOwnFont(IHttpClientFactory http, IMemoryCache cache, AuthServerOptionsInForce options, ILogger<SignInOwnFont> logger)
{
    public const string HttpClientName = "Coworkee.SignInFont";

    /// <summary>Largest font file served.</summary>
    public const int MaxBytes = 10 * 1024 * 1024;

    private const string Prefix = AuthAssets.BasePath + "/fonts/own/";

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

        var font = await cache.GetOrCreateAsync("coworkee:sign-in-font:" + url, async entry =>
        {
            // ponytail: concurrent first requests fetch twice; the hour keeps it rare
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1);
            var loaded = await LoadAsync(url, context.RequestAborted);
            if (loaded is null)
            {
                // a failure is tried again after a minute, not an hour
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(1);
            }

            entry.Size = loaded?.Bytes.Length ?? 1;
            return loaded;
        });
        if (font is null)
        {
            return Results.NotFound();
        }

        context.Response.Headers.CacheControl = "public, max-age=3600";
        return Results.Bytes(font.Bytes, font.ContentType);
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
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            NotLoaded(url, exception.Message);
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
