using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.ApiKeys;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Auditing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Ai.Tests;

/// <summary>Keys change afterwards: their permissions and groups, at once; revoked keys can be deleted.</summary>
public sealed class ApiKeyEditTests(AiApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Fact]
    public async Task The_owner_changes_a_keys_permissions_and_the_next_request_has_them_but_never_more_than_the_owner()
    {
        var user = app.As(await app.UserAsync(Admin, ApiKeyPermissions.Create, AiPermissions.Chat, NotePermissions.Write, IdentityPermissions.Users.View), _setup.TenantId);
        var created = await CreateAsync(user, AiPermissions.Chat);
        var key = KeyClient(created.Secret);
        (await PermissionsAsync(key)).ShouldBe([AiPermissions.Chat]);

        var changed = await UpdateAsync(user, created.Key.Id, new UpdateApiKeyRequest([AiPermissions.Chat, NotePermissions.Write, NotePermissions.Write]));

        changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await changed.Content.ReadFromJsonAsync<ApiKeyDto>(Ct))!.Scopes.ShouldBe([AiPermissions.Chat, NotePermissions.Write]);
        (await PermissionsAsync(key)).ShouldBe([AiPermissions.Chat, NotePermissions.Write], ignoreOrder: true);
        (await UpdateAsync(user, created.Key.Id, new UpdateApiKeyRequest([IdentityPermissions.Users.View]))).EnsureSuccessStatusCode();
        (await PermissionsAsync(key)).ShouldBe([IdentityPermissions.Users.View]);

        // what the owner does not have is forbidden, nothing changes
        (await UpdateAsync(user, created.Key.Id, new UpdateApiKeyRequest([AiPermissions.Chat, IdentityPermissions.Roles.Manage]))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await TryCreateAsync(user, IdentityPermissions.Roles.Manage)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await PermissionsAsync(key)).ShouldBe([IdentityPermissions.Users.View]);
        (await UpdateAsync(user, created.Key.Id, new UpdateApiKeyRequest([]))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Only_the_owner_changes_an_active_key_never_a_key_itself()
    {
        var owner = app.As(await app.UserAsync(Admin, ApiKeyPermissions.Create, AiPermissions.Chat, NotePermissions.Write), _setup.TenantId);
        var created = await CreateAsync(owner, ApiKeyPermissions.Create, AiPermissions.Chat);
        var other = app.As(await app.UserAsync(Admin, ApiKeyPermissions.Create, AiPermissions.Chat, NotePermissions.Write), _setup.TenantId);

        (await UpdateAsync(other, created.Key.Id, new UpdateApiKeyRequest([AiPermissions.Chat]))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await UpdateAsync(Admin, created.Key.Id, new UpdateApiKeyRequest([AiPermissions.Chat]))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await UpdateAsync(KeyClient(created.Secret), created.Key.Id, new UpdateApiKeyRequest([AiPermissions.Chat]))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await owner.PostAsync($"/api/v1/identity/api-keys/{created.Key.Id}/revoke", null, Ct)).EnsureSuccessStatusCode();
        (await UpdateAsync(owner, created.Key.Id, new UpdateApiKeyRequest([AiPermissions.Chat]))).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Revoked_keys_are_deleted_for_good_and_the_audit_trail_keeps_it()
    {
        var owner = app.As(await app.UserAsync(Admin, ApiKeyPermissions.Create, AiPermissions.Chat), _setup.TenantId);
        var created = await CreateAsync(owner, AiPermissions.Chat);
        var other = app.As(await app.UserAsync(Admin, ApiKeyPermissions.Create, AiPermissions.Chat), _setup.TenantId);

        // an active key is revoked first
        (await owner.DeleteAsync($"/api/v1/identity/api-keys/{created.Key.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await owner.PostAsync($"/api/v1/identity/api-keys/{created.Key.Id}/revoke", null, Ct)).EnsureSuccessStatusCode();
        (await other.DeleteAsync($"/api/v1/identity/api-keys/{created.Key.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await KeyClient(created.Secret).DeleteAsync($"/api/v1/identity/api-keys/{created.Key.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        (await owner.DeleteAsync($"/api/v1/identity/api-keys/{created.Key.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await owner.GetFromJsonAsync<ApiKeyDto[]>("/api/v1/identity/api-keys", Ct))!.ShouldBeEmpty();
        (await app.InDbAsync(db => db.Set<ApiKey>().IgnoreQueryFilters().AnyAsync(k => k.Id == created.Key.Id, Ct))).ShouldBeFalse();
        (await app.InDbAsync(db => db.Set<AuditEntry>().IgnoreQueryFilters()
            .AnyAsync(e => e.EntityType == nameof(ApiKey) && e.EntityId == created.Key.Id.ToString() && e.Action == AuditAction.Deleted, Ct))).ShouldBeTrue();
        (await owner.DeleteAsync($"/api/v1/identity/api-keys/{created.Key.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Administrators_delete_the_revoked_keys_of_their_organisation()
    {
        var owner = app.As(await app.UserAsync(Admin, ApiKeyPermissions.Create, AiPermissions.Chat), _setup.TenantId);
        var created = await CreateAsync(owner, AiPermissions.Chat);
        (await Admin.PostAsync($"/api/v1/identity/api-keys/{created.Key.Id}/revoke", null, Ct)).EnsureSuccessStatusCode();

        (await Admin.DeleteAsync($"/api/v1/identity/api-keys/{created.Key.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await owner.GetFromJsonAsync<ApiKeyDto[]>("/api/v1/identity/api-keys", Ct))!.ShouldBeEmpty();
    }

    // ApiKeys.Manage without ApiKeys.Create is enough for the keys of others (here of a user who lost the right to keys); without either nothing
    [Fact]
    public async Task A_manager_without_own_keys_revokes_and_deletes_the_keys_of_others()
    {
        var ownerId = await app.UserAsync(Admin, ApiKeyPermissions.Create, AiPermissions.Chat);
        var owner = app.As(ownerId, _setup.TenantId);
        var created = await CreateAsync(owner, AiPermissions.Chat);
        (await Admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/User/{ownerId}", new NameListRequest([AiPermissions.Chat]), Ct)).EnsureSuccessStatusCode();
        var manager = app.As(await app.UserAsync(Admin, ApiKeyPermissions.Manage, AiPermissions.Chat), _setup.TenantId);
        var nobody = app.As(await app.UserAsync(Admin, AiPermissions.Chat), _setup.TenantId);

        (await nobody.PostAsync($"/api/v1/identity/api-keys/{created.Key.Id}/revoke", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await manager.PostAsync($"/api/v1/identity/api-keys/{created.Key.Id}/revoke", null, Ct)).EnsureSuccessStatusCode();
        (await nobody.DeleteAsync($"/api/v1/identity/api-keys/{created.Key.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await manager.DeleteAsync($"/api/v1/identity/api-keys/{created.Key.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await app.InDbAsync(db => db.Set<Coworkee.Identity.ApiKeys.ApiKey>().IgnoreQueryFilters().AnyAsync(k => k.Id == created.Key.Id, Ct))).ShouldBeFalse();
    }

    [Fact]
    public async Task A_key_restricted_to_groups_sees_only_those_and_can_be_moved_to_others()
    {
        var a = await GroupAsync("Hamburg");
        var b = await GroupAsync("Bremen");
        var foreign = await GroupAsync("Munich");
        var userId = await app.UserAsync(Admin, ApiKeyPermissions.Create, AiPermissions.Chat);
        await MembersAsync(a, userId);
        await MembersAsync(b, userId);
        var user = app.As(userId, _setup.TenantId);
        (await GroupsAsync(user)).ShouldBe([a, b], ignoreOrder: true);

        var wide = await CreateAsync(user, AiPermissions.Chat);
        var narrow = await CreateAsync(user, [a], AiPermissions.Chat);

        narrow.Key.GroupIds.ShouldBe([a]);
        (await GroupsAsync(KeyClient(wide.Secret))).ShouldBe([a, b], ignoreOrder: true);
        (await GroupsAsync(KeyClient(narrow.Secret))).ShouldBe([a]);

        // moved to the other group: the next request sees that one only
        (await UpdateAsync(user, narrow.Key.Id, new UpdateApiKeyRequest([AiPermissions.Chat], [b]))).EnsureSuccessStatusCode();
        (await GroupsAsync(KeyClient(narrow.Secret))).ShouldBe([b]);
        (await UpdateAsync(user, narrow.Key.Id, new UpdateApiKeyRequest([AiPermissions.Chat]))).EnsureSuccessStatusCode();
        (await GroupsAsync(KeyClient(narrow.Secret))).ShouldBe([a, b], ignoreOrder: true);

        // a group the user does not reach is forbidden, on a new key and on a changed one
        (await TryCreateAsync(user, [foreign], AiPermissions.Chat)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await UpdateAsync(user, narrow.Key.Id, new UpdateApiKeyRequest([AiPermissions.Chat], [a, foreign]))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await GroupsAsync(KeyClient(narrow.Secret))).ShouldBe([a, b], ignoreOrder: true);
    }

    [Fact]
    public async Task An_administrator_restricts_a_key_to_any_group_of_the_organisation_but_not_to_another_organisations()
    {
        var hamburg = await GroupAsync("Hamburg");
        var bremen = await GroupAsync("Bremen");
        var admin = await CreateAsync(Admin, [bremen], AiPermissions.Chat, IdentityPermissions.Groups.ScopeAll);

        // a restricted key is a fixed selection: also for those who see every group, only its groups count
        var mine = (await KeyClient(admin.Secret).GetFromJsonAsync<MyGroupDto[]>("/api/v1/identity/groups/mine", Ct))!;
        mine.Where(g => g.Selected).Select(g => g.Id).ShouldBe([bremen]);
        mine.Select(g => g.Id).ShouldNotContain(hamburg);
        // the key reaches every group only with the permission among its own: without it, the administrator (no member of a group) reaches none of its groups
        (await KeyClient((await CreateAsync(Admin, [bremen], AiPermissions.Chat)).Secret).GetAsync("/api/v1/identity/groups/mine", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        // the group of another organisation is unknown here
        var otherTenant = await app.InDbAsync(async db =>
        {
            var tenant = new Tenant { Name = "Globex", Identifier = "globex-" + Guid.NewGuid().ToString("N")[..6] };
            var group = new UserGroup { TenantId = tenant.Id, Name = "Globex HQ" };
            db.Add(tenant);
            db.Add(group);
            await db.SaveChangesAsync(Ct);
            return group.Id;
        });
        (await TryCreateAsync(Admin, [otherTenant], AiPermissions.Chat)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_key_whose_user_left_its_groups_is_refused_and_never_sees_more()
    {
        var a = await GroupAsync("Hamburg");
        var b = await GroupAsync("Bremen");
        var userId = await app.UserAsync(Admin, ApiKeyPermissions.Create, AiPermissions.Chat);
        await MembersAsync(a, userId);
        await MembersAsync(b, userId);
        var key = KeyClient((await CreateAsync(app.As(userId, _setup.TenantId), [a], AiPermissions.Chat)).Secret);

        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{a}/members/remove", new IdListRequest([userId]), Ct)).EnsureSuccessStatusCode();

        // Bremen is still the user's, but not the key's: no group left reads as none, never as all
        (await key.GetAsync("/api/v1/identity/groups/mine", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_key_whose_groups_are_all_gone_is_refused()
    {
        var group = await GroupAsync("Hamburg");
        var key = await CreateAsync(Admin, [group], AiPermissions.Chat, IdentityPermissions.Groups.ScopeAll);
        (await KeyClient(key.Secret).GetAsync("/api/v1/identity/permissions/me", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await Admin.DeleteAsync($"/api/v1/identity/groups/{group}", Ct)).EnsureSuccessStatusCode();

        (await KeyClient(key.Secret).GetAsync("/api/v1/identity/permissions/me", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private async Task<Guid> GroupAsync(string name)
    {
        var response = await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest(name, null), Ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Guid>(Ct);
    }

    private async Task MembersAsync(Guid group, params Guid[] users) =>
        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{group}/members/add", new IdListRequest(users), Ct)).EnsureSuccessStatusCode();

    private static async Task<Guid[]> GroupsAsync(HttpClient client) =>
        [.. (await client.GetFromJsonAsync<MyGroupDto[]>("/api/v1/identity/groups/mine", Ct))!.Select(g => g.Id)];

    private HttpClient KeyClient(string secret)
    {
        var client = app.App.GetTestClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        return client;
    }

    private static async Task<string[]> PermissionsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<string[]>("/api/v1/identity/permissions/me", Ct))!;

    private static Task<HttpResponseMessage> UpdateAsync(HttpClient client, Guid id, UpdateApiKeyRequest request) =>
        client.PutAsJsonAsync($"/api/v1/identity/api-keys/{id}", request, Ct);

    private static Task<HttpResponseMessage> TryCreateAsync(HttpClient client, params string[] scopes) => TryCreateAsync(client, [], scopes);

    private static Task<HttpResponseMessage> TryCreateAsync(HttpClient client, Guid[] groups, params string[] scopes) =>
        client.PostAsJsonAsync("/api/v1/identity/api-keys", new CreateApiKeyRequest("Claude Desktop", null, DateTimeOffset.UtcNow.AddDays(30), scopes, GroupIds: groups), Ct);

    private static Task<CreatedApiKeyDto> CreateAsync(HttpClient client, params string[] scopes) => CreateAsync(client, [], scopes);

    private static async Task<CreatedApiKeyDto> CreateAsync(HttpClient client, Guid[] groups, params string[] scopes)
    {
        var response = await TryCreateAsync(client, groups, scopes);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<CreatedApiKeyDto>(Ct))!;
    }
}
