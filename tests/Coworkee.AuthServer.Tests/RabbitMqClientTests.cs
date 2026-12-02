using System.IdentityModel.Tokens.Jwt;
using System.Net;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.AuthServer.Tests;

/// <summary>The client UseRabbitMq registers for RabbitMQ's management UI: tokens for the resource server rabbitmq, only for it and only for system administrators.</summary>
public sealed class RabbitMqClientTests(AuthApp app) : IAsyncLifetime
{
    private const string Scope = "openid profile email rabbitmq-admin";
    private Coworkee.Contracts.Identity.SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private OidcFlow ManagementUi() => new(app, AuthApp.RabbitMqClientId, AuthApp.RabbitMqUrl + "/js/oidc-oauth/login-callback.html") { Scope = Scope };

    [Fact]
    public async Task The_system_administrator_gets_a_token_rabbitmq_takes_as_administrator()
    {
        var tokens = await ManagementUi().SignInAsync("admin@acme.test", "Admin#12345");

        var access = new JwtSecurityTokenHandler().ReadJwtToken(tokens.GetProperty("access_token").GetString());
        access.Audiences.ShouldBe(["rabbitmq"]);
        // RabbitMQ reads the scopes as one string and maps rabbitmq-admin to its administrator tag and permissions (scope alias)
        access.Claims.Single(c => c.Type == "scope").Value.Split(' ').ShouldContain("rabbitmq-admin");
        access.Claims.Single(c => c.Type == "email").Value.ShouldBe("admin@acme.test");
        // signed with a key of /.well-known/jwks, where RabbitMQ fetches it
        access.Header.Kid.ShouldNotBeNullOrEmpty();
        access.SignatureAlgorithm.ShouldBe("RS256");
    }

    [Fact]
    public async Task Other_users_are_turned_away()
    {
        using (CurrentUserScope.Begin(new ImpersonatedUser(null, null)))
        using (var scope = app.App.Services.CreateScope())
        {
            var user = new User { TenantId = _setup.TenantId, UserName = "mallory@acme.test", Email = "mallory@acme.test", EmailConfirmed = true };
            (await scope.ServiceProvider.GetRequiredService<UserManager<User>>().CreateAsync(user, "Passw0rd!x")).Succeeded.ShouldBeTrue();
            await scope.ServiceProvider.GetRequiredService<AuthTestDbContext>().SaveChangesAsync(Ct);
        }

        var flow = ManagementUi();
        (await flow.LoginAsync("mallory@acme.test", "Passw0rd!x", flow.AuthorizeUrl)).StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var response = await flow.FollowAsync(await flow.AuthorizeAsync());

        response.Headers.Location!.ToString().ShouldStartWith(AuthApp.RabbitMqUrl);
        response.Headers.Location.Query.ShouldContain("error=access_denied");
        response.Headers.Location.Query.ShouldNotContain("code=");
    }

    [Theory]
    [InlineData(AuthApp.ClientId, AuthApp.RedirectUri)]
    [InlineData(AuthApp.SpaClientId, AuthApp.SpaUrl)]
    public async Task No_other_client_may_ask_for_the_rabbitmq_scope(string clientId, string redirectUri)
    {
        var flow = new OidcFlow(app, clientId, redirectUri) { Scope = Scope };
        (await flow.LoginAsync("admin@acme.test", "Admin#12345", flow.AuthorizeUrl)).StatusCode.ShouldBe(HttpStatusCode.Redirect);

        var response = await flow.FollowAsync(await flow.AuthorizeAsync());

        (response.Headers.Location?.ToString() ?? string.Empty).ShouldNotContain("code=");
        (response.Headers.Location?.Query ?? await response.Content.ReadAsStringAsync(Ct)).ShouldContain("not allowed to use the specified scope");
    }

    [Theory]
    [InlineData("/.well-known/openid-configuration", "GET")]
    [InlineData("/connect/token", "POST")]
    public async Task The_management_ui_reads_the_discovery_and_redeems_the_code_from_the_browser(string path, string method)
    {
        using var request = new HttpRequestMessage(HttpMethod.Options, path);
        request.Headers.Add("Origin", AuthApp.RabbitMqUrl);
        request.Headers.Add("Access-Control-Request-Method", method);
        request.Headers.Add("Access-Control-Request-Headers", "content-type");

        var response = await app.Browser().SendAsync(request, Ct);

        response.Headers.GetValues("Access-Control-Allow-Origin").ShouldBe([AuthApp.RabbitMqUrl]);
    }
}
