using System.Net;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Pdf;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Permissions;
using Coworkee.Identity.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.AuthServer.Tests;

/// <summary>A client with <c>Permission</c> (the sign-in proxy of the PDF tools): users of any organisation who hold the permission sign in, others are turned away.</summary>
public sealed class PermissionClientTests(AuthApp app) : IAsyncLifetime
{
    private const string Password = "Passw0rd!x";

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private OidcFlow Flow(string scope = "openid profile email") => new(app, AuthApp.PdfToolsClientId, AuthApp.PdfToolsRedirectUri, "pdf-secret") { Scope = scope };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_user_with_the_permission_signs_in_and_one_without_is_turned_away()
    {
        await CreateUserAsync("paula@acme.test", PdfToolsPermissions.Use);
        await CreateUserAsync("eve@acme.test");

        (await Flow().SignInAsync("paula@acme.test", Password)).GetProperty("id_token").GetString().ShouldNotBeNullOrEmpty();

        var flow = Flow();
        (await flow.LoginAsync("eve@acme.test", Password, flow.AuthorizeUrl)).StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var response = await flow.FollowAsync(await flow.AuthorizeAsync());
        response.Headers.Location!.ToString().ShouldStartWith(AuthApp.PdfToolsRedirectUri);
        response.Headers.Location.Query.ShouldContain("error=access_denied");
    }

    [Fact]
    public async Task The_administrator_has_the_permission_as_every_other()
    {
        (await Flow().SignInAsync("admin@acme.test", "Admin#12345")).GetProperty("id_token").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task A_user_who_loses_the_permission_loses_the_tool_at_the_next_refresh()
    {
        var user = await CreateUserAsync("rita@acme.test", PdfToolsPermissions.Use);
        var flow = Flow("openid profile email offline_access");
        var tokens = await flow.SignInAsync("rita@acme.test", Password);
        (await flow.RefreshAsync(tokens)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new SetGrants(PermissionProviderType.User, user, []))).IsSuccess.ShouldBeTrue();

        var refused = await flow.RefreshAsync(tokens);
        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync(Ct)).ShouldContain("invalid_grant");
    }

    [Fact]
    public async Task A_permission_taken_away_where_this_process_hears_nothing_of_it_counts_at_the_next_refresh()
    {
        var user = await CreateUserAsync("rosa@acme.test", PdfToolsPermissions.Use);
        var flow = Flow("openid profile email offline_access");
        var tokens = await flow.SignInAsync("rosa@acme.test", Password);
        (await flow.RefreshAsync(tokens)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // like the api in another process without Redis (or a lost invalidation): the grant goes, this process's cache is not told
        using (CurrentUserScope.Begin(new ImpersonatedUser(_setup.AdminUserId, _setup.TenantId)))
        using (var scope = app.App.Services.CreateScope())
        {
            (await scope.ServiceProvider.GetRequiredService<AuthTestDbContext>().Set<PermissionGrant>()
                .Where(g => g.ProviderType == PermissionProviderType.User && g.ProviderKey == user).ExecuteDeleteAsync(Ct)).ShouldBe(1);
        }

        var refused = await flow.RefreshAsync(tokens);
        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync(Ct)).ShouldContain("invalid_grant");
    }

    [Fact]
    public async Task A_client_with_permission_and_system_administrators_only_needs_both()
    {
        await CreateUserAsync("pia@acme.test", PdfToolsPermissions.Use);
        OidcFlow Both() => new(app, AuthApp.AdminPdfToolsClientId, AuthApp.PdfToolsRedirectUri, "admin-pdf-secret") { Scope = "openid profile email" };

        // the administrator of the system organisation holds every permission
        (await Both().SignInAsync("admin@acme.test", "Admin#12345")).GetProperty("id_token").GetString().ShouldNotBeNullOrEmpty();

        // the permission alone is not enough
        var flow = Both();
        (await flow.LoginAsync("pia@acme.test", Password, flow.AuthorizeUrl)).StatusCode.ShouldBe(HttpStatusCode.Redirect);
        var response = await flow.FollowAsync(await flow.AuthorizeAsync());
        response.Headers.Location!.Query.ShouldContain("error=access_denied");
        (await Flow().SignInAsync("pia@acme.test", Password)).GetProperty("id_token").GetString().ShouldNotBeNullOrEmpty();
    }

    private async Task<Guid> CreateUserAsync(string email, params string[] permissions)
    {
        var user = (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new CreateUser(new CreateUserRequest(email, Password, null, null)))).Value.Id;
        if (permissions.Length > 0)
        {
            (await OidcFlow.SendAsync(app, _setup.AdminUserId, _setup.TenantId, new SetGrants(PermissionProviderType.User, user, permissions))).IsSuccess.ShouldBeTrue();
        }

        return user;
    }
}
