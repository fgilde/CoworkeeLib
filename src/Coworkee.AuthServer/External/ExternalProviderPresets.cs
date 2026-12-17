using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Coworkee.Contracts.Configuration;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Coworkee.AuthServer.External;

/// <summary>What each kind of sign-in provider needs: its authority, scopes, the origins its sign-in redirects to and how it vouches for an email address.</summary>
public static class ExternalProviderPresets
{
    private const string MicrosoftLogin = "https://login.microsoftonline.com";

    /// <summary>The tenant of personal Microsoft accounts, whose addresses Microsoft verifies.</summary>
    private const string MicrosoftConsumers = "9188040d-6c67-4c5b-b112-36a304b66dad";

    private const string TenantIdClaim = "http://schemas.microsoft.com/identity/claims/tenantid";

    /// <summary>The issuer of the OpenID Connect types; null for the OAuth types, whose handlers know their addresses.</summary>
    public static string? Authority(ExternalProviderOptions o) => o.Type switch
    {
        ExternalProviderType.OpenIdConnect or ExternalProviderType.Keycloak => o.Authority,
        ExternalProviderType.Microsoft => $"{MicrosoftLogin}/common/v2.0",
        ExternalProviderType.EntraId => $"{MicrosoftLogin}/{o.TenantId}/v2.0",
        ExternalProviderType.Google => "https://accounts.google.com",
        ExternalProviderType.LinkedIn => "https://www.linkedin.com/oauth",
        ExternalProviderType.Auth0 => $"https://{o.Domain}/",
        _ => null,
    };

    /// <summary>The configured scopes; left at <see cref="ExternalProviderOptions.DefaultScopes"/> the ones the provider expects.</summary>
    public static IReadOnlyList<string> Scopes(ExternalProviderOptions o) => !o.Scopes.SequenceEqual(ExternalProviderOptions.DefaultScopes) ? o.Scopes : o.Type switch
    {
        ExternalProviderType.GitHub => ["read:user", "user:email"],
        ExternalProviderType.Spotify => ["user-read-email"],
        ExternalProviderType.Discord => ["identify", "email"],
        ExternalProviderType.Apple => ["name", "email"],
        _ => ExternalProviderOptions.DefaultScopes,
    };

    /// <summary>The origins the sign-in form redirects to (content security policy form-action).</summary>
    public static IEnumerable<string> Origins(ExternalProviderOptions o) =>
        new[] { Authority(o), o.BrowserUrl }.Concat(o.Type switch
            {
                ExternalProviderType.Microsoft or ExternalProviderType.EntraId => ["https://login.live.com"],
                ExternalProviderType.Apple => ["https://appleid.apple.com"],
                ExternalProviderType.GitHub => ["https://github.com"],
                ExternalProviderType.Spotify => ["https://accounts.spotify.com"],
                ExternalProviderType.Discord => ["https://discord.com"],
                _ => Array.Empty<string>(),
            })
            .Select(address => Uri.TryCreate(address, UriKind.Absolute, out var uri) ? uri.GetLeftPart(UriPartial.Authority) : null)
            .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>The names of the required fields of the provider's type that are empty; a provider with any is not offered.</summary>
    public static IReadOnlyList<string> Missing(ExternalProviderOptions o) =>
    [
        .. ExternalProviderBrands.For(o.Type).Fields
            .Where(f => f.Required && string.IsNullOrWhiteSpace(typeof(ExternalProviderOptions).GetProperty(f.Name)!.GetValue(o) as string))
            .Select(f => f.Name),
    ];

    public static string? Email(ExternalProviderType type, ClaimsPrincipal principal) =>
        principal.FindFirstValue(ClaimTypes.Email) ?? principal.FindFirstValue("email")
        ?? (type == ExternalProviderType.EntraId && principal.FindFirstValue("preferred_username") is { } name && name.Contains('@') ? name : null);

    /// <summary>
    /// Whether the provider vouches for the address: <c>email_verified</c> by default; Microsoft and Entra ID only with <c>xms_edov</c>
    /// (Microsoft also for personal accounts); GitHub and Spotify never (<see cref="ExternalProviderOptions.TrustEmail"/> decides for them).
    /// </summary>
    public static bool EmailVerified(ExternalProviderType type, ClaimsPrincipal principal) => type switch
    {
        ExternalProviderType.GitHub or ExternalProviderType.Spotify => false,
        ExternalProviderType.Microsoft or ExternalProviderType.EntraId => IsTrue(principal, "xms_edov")
            || (type == ExternalProviderType.Microsoft && (principal.FindFirstValue("tid") ?? principal.FindFirstValue(TenantIdClaim)) == MicrosoftConsumers),
        _ => IsTrue(principal, "email_verified"),
    };

    /// <summary>What every remote provider shares: the external cookie, the callback path and a failure that returns to the page that started the sign-in.</summary>
    public static void ConfigureRemote(RemoteAuthenticationOptions o, string scheme)
    {
        o.SignInScheme = IdentityConstants.ExternalScheme;
        o.CallbackPath = $"/signin-{scheme}";
        o.Events.OnRemoteFailure = failure =>
        {
            var message = failure.Failure?.Message ?? "error";
            var target = failure.Properties?.RedirectUri is { Length: > 0 } uri ? uri : "/Account/ExternalLogin?handler=Callback";
            failure.Response.Redirect(QueryHelpers.AddQueryString(target, "remoteError", message[..Math.Min(message.Length, 200)]));
            failure.HandleResponse();
            return Task.CompletedTask;
        };
    }

    public static void ConfigureOpenIdConnect(OpenIdConnectOptions oidc, EffectiveProvider provider)
    {
        var options = provider.Options;
        ConfigureRemote(oidc, provider.Scheme);
        oidc.Authority = Authority(options);
        oidc.ClientId = options.ClientId;
        oidc.ClientSecret = options.ClientSecret;
        oidc.RequireHttpsMetadata = options.RequireHttpsMetadata;
        oidc.ResponseType = "code";
        oidc.UsePkce = true;
        oidc.SignedOutCallbackPath = $"/signout-callback-{provider.Scheme}";
        oidc.GetClaimsFromUserInfoEndpoint = true;
        oidc.SaveTokens = false;
        oidc.Scope.Clear();
        foreach (var scope in Scopes(options))
        {
            oidc.Scope.Add(scope);
        }

        if (options.Type == ExternalProviderType.Microsoft)
        {
            // the common endpoint names its issuer with a {tenantid} placeholder: each token's issuer must be the one of its own tenant
            oidc.TokenValidationParameters.IssuerValidator = MicrosoftIssuer;
        }
    }

    private static string MicrosoftIssuer(string issuer, SecurityToken token, TokenValidationParameters parameters)
    {
        var tenant = token switch
        {
            JsonWebToken jwt when jwt.TryGetPayloadValue<string>("tid", out var tid) => tid,
            JwtSecurityToken jwt => jwt.Claims.FirstOrDefault(c => c.Type == "tid")?.Value,
            _ => null,
        };
        return tenant is { Length: > 0 } && string.Equals(issuer, $"{MicrosoftLogin}/{tenant}/v2.0", StringComparison.Ordinal)
            ? issuer
            : throw new SecurityTokenInvalidIssuerException($"The issuer '{issuer}' is not the one of the token's tenant.") { InvalidIssuer = issuer };
    }

    private static bool IsTrue(ClaimsPrincipal principal, string claim) => string.Equals(principal.FindFirstValue(claim), "true", StringComparison.OrdinalIgnoreCase);
}
