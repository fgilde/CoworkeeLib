using System.IdentityModel.Tokens.Jwt;
using System.Net;
using Coworkee.AuthServer.Clients;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.AuthServer.Tests;

public sealed class ClientAdminTests(AuthApp app) : IAsyncLifetime
{
    private const string Admin = "admin@acme.test";
    private const string Password = "Admin#12345";
    private const string Callback = "https://other.test/cb";
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Clients_and_scopes_from_the_configuration_are_read_only()
    {
        var configured = (await SendAsync(new GetClients())).Value.Single(c => c.ClientId == AuthApp.ClientId);
        var scope = (await SendAsync(new GetScopes())).Value.Single(s => s.Name == "test_api");

        configured.Managed.ShouldBeTrue();
        scope.BuiltIn.ShouldBeTrue();
        scope.Resources.ShouldBe(["test_api"]);
        (await SendAsync(new DeleteClient(configured.Id))).Error!.Code.ShouldBe("auth.client_managed");
        (await SendAsync(new DeleteScope(scope.Id))).Error!.Code.ShouldBe("auth.scope_managed");
    }

    [Fact]
    public async Task A_confidential_client_gets_its_secret_once_and_signs_in_with_it()
    {
        var created = (await SendAsync(new CreateClient(Request("partner", "confidential", "implicit")))).Value;
        created.ClientSecret.ShouldNotBeNullOrEmpty();

        var tokens = await new OidcFlow(app, "partner", Callback, created.ClientSecret) { Scope = "openid profile offline_access" }.SignInAsync(Admin, Password);

        tokens.GetProperty("access_token").GetString().ShouldNotBeNullOrEmpty();
        (await SendAsync(new GetClients())).Value.Single(c => c.ClientId == "partner").Managed.ShouldBeFalse();
        (await SendAsync(new CreateClient(Request("partner", "public", "implicit")))).Error!.Code.ShouldBe("auth.client_exists");
    }

    // self-registered clients pile up: the Applications page reads a page from the database, searched by id, name or redirect address
    [Fact]
    public async Task The_clients_are_paged_and_searched_by_the_server()
    {
        foreach (var id in new[] { "paged-c", "paged-a", "paged-b" })
        {
            (await SendAsync(new CreateClient(Request(id, "public", "implicit")))).IsSuccess.ShouldBeTrue();
        }

        var first = (await SendAsync(new GetClientPage(new Contracts.PageRequest(1, 2, "PAGED-")))).Value;
        var second = (await SendAsync(new GetClientPage(new Contracts.PageRequest(2, 2, "paged-")))).Value;

        first.Items.Select(c => c.ClientId).ShouldBe(["paged-a", "paged-b"]);
        first.TotalCount.ShouldBe(3);
        second.Items.Select(c => c.ClientId).ShouldBe(["paged-c"]);
        (await SendAsync(new GetClientPage(new Contracts.PageRequest(1, 50, "other.test")))).Value.TotalCount.ShouldBe(3);
        (await SendAsync(new GetClientPage(new Contracts.PageRequest(1, 500)))).Error!.Kind.ShouldBe(ErrorKind.Validation);
    }

    [Fact]
    public async Task Invalid_clients_are_refused()
    {
        var result = await SendAsync(new CreateClient(Request("bad id", "secret-ish", "implicit") with { RedirectUris = ["not-an-address"] }));

        result.Error!.Kind.ShouldBe(ErrorKind.Validation);
    }

