using System.Net.Http.Json;
using Coworkee.Application.Setup;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Setup;
using Coworkee.OData.Transfer;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Coworkee.Application.Groups;

namespace Coworkee.Identity.Tests;

/// <summary>Selections and schedules written when a group implied its sub-groups get the sub-groups once; later narrowing stays.</summary>
public sealed class ExactGroupSelectionSeedTests(IdentityApp app) : IAsyncLifetime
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
    public async Task Legacy_selection_gets_its_descendants_once()
    {
        var (user, p, c1, c1a) = await LegacyAsync();

        await SeedAsync(_setup.TenantId);

        (await StoredAsync(user)).ShouldBe([(p, true), (c1, true), (c1a, true)], ignoreOrder: true);
        // what the old expansion made active, now stored
        (await ActiveAsync(user)).ShouldBe([p, c1, c1a], ignoreOrder: true);
    }

    [Fact]
    public async Task A_second_run_keeps_a_narrowed_selection()
    {
        var (user, p, _, _) = await LegacyAsync();
        await SeedAsync(_setup.TenantId);

        (await app.As(user, _setup.TenantId).PutAsJsonAsync("/api/v1/identity/groups/mine/selection", new IdListRequest([p]), Ct)).EnsureSuccessStatusCode();
        await SeedAsync(_setup.TenantId);

        (await StoredAsync(user)).ShouldBe([(p, true)]);
        (await ActiveAsync(user)).ShouldBe([p]);
    }

    [Fact]
    public async Task Saving_the_same_group_before_the_seed_makes_the_row_exact()
    {
        var (user, p, _, _) = await LegacyAsync();

        (await app.As(user, _setup.TenantId).PutAsJsonAsync("/api/v1/identity/groups/mine/selection", new IdListRequest([p]), Ct)).EnsureSuccessStatusCode();
        await SeedAsync(_setup.TenantId);

        (await StoredAsync(user)).ShouldBe([(p, true)]);
    }

    [Fact]
    public async Task An_exact_row_of_a_sub_group_is_not_added_twice()
    {
        var (user, p, c1, c1a) = await LegacyAsync();
        await app.InDbAsync(null, db => { db.Add(new GroupSelection { UserId = user, GroupId = c1, Exact = true }); return Task.FromResult(0); });

        await SeedAsync(_setup.TenantId);

        (await StoredAsync(user)).ShouldBe([(p, true), (c1, true), (c1a, true)], ignoreOrder: true);
    }

    [Fact]
    public async Task Legacy_schedule_groups_get_their_descendants()
    {
        var (_, p, c1, c1a) = await LegacyAsync();
        var other = Guid.CreateVersion7();
        await app.InDbAsync(null, db =>
        {
            db.Add(Schedule(_setup.TenantId, "with", [p]));
            db.Add(Schedule(_setup.TenantId, "none", []));
            db.Add(Schedule(other, "foreign", [p]));
            return Task.FromResult(0);
        });

        await SeedAsync(_setup.TenantId);
        await SeedAsync(_setup.TenantId);

        var rows = await app.InDbAsync(null, db => db.Set<ExportSchedule>().IgnoreQueryFilters().AsNoTracking().ToListAsync(Ct));
        rows.Single(s => s.Name == "with").Groups.ShouldBe([p, c1, c1a], ignoreOrder: true);
        rows.Single(s => s.Name == "with").GroupsExact.ShouldBeTrue();
        rows.Single(s => s.Name == "none").Groups.ShouldBeEmpty();
        rows.Single(s => s.Name == "none").GroupsExact.ShouldBeTrue();
        // another tenant's schedule is left for its own run
        rows.Single(s => s.Name == "foreign").Groups.ShouldBe([p]);
        rows.Single(s => s.Name == "foreign").GroupsExact.ShouldBeFalse();
    }

    [Fact]
    public async Task Another_tenants_legacy_selection_is_untouched()
    {
        var (_, _, _, _) = await LegacyAsync();
        var other = Guid.CreateVersion7();
        var parent = new UserGroup { Name = "Pb", TenantId = other, Code = "00001" };
        var child = new UserGroup { Name = "Cb", TenantId = other, Code = "00001.00001", ParentId = parent.Id };
        var (pb, cb) = (parent.Id, child.Id);
        await app.InDbAsync(null, db =>
        {
            db.AddRange(parent, child);
            db.Add(new GroupSelection { UserId = _setup.AdminUserId, GroupId = pb });
            return Task.FromResult(0);
        });

        await SeedAsync(_setup.TenantId);

        (await StoredAsync(_setup.AdminUserId)).ShouldBe([(pb, false)]);

        await SeedAsync(other);

        (await StoredAsync(_setup.AdminUserId)).ShouldBe([(pb, true), (cb, true)], ignoreOrder: true);
    }

    private Task SeedAsync(Guid tenant) => app.App.Services.RunSeedContributorAsync<ExactGroupSelectionSeed>(new SeedContext(tenant, false, false), Ct);

    private static ExportSchedule Schedule(Guid tenant, string name, List<Guid> groups) =>
        new() { TenantId = tenant, UserId = Guid.CreateVersion7(), EntitySet = "Gadgets", Name = name, TimeZone = "UTC", Groups = groups };

    private async Task<(Guid, bool)[]> StoredAsync(Guid user) =>
        [.. (await app.InDbAsync(null, db => db.Set<GroupSelection>().AsNoTracking().Where(s => s.UserId == user).ToListAsync(Ct))).Select(s => (s.GroupId, s.Exact))];

    private async Task<IReadOnlyList<Guid>> ActiveAsync(Guid user)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(user, _setup.TenantId));
        await using var scope = app.App.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext();
        return await scope.ServiceProvider.GetRequiredService<IGroupScope>().ActiveAsync(Ct);
    }

    /// <summary>A member of P (children C1 and below it C1a) whose stored selection is the pre-conversion row of P alone: P, C1 and C1a were active.</summary>
    private async Task<(Guid User, Guid P, Guid C1, Guid C1a)> LegacyAsync()
    {
        var user = await Id<UserDto>("/api/v1/identity/users", new CreateUserRequest("legacy@example.com", "Passw0rd!x", null, null), u => u.Id);
        var p = await Id<Guid>("/api/v1/identity/groups", new GroupRequest("P", null), g => g);
        var c1 = await Id<Guid>("/api/v1/identity/groups", new GroupRequest("C1", null, p), g => g);
        var c1a = await Id<Guid>("/api/v1/identity/groups", new GroupRequest("C1a", null, c1), g => g);
        (await Admin.PostAsJsonAsync($"/api/v1/identity/groups/{p}/members/add", new IdListRequest([user]), Ct)).EnsureSuccessStatusCode();
        await app.InDbAsync(null, db => { db.Add(new GroupSelection { UserId = user, GroupId = p, Exact = false }); return Task.FromResult(0); });
        return (user, p, c1, c1a);
    }

    private async Task<Guid> Id<T>(string url, object body, Func<T, Guid> id)
    {
        var response = await Admin.PostAsJsonAsync(url, body, Ct);
        response.EnsureSuccessStatusCode();
        return id((await response.Content.ReadFromJsonAsync<T>(Ct))!);
    }
}
