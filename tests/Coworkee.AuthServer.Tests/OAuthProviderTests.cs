using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using AspNet.Security.OAuth.Apple;
using AspNet.Security.OAuth.Discord;
using AspNet.Security.OAuth.GitHub;
using Coworkee.AuthServer.External;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Extensions.Options;
using System.Text.Encodings.Web;

namespace Coworkee.AuthServer.Tests;

public sealed partial class OAuthProviderTests(AuthApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Dictionary<string, ExternalProviderOptions> Providers =>
        app.App.Services.GetRequiredService<IOptionsMonitor<AuthServerOptions>>().CurrentValue.External.Providers;

    private IServiceProvider Services => app.App.Services;

    private async Task<T> WithProviderAsync<T>(string scheme, ExternalLoginOptions added, Func<Task<T>> check)
    {
        Providers[scheme] = added.Providers[scheme];
        try
        {
            await ForgetAsync();
            return await check();
        }
        finally
        {
            Providers.Remove(scheme);
            await ForgetAsync();
        }
    }

    [Fact]
    public async Task GitHub_options_follow_the_stored_provider()
    {
        var o = await WithProviderAsync("github", new ExternalLoginOptions().AddGitHub("gh-id", "gh-secret"), async () =>
        {
            using var browser = app.Browser();
            (await browser.GetAsync("/Account/Login", Ct)).EnsureSuccessStatusCode();
            return Services.GetRequiredService<IOptionsMonitor<GitHubAuthenticationOptions>>().Get("github");
        });

        o.ClientId.ShouldBe("gh-id");
        o.ClientSecret.ShouldBe("gh-secret");
        o.Scope.ShouldBe(["read:user", "user:email"], ignoreOrder: true);
        o.CallbackPath.ToString().ShouldBe("/signin-github");
        o.SignInScheme.ShouldBe("Identity.External");
    }

    [Fact]
    public async Task Spotify_options_follow_the_stored_provider()
    {
        var o = await WithProviderAsync("spotify", new ExternalLoginOptions().AddSpotify("sp-id", "sp-secret"), async () =>
        {
            using var browser = app.Browser();
            (await browser.GetAsync("/Account/Login", Ct)).EnsureSuccessStatusCode();
            return Services.GetRequiredService<IOptionsMonitor<AspNet.Security.OAuth.Spotify.SpotifyAuthenticationOptions>>().Get("spotify");
        });

        o.ClientId.ShouldBe("sp-id");
        o.ClientSecret.ShouldBe("sp-secret");
        o.Scope.ShouldBe(["user-read-email"]);
        o.CallbackPath.ToString().ShouldBe("/signin-spotify");
        o.SignInScheme.ShouldBe("Identity.External");
        o.SaveTokens.ShouldBeFalse();
    }

    [Fact]
    public async Task Discord_maps_its_verified_flag()
    {
        var o = await WithProviderAsync("discord", new ExternalLoginOptions().AddDiscord("d-id", "d-secret"), async () =>
        {
            using var browser = app.Browser();
            (await browser.GetAsync("/Account/Login", Ct)).EnsureSuccessStatusCode();
            return Services.GetRequiredService<IOptionsMonitor<DiscordAuthenticationOptions>>().Get("discord");
        });

        o.ClaimActions.ShouldContain(a => a.ClaimType == "email_verified");
        o.Scope.ShouldBe(["identify", "email"], ignoreOrder: true);
    }

    [Fact]
    public async Task Apple_signs_its_client_secret_with_the_stored_key()
    {
        var o = await WithProviderAsync("apple", new ExternalLoginOptions().AddApple("com.example.web", "TEAM123456", "KEY1234567", "-----BEGIN PRIVATE KEY-----pem"), async () =>
        {
            using var browser = app.Browser();
            (await browser.GetAsync("/Account/Login", Ct)).EnsureSuccessStatusCode();
            return Services.GetRequiredService<IOptionsMonitor<AppleAuthenticationOptions>>().Get("apple");
        });

        o.GenerateClientSecret.ShouldBeTrue();
        o.ClientId.ShouldBe("com.example.web");
        o.TeamId.ShouldBe("TEAM123456");
        o.KeyId.ShouldBe("KEY1234567");
        (await o.PrivateKey!("kid", Ct)).ToString().ShouldBe("-----BEGIN PRIVATE KEY-----pem");
        o.Scope.ShouldBe(["name", "email"], ignoreOrder: true);
    }

    [Fact]
    public async Task A_ui_github_provider_redirects_to_github_and_the_policy_allows_it()
    {
        var request = new SignInProviderRequest("github", ExternalProviderType.GitHub, null, null, null, null, null, null, null, null, null, null, null, null, false)
            with { DisplayName = "GitHub", ClientId = "gh-id", ClientSecret = "gh-secret" };
        (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new CreateSignInProvider(request))).IsSuccess.ShouldBeTrue();

        using var browser = app.Browser();
        var page = await browser.GetStringAsync("/Account/Login", Ct);
        page.ShouldContain("data-provider=\"github\"");
        using var challenge = await browser.PostAsync("/Account/Login?handler=External", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["provider"] = "github",
            ["__RequestVerificationToken"] = Antiforgery().Match(page).Groups[1].Value,
        }), Ct);

        challenge.StatusCode.ShouldBe(HttpStatusCode.Redirect);
        challenge.Headers.Location!.Host.ShouldBe("github.com");
        using var response = await browser.GetAsync("/Account/Login", Ct);
        var formAction = response.Headers.GetValues("Content-Security-Policy").Single().Split(';').Select(d => d.Trim()).Single(d => d.StartsWith("form-action ", StringComparison.Ordinal));
        formAction.Split(' ').ShouldContain("https://github.com");
    }

    [Fact]
    public async Task The_api_host_offers_oauth_types_only_with_the_module()
    {
        var types = (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new GetSignInProviders())).Value.Types;

        types.ShouldContain(ExternalProviderType.GitHub);
        types.ShouldContain(ExternalProviderType.Apple);
    }


    private static string NewPem(out ECDsa key)
    {
        key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return key.ExportPkcs8PrivateKeyPem();
    }

    private async Task<string> AppleSecretAsync(string pem, string teamId = "TEAM123456", string keyId = "KEY1234567")
    {
        Providers["apple"] = new ExternalLoginOptions().AddApple("com.example.web", teamId, keyId, pem).Providers["apple"];
        await ForgetAsync();
        using (var browser = app.Browser())
        {
            (await browser.GetAsync("/Account/Login", Ct)).EnsureSuccessStatusCode();
        }

        var options = Services.GetRequiredService<IOptionsMonitor<AppleAuthenticationOptions>>().Get("apple");
        var scheme = new AuthenticationScheme("apple", null, typeof(AppleAuthenticationHandler));
        return await options.ClientSecretGenerator.GenerateAsync(new AppleGenerateClientSecretContext(new DefaultHttpContext(), scheme, options));
    }

    [Fact]
    public async Task Apple_generates_a_signed_client_secret_from_the_stored_pem()
    {
        var pem = NewPem(out var key);
        try
        {
            var secret = await AppleSecretAsync(pem);
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(secret);
            jwt.Header.Alg.ShouldBe("ES256");
            jwt.Header.Kid.ShouldBe("KEY1234567");
            jwt.Issuer.ShouldBe("TEAM123456");
            jwt.Subject.ShouldBe("com.example.web");
            new JwtSecurityTokenHandler().ValidateToken(secret, new TokenValidationParameters
            {
                IssuerSigningKey = new ECDsaSecurityKey(key) { KeyId = "KEY1234567" }, ValidIssuer = "TEAM123456", ValidAudience = "https://appleid.apple.com", ValidateLifetime = false,
            }, out _);
        }
        finally
        {
            Providers.Remove("apple");
            await ForgetAsync();
        }
    }

    [Fact]
    public async Task Replacing_the_apple_key_under_the_same_ids_signs_with_the_new_one()
    {
        var first = NewPem(out _);
        var second = NewPem(out var key2);
        try
        {
            await AppleSecretAsync(first);
            var after = await AppleSecretAsync(second);

            new JwtSecurityTokenHandler().ValidateToken(after, new TokenValidationParameters
            {
                IssuerSigningKey = new ECDsaSecurityKey(key2) { KeyId = "KEY1234567" }, ValidIssuer = "TEAM123456", ValidAudience = "https://appleid.apple.com", ValidateLifetime = false,
            }, out _);
        }
        finally
        {
            Providers.Remove("apple");
            await ForgetAsync();
        }
    }

    [Fact]
    public async Task Rotating_the_apple_key_gives_a_new_client_secret()
    {
        var first = NewPem(out _);
        var second = NewPem(out var key2);
        try
        {
            var before = await AppleSecretAsync(first);
            var after = await AppleSecretAsync(second, "TEAM999999", "KEY7654321");

            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(after);
            jwt.Header.Kid.ShouldBe("KEY7654321");
            jwt.Issuer.ShouldBe("TEAM999999");
            new JwtSecurityTokenHandler().ValidateToken(after, new TokenValidationParameters
            {
                IssuerSigningKey = new ECDsaSecurityKey(key2) { KeyId = "KEY7654321" }, ValidIssuer = "TEAM999999", ValidAudience = "https://appleid.apple.com", ValidateLifetime = false,
            }, out _);
            after.ShouldNotBe(before);
        }
        finally
        {
            Providers.Remove("apple");
            await ForgetAsync();
        }
    }

    [Theory]
    [InlineData("{\"id\":\"1\",\"email\":\"a@b.c\",\"verified\":true}", true)]
    [InlineData("{\"id\":\"1\",\"email\":\"a@b.c\",\"verified\":false}", false)]
    [InlineData("{\"id\":\"1\",\"email\":\"a@b.c\"}", false)]
    public async Task Discord_email_is_verified_only_when_discord_says_so(string json, bool expected)
    {
        var principal = await WithProviderAsync("discord", new ExternalLoginOptions().AddDiscord("d-id", "d-secret"), async () =>
        {
            using var browser = app.Browser();
            (await browser.GetAsync("/Account/Login", Ct)).EnsureSuccessStatusCode();
            var o = Services.GetRequiredService<IOptionsMonitor<DiscordAuthenticationOptions>>().Get("discord");
            var identity = new ClaimsIdentity("test");
            using var doc = JsonDocument.Parse(json);
            foreach (var action in o.ClaimActions)
            {
                action.Run(doc.RootElement, identity, "discord");
            }

            return new ClaimsPrincipal(identity);
        });

        ExternalProviderPresets.EmailVerified(ExternalProviderType.Discord, principal).ShouldBe(expected);
    }

    [Fact]
    public async Task Apple_copies_the_verified_flag_of_the_id_token()
    {
        var claims = await WithProviderAsync("apple", new ExternalLoginOptions().AddApple("com.example.web", "TEAM123456", "KEY1234567", NewPem(out _)), async () =>
        {
            using var browser = app.Browser();
            (await browser.GetAsync("/Account/Login", Ct)).EnsureSuccessStatusCode();
            var handler = new AppleAuthenticationHandler(Services.GetRequiredService<IOptionsMonitor<AppleAuthenticationOptions>>(),
                Services.GetRequiredService<ILoggerFactory>(), UrlEncoder.Default);
            await handler.InitializeAsync(new AuthenticationScheme("apple", null, typeof(AppleAuthenticationHandler)), new DefaultHttpContext { RequestServices = Services });
            var token = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(claims:
                [new Claim("sub", "u1"), new Claim("email", "a@b.c"), new Claim("email_verified", "true")]));
            return ((IEnumerable<Claim>)typeof(AppleAuthenticationHandler).GetMethod("ExtractClaimsFromToken", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(handler, [token])!).ToList();
        });

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        ExternalProviderPresets.EmailVerified(ExternalProviderType.Apple, principal).ShouldBeTrue();
        ExternalProviderPresets.Email(ExternalProviderType.Apple, principal).ShouldBe("a@b.c");
    }

    private async Task ForgetAsync() => await Services.GetRequiredService<HybridCache>().RemoveByTagAsync(ExternalSchemes.CacheTag, Ct);

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex Antiforgery();
}
