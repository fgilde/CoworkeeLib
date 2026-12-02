using System.Net;
using System.Net.Http.Json;
using Coworkee.AspNetCore.RateLimiting;
using Coworkee.Contracts;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.RateLimiting;
using Microsoft.AspNetCore.TestHost;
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
        await CreateAsync(Request(RateLimitTarget.Route, limit: 2) with { RoleIds = [role] });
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

        var preview = await ReadAsync<List<RateLimitRuleDto>>(await Admin.GetAsync($"{Api}/preview?userId={bob.Id}&tenantId={_setup.TenantId}&route=/limits/probe&method=GET", Ct));
        preview.Select(r => r.Id).ShouldBe([forGroup.Id]);
        (await ReadAsync<List<RateLimitRuleDto>>(await Admin.GetAsync($"{Api}/preview?route=limits/probe", Ct))).Select(r => r.Id).ShouldBe([baseline.Id]);
        // cached per user: no query per request
        await app.AsActorAsync(bob.Id, _setup.TenantId, async services =>
        {
            var audience = await RateLimitAudience.GetAsync(services, _setup.TenantId, bob.Id, Ct);
            audience.ShouldBe([role, parent, child], ignoreOrder: true);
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

    private static RateLimitRuleRequest Request(RateLimitTarget target, int limit) =>
        new(target, null, target == RateLimitTarget.Route ? "/limits/probe" : null, null, limit, TimeSpan.FromMinutes(1));

    private async Task<int> CountAllowedAsync(HttpClient client)
    {
        for (var allowed = 0; allowed < 10; allowed++)
        {
            if ((await client.GetAsync("/limits/probe", Ct)).StatusCode == HttpStatusCode.TooManyRequests)
            {
                return allowed;
            }
        }

        return 10;
    }

    private async Task<RateLimitRuleDto> CreateAsync(RateLimitRuleRequest request) =>
        await ReadAsync<RateLimitRuleDto>(await Admin.PostAsJsonAsync(Api, request, CoworkeeJson.Web, Ct));

    private async Task<List<RateLimitRuleDto>> RulesAsync() => await ReadAsync<List<RateLimitRuleDto>>(await Admin.GetAsync(Api, Ct));

    private async Task<UserDto> CreateUserAsync(string email) =>
        await ReadAsync<UserDto>(await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest(email, "Passw0rd!x", null, null), Ct));

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        response.IsSuccessStatusCode.ShouldBeTrue(await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(CoworkeeJson.Web, Ct))!;
    }
}