    [Fact]
    public async Task Explicit_consent_asks_once_and_the_user_can_revoke_the_application()
    {
        await SendAsync(new CreateClient(Request("partner", "public", "explicit")));
        var flow = new OidcFlow(app, "partner", Callback) { Scope = "openid profile offline_access" };
        await flow.LoginAsync(Admin, Password, flow.AuthorizeUrl);

        var consent = await flow.FollowAsync(await flow.AuthorizeAsync());
        var page = consent.RequestMessage!.RequestUri!.PathAndQuery;
        page.ShouldStartWith("/Account/Consent");
        (await consent.Content.ReadAsStringAsync(Ct)).ShouldContain("asks for access");
        var (allowed, _) = await flow.PostFormAsync(page, [], "Allow");
        var tokens = await flow.RedeemAsync(await flow.FollowAsync(allowed));
        (await flow.FollowAsync(await flow.AuthorizeAsync())).Headers.Location!.ToString().ShouldStartWith(Callback);

        var applications = await flow.Browser.GetStringAsync("/Account/Manage/Applications", Ct);
        applications.ShouldContain("Partner");
        var id = System.Text.RegularExpressions.Regex.Match(applications, "name=\"applicationId\" value=\"([^\"]+)\"").Groups[1].Value;
        (await flow.PostFormAsync("/Account/Manage/Applications", new() { ["applicationId"] = id })).Html.ShouldContain("The access was revoked");

        (await flow.RefreshAsync(tokens)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await flow.FollowAsync(await flow.AuthorizeAsync())).RequestMessage!.RequestUri!.PathAndQuery.ShouldStartWith("/Account/Consent");
    }

    [Fact]
    public async Task Declining_the_consent_returns_an_error_to_the_client()
    {
        await SendAsync(new CreateClient(Request("partner", "public", "explicit")));
        var flow = new OidcFlow(app, "partner", Callback) { Scope = "openid profile" };
        await flow.LoginAsync(Admin, Password, flow.AuthorizeUrl);
        var page = (await flow.FollowAsync(await flow.AuthorizeAsync())).RequestMessage!.RequestUri!.PathAndQuery;

        var (denied, _) = await flow.PostFormAsync(page, [], "Deny");

        var callback = await flow.FollowAsync(denied);
        callback.Headers.Location!.ToString().ShouldStartWith(Callback);
        callback.Headers.Location.Query.ShouldContain("error=consent_required");
    }

    [Fact]
    public async Task Stored_scopes_add_their_resources_to_the_access_token()
    {
        (await SendAsync(new CreateScope(new ScopeRequest("reports", "Reports", null, ["reports_api"])))).IsSuccess.ShouldBeTrue();
        await SendAsync(new CreateClient(Request("partner", "public", "implicit") with { Scopes = ["openid", "reports"] }));

        var tokens = await new OidcFlow(app, "partner", Callback) { Scope = "openid reports" }.SignInAsync(Admin, Password);

        new JwtSecurityTokenHandler().ReadJwtToken(tokens.GetProperty("access_token").GetString()).Audiences.ShouldContain("reports_api");
    }

    [Fact]
    public async Task Account_pages_allow_the_origins_of_stored_clients_and_show_the_branding()
    {
        await SendAsync(new CreateClient(Request("partner", "public", "implicit")));
        await app.App.Services.GetRequiredService<HybridCache>().RemoveAsync("coworkee:auth-clients", Ct);

        using var response = await app.Browser().GetAsync("/Account/Login", Ct);

        response.Headers.GetValues("Content-Security-Policy").Single().ShouldContain("https://other.test");
        var html = await response.Content.ReadAsStringAsync(Ct);
        html.ShouldContain("data-testid=\"brand\"");
        html.ShouldContain("--signal:");
    }

