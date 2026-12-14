using Coworkee.Contracts.Configuration;

namespace Coworkee.Contracts.Identity;

/// <summary>Where a sign-in provider comes from: the host's code or configuration, or the admin page.</summary>
public enum SignInProviderSource
{
    Code,
    Ui,
}

/// <summary>
/// A sign-in provider of the admin list; secrets never leave the server (<see cref="HasSecret"/> only). <see cref="ButtonLabel"/> is the admin's label
/// (for a provider from code the override), <see cref="DefaultButtonLabel"/> what the code says; <see cref="Order"/> is the position on the sign-in page.
/// </summary>
public sealed record SignInProviderDto(
    Guid Id,
    string Scheme,
    ExternalProviderType Type,
    SignInProviderSource Source,
    string DisplayName,
    string? ButtonLabel,
    string? DefaultButtonLabel,
    int Order,
    string? IconUrl,
    string? Authority,
    string? ClientId,
    bool HasSecret,
    string? TenantId,
    string? Domain,
    string? TeamId,
    string? KeyId,
    IReadOnlyList<string> Scopes,
    bool TrustEmail);

/// <summary>A provider added or changed on the admin page; an empty <see cref="ClientSecret"/> or <see cref="PrivateKey"/> keeps the stored one.</summary>
public sealed record SignInProviderRequest(
    string Scheme,
    ExternalProviderType Type,
    string? DisplayName,
    string? ButtonLabel,
    string? IconUrl,
    string? Authority,
    string? ClientId,
    string? ClientSecret,
    string? TenantId,
    string? Domain,
    string? TeamId,
    string? KeyId,
    string? PrivateKey,
    IReadOnlyList<string>? Scopes,
    bool TrustEmail);

public sealed record SignInProviderLabelRequest(string? ButtonLabel);

public sealed record SignInProviderOrderRequest(IReadOnlyList<Guid> Ids);

/// <summary>
/// The sign-in methods in force: the password, the provider schemes, <see cref="PasswordForced"/> when nothing selected works, so the password stays on,
/// and the mode the operator fixed (<c>ModeOverride</c>).
/// </summary>
public sealed record SignInMethodsDto(bool Password, IReadOnlyList<string> Schemes, bool PasswordForced, string? FixedMode);

/// <summary>The providers, the types this host can add (<see cref="Types"/>), the auth server's address and the sign-in methods.</summary>
public sealed record SignInProvidersDto(IReadOnlyList<SignInProviderDto> Providers, IReadOnlyList<ExternalProviderType> Types, string? AuthUrl, SignInMethodsDto Methods);
