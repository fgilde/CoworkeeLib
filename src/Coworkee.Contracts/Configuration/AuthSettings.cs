namespace Coworkee.Contracts.Configuration;

public static class AuthSettings
{
    /// <summary>Which sign-in forms the auth server shows (a <see cref="LoginMode"/> name); defined only when an external provider is configured.</summary>
    public const string LoginMode = "Auth.LoginMode";

    /// <summary>The sign-in methods the auth server offers: <see cref="SignInMethodKeys"/> ("password" or a provider scheme), comma separated; empty offers all, unset falls back to <see cref="LoginMode"/>.</summary>
    public const string SignInMethods = "Auth.SignInMethods";

    /// <summary>Whether the sign-in page goes straight to the provider when it is the only sign-in method.</summary>
    public const string SkipToSingleProvider = "Auth.SkipToSingleProvider";

    /// <summary>Whether users sign in with passkeys and manage them on the account pages; on by default.</summary>
    public const string PasskeysEnabled = "Account.Passkeys.Enabled";

    /// <summary>How many sessions a user may have at once; 0 (the default) is unlimited. A user's own limit wins (<c>User.MaxSessions</c>).</summary>
    public const string MaxSessionsPerUser = "Account.Sessions.MaxPerUser";

    /// <summary>What a sign-in beyond the limit does: one of <see cref="SessionLimitModes"/>.</summary>
    public const string SessionLimitMode = "Account.Sessions.LimitMode";
}

public static partial class SignInMethodKeys
{
    public const string Password = "password";

    /// <summary>
    /// A sign-in method is "password" or the scheme of a provider: starts with a letter, 2 to 50 letters, digits, dots, underscores and hyphens, in any case
    /// (schemes of the configuration keep theirs; keys are compared ignoring the case).
    /// </summary>
    public static bool IsValid(string key) => key.Equals(Password, StringComparison.OrdinalIgnoreCase) || SchemeRule().IsMatch(key);

    /// <summary>
    /// The scheme of a provider added on the admin page or in the app host: lower case, starts with a letter, 2 to 50 letters, digits and hyphens, not "password".
    /// Schemes of the configuration may be any <see cref="IsValid"/> key that is not "password".
    /// </summary>
    public static bool IsNewScheme(string scheme) => scheme != Password && NewSchemeRule().IsMatch(scheme);

    /// <summary>Why a comma-separated list of sign-in methods is malformed: its first key that is not <see cref="IsValid"/>; null when every key is.</summary>
    public static string? Problem(string? value) =>
        (value ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(k => !IsValid(k)) is { } bad
            ? $"{bad} is no sign-in method: use password or the scheme of a sign-in provider."
            : null;

    /// <summary>The keys of a stored selection of sign-in methods: lower case, without blanks and repeats.</summary>
    public static IReadOnlyList<string> Parse(string? value) =>
        [.. (value ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(k => k.ToLowerInvariant()).Distinct()];

    /// <summary>
    /// The selection to store: empty when the password and every one of the <paramref name="available"/> providers are on, so providers added later are on
    /// as well; else "password" first and the <paramref name="schemes"/> in their order, lower case.
    /// </summary>
    public static string Format(bool password, IReadOnlyList<string> schemes, IReadOnlyList<string> available)
    {
        if (password && available.All(a => schemes.Contains(a, StringComparer.OrdinalIgnoreCase)))
        {
            return string.Empty;
        }

        var keys = schemes.Select(s => s.ToLowerInvariant());
        return string.Join(',', password ? keys.Prepend(Password) : keys);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^[A-Za-z][A-Za-z0-9._-]{1,49}\z")]
    private static partial System.Text.RegularExpressions.Regex SchemeRule();

    [System.Text.RegularExpressions.GeneratedRegex(@"^[a-z][a-z0-9-]{1,49}\z")]
    private static partial System.Text.RegularExpressions.Regex NewSchemeRule();
}

public static class SessionLimitModes
{
    /// <summary>The new sign-in goes on, the oldest sessions end (the default).</summary>
    public const string EndOldest = "EndOldest";

    /// <summary>The new sign-in is refused until a session ends.</summary>
    public const string Refuse = "Refuse";

    public static readonly string[] All = [EndOldest, Refuse];
}
