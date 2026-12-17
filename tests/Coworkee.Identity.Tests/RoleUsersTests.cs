using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.Domain;
using Microsoft.AspNetCore.Identity;

namespace Coworkee.Identity.Tests;

/// <summary>The Users tab of a role: the queries it sends, the requests that give and take the role, who may send them, and the tenant borders.</summary>
public sealed class RoleUsersTests(IdentityApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync()
    {
        await app.ResetAllAsync();
        _setup = await app.SetupAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Fact]
    public async Task The_tab_queries_list_direct_users_and_members_of_groups_with_the_role_with_what_tells_them_apart()
    {
        var role = await RoleAsync("Clerks");
        var direct = await UserAsync("direct", role);
        var member = await UserAsync("member");
        await UserAsync("other");
        var group = await GroupAsync("Desk", role, member);

        var groups = await ValuesAsync(Admin, $"/odata/Groups?$filter=Roles/any(r: r/RoleId eq {role})&$select=Id,Name");
        var users = await ValuesAsync(Admin, $"/odata/Users?$filter=Roles/any(r: r/RoleId eq {role}) or Groups/any(m: m/GroupId in ({group}))&$orderby=Email"
            + "&$select=Id,Email,FirstName,LastName,IsActive,Roles,Groups");

        groups.Select(g => g.GetProperty("Name").GetString()).ShouldBe(["Desk"]);
        users.Select(u => u.GetProperty("Email").GetString()).ShouldBe(["direct@example.com", "member@example.com"]);
        users[0].GetProperty("Roles").EnumerateArray().Select(r => r.GetProperty("RoleId").GetGuid()).ShouldBe([role]);
        users[1].GetProperty("Roles").EnumerateArray().ShouldBeEmpty();
        users[1].GetProperty("Groups").EnumerateArray().Select(m => m.GetProperty("GroupId").GetGuid()).ShouldBe([group]);
        // the add dialog offers everyone but the direct users
        (await ValuesAsync(Admin, $"/odata/Users?$filter=not Roles/any(r: r/RoleId eq {role})")).Select(u => u.GetProperty("Id").GetGuid()).ShouldNotContain(direct);
    }

    [Fact]
    public async Task Giving_and_taking_the_role_needs_Users_Manage_and_readers_get_403()
    {
        var role = await RoleAsync("Clerks");
        var user = await UserAsync("clerk");
        var reader = app.As(await UserAsync("reader", await RoleAsync("Readers", IdentityPermissions.Roles.View, IdentityPermissions.Users.View, IdentityPermissions.Groups.View)),
            _setup.TenantId);

        (await reader.PostAsync($"/api/v1/identity/users/{user}/roles/{role}", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ValuesAsync(reader, $"/odata/Users?$filter=Roles/any(r: r/RoleId eq {role})")).ShouldBeEmpty();

        (await Admin.PostAsync($"/api/v1/identity/users/{user}/roles/{role}", null, Ct)).EnsureSuccessStatusCode();
        (await ValuesAsync(reader, $"/odata/Users?$filter=Roles/any(r: r/RoleId eq {role})")).Select(u => u.GetProperty("Id").GetGuid()).ShouldBe([user]);
        (await reader.DeleteAsync($"/api/v1/identity/users/{user}/roles/{role}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await Admin.DeleteAsync($"/api/v1/identity/users/{user}/roles/{role}", Ct)).EnsureSuccessStatusCode();
        (await ValuesAsync(reader, $"/odata/Users?$filter=Roles/any(r: r/RoleId eq {role})")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Users_and_roles_of_another_tenant_are_neither_listed_nor_given()
    {
        var role = await RoleAsync("Clerks");
        var user = await UserAsync("clerk");
        var (foreignUser, foreignRole) = await app.InDbAsync(null, db =>
        {
            var tenant = new Tenant { Name = "Other", Identifier = "other" };
            var other = new User { UserName = "x@other", Email = "x@other", TenantId = tenant.Id };
            var otherRole = new Role { Name = "Clerks", NormalizedName = "CLERKS", TenantId = tenant.Id };
            db.AddRange(tenant, other, otherRole);
            db.Add(new IdentityUserRole<Guid> { UserId = other.Id, RoleId = otherRole.Id });
            return Task.FromResult((other.Id, otherRole.Id));
        });

        (await Admin.PostAsync($"/api/v1/identity/users/{foreignUser}/roles/{role}", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Admin.PostAsync($"/api/v1/identity/users/{user}/roles/{foreignRole}", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ValuesAsync(Admin, $"/odata/Users?$filter=Roles/any(r: r/RoleId eq {foreignRole})")).ShouldBeEmpty();
        (await Admin.GetFromJsonAsync<RoleDto[]>("/api/v1/identity/roles", Ct))!.Select(r => r.Id).ShouldNotContain(foreignRole);
    }

    [Fact]
    public async Task The_roles_say_which_code_finds_a_role_by_its_name()
    {
        await RoleAsync(RoleAdministrationTests.FixedName);
        await RoleAsync("Clerks");

        var roles = (await Admin.GetFromJsonAsync<RoleDto[]>("/api/v1/identity/roles", Ct))!;

        roles.Single(r => r.Name == RoleAdministrationTests.FixedName).FixedBy.ShouldBe(RoleAdministrationTests.UsedBy);
        roles.Where(r => r.Name != RoleAdministrationTests.FixedName).ShouldAllBe(r => r.FixedBy == null);
    }

    private static async Task<List<JsonElement>> ValuesAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url, Ct);
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync(Ct));
        return [.. (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("value").EnumerateArray()];
    }

    private async Task<Guid> RoleAsync(string name, params string[] permissions)
    {
        var role = await (await Admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest(name, null), Ct)).Content.ReadFromJsonAsync<Guid>(Ct);
        if (permissions.Length > 0)
        {
            (await Admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Role/{role}", new NameListRequest(permissions), Ct)).EnsureSuccessStatusCode();
        }

        return role;
    }

    private async Task<Guid> UserAsync(string name, params Guid[] roles)
    {
        var response = await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest($"{name}@example.com", "Passw0rd!x", null, null), Ct);
        response.EnsureSuccessStatusCode();
        var user = (await response.Content.ReadFromJsonAsync<UserDto>(Ct))!.Id;
        if (roles.Length > 0)
        {
            (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{user}/roles", new IdListRequest(roles), Ct)).EnsureSuccessStatusCode();
        }

        return user;
    }

    private async Task<Guid> GroupAsync(string name, Guid role, params Guid[] members)
    {
        var group = await (await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest(name, null), Ct)).Content.ReadFromJsonAsync<Guid>(Ct);
        (await Admin.PutAsJsonAsync($"/api/v1/identity/groups/{group}/members", new IdListRequest(members), Ct)).EnsureSuccessStatusCode();
        (await Admin.PutAsJsonAsync($"/api/v1/identity/groups/{group}/roles", new IdListRequest([role]), Ct)).EnsureSuccessStatusCode();
        return group;
    }
}
