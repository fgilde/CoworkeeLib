using System.Net;
using System.Net.Http.Json;
using Coworkee.AspNetCore.RateLimiting;
using Coworkee.Contracts;
using Coworkee.Contracts.Auditing;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.RateLimiting;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Settings.RateLimits;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Settings.Tests;

public sealed class RateLimitTests(SettingsApp app) : IAsyncLifetime
{
    private const string Api = "/api/v1/rate-limits";
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        // the reset emptied the table behind the cache's back
        await app.App.Services.GetRequiredService<HybridCache>().RemoveByTagAsync("coworkee:rate-limits");
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Fact]
    public async Task A_built_in_rule_changed_applies_at_once_and_a_reset_brings_back_the_library_values()
    {
        (await RulesAsync()).Single(r => r.BuiltIn == "upload").ShouldSatisfyAllConditions(
            r => r.Source.ShouldBe(RateLimitRuleSource.BuiltIn), r => r.PermitLimit.ShouldBe(120), r => r.Id.ShouldBeNull());

        var changed = await ReadAsync<RateLimitRuleDto>(await Admin.PutAsJsonAsync($"{Api}/built-in/upload",
            Request(RateLimitTarget.Route, limit: 1) with { Route = "/elsewhere", RoleIds = null }, CoworkeeJson.Web, Ct));

        changed.ShouldSatisfyAllConditions(r => r.Source.ShouldBe(RateLimitRuleSource.Rule), r => r.Target.ShouldBe(RateLimitTarget.Policy),
            r => r.Policy.ShouldBe("upload"), r => r.PermitLimit.ShouldBe(1));
        (await Admin.GetAsync("/limits/upload", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Admin.GetAsync("/limits/upload", Ct)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);

        (await Admin.DeleteAsync($"{Api}/built-in/upload", Ct)).EnsureSuccessStatusCode();

        (await RulesAsync()).Single(r => r.BuiltIn == "upload").Source.ShouldBe(RateLimitRuleSource.BuiltIn);
        (await Admin.GetAsync("/limits/upload", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Roles_and_groups_raise_the_limit_the_most_generous_wins_and_anonymous_callers_get_the_baseline()
    {
        var bob = await CreateUserAsync("bob@acme.test");
        var role = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest("Partners", null), Ct));
        var parent = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest("Sales", null), Ct));
        var child = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/groups", new GroupRequest("Sales north", null, parent), Ct));
        var baseline = await CreateAsync(Request(RateLimitTarget.Route, limit: 1));
        var forRole = await CreateAsync(Request(RateLimitTarget.Route, limit: 2) with { RoleIds = [role] });
        var forGroup = await CreateAsync(Request(RateLimitTarget.Route, limit: 3) with { GroupIds = [parent] });
        var asBob = app.As(bob.Id, _setup.TenantId);
        var anonymous = app.App.GetTestClient();

        (await CountAllowedAsync(anonymous)).ShouldBe(1);
        (await CountAllowedAsync(asBob)).ShouldBe(1);

        (await Admin.PostAsync($"/api/v1/identity/users/{bob.Id}/roles/{role}", null, Ct)).EnsureSuccessStatusCode();
        (await CountAllowedAsync(asBob)).ShouldBe(2);

        // a member of the sub-group gets the rule of its parent; three beats two
        (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{bob.Id}/groups", new IdListRequest([child]), Ct)).EnsureSuccessStatusCode();
        (await CountAllowedAsync(asBob)).ShouldBe(3);
        (await CountAllowedAsync(anonymous)).ShouldBe(0);

        // the group's place in the tree counts (the cached roles and groups are dropped on every change): out of the parent the role rule is the most
        // generous left, back under it the group rule, with the parent deleted (and the sub-group with it) the role rule again
        (await Admin.PutAsJsonAsync($"/api/v1/identity/groups/{child}/parent", new MoveGroupRequest(null), Ct)).EnsureSuccessStatusCode();
        (await PreviewAsync(bob.Id)).ShouldBe([forRole.Id]);
        (await Admin.PutAsJsonAsync($"/api/v1/identity/groups/{child}/parent", new MoveGroupRequest(parent), Ct)).EnsureSuccessStatusCode();
        (await PreviewAsync(bob.Id)).ShouldBe([forGroup.Id]);
        // deleted as DeleteGroup does (this host lacks the data filter tables its handler also clears): the sub-group, then the parent
        await app.InDbAsync(async db =>
        {
            db.RemoveRange(await db.Set<Coworkee.Identity.Domain.UserGroup>().IgnoreQueryFilters().Where(g => g.Id == child || g.Id == parent).OrderBy(g => g.Id == parent).ToListAsync(Ct));
            return await db.SaveChangesAsync(Ct);
        });
        (await PreviewAsync(bob.Id)).ShouldBe([forRole.Id]);

        (await ReadAsync<List<RateLimitRuleDto>>(await Admin.GetAsync($"{Api}/preview?route=limits/probe", Ct))).Select(r => r.Id).ShouldBe([baseline.Id]);
        // cached per user: no query per request
        await app.AsActorAsync(bob.Id, _setup.TenantId, async services =>
        {
            var audience = await RateLimitAudience.GetAsync(services, _setup.TenantId, bob.Id, Ct);
            audience.ShouldBe([role]);
            (await RateLimitAudience.GetAsync(services, _setup.TenantId, bob.Id, Ct)).ShouldBeSameAs(audience);
            return true;
        });
    }

    [Fact]
    public async Task Own_rules_apply_change_and_go_without_a_restart()
    {
        var anonymous = app.App.GetTestClient();
        (await anonymous.GetAsync("/limits/probe", Ct)).Headers.Contains("RateLimit").ShouldBeFalse();
        // every request reads the rules: the cached instance itself, no copy and no query
        var source = app.App.Services.GetRequiredService<IRateLimitRuleSource>();
        (await source.GetAsync(Ct)).ShouldBeSameAs(await source.GetAsync(Ct));

        var rule = await CreateAsync(Request(RateLimitTarget.Route, limit: 1) with { Algorithm = RateLimitAlgorithm.SlidingWindow, Note = " probe " });
        rule.Note.ShouldBe("probe");
        var limited = await anonymous.GetAsync("/limits/probe", Ct);
        limited.Headers.GetValues("RateLimit-Policy").Single().ShouldBe($"\"{rule.Id:N}\";q=1;w=60");
        (await anonymous.GetAsync("/limits/probe", Ct)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);

        (await Admin.PutAsJsonAsync($"{Api}/{rule.Id}", Request(RateLimitTarget.Route, limit: 5), CoworkeeJson.Web, Ct)).EnsureSuccessStatusCode();
        (await anonymous.GetAsync("/limits/probe", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await Admin.PutAsJsonAsync($"{Api}/{rule.Id}", Request(RateLimitTarget.Route, limit: 1) with { Enabled = false }, CoworkeeJson.Web, Ct)).EnsureSuccessStatusCode();
        (await anonymous.GetAsync("/limits/probe", Ct)).Headers.Contains("RateLimit").ShouldBeFalse();

        (await Admin.DeleteAsync($"{Api}/{rule.Id}", Ct)).EnsureSuccessStatusCode();
        (await RulesAsync()).ShouldNotContain(r => r.Id == rule.Id);
        (await Admin.DeleteAsync($"{Api}/{rule.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_route_catalogue_lists_every_route_with_the_rules_that_apply()
    {
        var forRole = await CreateAsync(Request(RateLimitTarget.Policy, limit: 500) with { Policy = "upload", RoleIds = [Guid.NewGuid()] });

        var routes = await ReadAsync<List<RateLimitRouteDto>>(await Admin.GetAsync($"{Api}/routes", Ct));

        var upload = routes.Single(r => r.Route == "/limits/upload");
        upload.ShouldSatisfyAllConditions(r => r.Method.ShouldBe("GET"), r => r.Policy.ShouldBe("upload"));
        upload.Rules.Select(r => r.BuiltIn ?? r.Id?.ToString()).ShouldBe(["upload", forRole.Id.ToString()], ignoreOrder: true);
        upload.Effective.Single().BuiltIn.ShouldBe("upload");
        routes.Single(r => r.Route == "/limits/probe").Rules.ShouldBeEmpty();
        routes.ShouldContain(r => r.Route == Api + "/" && r.Method == "GET" && r.Tag == "Rate limits");
    }

    [Fact]
    public async Task Rules_are_checked_before_they_are_stored()
    {
        async Task<HttpStatusCode> CreateStatusAsync(RateLimitRuleRequest request) => (await Admin.PostAsJsonAsync(Api, request, CoworkeeJson.Web, Ct)).StatusCode;

        (await CreateStatusAsync(Request(RateLimitTarget.Route, limit: 0))).ShouldBe(HttpStatusCode.BadRequest);
        (await CreateStatusAsync(Request(RateLimitTarget.Route, limit: 1) with { Window = TimeSpan.FromDays(2) })).ShouldBe(HttpStatusCode.BadRequest);
        (await CreateStatusAsync(Request(RateLimitTarget.Route, limit: 1) with { Window = TimeSpan.FromMilliseconds(1500) })).ShouldBe(HttpStatusCode.BadRequest);
        (await CreateStatusAsync(Request(RateLimitTarget.Route, limit: 1) with { Route = null })).ShouldBe(HttpStatusCode.BadRequest);
        (await CreateStatusAsync(Request(RateLimitTarget.Policy, limit: 1) with { Policy = "nope" })).ShouldBe(HttpStatusCode.BadRequest);
        (await CreateStatusAsync(Request(RateLimitTarget.Route, limit: 1) with { Method = "FETCH" })).ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PutAsJsonAsync($"{Api}/built-in/ai", Request(RateLimitTarget.Policy, limit: 1) with { RoleIds = [Guid.NewGuid()] }, CoworkeeJson.Web, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Admin.PutAsJsonAsync($"{Api}/built-in/nope", Request(RateLimitTarget.Policy, limit: 1), CoworkeeJson.Web, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await RulesAsync()).ShouldAllBe(r => r.Source == RateLimitRuleSource.BuiltIn);
    }

    [Fact]
    public async Task Managing_rate_limits_needs_the_permission_and_the_system_tenant()
    {
        var bob = await CreateUserAsync("bob@acme.test");
        var (otherAdmin, otherTenant) = await app.CreateTenantAdminAsync();

        foreach (var client in new[] { app.As(bob.Id, _setup.TenantId), app.As(otherAdmin, otherTenant) })
        {
            (await client.GetAsync(Api, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await client.GetAsync($"{Api}/routes", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await client.PostAsJsonAsync(Api, Request(RateLimitTarget.Route, limit: 1), CoworkeeJson.Web, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await client.DeleteAsync($"{Api}/built-in", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        (await RulesAsync()).ShouldAllBe(r => r.Source == RateLimitRuleSource.BuiltIn);
    }

    [Fact]
    public async Task Concurrent_first_changes_of_a_built_in_rule_all_succeed_and_store_one_row()
    {
        var responses = await Task.WhenAll(Enumerable.Range(1, 6).Select(i =>
            Admin.PutAsJsonAsync($"{Api}/built-in/upload", Request(RateLimitTarget.Route, limit: i) with { Route = "/elsewhere", RoleIds = null }, CoworkeeJson.Web, Ct)));

        responses.ShouldAllBe(r => r.IsSuccessStatusCode);
        (await app.InDbAsync(db => db.Set<RateLimit>().CountAsync(r => r.BuiltIn == "upload", Ct))).ShouldBe(1);
    }

    // the suite also runs on SQL Server and SQLite (CI providers job): each names and renames a table its own way
    private static Task<int> RenameRulesTableAsync(DbContext db, string from, string to)
    {
        var schema = db.Model.FindEntityType(typeof(RateLimit))!.GetSchema();
        var sql = db.GetService<ISqlGenerationHelper>();
        return db.Database.ExecuteSqlRawAsync(db.Database.ProviderName!.EndsWith(".SqlServer", StringComparison.Ordinal)
            ? $"EXEC sp_rename N'{schema}.{from}', N'{to}'"
            : $"ALTER TABLE {sql.DelimitIdentifier(from, schema)} RENAME TO {sql.DelimitIdentifier(to)}", Ct);
    }

    [Fact]
    public async Task Before_the_migration_the_rules_answer_a_clear_problem_and_the_status_tells_whether_limiting_is_on()
    {
        (await ReadAsync<RateLimitingStatusDto>(await Admin.GetAsync($"{Api}/status", Ct))).Enabled.ShouldBeTrue();
        (await app.As((await CreateUserAsync("carl@acme.test")).Id, _setup.TenantId).GetAsync($"{Api}/status", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        await app.InDbAsync(db => RenameRulesTableAsync(db, "RateLimits", "RateLimitsAway"));
        try
        {
            var response = await Admin.GetAsync(Api, Ct);
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await response.Content.ReadAsStringAsync(Ct)).ShouldContain("rate_limits.table_missing");

            // the changes too, whether the handler reads the table or only the save writes it
            foreach (var write in new[]
            {
                Admin.PostAsJsonAsync(Api, Request(RateLimitTarget.Route, limit: 1), CoworkeeJson.Web, Ct),
                Admin.PostAsJsonAsync(Api, Request(RateLimitTarget.Route, limit: 2) with { RoleIds = [Guid.NewGuid()] }, CoworkeeJson.Web, Ct),
                Admin.PutAsJsonAsync($"{Api}/{Guid.NewGuid()}", Request(RateLimitTarget.Route, limit: 1), CoworkeeJson.Web, Ct),
                Admin.DeleteAsync($"{Api}/{Guid.NewGuid()}", Ct),
                Admin.PutAsJsonAsync($"{Api}/built-in/upload", Request(RateLimitTarget.Route, limit: 1), CoworkeeJson.Web, Ct),
                Admin.DeleteAsync($"{Api}/built-in/upload", Ct),
                Admin.DeleteAsync($"{Api}/built-in", Ct),
            })
            {
                var answer = await write;
                answer.StatusCode.ShouldBe(HttpStatusCode.Conflict);
                (await answer.Content.ReadAsStringAsync(Ct)).ShouldContain("rate_limits.table_missing");
            }

            // the routes, the request log's limits and the preview show the built-in rules, which still apply
            (await ReadAsync<List<RateLimitRouteDto>>(await Admin.GetAsync($"{Api}/routes", Ct))).Single(r => r.Route == "/limits/upload")
                .Effective.Single().BuiltIn.ShouldBe("upload");
        }
        finally
        {
            await app.InDbAsync(db => RenameRulesTableAsync(db, "RateLimitsAway", "RateLimits"));
        }
    }

    [Fact]
    public async Task Request_log_viewers_of_the_system_tenant_read_the_effective_limits_and_nothing_else()
    {
        await ReadAsync<RateLimitRuleDto>(await Admin.PutAsJsonAsync($"{Api}/built-in/upload",
            Request(RateLimitTarget.Policy, limit: 50) with { Note = "for the admins only" }, CoworkeeJson.Web, Ct));
        var viewer = await UserAsync(AuditPermissions.Requests);

        var upload = (await ReadAsync<List<RateLimitRouteDto>>(await viewer.GetAsync($"{Api}/routes/effective", Ct))).Single(r => r.Route == "/limits/upload");

        upload.Rules.ShouldBeEmpty();
        upload.Effective.Single().ShouldSatisfyAllConditions(r => r.BuiltIn.ShouldBe("upload"), r => r.PermitLimit.ShouldBe(50), r => r.Note.ShouldBeNull());
        (await viewer.GetAsync($"{Api}/routes", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.GetAsync(Api, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        // without the permission, and in another tenant (installation-wide limits are not the tenant's business)
        var bob = await CreateUserAsync("bob@acme.test");
        var (otherAdmin, otherTenant) = await app.CreateTenantAdminAsync();
        (await app.As(bob.Id, _setup.TenantId).GetAsync($"{Api}/routes/effective", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await app.As(otherAdmin, otherTenant).GetAsync($"{Api}/routes/effective", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private async Task<List<Guid?>> PreviewAsync(Guid userId) =>
        [.. (await ReadAsync<List<RateLimitRuleDto>>(await Admin.GetAsync($"{Api}/preview?userId={userId}&tenantId={_setup.TenantId}&route=/limits/probe&method=GET", Ct)))
            .Select(r => r.Id)];

    [Fact]
    public async Task An_audience_rule_needs_a_limit_for_everyone_on_its_target()
    {
        var partners = new[] { Guid.NewGuid() };
        async Task<HttpResponseMessage> CreateRawAsync(RateLimitRuleRequest request) => await Admin.PostAsJsonAsync(Api, request, CoworkeeJson.Web, Ct);

        var refused = await CreateRawAsync(Request(RateLimitTarget.AllRoutes, limit: 10_000) with { RoleIds = partners });
        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync(Ct)).ShouldContain("add a limit for everyone on this target first");
        (await CreateRawAsync(Request(RateLimitTarget.Route, limit: 10) with { RoleIds = partners })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        // a disabled audience rule waits for its baseline
        (await CreateRawAsync(Request(RateLimitTarget.Route, limit: 10) with { RoleIds = partners, Enabled = false })).StatusCode.ShouldBe(HttpStatusCode.OK);

        // the built-in policy and a route of the policy have their baseline
        (await CreateRawAsync(Request(RateLimitTarget.Policy, limit: 500) with { Policy = "upload", GroupIds = partners })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await CreateRawAsync(Request(RateLimitTarget.Route, limit: 500) with { Route = "/limits/upload", RoleIds = partners })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await CreateRawAsync(Request(RateLimitTarget.Route, limit: 500) with { Route = "/limits/pair", RoleIds = partners })).StatusCode.ShouldBe(HttpStatusCode.OK);

        var baseline = await CreateAsync(Request(RateLimitTarget.Route, limit: 1));
        (await CreateRawAsync(Request(RateLimitTarget.Route, limit: 10) with { RoleIds = partners })).StatusCode.ShouldBe(HttpStatusCode.OK);
        // the baseline cannot become an audience rule of its own target: it would leave the others without one
        (await Admin.PutAsJsonAsync($"{Api}/{baseline.Id}", Request(RateLimitTarget.Route, limit: 1) with { RoleIds = partners }, CoworkeeJson.Web, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_route_limit_for_everyone_replaces_the_policy_baseline_and_partners_keep_their_policy_rule()
    {
        var bob = await CreateUserAsync("bob@acme.test");
        var role = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest("Partners", null), Ct));
        (await Admin.PutAsJsonAsync($"{Api}/built-in/upload", Request(RateLimitTarget.Policy, limit: 1), CoworkeeJson.Web, Ct)).EnsureSuccessStatusCode();
        await CreateAsync(Request(RateLimitTarget.Policy, limit: 4) with { Policy = "upload", RoleIds = [role] });
        var asBob = app.As(bob.Id, _setup.TenantId);

        (await CountAllowedAsync(asBob, "/limits/upload")).ShouldBe(1);
        await CreateAsync(Request(RateLimitTarget.Route, limit: 2) with { Route = "/limits/upload" });
        (await CountAllowedAsync(app.App.GetTestClient(), "/limits/upload")).ShouldBe(2);

        (await Admin.PostAsync($"/api/v1/identity/users/{bob.Id}/roles/{role}", null, Ct)).EnsureSuccessStatusCode();
        (await CountAllowedAsync(asBob, "/limits/upload")).ShouldBe(4);
    }

    [Fact]
    public async Task A_change_of_a_built_in_rule_the_configuration_no_longer_has_is_listed_as_orphaned_and_can_be_deleted()
    {
        var orphan = await app.InDbAsync(async db =>
        {
            var row = new Coworkee.Settings.RateLimits.RateLimit { BuiltIn = "gone", Target = RateLimitTarget.Policy, Policy = "gone", PermitLimit = 1, Window = TimeSpan.FromMinutes(1) };
            db.Add(row);
            await db.SaveChangesAsync(Ct);
            return row.Id;
        });
        var changed = await ReadAsync<RateLimitRuleDto>(await Admin.PutAsJsonAsync($"{Api}/built-in/ai", Request(RateLimitTarget.Policy, limit: 5), CoworkeeJson.Web, Ct));

        (await RulesAsync()).Single(r => r.Id == orphan).Source.ShouldBe(RateLimitRuleSource.Orphaned);
        (await app.App.Services.GetRequiredService<IRateLimitRuleSource>().GetAsync(Ct)).Rules.ShouldNotContain(r => r.Id == orphan);
        (await Admin.DeleteAsync($"{Api}/{changed.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound); // a built-in rule is reset, not deleted
        (await Admin.DeleteAsync($"{Api}/{orphan}", Ct)).EnsureSuccessStatusCode();
        (await RulesAsync()).ShouldNotContain(r => r.Id == orphan);
    }

    [Fact]
    public async Task A_rule_change_reads_well_in_the_audit_log()
    {
        var rule = await CreateAsync(Request(RateLimitTarget.Route, limit: 5) with { Partition = RateLimitPartition.IpAddress });

        var audited = await app.InDbAsync(db => db.Set<AuditEntry>().SingleAsync(e => e.EntityType == "RateLimit" && e.EntityId == rule.Id!.ToString(), Ct));

        audited.Changes.ShouldContain(c => c.Property == "Target" && c.NewValue == "\"Route\"");
        audited.Changes.ShouldContain(c => c.Property == "Partition" && c.NewValue == "\"IpAddress\"");
        audited.Changes.ShouldContain(c => c.Property == "Route" && c.NewValue == "\"/limits/probe\"");
    }

    private static RateLimitRuleRequest Request(RateLimitTarget target, int limit) =>
        new(target, null, target == RateLimitTarget.Route ? "/limits/probe" : null, null, limit, TimeSpan.FromMinutes(1));

    private async Task<int> CountAllowedAsync(HttpClient client, string path = "/limits/probe")
    {
        for (var allowed = 0; allowed < 10; allowed++)
        {
            if ((await client.GetAsync(path, Ct)).StatusCode == HttpStatusCode.TooManyRequests)
            {
                return allowed;
            }
        }

        return 10;
    }

    private async Task<RateLimitRuleDto> CreateAsync(RateLimitRuleRequest request) =>
        await ReadAsync<RateLimitRuleDto>(await Admin.PostAsJsonAsync(Api, request, CoworkeeJson.Web, Ct));

    private async Task<List<RateLimitRuleDto>> RulesAsync() => await ReadAsync<List<RateLimitRuleDto>>(await Admin.GetAsync(Api, Ct));

    private async Task<HttpClient> UserAsync(string permission)
    {
        var user = await CreateUserAsync($"u-{Guid.NewGuid():N}@acme.test");
        var role = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest("Role " + Guid.NewGuid().ToString("N")[..6], null), Ct));
        (await Admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Role/{role}", new NameListRequest([permission]), Ct)).EnsureSuccessStatusCode();
        (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{user.Id}/roles", new IdListRequest([role]), Ct)).EnsureSuccessStatusCode();
        return app.As(user.Id, _setup.TenantId);
    }

    private async Task<UserDto> CreateUserAsync(string email) =>
        await ReadAsync<UserDto>(await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest(email, "Passw0rd!x", null, null), Ct));

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(CoworkeeJson.Web, Ct))!;
    }
}
