using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Coworkee.Contracts.Features;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Webhooks;
using Coworkee.Identity.Domain;
using Coworkee.OData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Webhooks.Tests;

/// <summary>Users, groups, roles and tenants send events by default: readable in the picker, safe in the payload, read as the owner, kept per tenant.</summary>
public sealed partial class SystemEntityWebhookTests(WebhooksApp app) : IAsyncLifetime
{
    private static readonly string[] SecretColumns =
        ["passwordHash", "passwordHistory", "securityStamp", "concurrencyStamp", "keptSession", "normalizedEmail", "normalizedUserName", "normalizedName"];

    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [GeneratedRegex("hash|stamp|secret|token|authenticator|recovery", RegexOptions.IgnoreCase)]
    private static partial Regex Secretish();

    [Fact]
    public async Task The_picker_lists_the_system_events_by_readable_names_to_who_may_read_their_sets()
    {
        var all = (await Admin.GetFromJsonAsync<WebhookEventTypeDto[]>("/api/v1/webhooks/event-types", Ct))!.ToDictionary(e => e.Name);

        all["users.created"].ShouldBe(new WebhookEventTypeDto("users.created", "User created") { Kind = WebhookEventKind.Entity, EntitySet = "Users", SetTitle = "Users", Action = "created", System = true });
        all["groups.member_added"].Description.ShouldBe("Member added to group");
        all["groups.member_added"].EntitySet.ShouldBe("Groups");
        all["users.role_added"].Description.ShouldBe("Role given to user");
        all["groups.role_removed"].Description.ShouldBe("Role taken from group");
        all["roles.deleted"].Description.ShouldBe("Role deleted");
        all["tenants.created"].Description.ShouldBe("Tenant created");
        all["gadgets.created"].System.ShouldBeFalse();
        // the picker shows the set's title: its display name, else its name in words
        all["gadgets.created"].SetTitle.ShouldBe("Gadgets");
        all["parcels.created"].SetTitle.ShouldBe("Parcel boxes");
        all.Keys.ShouldNotContain("api_keys.created");
        all.Keys.ShouldNotContain("user_sessions.created");

        // users only: no groups, roles or tenants, and no role links (they name a role)
        var viewer = app.As(await CreateUserAsync("viewer@acme.test", WebhookPermissions.Manage, IdentityPermissions.Users.View), _setup.TenantId);
        var his = (await viewer.GetFromJsonAsync<WebhookEventTypeDto[]>("/api/v1/webhooks/event-types", Ct))!.Where(e => e.System).Select(e => e.Name).ToList();
        his.ShouldBe(["users.created", "users.deleted", "users.updated"]);

        // tenants are offered in the system tenant only, even with the permission
        var (other, otherAdmin) = await CreateTenantAsync("beta");
        var theirs = (await app.As(otherAdmin, other).GetFromJsonAsync<WebhookEventTypeDto[]>("/api/v1/webhooks/event-types", Ct))!.Select(e => e.Name).ToList();
        theirs.ShouldContain("users.created");
        theirs.ShouldNotContain("tenants.created");
    }

    [Fact]
    public async Task User_events_carry_the_columns_of_the_Users_set_and_never_a_secret()
    {
        await SubscribeAsync(Admin, ["users.*"]);

        var user = await ReadAsync<UserDto>(await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest("lisa@acme.test", "Passw0rd!x", "Lisa", "Lane"), Ct));
        (await Admin.PostAsJsonAsync($"/api/v1/identity/users/{user.Id}/lock", new LockUserRequest(app.Clock.GetUtcNow().AddDays(1)), Ct)).EnsureSuccessStatusCode();
        await app.SettleAsync();

        var bodies = app.Received.Select(r => JsonDocument.Parse(r.Body).RootElement).ToList();
        bodies.Select(b => b.GetProperty("type").GetString()).ShouldContain("users.created");
        bodies.Select(b => b.GetProperty("type").GetString()).ShouldContain("users.updated");
        foreach (var data in bodies.Select(b => b.GetProperty("data")))
        {
            data.GetProperty("id").GetGuid().ShouldBe(user.Id);
            data.GetProperty("email").GetString().ShouldBe("lisa@acme.test");
            var names = data.EnumerateObject().Select(p => p.Name).ToList();
            names.Intersect(SecretColumns).ShouldBeEmpty();
            names.Where(n => Secretish().IsMatch(n)).ShouldBeEmpty();
        }

