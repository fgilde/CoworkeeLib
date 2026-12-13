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

    /// <summary>A sign-in method is "password" or the scheme of a provider: lower case, starts with a letter, 2 to 50 characters of letters, digits and hyphens.</summary>
    public static bool IsValid(string key) => key == Password || (key is { Length: >= 2 and <= 50 } && SchemeRule().IsMatch(key));

    /// <summary>Why a comma-separated list of sign-in methods is malformed: its first key that is not <see cref="IsValid"/>; null when every key is.</summary>
    public static string? Problem(string? value) =>
        (value ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(k => !IsValid(k)) is { } bad
            ? $"{bad} is no sign-in method: use password or the scheme of a sign-in provider."
            : null;

    [System.Text.RegularExpressions.GeneratedRegex(@"^[a-z][a-z0-9-]{1,49}\z")]
    private static partial System.Text.RegularExpressions.Regex SchemeRule();
}

public static class SessionLimitModes
{
    /// <summary>The new sign-in goes on, the oldest sessions end (the default).</summary>
    public const string EndOldest = "EndOldest";

    /// <summary>The new sign-in is refused until a session ends.</summary>
    public const string Refuse = "Refuse";

    public static readonly string[] All = [EndOldest, Refuse];
}
