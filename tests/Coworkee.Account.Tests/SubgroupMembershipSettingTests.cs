using System.Net.Http.Json;
using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.Contracts.Settings;
using Coworkee.Settings;

namespace Coworkee.Account.Tests;

public sealed class SubgroupMembershipSettingTests(AccountApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Theory]
    [InlineData("global")]
    [InlineData("tenant")]
    public async Task Switching_the_setting_off_limits_the_groups_to_the_memberships_and_on_again_reaches_the_sub_groups(string scope)
    {
        var p = await GroupAsync("P");
        var c = await GroupAsync("C", p);
        var c2 = await GroupAsync("C2", p);
        var bob = (await (await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest("bob@acme.test", "Passw0rd!x", null, null), Ct))
            .Content.ReadFromJsonAsync<UserDto>(Ct))!;
        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{p}/members/add", new IdListRequest([bob.Id]), Ct)).EnsureSuccessStatusCode();
        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{c}/members/add", new IdListRequest([bob.Id]), Ct)).EnsureSuccessStatusCode();
        var asBob = app.As(bob.Id, _setup.TenantId);

        (await MineAsync(asBob)).ShouldBe([p, c, c2], ignoreOrder: true);

        await SetAsync(scope, "false");

        (await MineAsync(asBob)).ShouldBe([p, c], ignoreOrder: true);

        await SetAsync(scope, "true");

        (await MineAsync(asBob)).ShouldBe([p, c, c2], ignoreOrder: true);
    }

    [Fact]
    public void A_change_reloads_the_groups_and_the_data_of_whom_it_reaches()
    {
        var mapper = new SubgroupMembershipSettingDefinitions();
        var global = new SettingValue { Name = SubgroupMembershipSetting.Name, Scope = SettingScope.Global, Value = "false" };
        var tenant = new SettingValue { Name = SubgroupMembershipSetting.Name, Scope = SettingScope.Tenant, Value = "false" };

        mapper.TopicsFor(global).ShouldBe([RealtimeTopics.GlobalPermissions]);
        mapper.SignalsFor(global).ShouldBe([DataFilterTopics.Changed]);
        mapper.TopicsFor(tenant).ShouldBe([RealtimeTopics.TenantPermissions]);
        mapper.SignalsFor(tenant).ShouldBe([DataFilterTopics.TenantChanged]);
        mapper.TopicsFor(new SettingValue { Name = "Account.ActiveRole", Scope = SettingScope.Global, Value = "false" }).ShouldBeEmpty();
    }

    private async Task SetAsync(string scope, string value) =>
        (await Admin.PutAsJsonAsync($"/api/v1/settings/{scope}", new SetSettingsRequest(new Dictionary<string, string?> { [SubgroupMembershipSetting.Name] = value }), Ct))
        .EnsureSuccessStatusCode();

    private async Task<Guid> GroupAsync(string name, Guid? parent = null) =>
        await (await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest(name, null, parent), Ct)).Content.ReadFromJsonAsync<Guid>(Ct);

    private static async Task<Guid[]> MineAsync(HttpClient client) =>
        [.. (await client.GetFromJsonAsync<List<MyGroupDto>>("/api/v1/identity/groups/mine", Ct))!.Select(g => g.Id)];
}
