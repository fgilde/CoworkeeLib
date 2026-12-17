using System.Net;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Pdf;
using Coworkee.Identity.Permissions;
using Coworkee.Identity.Users;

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