        bodies.Last().GetProperty("data").GetProperty("lockoutEnd").ValueKind.ShouldNotBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_change_of_hidden_or_sign_in_columns_only_like_a_renewed_security_stamp_or_a_sign_in_is_no_event()
    {
        await SubscribeAsync(Admin, ["users.updated"]);

        await app.WithDbAsync(_setup.AdminUserId, _setup.TenantId, async db =>
        {
            var user = await db.Set<User>().SingleAsync(u => u.Id == _setup.AdminUserId, Ct);
            (user.SecurityStamp, user.ConcurrencyStamp, user.KeptSession) = (Guid.NewGuid().ToString(), Guid.NewGuid().ToString(), "sid");
            (user.LastLoginAt, user.AccessFailedCount) = (DateTimeOffset.UtcNow, user.AccessFailedCount + 1);
            return await db.SaveChangesAsync(Ct);
        });
        await app.SettleAsync();

        app.Received.ShouldBeEmpty();
    }

    [Fact]
    public async Task Members_and_roles_arrive_with_both_rows()
    {
        await SubscribeAsync(Admin, ["groups.member_added", "groups.member_removed", "users.role_added", "groups.role_added"]);
        var user = await ReadAsync<UserDto>(await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest("max@acme.test", "Passw0rd!x", "Max", null), Ct));
        var group = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest("Sales", null), Ct));
        var role = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest("Sellers", null), Ct));

        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{group}/members/add", new IdListRequest([user.Id]), Ct)).EnsureSuccessStatusCode();
        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{group}/members/remove", new IdListRequest([user.Id]), Ct)).EnsureSuccessStatusCode();
        (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{user.Id}/roles", new IdListRequest([role]), Ct)).EnsureSuccessStatusCode();
        (await Admin.PutAsJsonAsync($"/api/v1/identity/groups/{group}/roles", new IdListRequest([role]), Ct)).EnsureSuccessStatusCode();
        await app.SettleAsync();

        var events = app.Received.Select(r => JsonDocument.Parse(r.Body).RootElement).ToDictionary(b => b.GetProperty("type").GetString()!, b => b.GetProperty("data"));
        events.Keys.Order(StringComparer.Ordinal).ShouldBe(["groups.member_added", "groups.member_removed", "groups.role_added", "users.role_added"]);
        foreach (var name in new[] { "groups.member_added", "groups.member_removed" })
        {
            (events[name].GetProperty("group").GetProperty("id").GetGuid(), events[name].GetProperty("user").GetProperty("id").GetGuid()).ShouldBe((group, user.Id));
            events[name].GetProperty("group").GetProperty("name").GetString().ShouldBe("Sales");
            events[name].GetProperty("user").TryGetProperty("passwordHash", out _).ShouldBeFalse();
        }

        (events["users.role_added"].GetProperty("user").GetProperty("id").GetGuid(), events["users.role_added"].GetProperty("role").GetProperty("id").GetGuid()).ShouldBe((user.Id, role));
        events["users.role_added"].GetProperty("role").TryGetProperty("concurrencyStamp", out _).ShouldBeFalse();
        (events["groups.role_added"].GetProperty("group").GetProperty("id").GetGuid(), events["groups.role_added"].GetProperty("role").GetProperty("name").GetString())
            .ShouldBe((group, "Sellers"));
    }

    [Fact]
    public async Task An_owner_who_may_not_read_a_set_gets_none_of_its_events()
    {
        var blind = await CreateUserAsync("blind@acme.test", WebhookPermissions.Manage);
        var groupsOnly = await CreateUserAsync("groups@acme.test", WebhookPermissions.Manage, IdentityPermissions.Groups.View);
        await SubscribeAsync(app.As(blind, _setup.TenantId), ["users.*", "groups.*", "tenants.*"], "?blind");
        await SubscribeAsync(app.As(groupsOnly, _setup.TenantId), ["groups.*"], "?groups");
        await SubscribeAsync(Admin, ["users.created", "groups.member_added"], "?admin");
        await SettledAsync();

        var user = await ReadAsync<UserDto>(await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest("eve@acme.test", "Passw0rd!x", null, null), Ct));
        var group = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest("Ops", null), Ct));
        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{group}/members/add", new IdListRequest([user.Id]), Ct)).EnsureSuccessStatusCode();
        await CreateTenantAsync("gamma");
        await app.SettleAsync();

        app.Received.Where(r => r.Query == "?blind").ShouldBeEmpty();
        // he sees the group but not its member: the member event needs both
        app.Received.Where(r => r.Query == "?groups").Select(Type).ShouldBe(["groups.created"]);
        app.Received.Where(r => r.Query == "?admin").Select(Type).Order(StringComparer.Ordinal).ShouldBe(["groups.member_added", "users.created"]);
    }

    [Fact]
    public async Task A_tenant_never_hears_of_another_tenants_users_and_tenant_events_go_to_the_system_tenant()
    {
        await SubscribeAsync(Admin, ["*"], "?host");
        var (other, otherAdmin) = await CreateTenantAsync("delta");
        await app.SettleAsync();
        await SubscribeAsync(app.As(otherAdmin, other), ["*"], "?delta");
        app.Received.Clear();

        var ours = await ReadAsync<UserDto>(await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest("ours@acme.test", "Passw0rd!x", null, null), Ct));
        var theirs = await ReadAsync<UserDto>(await app.As(otherAdmin, other).PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest("theirs@delta.test", "Passw0rd!x", null, null), Ct));
        (await Admin.PutAsJsonAsync($"/api/v1/tenants/{other}", new TenantRequest("Delta Ltd", "delta", true), Ct)).EnsureSuccessStatusCode();
        await app.SettleAsync();

        var host = app.Received.Where(r => r.Query == "?host").Select(r => JsonDocument.Parse(r.Body).RootElement).ToList();
        var delta = app.Received.Where(r => r.Query == "?delta").Select(r => JsonDocument.Parse(r.Body).RootElement).ToList();
        host.Where(b => b.GetProperty("type").GetString() == "users.created").Select(b => b.GetProperty("data").GetProperty("id").GetGuid()).ShouldBe([ours.Id]);
        delta.Where(b => b.GetProperty("type").GetString() == "users.created").Select(b => b.GetProperty("data").GetProperty("id").GetGuid()).ShouldBe([theirs.Id]);
        host.ShouldAllBe(b => b.GetProperty("tenant").GetGuid() == _setup.TenantId);
        delta.ShouldAllBe(b => b.GetProperty("tenant").GetGuid() == other);
        delta.Select(b => b.GetProperty("type").GetString()).ShouldNotContain("tenants.updated");
        var updated = host.Single(b => b.GetProperty("type").GetString() == "tenants.updated").GetProperty("data");
        (updated.GetProperty("id").GetGuid(), updated.GetProperty("name").GetString()).ShouldBe((other, "Delta Ltd"));
    }

    [Fact]
    public async Task A_new_tenant_is_told_to_the_system_tenant_although_it_is_saved_under_its_own_id()
    {
        await SubscribeAsync(Admin, ["tenants.created"]);

        var (other, _) = await CreateTenantAsync("epsilon");
        await app.SettleAsync();

        var body = JsonDocument.Parse(app.Received.ShouldHaveSingleItem().Body).RootElement;
        (body.GetProperty("tenant").GetGuid(), body.GetProperty("data").GetProperty("id").GetGuid()).ShouldBe((_setup.TenantId, other));
    }

    [Fact]
    public void Apps_switch_the_system_sets_off_or_leave_out_one_of_them()
    {
        var registry = app.App.Services.GetRequiredService<ODataEntityRegistry>();
        WebhookEntities Of(Action<WebhookOptions> configure)
        {
            var options = new WebhookOptions();
            configure(options);
            return new WebhookEntities(Options.Create(options), registry, []);
        }

        var on = Of(_ => { });
        on.Types.ShouldBe([typeof(User), typeof(UserGroup), typeof(Role), typeof(Tenant)], ignoreOrder: true);
        on.Links.Count.ShouldBe(3);

        var off = Of(o => o.SystemEntities = false);
        off.Types.ShouldBeEmpty();
        off.Links.ShouldBeEmpty();

        // without users: no user events, no member events and no roles given to users; roles given to groups stay
        var withoutUsers = Of(o => o.Exclude<User>());
        withoutUsers.Types.ShouldBe([typeof(UserGroup), typeof(Role), typeof(Tenant)], ignoreOrder: true);
        withoutUsers.Links.Keys.ShouldBe([typeof(UserGroupRole)]);
    }

    // the outbox runs when the test says so: what the preparation changed goes out before the endpoints under test may hear of it
    private async Task SettledAsync()
    {
        await app.SettleAsync();
        app.Received.Clear();
    }

    private static string Type(ReceivedWebhook received) => JsonDocument.Parse(received.Body).RootElement.GetProperty("type").GetString()!;

    private async Task<(Guid Tenant, Guid Admin)> CreateTenantAsync(string identifier)
    {
        var tenant = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/tenants",
            new CreateTenantRequest(identifier, identifier, true, $"admin@{identifier}.test", "Admin#12345"), Ct));
        var admin = await app.WithDbAsync(null, tenant, db => db.Set<User>().IgnoreQueryFilters().Where(u => u.TenantId == tenant).Select(u => u.Id).SingleAsync(Ct));
        return (tenant, admin);
    }

    private async Task SubscribeAsync(HttpClient client, string[] events, string query = "") =>
        (await client.PostAsJsonAsync("/api/v1/webhooks", new WebhookRequest(app.ReceiverUrl + query, events, "test"), Ct)).EnsureSuccessStatusCode();

    private async Task<Guid> CreateUserAsync(string email, params string[] permissions)
    {
        var user = await ReadAsync<UserDto>(await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest(email, "Passw0rd!x", null, null), Ct));
        var role = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest($"Role {email}", null), Ct));
        (await Admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Role/{role}", new NameListRequest(permissions), Ct)).EnsureSuccessStatusCode();
        (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{user.Id}/roles", new IdListRequest([role]), Ct)).EnsureSuccessStatusCode();
        return user.Id;
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }
}
