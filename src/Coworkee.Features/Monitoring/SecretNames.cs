using System.Text.RegularExpressions;

namespace Coworkee.Features.Monitoring;

/// <summary>
/// Variables that look like secrets: their values stay masked even when they are plain values. By name (passwords, keys, tokens, headers,
/// addresses, connection strings, the managed identity's endpoint and header) or by value (an address with credentials, <c>scheme://user:pass@host</c>).
/// </summary>
internal static partial class SecretNames
{
    public static bool LooksSecret(string name, string? value) => Name().IsMatch(name) || (value is not null && Credentials().IsMatch(value));

    // KEY only at the end of a word part, so Keycloak or KeyVaultName stay plain; masking too much is the safe side
    [GeneratedRegex("password|secret|token|pwd|header|uri|connectionstring|credential|^identity_|^msi_|keys?(?![a-z])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Name();

    // the user info of an address: anything between "://" and an "@" before the first "/"
    [GeneratedRegex(@"[a-z][a-z0-9+.\-]*://[^/\s@]+@", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Credentials();
}
