using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts;
using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.Testing;
using Microsoft.AspNetCore.TestHost;

namespace Coworkee.Realtime.Tests;

/// <summary>Permission changes reach the clients of the organisation, and an active role narrows what a user may do on the server.</summary>
public sealed class LivePermissionTests(RealtimeApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.App.GetTestClient().AsUser(_setup.AdminUserId, _setup.TenantId);

    [Fact]
    public async Task Assigning_a_role_tells_the_organisation_and_the_new_permissions_are_served_at_once()
    {
        var bob = await CreateUserAsync("bob@acme.test");
        var readers = await CreateRoleAsync("Ticket readers", Ticket.ViewPermission);
        await using var listener = await app.ConnectAsync(bob.Id, _setup.TenantId);
        await listener.SubscribeAsync(RealtimeTopics.TenantPermissions);
        (await PermissionsOfAsync(bob.Id)).ShouldNotContain(Ticket.ViewPermission);

        (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{bob.Id}/roles", new IdListRequest([readers]), Ct)).EnsureSuccessStatusCode();

        await listener.NextAsync(e => e.Topic == RealtimeTopics.TenantPermissions);
        (await PermissionsOfAsync(bob.Id)).ShouldContain(Ticket.ViewPermission);
    }

    [Fact]
    public async Task Adding_and_removing_a_member_of_a_group_tells_the_member()
    {
        // the group picker of the member reloads its groups on this topic (GroupScopeState)
        var bob = await CreateUserAsync("bob@acme.test");
        var group = await (await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest("Hamburg", null), Ct)).Content.ReadFromJsonAsync<Guid>(Ct);
        await using var listener = await app.ConnectAsync(bob.Id, _setup.TenantId);
        await listener.SubscribeAsync(RealtimeTopics.TenantPermissions);

        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{group}/members/add", new IdListRequest([bob.Id]), Ct)).EnsureSuccessStatusCode();
        await listener.NextAsync(e => e.Topic == RealtimeTopics.TenantPermissions);

        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{group}/members/remove", new IdListRequest([bob.Id]), Ct)).EnsureSuccessStatusCode();
        await listener.NextAsync(e => e.Topic == RealtimeTopics.TenantPermissions);
    }

    [Fact]
    public async Task Roles_memberships_group_moves_and_the_active_role_signal_the_data_filters_of_the_organisation_only()
    {
        // role and group filters follow these rows: open tables, reports and client copies reload on the signal, once per save, without learning what changed
        var bob = await CreateUserAsync("bob@acme.test");
        var readers = await CreateRoleAsync("Ticket readers");
        var writers = await CreateRoleAsync("Ticket writers");
        var group = await (await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest("Hamburg", null), Ct)).Content.ReadFromJsonAsync<Guid>(Ct);
        var north = await (await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest("North", null), Ct)).Content.ReadFromJsonAsync<Guid>(Ct);
        var asBob = app.App.GetTestClient().AsUser(bob.Id, _setup.TenantId);
        var (otherAdmin, otherTenant) = await app.CreateTenantAdminAsync();
        await using var listener = await app.ConnectAsync(bob.Id, _setup.TenantId);
        await using var other = await app.ConnectAsync(otherAdmin, otherTenant);
        await listener.SubscribeAsync(DataFilterTopics.TenantChanged);
        await other.SubscribeAsync(DataFilterTopics.TenantChanged);

        async Task SignalsAsync(Func<Task<HttpResponseMessage>> change)
        {
            listener.Events.Clear();
            (await change()).EnsureSuccessStatusCode();
            var signal = await listener.NextAsync(e => e.Topic == DataFilterTopics.TenantChanged);
            signal.Type.ShouldBe(RealtimeEventTypes.Signal);
            signal.Actor.ShouldBeNull();
            signal.Payload.EnumerateObject().ShouldBeEmpty();
        }

        await SignalsAsync(() => Admin.PutAsJsonAsync($"/api/v1/identity/users/{bob.Id}/roles", new IdListRequest([readers, writers]), Ct));
        await Task.Delay(500, Ct);
        listener.Events.Count(e => e.Topic == DataFilterTopics.TenantChanged).ShouldBe(1);
        await SignalsAsync(() => Admin.PostAsJsonAsync($"/api/v1/identity/groups/{group}/members/add", new IdListRequest([bob.Id]), Ct));
        await SignalsAsync(() => Admin.PutAsJsonAsync($"/api/v1/identity/groups/{group}/roles", new IdListRequest([readers]), Ct));
        await SignalsAsync(() => Admin.PutAsJsonAsync($"/api/v1/identity/groups/{group}/parent", new MoveGroupRequest(north), Ct));
        await SignalsAsync(() => asBob.PutAsJsonAsync("/api/v1/identity/roles/me/active", new SetActiveRoleRequest(readers), Ct));

        other.Events.ShouldNotContain(e => e.Topic == DataFilterTopics.TenantChanged);
    }

    [Fact]
    public async Task Editing_the_grants_of_a_role_tells_the_organisation()
    {
        var readers = await CreateRoleAsync("Ticket readers");
        await using var listener = await app.ConnectAsync(_setup.AdminUserId, _setup.TenantId);
        await listener.SubscribeAsync(RealtimeTopics.TenantPermissions);

        (await Admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Role/{readers}", new NameListRequest([Ticket.ViewPermission]), Ct)).EnsureSuccessStatusCode();

        await listener.NextAsync(e => e.Topic == RealtimeTopics.TenantPermissions);
    }

    [Fact]
    public async Task An_active_role_narrows_the_permissions_to_that_role_and_never_widens_them()
    {
        var bob = await CreateUserAsync("bob@acme.test");
        var readers = await CreateRoleAsync("Ticket readers", Ticket.ViewPermission);
        var viewers = await CreateRoleAsync("User viewers", IdentityPermissions.Users.View);
        (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{bob.Id}/roles", new IdListRequest([readers, viewers]), Ct)).EnsureSuccessStatusCode();
        (await Admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/User/{bob.Id}", new NameListRequest([IdentityPermissions.Roles.View]), Ct)).EnsureSuccessStatusCode();
        var asBob = app.App.GetTestClient().AsUser(bob.Id, _setup.TenantId);

        var mine = (await asBob.GetFromJsonAsync<MyRolesDto>($"/api/v1/identity/roles/me?permission={Ticket.ViewPermission}", Ct))!;
        (mine.Enabled, mine.ActiveRoleId).ShouldBe((true, null));
        mine.Roles.Single(r => r.Id == readers).Grants.ShouldBeTrue();
        mine.Roles.Single(r => r.Id == viewers).Grants.ShouldBeFalse();

        (await asBob.PutAsJsonAsync("/api/v1/identity/roles/me/active", new SetActiveRoleRequest(viewers), Ct)).EnsureSuccessStatusCode();

        var narrowed = await PermissionsOfAsync(bob.Id);
        narrowed.ShouldContain(IdentityPermissions.Users.View);
        narrowed.ShouldNotContain(Ticket.ViewPermission);
        narrowed.ShouldNotContain(IdentityPermissions.Roles.View);
        (await asBob.GetFromJsonAsync<MyRolesDto>("/api/v1/identity/roles/me", Ct))!.ActiveRoleId.ShouldBe(viewers);
        (await asBob.GetAsync("/api/v1/identity/roles", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await asBob.PutAsJsonAsync("/api/v1/identity/roles/me/active", new SetActiveRoleRequest(null), Ct)).EnsureSuccessStatusCode();

        (await PermissionsOfAsync(bob.Id)).ShouldContain(Ticket.ViewPermission);
        (await asBob.GetAsync("/api/v1/identity/roles", Ct)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Only_an_own_role_can_become_active_and_switching_tells_the_organisation()
    {
        var bob = await CreateUserAsync("bob@acme.test");
        var readers = await CreateRoleAsync("Ticket readers", Ticket.ViewPermission);
        var other = await CreateRoleAsync("Others");
        (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{bob.Id}/roles", new IdListRequest([readers]), Ct)).EnsureSuccessStatusCode();
        var asBob = app.App.GetTestClient().AsUser(bob.Id, _setup.TenantId);
        await using var listener = await app.ConnectAsync(bob.Id, _setup.TenantId);
        await listener.SubscribeAsync(RealtimeTopics.TenantPermissions);

        (await asBob.PutAsJsonAsync("/api/v1/identity/roles/me/active", new SetActiveRoleRequest(other), Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await asBob.PutAsJsonAsync("/api/v1/identity/roles/me/active", new SetActiveRoleRequest(readers), Ct)).EnsureSuccessStatusCode();

        await listener.NextAsync(e => e.Topic == RealtimeTopics.TenantPermissions);
    }

    [Fact]
    public async Task Moving_the_users_of_a_role_tells_the_organisation_and_their_permissions_follow_at_once()
    {
        var bob = await CreateUserAsync("bob@acme.test");
        var plain = await CreateRoleAsync("Plain");
        var readers = await CreateRoleAsync("Ticket readers", Ticket.ViewPermission);
        (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{bob.Id}/roles", new IdListRequest([plain]), Ct)).EnsureSuccessStatusCode();
        (await PermissionsOfAsync(bob.Id)).ShouldNotContain(Ticket.ViewPermission);
        await using var listener = await app.ConnectAsync(bob.Id, _setup.TenantId);
        await listener.SubscribeAsync(RealtimeTopics.TenantPermissions);

        (await Admin.PostAsJsonAsync($"/api/v1/identity/roles/{plain}/users/transfer", new TransferRoleUsersRequest([readers], Move: true), Ct)).EnsureSuccessStatusCode();

        await listener.NextAsync(e => e.Topic == RealtimeTopics.TenantPermissions);
        (await PermissionsOfAsync(bob.Id)).ShouldContain(Ticket.ViewPermission);
    }

    [Fact]
    public async Task A_renamed_role_reaches_open_role_lists()
    {
        var readers = await CreateRoleAsync("Ticket readers");
        await using var listener = await app.ConnectAsync(_setup.AdminUserId, _setup.TenantId);
        await listener.SubscribeAsync("type:Role");

        (await Admin.PutAsJsonAsync($"/api/v1/identity/roles/{readers}", new RoleRequest("Ticket viewers", null), Ct)).EnsureSuccessStatusCode();

        await listener.NextAsync(e => e.Topic == "type:Role");
    }

    [Fact]
    public async Task Deactivating_a_user_ends_his_sessions()
    {
        var bob = await CreateUserAsync("bob@acme.test");
        await using var listener = await app.ConnectAsync(bob.Id, _setup.TenantId);
        await listener.SubscribeAsync(RealtimeTopics.User(bob.Id));

        (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{bob.Id}", new UpdateUserRequest(null, null, false), Ct)).EnsureSuccessStatusCode();

        await listener.NextAsync(e => e.Type == RealtimeEventTypes.SessionRevoked);
    }

    [Fact]
    public async Task Losing_a_role_takes_back_the_topics_it_allowed()
    {
        var bob = await CreateUserAsync("bob@acme.test");
        var readers = await CreateRoleAsync("Ticket readers", Ticket.ViewPermission);
        (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{bob.Id}/roles", new IdListRequest([readers]), Ct)).EnsureSuccessStatusCode();
        await using var listener = await app.ConnectAsync(bob.Id, _setup.TenantId);
        await listener.SubscribeAsync("type:Ticket");
        await listener.SubscribeAsync(RealtimeTopics.TenantPermissions);
        await using var admin = await app.ConnectAsync(_setup.AdminUserId, _setup.TenantId);
        await admin.SubscribeAsync("type:Ticket");

        (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{bob.Id}/roles", new IdListRequest([]), Ct)).EnsureSuccessStatusCode();
        await listener.NextAsync(e => e.Topic == RealtimeTopics.TenantPermissions);
        await Task.Delay(RealtimeAccessSignal.Settle * 3, Ct);

        await CreateTicketAsync("Secret");
        await admin.NextAsync(e => e.Topic == "type:Ticket");
        await Task.Delay(500, Ct);
        listener.Events.ShouldNotContain(e => e.Topic == "type:Ticket");
    }

    [Fact]
    public async Task Switching_to_a_role_without_the_permission_takes_back_the_topic_and_switching_back_allows_it_again()
    {
        var bob = await CreateUserAsync("bob@acme.test");
        var readers = await CreateRoleAsync("Ticket readers", Ticket.ViewPermission);
        var viewers = await CreateRoleAsync("User viewers", IdentityPermissions.Users.View);
        (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{bob.Id}/roles", new IdListRequest([readers, viewers]), Ct)).EnsureSuccessStatusCode();
        var asBob = app.App.GetTestClient().AsUser(bob.Id, _setup.TenantId);
        await using var listener = await app.ConnectAsync(bob.Id, _setup.TenantId);
        await listener.SubscribeAsync("type:Ticket");

        (await asBob.PutAsJsonAsync("/api/v1/identity/roles/me/active", new SetActiveRoleRequest(viewers), Ct)).EnsureSuccessStatusCode();
        await Task.Delay(RealtimeAccessSignal.Settle * 3, Ct);
        await CreateTicketAsync("Hidden");
        await Task.Delay(1000, Ct);
        listener.Events.ShouldNotContain(e => e.Topic == "type:Ticket");
        await Should.ThrowAsync<Microsoft.AspNetCore.SignalR.HubException>(() => listener.SubscribeAsync("type:Ticket"));

        (await asBob.PutAsJsonAsync("/api/v1/identity/roles/me/active", new SetActiveRoleRequest(readers), Ct)).EnsureSuccessStatusCode();
        await listener.SubscribeAsync("type:Ticket");
        await CreateTicketAsync("Visible");
        await listener.NextAsync(e => e.Topic == "type:Ticket");
    }

    private Task<Guid> CreateTicketAsync(string title) => app.AsActorAsync(_setup.AdminUserId, _setup.TenantId, async db =>
    {
        var ticket = new Ticket { Title = title };
        db.Add(ticket);
        await db.SaveChangesAsync(Ct);
        return ticket.Id;
    });

    private async Task<UserDto> CreateUserAsync(string email) =>
        (await (await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest(email, "Passw0rd!x", null, null), Ct)).Content.ReadFromJsonAsync<UserDto>(Ct))!;

    private async Task<Guid> CreateRoleAsync(string name, params string[] permissions)
    {
        var role = (await (await Admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest(name, null), Ct)).Content.ReadFromJsonAsync<Guid>(Ct))!;
        if (permissions.Length > 0)
        {
            (await Admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Role/{role}", new NameListRequest(permissions), Ct)).EnsureSuccessStatusCode();
        }

        return role;
    }

    private async Task<string[]> PermissionsOfAsync(Guid userId) =>
        (await app.App.GetTestClient().AsUser(userId, _setup.TenantId).GetFromJsonAsync<string[]>("/api/v1/identity/permissions/me", Ct))!;
}
