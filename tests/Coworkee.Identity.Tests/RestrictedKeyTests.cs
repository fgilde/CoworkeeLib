using System.Net.Http.Json;
using Coworkee.Application.Groups;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.Identity.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Identity.Tests;

/// <summary>
/// An API key restricted to groups narrows every shortcut that would otherwise widen a view (a selection, ScopeAll, administrator reach, impersonation), and
/// only for its own user: code acting as someone else inside the request gets that user's groups.
/// </summary>
public sealed class RestrictedKeyTests(IdentityApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private Guid _a;
    private Guid _hamburg;
    private Guid _b;
    private Guid _bob;

    public async ValueTask InitializeAsync()
    {
        Scoped(false);
        await app.ResetAllAsync();
        _setup = await app.SetupAsync();
        _a = await PostAsync<Guid>(Admin, "/api/v1/identity/groups", new GroupRequest("Customer A", null));
        _hamburg = await PostAsync<Guid>(Admin, "/api/v1/identity/groups", new GroupRequest("Hamburg", null, _a));
        _b = await PostAsync<Guid>(Admin, "/api/v1/identity/groups", new GroupRequest("Customer B", null));
        _bob = (await PostAsync<UserDto>(Admin, "/api/v1/identity/users", new CreateUserRequest("bob@b.test", "Passw0rd!x", null, null))).Id;
        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{_b}/members/add", new IdListRequest([_bob]), Ct)).EnsureSuccessStatusCode();
    }

    public ValueTask DisposeAsync()
    {
        Scoped(false);
        return ValueTask.CompletedTask;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private static readonly string[] AdminScopes =
        [IdentityPermissions.Groups.ScopeAll, IdentityPermissions.Users.Manage, IdentityPermissions.Users.View, IdentityPermissions.Users.Impersonate];

    [Fact]
    public async Task An_empty_or_foreign_selection_under_a_restricted_key_is_its_groups_never_all()
    {
        var key = await KeyAsync([_b]);
        await using var scope = app.App.Services.CreateAsyncScope();
        var groups = scope.ServiceProvider.GetRequiredService<IGroupScope>();
        using var actor = CurrentUserScope.Begin(new KeyActor(_setup.AdminUserId, _setup.TenantId, key, AdminScopes));

        using (GroupScope.Selection([_a]))
        {
            (await groups.SelectedAsync(Ct)).ShouldBe([_b]);
            (await groups.ActiveAsync(Ct)).ShouldBe([_b]);
        }

        using (GroupScope.Selection([]))
        {
            (await groups.SelectedAsync(Ct)).ShouldBe([_b]);
        }
    }

    [Fact]
    public async Task Acting_as_another_user_inside_a_key_request_gets_that_users_groups_and_no_cached_restriction()
    {
        var key = await KeyAsync([_hamburg]);
        await using var scope = app.App.Services.CreateAsyncScope();
        var groups = scope.ServiceProvider.GetRequiredService<IGroupScope>();

        using (CurrentUserScope.Begin(new KeyActor(_setup.AdminUserId, _setup.TenantId, key, AdminScopes)))
        {
            (await groups.AccessibleAsync(Ct)).ShouldBe([_hamburg]);

            // fan-out to Bob inside the key's request: the request still names the key, the restriction is not Bob's
            using (CurrentUserScope.Begin(new KeyActor(_bob, _setup.TenantId, key, null)))
            {
                (await groups.AccessibleAsync(Ct)).ShouldBe([_b]);
                (await groups.RestrictionAsync(Ct)).ShouldBeNull();
            }
        }

        // the same user without the key in the same scope: not the key's cached groups
        using (CurrentUserScope.Begin(new KeyActor(_setup.AdminUserId, _setup.TenantId, null, null)))
        {
            (await groups.AccessibleAsync(Ct)).ShouldBe([_a, _hamburg, _b], ignoreOrder: true);
        }
    }

    // also without group-scoped administration (the default), where an administrator otherwise reaches the whole organisation
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_restricted_administrator_key_administers_within_its_groups_only(bool groupScoped)
    {
        Scoped(groupScoped);
        var key = await KeyAsync([_a]);
        await using var scope = app.App.Services.CreateAsyncScope();
        var reach = scope.ServiceProvider.GetRequiredService<AdminReach>();
        using var actor = CurrentUserScope.Begin(new KeyActor(_setup.AdminUserId, _setup.TenantId, key, AdminScopes));

        (await reach.GroupIdsAsync(Ct)).ShouldBe([_a, _hamburg], ignoreOrder: true);
        (await reach.ReachesUserAsync(_bob, Ct)).ShouldBeFalse();
        (await reach.ReachesGroupAsync(_b, Ct)).ShouldBeFalse();
        (await reach.CheckAllAsync(Ct)).ShouldBe(AdminReach.AllGroupsRequired);
    }

    [Fact]
    public async Task A_restricted_key_cannot_start_an_impersonation()
    {
        var key = await KeyAsync([_b]);
        await using var scope = app.App.Services.CreateAsyncScope();
        using var actor = CurrentUserScope.Begin(new KeyActor(_setup.AdminUserId, _setup.TenantId, key, AdminScopes));

        var result = await scope.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(new StartImpersonation(_bob), Ct);

        result.IsSuccess.ShouldBeFalse();
        result.Error!.Kind.ShouldBe(Core.Results.ErrorKind.Forbidden);
    }

    private async Task<Guid> KeyAsync(Guid[] groups) =>
        (await PostAsync<CreatedApiKeyDto>(Admin, "/api/v1/identity/api-keys",
            new CreateApiKeyRequest("key", null, DateTimeOffset.UtcNow.AddDays(1), AdminScopes, GroupIds: groups))).Key.Id;

    private void Scoped(bool on) => app.App.Services.GetRequiredService<IOptions<IdentityAdministrationOptions>>().Value.GroupScopedAdministration = on;

    private static async Task<T> PostAsync<T>(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private sealed record KeyActor(Guid? UserId, Guid? TenantId, Guid? ApiKeyId, IReadOnlyCollection<string>? PermissionScopes) : ICurrentUser
    {
        public bool IsAuthenticated => true;

        public IReadOnlyCollection<string> Roles => [];
    }
}