    [Fact]
    public async Task A_seed_that_fails_at_start_is_tried_again_until_the_clients_exist()
    {
        var services = app.App.Services;
        await using (var scope = services.CreateAsyncScope())
        {
            var manager = scope.ServiceProvider.GetRequiredService<OpenIddict.Abstractions.IOpenIddictApplicationManager>();
            await manager.DeleteAsync((await manager.FindByClientIdAsync(AuthApp.SpaClientId, Ct))!, Ct);
        }

        // the first scope fails as a database still migrating does; the retry finds it ready
        using var seeder = new AuthClientSeeder(new FlakyScopes(services.GetRequiredService<IServiceScopeFactory>()),
            services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Coworkee.Contracts.Configuration.AuthServerOptions>>(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthClientSeeder>.Instance) { RetryDelay = TimeSpan.FromMilliseconds(50) };

        await seeder.StartAsync(Ct);
        object? client = null;
        for (var i = 0; i < 100 && client is null; i++)
        {
            await Task.Delay(50, Ct);
            await using var scope = services.CreateAsyncScope();
            client = await scope.ServiceProvider.GetRequiredService<OpenIddict.Abstractions.IOpenIddictApplicationManager>().FindByClientIdAsync(AuthApp.SpaClientId, Ct);
        }

        await seeder.StopAsync(Ct);
        client.ShouldNotBeNull();
    }

    private sealed class FlakyScopes(IServiceScopeFactory inner) : IServiceScopeFactory
    {
        private int _calls;

        public IServiceScope CreateScope() =>
            Interlocked.Increment(ref _calls) == 1 ? throw new InvalidOperationException("Invalid object name 'OpenIddictApplications'.") : inner.CreateScope();
    }

    [Fact]
    public async Task Clients_and_scopes_the_configuration_dropped_are_removed_at_startup_admin_created_ones_stay()
    {
        await SendAsync(new CreateClient(Request("partner", "public", "implicit")));
        await SendAsync(new CreateScope(new ScopeRequest("reports", null, null, ["reports_api"])));
        await using (var scope = app.App.Services.CreateAsyncScope())
        {
            var managed = new Dictionary<string, System.Text.Json.JsonElement> { [AuthClientSeeder.ManagedProperty] = System.Text.Json.JsonSerializer.SerializeToElement(true) };
            var client = new OpenIddict.Abstractions.OpenIddictApplicationDescriptor { ClientId = "retired", ClientType = "public" };
            var apiScope = new OpenIddict.Abstractions.OpenIddictScopeDescriptor { Name = "retired_api" };
            foreach (var (key, value) in managed)
            {
                client.Properties[key] = value;
                apiScope.Properties[key] = value;
            }

            await scope.ServiceProvider.GetRequiredService<OpenIddict.Abstractions.IOpenIddictApplicationManager>().CreateAsync(client, Ct);
            await scope.ServiceProvider.GetRequiredService<OpenIddict.Abstractions.IOpenIddictScopeManager>().CreateAsync(apiScope, Ct);
        }

        await app.App.Services.GetRequiredService<AuthClientSeeder>().SeedAsync(Ct);

        (await SendAsync(new GetClients())).Value.Select(c => c.ClientId).ShouldBe([AuthApp.ClientId, AuthApp.ToolClientId, AuthApp.SpaClientId, AuthApp.RabbitMqClientId, AuthApp.PdfToolsClientId, AuthApp.AdminPdfToolsClientId, "mcp", "partner"], ignoreOrder: true);
        (await SendAsync(new GetScopes())).Value.Select(s => s.Name).ShouldBe(["rabbitmq-admin", "reports", "Shop", "test_api"], ignoreOrder: true);
    }

    [Fact]
    public void A_logo_from_another_origin_is_allowed_as_image()
    {
        var policy = CoworkeeAuthServerModule.ContentSecurityPolicy(new Contracts.Configuration.AuthServerOptions { LogoUrl = "https://web.test/coworkee-icon.svg" }, StoredClients.None);

        policy.ShouldContain("img-src 'self' data: https://web.test;");
        CoworkeeAuthServerModule.ContentSecurityPolicy(new Contracts.Configuration.AuthServerOptions { LogoUrl = "/logo.svg" }, StoredClients.None).ShouldContain("img-src 'self' data:;");
    }

    [Fact]
    public void Only_the_configured_origins_may_frame_the_account_pages()
    {
        CoworkeeAuthServerModule.ContentSecurityPolicy(new Contracts.Configuration.AuthServerOptions(), StoredClients.None).ShouldContain("frame-ancestors 'none';");
        CoworkeeAuthServerModule.ContentSecurityPolicy(new Contracts.Configuration.AuthServerOptions { FrameAncestors = ["https://desk.test/app", "not a url"] }, StoredClients.None)
            .ShouldContain("frame-ancestors https://desk.test;");
    }

    private static ClientRequest Request(string clientId, string type, string consent) =>
        new(clientId, "Partner", type, consent, [Callback], [], [ClientGrantTypes.AuthorizationCode, ClientGrantTypes.RefreshToken], ["openid", "profile", "offline_access"]);

    private Task<T> SendAsync<T>(Coworkee.Application.Messaging.IRequest<T> request) => OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, request);
}
