using Coworkee.Contracts.Configuration;

namespace Coworkee.AuthServer.External;

/// <summary>The sign-in methods a page offers: the password form and the schemes of the providers, in their order.</summary>
/// <param name="PasswordForced">Nothing selected works any more, so the password stays on.</param>
public sealed record SignInMethodSet(bool Password, IReadOnlyList<string> Schemes, bool PasswordForced)
{
    public bool HasProviders => Schemes.Count > 0;

    /// <summary>The login mode of the same forms, for pages that still read it.</summary>
    public LoginMode Mode => !Password ? LoginMode.External : HasProviders ? LoginMode.Both : LoginMode.Internal;

    public bool Offers(string scheme) => Schemes.Contains(scheme, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// <see cref="AuthSettings.SignInMethods"/>: unset falls back to the stored or configured <see cref="LoginMode"/>, empty means every method
/// (also providers added later), a list means exactly these. The operator's override wins; without a working method the password stays on.
/// </summary>
public static class SignInMethodRules
{
    public static SignInMethodSet Resolve(IReadOnlyList<string> available, string? stored, LoginMode? legacy, LoginMode configured, LoginMode? forced)
    {
        if (available.Count == 0)
        {
            return new SignInMethodSet(true, [], false);
        }

        var methods = (forced ?? (stored is null ? legacy ?? configured : null)) switch
        {
            LoginMode.Internal => new SignInMethodSet(true, [], false),
            LoginMode.External => new SignInMethodSet(false, available, false),
            LoginMode.Both => new SignInMethodSet(true, available, false),
            _ when string.IsNullOrWhiteSpace(stored) => new SignInMethodSet(true, available, false),
            _ => Selected(available, Parse(stored)),
        };
        return methods is { Password: false, HasProviders: false } ? new SignInMethodSet(true, [], true) : methods;
    }

    public static IReadOnlyList<string> Parse(string? value) =>
        [.. (value ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(k => k.ToLowerInvariant()).Distinct()];

    /// <summary>The value to store: empty when the password and every available provider are on, so providers added later are on as well.</summary>
    public static string Format(bool password, IReadOnlyList<string> schemes, IReadOnlyList<string> available)
    {
        if (password && available.All(a => schemes.Contains(a, StringComparer.OrdinalIgnoreCase)))
        {
            return string.Empty;
        }

        var keys = schemes.Select(s => s.ToLowerInvariant());
        return string.Join(',', password ? keys.Prepend(SignInMethodKeys.Password) : keys);
    }

    public static string? CheckFormat(string? value) =>
        (value ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(k => !SignInMethodKeys.IsValid(k)) is { } bad
            ? $"{bad} is no sign-in method: use password or the scheme of a sign-in provider."
            : null;

    /// <summary>Why a selection may not be stored: a malformed or unknown key, or nothing in it that works.</summary>
    public static string? Check(string? value, IReadOnlyList<string> available)
    {
        if (CheckFormat(value) is { } malformed)
        {
            return malformed;
        }

        if (Parse(value).FirstOrDefault(k => k != SignInMethodKeys.Password && !available.Contains(k, StringComparer.OrdinalIgnoreCase)) is { } unknown)
        {
            return $"There is no sign-in method {unknown}.";
        }

        return value is not null && Resolve(available, value, null, LoginMode.Both, null).PasswordForced ? "Keep at least one way to sign in." : null;
    }

    private static SignInMethodSet Selected(IReadOnlyList<string> available, IReadOnlyList<string> keys) =>
        new(keys.Contains(SignInMethodKeys.Password), [.. available.Where(a => keys.Contains(a, StringComparer.OrdinalIgnoreCase))], false);
}
