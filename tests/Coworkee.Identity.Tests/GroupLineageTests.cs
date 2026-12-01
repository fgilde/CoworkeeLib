using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.Domain;

namespace Coworkee.Identity.Tests;

public sealed class GroupLineageTests(IdentityApp app) : IAsyncLifetime
{
    private const string Url = "/api/v1/identity/groups/mine/lineage";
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
    public async Task Lineage_is_memberships_and_their_ancestors()
    {
        var user = await UserAsync("member");
        var root = await GroupAsync("Root");
        var mid = await GroupAsync("Mid", root);
        var leaf = await GroupAsync("Leaf", mid);
        await GroupAsync("Other");
        await AddMemberAsync(leaf, user);

        (await LineageAsync(user)).ShouldBe([leaf, mid, root], ignoreOrder: true);
    }

    [Fact]
    public async Task Lineage_is_empty_without_groups()
    {
        await GroupAsync("Root");

        (await LineageAsync(await UserAsync("loner"))).ShouldBeEmpty();
    }

    [Fact]
    public async Task Lineage_needs_sign_in() =>
        (await app.Anonymous().GetAsync(Url, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

    [Fact]
    public async Task Groups_of_another_tenant_never_appear()
    {
        var mine = await GroupAsync("Mine");
        await AddMemberAsync(mine, _setup.AdminUserId);
        // a group of another tenant with the same user as member
        var foreign = await app.InDbAsync(null, async db =>
        {
            var tenant = new Tenant { Name = "Other", Identifier = "other" };
            db.Add(tenant);
            var group = new UserGroup { TenantId = tenant.Id, Name = "Foreign", Code = "99999" };
            group.Members.Add(new UserGroupMember { UserId = _setup.AdminUserId });
            db.Add(group);
            await Task.CompletedTask;
            return group.Id;
        });

        var lineage = await LineageAsync(_setup.AdminUserId);

        lineage.ShouldContain(mine);
        lineage.ShouldNotContain(foreign);
    }

    private async Task<Guid[]> LineageAsync(Guid user) => (await app.As(user, _setup.TenantId).GetFromJsonAsync<Guid[]>(Url, Ct))!;

    private async Task AddMemberAsync(Guid group, Guid user) =>
        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{group}/members/add", new IdListRequest([user]), Ct)).EnsureSuccessStatusCode();

    private async Task<Guid> GroupAsync(string name, Guid? parent = null)
    {
        var response = await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest(name, null, parent), Ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<Guid>(Ct);
    }

    private async Task<Guid> UserAsync(string name)
    {
        var response = await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest($"{name}@example.com", "Passw0rd!x", null, null), Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<UserDto>(Ct))!.Id;
    }
}
