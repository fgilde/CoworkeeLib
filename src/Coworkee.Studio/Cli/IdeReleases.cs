using System.Text.Json;

namespace Coworkee.Studio.Cli;

/// <summary>The newest IDE extension release: its version and the download of each asset.</summary>
/// <summary>The assets of a release; the digests (<c>sha256:&lt;hex&gt;</c>, from GitHub) check the downloads, null when GitHub lists none.</summary>
public sealed record IdeRelease(string Version, string VsixUrl, string JetBrainsZipUrl, string? VsixDigest = null, string? ZipDigest = null);

/// <summary>The newest <c>ide-v*</c> release of the Coworkee repository on GitHub (before and besides the marketplaces).</summary>
public static class IdeReleases
{
    public const string Api = "https://api.github.com/repos/fgilde/CoworkeeLib/releases?per_page=50";

    /// <summary>Set to 1 to take prereleases too (trying an <c>ide-v0.1.x</c> skeleton).</summary>
    public const string PrereleaseVariable = "COWORKEE_IDE_PRERELEASE";

    /// <summary>The newest <c>ide-v*</c> release with both assets; prereleases only when asked.</summary>
    public static IdeRelease? Parse(string releasesJson, bool includePrereleases = false)
    {
        using var document = JsonDocument.Parse(releasesJson);
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        IdeRelease? newest = null;
        Version? newestNumber = null;
        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (!release.TryGetProperty("tag_name", out var tag) || tag.GetString() is not { } name || !name.StartsWith("ide-v", StringComparison.Ordinal)
                || (!includePrereleases && release.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True))
            {
                continue;
            }

            var version = name["ide-v".Length..];
            if (!System.Version.TryParse(version.Split('-')[0], out var number) || !release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var vsix = Asset(assets, $"Coworkee.VisualStudio-{version}.vsix");
            var zip = Asset(assets, $"coworkee-ide-{version}.zip");
            if (vsix is { } v && zip is { } z && (newestNumber is null || number > newestNumber))
            {
                (newest, newestNumber) = (new IdeRelease(version, v.Url, z.Url, v.Digest, z.Digest), number);
            }
        }

        return newest;
    }

    /// <summary>Asks GitHub; no network or an unexpected answer: null.</summary>
    public static async Task<IdeRelease?> LatestAsync(HttpClient http, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Api);
            request.Headers.UserAgent.ParseAdd("Coworkee-Studio");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            return Parse(await response.Content.ReadAsStringAsync(cancellationToken), Environment.GetEnvironmentVariable(PrereleaseVariable) == "1");
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    private static (string Url, string? Digest)? Asset(JsonElement assets, string name) => assets.EnumerateArray()
        .Where(a => a.TryGetProperty("name", out var n) && n.GetString() == name && a.TryGetProperty("browser_download_url", out var u) && u.GetString() is not null)
        .Select(a => ((string Url, string? Digest)?)(a.GetProperty("browser_download_url").GetString()!,
            a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null))
        .FirstOrDefault();

    /// <summary>Throws when the file's SHA-256 is not the <paramref name="digest"/> (<c>sha256:&lt;hex&gt;</c>); no digest: nothing to check.</summary>
    public static void Verify(string path, string? digest)
    {
        if (digest is null)
        {
            return;
        }

        using var file = File.OpenRead(path);
        var actual = "sha256:" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(file));
        if (!string.Equals(actual, digest, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"{Path.GetFileName(path)} does not match the checksum of the release ({digest}).");
        }
    }
}
