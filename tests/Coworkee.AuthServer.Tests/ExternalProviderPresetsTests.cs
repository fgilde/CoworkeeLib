using System.Security.Claims;
using Coworkee.AuthServer.External;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Coworkee.AuthServer.Tests;

public sealed class ExternalProviderPresetsTests
{
    private const string ConsumerTenant = "9188040d-6c67-4c5b-b112-36a304b66dad";

    [Fact]
    public void Entra_id_authority_takes_the_tenant() =>
        ExternalProviderPresets.Authority(new() { Type = ExternalProviderType.EntraId, TenantId = "tid" }).ShouldBe("https://login.microsoftonline.com/tid/v2.0");

    [Fact]
    public void Google_gets_its_authority_and_the_default_scopes()
    {
        var oidc = new OpenIdConnectOptions();
        var google = new ExternalLoginOptions().AddGoogle("id", "secret").Providers["google"];

        ExternalProviderPresets.ConfigureOpenIdConnect(oidc, new EffectiveProvider("google", google, SignInProviderSource.Code));

        oidc.Authority.ShouldBe("https://accounts.google.com");
        oidc.Scope.ShouldBe(["openid", "profile", "email"]);
        (oidc.ClientId, oidc.ClientSecret, oidc.CallbackPath.Value, oidc.SignInScheme).ShouldBe(("id", "secret", "/signin-google", "Identity.External"));
    }

    [Fact]
    public void Auth0_authority_is_the_domain() =>
        ExternalProviderPresets.Authority(new() { Type = ExternalProviderType.Auth0, Domain = "acme.eu.auth0.com" }).ShouldBe("https://acme.eu.auth0.com/");

    [Fact]
    public void Microsoft_accepts_the_issuer_of_the_tokens_tenant_only()
    {
        var oidc = new OpenIdConnectOptions();
        ExternalProviderPresets.ConfigureOpenIdConnect(oidc,
            new EffectiveProvider("microsoft", new ExternalLoginOptions().AddMicrosoft("id", "secret").Providers["microsoft"], SignInProviderSource.Code));
        var validate = oidc.TokenValidationParameters.IssuerValidator;

        validate("https://login.microsoftonline.com/T1/v2.0", Token("T1"), oidc.TokenValidationParameters).ShouldBe("https://login.microsoftonline.com/T1/v2.0");
        Should.Throw<SecurityTokenInvalidIssuerException>(() => validate("https://login.microsoftonline.com/T1/v2.0", Token("T2"), oidc.TokenValidationParameters));
    }

    [Fact]
    public void Email_verification_follows_the_provider()
    {
        ExternalProviderPresets.EmailVerified(ExternalProviderType.Google, User(("email_verified", "true"))).ShouldBeTrue();
        ExternalProviderPresets.EmailVerified(ExternalProviderType.Microsoft, User(("tid", "T1"), ("email_verified", "true"))).ShouldBeFalse();
        ExternalProviderPresets.EmailVerified(ExternalProviderType.Microsoft, User(("tid", "T1"), ("xms_edov", "true"))).ShouldBeTrue();
        ExternalProviderPresets.EmailVerified(ExternalProviderType.Microsoft, User(("tid", ConsumerTenant))).ShouldBeTrue();
        ExternalProviderPresets.EmailVerified(ExternalProviderType.EntraId, User(("tid", ConsumerTenant))).ShouldBeFalse();
        ExternalProviderPresets.EmailVerified(ExternalProviderType.GitHub, User(("email_verified", "true"))).ShouldBeFalse();
    }

    [Fact]
    public void Entra_id_takes_the_address_from_the_user_name_when_it_sends_no_email()
    {
        ExternalProviderPresets.Email(ExternalProviderType.EntraId, User(("preferred_username", "ada@acme.test"))).ShouldBe("ada@acme.test");
        ExternalProviderPresets.Email(ExternalProviderType.EntraId, User(("preferred_username", "ada"))).ShouldBeNull();
        ExternalProviderPresets.Email(ExternalProviderType.Google, User(("preferred_username", "ada@acme.test"))).ShouldBeNull();
        ExternalProviderPresets.Email(ExternalProviderType.Google, User((ClaimTypes.Email, "ada@acme.test"))).ShouldBe("ada@acme.test");
    }

    [Fact]
    public void Missing_names_the_empty_required_fields()
    {
        ExternalProviderPresets.Missing(new() { Type = ExternalProviderType.EntraId, ClientId = "id", ClientSecret = "s" }).ShouldBe(["TenantId"]);
        ExternalProviderPresets.Missing(new() { Type = ExternalProviderType.Apple, ClientId = "id", TeamId = "team" }).ShouldBe(["KeyId", "PrivateKey"]);
        ExternalProviderPresets.Missing(new() { Authority = "https://id.test", ClientId = "id" }).ShouldBeEmpty();
    }

    [Fact]
    public void Origins_cover_the_redirects_of_the_preset()
    {
        ExternalProviderPresets.Origins(new() { Type = ExternalProviderType.Microsoft })
            .ShouldBe(["https://login.microsoftonline.com", "https://login.live.com"], ignoreOrder: true);
        ExternalProviderPresets.Origins(new() { Type = ExternalProviderType.Auth0, Domain = "acme.eu.auth0.com" }).ShouldBe(["https://acme.eu.auth0.com"]);
        ExternalProviderPresets.Origins(new() { Type = ExternalProviderType.Keycloak, Authority = "http://keycloak:8080/realms/shop", BrowserUrl = "https://login.example.com" })
            .ShouldBe(["http://keycloak:8080", "https://login.example.com"]);
        ExternalProviderPresets.Origins(new() { Type = ExternalProviderType.GitHub }).ShouldBe(["https://github.com"]);
    }

    [Fact]
    public void Configured_scopes_win_over_the_preset()
    {
        ExternalProviderPresets.Scopes(new() { Type = ExternalProviderType.GitHub }).ShouldBe(["read:user", "user:email"]);
        ExternalProviderPresets.Scopes(new() { Type = ExternalProviderType.GitHub, Scopes = ["repo"] }).ShouldBe(["repo"]);
    }

    private static JsonWebToken Token(string tenant) =>
        new(new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor { Claims = new Dictionary<string, object> { ["tid"] = tenant } }));

    private static ClaimsPrincipal User(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity(claims.Select(c => new Claim(c.Type, c.Value)), "test"));
}
