using System.Text.RegularExpressions;

namespace Coworkee.Features.Monitoring;

/// <summary>Names of environment variables that look like secrets: their values stay masked even when they are plain values.</summary>
internal static partial class SecretNames
{
    public static bool LooksSecret(string name) => Pattern().IsMatch(name);

    // KEY only at the end of a word part, so Keycloak or KeyVaultName stay plain; masking too much is the safe side
    [GeneratedRegex("password|secret|token|pwd|^connectionstrings__|keys?(?![a-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
