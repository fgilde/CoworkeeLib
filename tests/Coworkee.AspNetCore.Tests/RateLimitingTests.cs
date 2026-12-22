using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.AspNetCore.RateLimiting;
using Coworkee.Contracts.RateLimiting;
using Coworkee.Core.Modularity;
using Coworkee.Core.Security;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Coworkee.AspNetCore.Tests;

public sealed class RateLimitingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_policy_answers_429_with_problem_details_once_the_window_is_used_up()
    {
        await using var app = await StartAsync(new() { ["Coworkee:RateLimiting:Policies:ai:PermitLimit"] = "2" });
        var client = app.GetTestClient();

        (await client.GetAsync("/limited", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync("/limited", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var rejected = await client.GetAsync("/limited", Ct);

        rejected.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        rejected.Headers.RetryAfter.ShouldNotBeNull();
        (await rejected.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe("rate_limited");
        (await client.GetAsync("/free", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_global_limit_is_off_unless_configured_and_everything_is_off_when_disabled()
    {
        await using (var app = await StartAsync(new() { ["Coworkee:RateLimiting:Global:PermitLimit"] = "1" }))
        {
            (await app.GetTestClient().GetAsync("/free", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await app.GetTestClient().GetAsync("/free", Ct)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        }

        await using var disabled = await StartAsync(new() { ["Coworkee:RateLimiting:Enabled"] = "false", ["Coworkee:RateLimiting:Policies:ai:PermitLimit"] = "1" });
        for (var i = 0; i < 3; i++)
        {
            (await disabled.GetTestClient().GetAsync("/limited", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task An_IPv6_caller_counts_per_64_subnet_and_a_mapped_IPv4_address_as_the_IPv4_address()
    {
        await using var app = await StartAsync(new() { ["Coworkee:RateLimiting:Global:PermitLimit"] = "1" });
        async Task<HttpStatusCode> FromAsync(string ip) =>
            (HttpStatusCode)(await app.GetTestServer().SendAsync(c =>
            {
                c.Request.Path = "/free";
                c.Connection.RemoteIpAddress = IPAddress.Parse(ip);
            }, Ct)).Response.StatusCode;

        (await FromAsync("2001:db8:0:1::1")).ShouldBe(HttpStatusCode.OK);
        // another address of the same /64: the same caller
        (await FromAsync("2001:db8:0:1:ffff::2")).ShouldBe(HttpStatusCode.TooManyRequests);
        (await FromAsync("2001:db8:0:2::1")).ShouldBe(HttpStatusCode.OK);

        (await FromAsync("10.0.0.1")).ShouldBe(HttpStatusCode.OK);
        (await FromAsync("::ffff:10.0.0.1")).ShouldBe(HttpStatusCode.TooManyRequests);
        (await FromAsync("10.0.0.2")).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_built_in_rules_are_the_policies_of_before_with_the_configured_values()
    {
        await using var app = await StartAsync(new() { ["Coworkee:RateLimiting:Policies:ai:PermitLimit"] = "2", ["Coworkee:RateLimiting:Policies:mine:PermitLimit"] = "5" });

        var rules = (await app.Services.GetRequiredService<IRateLimitRuleSource>().GetAsync(Ct)).Rules;

        rules.Select(r => (r.BuiltIn, r.Source, r.PermitLimit, r.Window)).ShouldBe(
        [
            ("auth", RateLimitRuleSource.BuiltIn, 60, TimeSpan.FromMinutes(1)),
            ("ai", RateLimitRuleSource.Configured, 2, TimeSpan.FromMinutes(1)),
            ("apiKeys", RateLimitRuleSource.BuiltIn, 10, TimeSpan.FromMinutes(1)),
            ("clientRegistration", RateLimitRuleSource.BuiltIn, 20, TimeSpan.FromMinutes(1)),
            ("upload", RateLimitRuleSource.BuiltIn, 120, TimeSpan.FromMinutes(1)),
            ("tokens", RateLimitRuleSource.BuiltIn, 120, TimeSpan.FromMinutes(1)),
            ("widgets", RateLimitRuleSource.BuiltIn, 60, TimeSpan.FromMinutes(1)),
            ("widgetsOrigin", RateLimitRuleSource.BuiltIn, 600, TimeSpan.FromMinutes(1)),
            ("mine", RateLimitRuleSource.Configured, 5, TimeSpan.FromMinutes(1)),
        ], ignoreOrder: true);
        rules.ShouldAllBe(r => r.Target == RateLimitTarget.Policy && r.Policy == r.BuiltIn && r.Algorithm == RateLimitAlgorithm.FixedWindow && !r.HasAudience);
    }

    [Fact]
    public async Task Limited_routes_send_the_RateLimit_headers_and_free_routes_none()
    {
        await using var app = await StartAsync(new() { ["Coworkee:RateLimiting:Policies:ai:PermitLimit"] = "2" });
        var client = app.GetTestClient();

        var first = await client.GetAsync("/limited", Ct);
        first.Headers.GetValues("RateLimit-Policy").Single().ShouldBe("\"ai\";q=2;w=60");
        first.Headers.GetValues("RateLimit").Single().ShouldBe("\"ai\";r=1;t=60");
        await client.GetAsync("/limited", Ct);
        var rejected = await client.GetAsync("/limited", Ct);
        rejected.Headers.GetValues("RateLimit").Single().ShouldStartWith("\"ai\";r=0;t=");
        rejected.Headers.RetryAfter!.Delta!.Value.TotalSeconds.ShouldBeInRange(1, 60);

        var free = await client.GetAsync("/free", Ct);
        free.Headers.Contains("RateLimit").ShouldBeFalse();
        free.Headers.Contains("RateLimit-Policy").ShouldBeFalse();
    }

    [Fact]
    public async Task Users_and_API_keys_have_budgets_of_their_own_and_anonymous_callers_one_per_IP_address()
    {
        await using var app = await StartAsync(new() { ["Coworkee:RateLimiting:Policies:ai:PermitLimit"] = "1" });
        var client = app.GetTestClient();
        var user = Guid.NewGuid();

        (await SendAsync(client, null, null)).ShouldBe(HttpStatusCode.OK);
        (await SendAsync(client, null, null)).ShouldBe(HttpStatusCode.TooManyRequests);
        (await SendAsync(client, user, null)).ShouldBe(HttpStatusCode.OK);
        (await SendAsync(client, user, null)).ShouldBe(HttpStatusCode.TooManyRequests);
        // a key of the same user counts on its own, as does a second key
        (await SendAsync(client, user, Guid.NewGuid())).ShouldBe(HttpStatusCode.OK);
        (await SendAsync(client, user, Guid.NewGuid())).ShouldBe(HttpStatusCode.OK);
        (await SendAsync(client, Guid.NewGuid(), null)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Work_without_a_request_of_its_own_counts_in_the_policys_counter_of_the_same_user()
    {
        await using var app = await StartAsync(new() { ["Coworkee:RateLimiting:Policies:ai:PermitLimit"] = "2" });
        var client = app.GetTestClient();
        var user = Guid.NewGuid();
        var caller = new FixedUser(user);

        (await SendAsync(client, user, null)).ShouldBe(HttpStatusCode.OK);
        (await RateLimitPolicyCounter.AcquireAsync(app.Services, CoworkeeRateLimitOptions.Ai, caller, Ct)).ShouldBeNull();
        // the request and the work used up the window together
        (await RateLimitPolicyCounter.AcquireAsync(app.Services, CoworkeeRateLimitOptions.Ai, caller, Ct)).ShouldNotBeNull().ShouldBeGreaterThan(TimeSpan.Zero);
        (await SendAsync(client, user, null)).ShouldBe(HttpStatusCode.TooManyRequests);
        // another user, another policy and rules for all routes do not count here
        (await RateLimitPolicyCounter.AcquireAsync(app.Services, CoworkeeRateLimitOptions.Ai, new FixedUser(Guid.NewGuid()), Ct)).ShouldBeNull();
        (await RateLimitPolicyCounter.AcquireAsync(app.Services, "unknown", caller, Ct)).ShouldBeNull();

        await using var disabled = await StartAsync(new() { ["Coworkee:RateLimiting:Enabled"] = "false", ["Coworkee:RateLimiting:Policies:ai:PermitLimit"] = "1" });
        for (var i = 0; i < 3; i++)
        {
            (await RateLimitPolicyCounter.AcquireAsync(disabled.Services, CoworkeeRateLimitOptions.Ai, caller, Ct)).ShouldBeNull();
        }
    }

    [Fact]
    public async Task Rules_apply_from_the_next_request_on_without_a_restart()
    {
        var source = new SwappableRules();
        await using var app = await StartAsync([], services => services.AddSingleton<IRateLimitRuleSource>(source));
        var client = app.GetTestClient();
        (await client.GetAsync("/free", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        source.Rules = new([Rule(RateLimitTarget.Route, route: "/free", limit: 1)]);
        (await client.GetAsync("/free", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync("/free", Ct)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await client.GetAsync("/limited", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        source.Rules = new([]);
        (await client.GetAsync("/free", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public void A_route_rule_without_audience_replaces_the_policy_baseline_and_audience_rules_of_both_apply()
    {
        var policy = Rule(RateLimitTarget.Policy, policy: "ai", limit: 30);
        var partners = Rule(RateLimitTarget.Policy, policy: "ai", limit: 300, roles: [Guid.NewGuid()]);
        var global = Rule(RateLimitTarget.AllRoutes, limit: 1000);
        var forRole = Rule(RateLimitTarget.Route, route: "api/chat", limit: 100, roles: [Guid.NewGuid()]);
        var routeBaseline = Rule(RateLimitTarget.Route, route: "/api/chat", method: "POST", limit: 60);

        new RateLimitRuleSet([policy, global, forRole]).Match("/api/chat", "ai", "POST").ShouldBe([[global], [forRole, policy]]);
        new RateLimitRuleSet([policy, partners, forRole, routeBaseline]).Match("/api/chat", "ai", "POST").ShouldBe([[forRole, routeBaseline, partners]]);
        new RateLimitRuleSet([policy, partners, forRole, routeBaseline]).Match("/api/chat", "ai", "GET").ShouldBe([[forRole, policy, partners]]);
        new RateLimitRuleSet([policy with { Enabled = false }]).Match("/api/chat", "ai", "GET").ShouldBeEmpty();
        new RateLimitRuleSet([global]).Match("/hubs/realtime", null, "POST", allRoutes: false).ShouldBeEmpty();
        // a group's MapGet("/") has the pattern "/api/chat/": the same route as typed without the slash
        new RateLimitRuleSet([routeBaseline]).Match("/api/chat/", null, "POST").ShouldBe([[routeBaseline]]);
    }

    [Fact]
    public void Probes_are_never_limited_also_in_the_route_catalogue()
    {
        static RouteEndpoint Endpoint(string pattern) =>
            new(_ => Task.CompletedTask, Microsoft.AspNetCore.Routing.Patterns.RoutePatternFactory.Parse(pattern), 0, EndpointMetadataCollection.Empty, pattern);

        RateLimitRuleSet.NeverLimited(Endpoint("/alive")).ShouldBeTrue();
        RateLimitRuleSet.NeverLimited(Endpoint("health/ready")).ShouldBeTrue();
        RateLimitRuleSet.NeverLimited(Endpoint("/metrics/{name}")).ShouldBeTrue();
        RateLimitRuleSet.NeverLimited(Endpoint("/healthcare")).ShouldBeFalse();
        new RateLimitRuleSet([Rule(RateLimitTarget.AllRoutes, limit: 1)]).Match(Endpoint("/alive"), "GET").ShouldBeEmpty();
    }

    [Fact]
    public async Task The_match_of_an_endpoint_is_remembered_and_goes_with_the_endpoint()
    {
        static RouteEndpoint Endpoint(string pattern) =>
            new(_ => Task.CompletedTask, Microsoft.AspNetCore.Routing.Patterns.RoutePatternFactory.Parse(pattern), 0, EndpointMetadataCollection.Empty, pattern);

        // not inlined: the endpoint must not live in a local of the test
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static WeakReference MatchAndForget(RateLimitRuleSet rules)
        {
            var endpoint = Endpoint("/free");
            rules.Match(endpoint, "GET").ShouldNotBeEmpty();
            rules.Match(endpoint, "POST").ShouldNotBeEmpty();
            return new WeakReference(endpoint);
        }

        var all = Rule(RateLimitTarget.AllRoutes, limit: 1000);
        var posts = Rule(RateLimitTarget.Route, route: "/free", method: "POST", limit: 5);
        var rules = new RateLimitRuleSet([all, posts]);
        var endpoint = Endpoint("/free");

        // per endpoint and method, the same list again
        var get = rules.Match(endpoint, "GET");
        get.ShouldBe([[all]]);
        rules.Match(endpoint, "GET").ShouldBeSameAs(get);
        rules.Match(endpoint, "POST").ShouldBe([[all], [posts]]);
        rules.Match(endpoint, "POST").ShouldBeSameAs(rules.Match(endpoint, "POST"));
        rules.Match(endpoint, null).ShouldBe([[all], [posts]]);
        rules.Match(endpoint, "GET").ShouldBeSameAs(get);
        // another endpoint of the same route has its own entry, a request without endpoint too
        rules.Match(Endpoint("/free"), "GET").ShouldSatisfyAllConditions(other => other.ShouldBe([[all]]), other => other.ShouldNotBeSameAs(get));
        rules.Match(null, "GET").ShouldBe([[all]]);
        rules.Match(null, "GET").ShouldBeSameAs(rules.Match(null, "GET"));
        // a method a client made up is not remembered
        rules.Match(endpoint, "BREW").ShouldNotBeSameAs(rules.Match(endpoint, "BREW"));

        // many requests at once: one entry
        var fresh = Endpoint("/free");
        var matches = await Task.WhenAll(Enumerable.Range(0, 32).Select(_ => Task.Run(() => rules.Match(fresh, "POST"), Ct)));
        matches.ShouldAllBe(m => ReferenceEquals(m, matches[0]));
        matches[0].ShouldBe([[all], [posts]]);

        // endpoints are built again when the routes change at runtime: the set does not keep the ones before
        var gone = MatchAndForget(rules);
        for (var i = 0; i < 3 && gone.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        gone.IsAlive.ShouldBeFalse();
        GC.KeepAlive(rules);
    }

    [Fact]
    public async Task Audience_rules_only_raise_a_baseline_and_hubs_and_health_checks_are_left_out()
    {
        var partner = Guid.NewGuid();
        var source = new SwappableRules { Rules = new([Rule(RateLimitTarget.AllRoutes, limit: 1, roles: [partner])]) };
        await using var app = await StartAsync([], services => services.AddSingleton<IRateLimitRuleSource>(source));
        var client = app.GetTestClient();

        // no limit for everyone on the target: the audience rule limits nobody
        for (var i = 0; i < 3; i++)
        {
            (await client.GetAsync("/free", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        source.Rules = new([Rule(RateLimitTarget.AllRoutes, limit: 1), Rule(RateLimitTarget.Route, route: "/health", limit: 1)]);
        for (var i = 0; i < 3; i++)
        {
            (await client.GetAsync("/health", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await client.GetAsync("/hub", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await client.GetAsync("/free", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync("/free", Ct)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Liveness_and_metrics_probes_are_never_counted_mapped_or_not()
    {
        var source = new SwappableRules { Rules = new([Rule(RateLimitTarget.AllRoutes, limit: 1, window: TimeSpan.FromHours(1))]) };
        await using var app = await StartAsync([], services => services.AddSingleton<IRateLimitRuleSource>(source));
        var client = app.GetTestClient();

        // /alive mapped as a plain endpoint, /metrics answered by a middleware (no endpoint): the template's probes of MapDefaultEndpoints and a scraper
        for (var i = 0; i < 3; i++)
        {
            (await client.GetAsync("/alive", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await client.GetAsync("/metrics", Ct)).StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
            (await client.GetAsync("/health/ready", Ct)).StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests);
        }

        (await client.GetAsync("/free", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync("/free", Ct)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task A_catch_all_route_on_a_probe_path_is_counted_like_any_other_route()
    {
        var source = new SwappableRules { Rules = new([Rule(RateLimitTarget.AllRoutes, limit: 1, window: TimeSpan.FromHours(1))]) };
        await using var app = await StartAsync(new() { ["Test:Fallback"] = "true" }, services => services.AddSingleton<IRateLimitRuleSource>(source));
        var client = app.GetTestClient();

        (await client.GetAsync("/alive", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync("/alive", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync("/health/anything", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync("/health/anything", Ct)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public void The_most_generous_applicable_rule_wins_and_anonymous_callers_get_the_baseline()
    {
        var (role, group, other) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var baseline = Rule(RateLimitTarget.Policy, policy: "ai", limit: 10);
        var forRole = Rule(RateLimitTarget.Policy, policy: "ai", limit: 100, roles: [role]);
        var forGroup = Rule(RateLimitTarget.Policy, policy: "ai", limit: 60, window: TimeSpan.FromSeconds(10), groups: [group]);
        var stricter = Rule(RateLimitTarget.Policy, policy: "ai", limit: 1, roles: [other]);
        RateLimitRuleDto[] rules = [baseline, forRole, forGroup, stricter];

        RateLimitRuleSet.MostGenerous(rules, null).ShouldBe(baseline);
        RateLimitRuleSet.MostGenerous(rules, new HashSet<Guid>()).ShouldBe(baseline);
        RateLimitRuleSet.MostGenerous(rules, new HashSet<Guid> { role }).ShouldBe(forRole);
        RateLimitRuleSet.MostGenerous(rules, new HashSet<Guid> { role, group }).ShouldBe(forGroup); // 6/s beats 100/min
        RateLimitRuleSet.MostGenerous(rules, new HashSet<Guid> { other }).ShouldBe(baseline);
        RateLimitRuleSet.MostGenerous([forRole], null).ShouldBeNull();
        RateLimitRuleSet.MostGenerous([forRole], new HashSet<Guid> { role }).ShouldBeNull(); // no baseline: nobody is limited
    }

    [Fact]
    public async Task A_fixed_window_renews_all_at_once_one_window_after_the_first_request()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-02T10:00:00.500Z", CultureInfo.InvariantCulture));
        var counters = new MemoryRateLimitCounters(clock);
        var rule = Rule(RateLimitTarget.AllRoutes, limit: 2);

        (await counters.AcquireAsync("k", rule, Ct)).ShouldBe(new RateLimitLease(true, 1, TimeSpan.FromMinutes(1)));
        clock.Advance(TimeSpan.FromSeconds(50));
        (await counters.AcquireAsync("k", rule, Ct)).Allowed.ShouldBeTrue();
        (await counters.AcquireAsync("k", rule, Ct)).ShouldBe(new RateLimitLease(false, 0, TimeSpan.FromSeconds(10)));
        (await counters.AcquireAsync("other", rule, Ct)).Allowed.ShouldBeTrue();
        clock.Advance(TimeSpan.FromSeconds(10));
        (await counters.AcquireAsync("k", rule, Ct)).ShouldBe(new RateLimitLease(true, 1, TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public async Task Full_in_memory_counters_let_new_callers_through_uncounted_and_take_them_again_once_windows_end()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-02T10:00:00Z", CultureInfo.InvariantCulture));
        var counters = new MemoryRateLimitCounters(clock, maxCounters: 3);
        var rule = Rule(RateLimitTarget.AllRoutes, limit: 1);

        // a flood of distinct callers (changing IP addresses) stays at the cap
        for (var i = 0; i < 1_000; i++)
        {
            (await counters.AcquireAsync($"ip:{i}", rule, Ct)).Allowed.ShouldBeTrue();
        }

        counters.Count.ShouldBe(3);
        counters.IsFull.ShouldBeTrue(); // the rate limits page says so
        (await counters.AcquireAsync("ip:0", rule, Ct)).Allowed.ShouldBeFalse(); // counted callers keep their budget
        (await counters.AcquireAsync("ip:999", rule, Ct)).Allowed.ShouldBeTrue(); // uncounted
        (await counters.AcquireAsync("ip:999", rule, Ct)).Allowed.ShouldBeTrue();

        // the windows end: the sweep (thread pool) frees the counters and new callers are counted again
        clock.Advance(TimeSpan.FromMinutes(2));
        await counters.AcquireAsync("ip:trigger", rule, Ct);
        for (var i = 0; i < 100 && counters.Count > 0; i++)
        {
            await Task.Delay(20, Ct);
        }

        counters.Count.ShouldBe(0);
        counters.IsFull.ShouldBeFalse();
        (await counters.AcquireAsync("ip:999", rule, Ct)).Allowed.ShouldBeTrue();
        (await counters.AcquireAsync("ip:999", rule, Ct)).Allowed.ShouldBeFalse();
    }

    [Fact]
    public async Task A_sliding_window_still_counts_the_share_of_the_previous_window_inside_it()
    {
        var clock = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-02T10:00:30Z", CultureInfo.InvariantCulture));
        var counters = new MemoryRateLimitCounters(clock);
        var rule = Rule(RateLimitTarget.AllRoutes, limit: 4) with { Algorithm = RateLimitAlgorithm.SlidingWindow };
        for (var i = 0; i < 4; i++)
        {
            (await counters.AcquireAsync("k", rule, Ct)).Allowed.ShouldBeTrue();
        }

        (await counters.AcquireAsync("k", rule, Ct)).Allowed.ShouldBeFalse();

        // 10:01:15: a quarter into the next window three quarters of the previous four requests still count (a fixed window would allow four again)
        clock.Advance(TimeSpan.FromSeconds(45));
        (await counters.AcquireAsync("k", rule, Ct)).ShouldBe(new RateLimitLease(true, 0, TimeSpan.FromSeconds(45)));
        var refused = await counters.AcquireAsync("k", rule, Ct);
        refused.Allowed.ShouldBeFalse();
        // the next one fits once the previous window's share is down to two: at 10:01:30
        refused.Reset.ShouldBe(TimeSpan.FromSeconds(15));
        clock.Advance(TimeSpan.FromSeconds(15));
        (await counters.AcquireAsync("k", rule, Ct)).Allowed.ShouldBeTrue();
    }

    private static Task<HttpStatusCode> CallAsync(
        WebApplication app, string path, string peer, string? origin = null, string? forwardedFor = null, IReadOnlyDictionary<string, string>? headers = null) =>
        app.GetTestServer().SendAsync(c =>
        {
            c.Request.Path = path;
            c.Connection.RemoteIpAddress = IPAddress.Parse(peer);
            if (origin is not null)
            {
                c.Request.Headers.Origin = origin;
            }

            if (forwardedFor is not null)
            {
                c.Request.Headers["X-Forwarded-For"] = forwardedFor;
            }

            foreach (var (name, value) in headers ?? new Dictionary<string, string>())
            {
                c.Request.Headers[name] = value;
            }
        }, Ct).ContinueWith(t => (HttpStatusCode)t.Result.Response.StatusCode, TaskScheduler.Default);

    private static Dictionary<string, string?> TwoPolicies(int origin = 3) => new()
    {
        ["Coworkee:RateLimiting:Policies:widgets:PermitLimit"] = "2",
        ["Coworkee:RateLimiting:Policies:widgetsOrigin:PermitLimit"] = origin.ToString(CultureInfo.InvariantCulture),
    };

    [Fact]
    public async Task An_endpoint_with_two_policies_counts_both_budgets()
    {
        await using var app = await StartAsync(TwoPolicies());

        (await CallAsync(app, "/widget", "1.1.1.1", "https://a.example")).ShouldBe(HttpStatusCode.OK);
        (await CallAsync(app, "/widget", "1.1.1.1", "https://b.example")).ShouldBe(HttpStatusCode.OK);
        (await CallAsync(app, "/widget", "1.1.1.1", "https://c.example")).ShouldBe(HttpStatusCode.TooManyRequests); // IP budget 2

        await using var origins = await StartAsync(TwoPolicies());
        (await CallAsync(origins, "/widget", "1.1.1.1", "https://a.example")).ShouldBe(HttpStatusCode.OK);
        (await CallAsync(origins, "/widget", "1.1.1.2", "https://a.example")).ShouldBe(HttpStatusCode.OK);
        (await CallAsync(origins, "/widget", "1.1.1.3", "https://a.example")).ShouldBe(HttpStatusCode.OK);
        (await CallAsync(origins, "/widget", "1.1.1.4", "https://a.example")).ShouldBe(HttpStatusCode.TooManyRequests); // origin budget 3
    }

    [Fact]
    public async Task Origin_partition_normalizes_and_groups_requests_without_origin()
    {
        await using var app = await StartAsync(TwoPolicies(origin: 2));

        (await CallAsync(app, "/widget", "1.1.1.1", "https://A.example")).ShouldBe(HttpStatusCode.OK);
        (await CallAsync(app, "/widget", "1.1.1.2", "https://a.example:443")).ShouldBe(HttpStatusCode.OK);
        (await CallAsync(app, "/widget", "1.1.1.3", "https://a.example")).ShouldBe(HttpStatusCode.TooManyRequests);

        (await CallAsync(app, "/widget", "1.1.1.4")).ShouldBe(HttpStatusCode.OK);
        (await CallAsync(app, "/widget", "1.1.1.5")).ShouldBe(HttpStatusCode.OK);
        (await CallAsync(app, "/widget", "1.1.1.6")).ShouldBe(HttpStatusCode.TooManyRequests); // "none" is one origin
    }

    [Fact]
    public async Task Own_origins_count_per_client_not_together()
    {
        var settings = TwoPolicies();
        settings["Coworkee:RateLimiting:OwnOrigins:0"] = "https://app.example";
        await using var app = await StartAsync(settings);

        for (var i = 1; i <= 5; i++)
        {
            (await CallAsync(app, "/widget", $"1.1.1.{i}", "https://app.example")).ShouldBe(HttpStatusCode.OK);
        }

        // one client keeps its own budget: the IP policy (2) answers the third
        (await CallAsync(app, "/widget", "1.1.1.1", "https://app.example")).ShouldBe(HttpStatusCode.OK);
        (await CallAsync(app, "/widget", "1.1.1.1", "https://app.example")).ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task The_origin_partition_alone_counts_an_own_origin_per_client()
    {
        var settings = new Dictionary<string, string?>
        {
            ["Coworkee:RateLimiting:Policies:widgetsOrigin:PermitLimit"] = "3",
            ["Coworkee:RateLimiting:OwnOrigins:0"] = "https://app.example",
        };
        await using var app = await StartAsync(settings);

        for (var i = 1; i <= 5; i++)
        {
            (await CallAsync(app, "/origin-only", $"1.1.1.{i}", "https://app.example")).ShouldBe(HttpStatusCode.OK);
        }

        for (var i = 0; i < 3; i++)
        {
            (await CallAsync(app, "/origin-only", "1.1.1.9", "https://app.example")).ShouldBe(HttpStatusCode.OK);
        }

        (await CallAsync(app, "/origin-only", "1.1.1.9", "https://app.example")).ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task The_request_host_counts_as_own_origin_behind_a_trusted_proxy()
    {
        var settings = new Dictionary<string, string?> { ["Coworkee:RateLimiting:Policies:widgetsOrigin:PermitLimit"] = "3" };
        var forwarded = new Dictionary<string, string> { ["X-Forwarded-Host"] = "app.example", ["X-Forwarded-Proto"] = "https" };
        await using var app = await StartAsync(settings);

        // the proxy (a private address, trusted by default) forwards five visitors of the app's own host: each has its own budget
        for (var i = 1; i <= 5; i++)
        {
            (await CallAsync(app, "/origin-only", "10.0.0.5", "https://app.example", $"203.0.113.{i}", forwarded)).ShouldBe(HttpStatusCode.OK);
        }

        // the scheme counts: http is another origin, which shares one budget
        for (var i = 1; i <= 3; i++)
        {
            (await CallAsync(app, "/origin-only", "10.0.0.5", "http://app.example", $"203.0.113.{i}", forwarded)).ShouldBe(HttpStatusCode.OK);
        }

        (await CallAsync(app, "/origin-only", "10.0.0.5", "http://app.example", "203.0.113.4", forwarded)).ShouldBe(HttpStatusCode.TooManyRequests);

        // an untrusted peer cannot claim the host: the origin's budget applies
        await using var direct = await StartAsync(settings);
        for (var i = 1; i <= 3; i++)
        {
            (await CallAsync(direct, "/origin-only", $"198.51.100.{i}", "https://app.example", headers: forwarded)).ShouldBe(HttpStatusCode.OK);
        }

        (await CallAsync(direct, "/origin-only", "198.51.100.4", "https://app.example", headers: forwarded)).ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task The_ip_partition_counts_the_forwarded_client()
    {
        await using var app = await StartAsync(TwoPolicies(origin: 100));

        (await CallAsync(app, "/widget", "10.0.0.5", forwardedFor: "203.0.113.7")).ShouldBe(HttpStatusCode.OK);
        (await CallAsync(app, "/widget", "10.0.0.5", forwardedFor: "203.0.113.7")).ShouldBe(HttpStatusCode.OK);
        (await CallAsync(app, "/widget", "10.0.0.5", forwardedFor: "203.0.113.8")).ShouldBe(HttpStatusCode.OK);
        (await CallAsync(app, "/widget", "10.0.0.5", forwardedFor: "203.0.113.7")).ShouldBe(HttpStatusCode.TooManyRequests);
    }

    private static RateLimitRuleDto Rule(
        RateLimitTarget target, string? policy = null, string? route = null, string? method = null, int limit = 10, TimeSpan? window = null,
        IReadOnlyList<Guid>? roles = null, IReadOnlyList<Guid>? groups = null) =>
        new(Guid.NewGuid(), null, RateLimitRuleSource.Rule, target, policy, route, method, limit, window ?? TimeSpan.FromMinutes(1), RateLimitAlgorithm.FixedWindow,
            RateLimitPartition.Caller, roles ?? [], groups ?? [], true, null);

    private static async Task<HttpStatusCode> SendAsync(HttpClient client, Guid? user, Guid? key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/limited");
        request.Headers.Add("X-User", user?.ToString());
        request.Headers.Add("X-Key", key?.ToString());
        return (await client.SendAsync(request, Ct)).StatusCode;
    }

    private static async Task<WebApplication> StartAsync(Dictionary<string, string?> settings, Action<IServiceCollection>? services = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(settings);
        builder.AddCoworkee<LimitedModule>();
        builder.Services.AddScoped<ICurrentUser, HeaderUser>();
        services?.Invoke(builder.Services);
        var app = builder.Build();
        app.UseCoworkee();
        await app.StartAsync(Ct);
        return app;
    }

    private sealed class SwappableRules : IRateLimitRuleSource
    {
        public RateLimitRuleSet Rules { get; set; } = new([]);

        public ValueTask<RateLimitRuleSet> GetAsync(CancellationToken cancellationToken) => ValueTask.FromResult(Rules);
    }

    private sealed record FixedUser(Guid? UserId) : ICurrentUser
    {
        public Guid? TenantId => null;

        public bool IsAuthenticated => true;

        public IReadOnlyCollection<string> Roles => [];
    }

    /// <summary>X-User and X-Key headers stand for a signed-in user and his API key.</summary>
    private sealed class HeaderUser(IHttpContextAccessor accessor) : ICurrentUser
    {
        public Guid? UserId => Read("X-User");

        public Guid? ApiKeyId => Read("X-Key");

        public Guid? TenantId => null;

        public bool IsAuthenticated => UserId is not null;

        public IReadOnlyCollection<string> Roles => [];

        private Guid? Read(string header) => Guid.TryParse(accessor.HttpContext?.Request.Headers[header].ToString(), out var id) ? id : null;
    }

    private sealed class LimitedModule : CoworkeeModule, IWebModule
    {
        public void ConfigureApplication(WebApplication app)
        {
            app.MapGet("/limited", () => Results.Ok()).RequireCoworkeeRateLimit(CoworkeeRateLimitOptions.Ai);
            app.MapGet("/free", () => Results.Ok());
            app.MapGet("/widget", () => Results.Ok()).RequireCoworkeeRateLimits(CoworkeeRateLimitOptions.Widgets, CoworkeeRateLimitOptions.WidgetsOrigin);
            app.MapGet("/origin-only", () => Results.Ok()).RequireCoworkeeRateLimit(CoworkeeRateLimitOptions.WidgetsOrigin);
            app.MapGet("/alive", () => Results.Ok());
            // as MapHealthChecks and MapHub mark their endpoints
            app.MapGet("/health", () => Results.Ok()).WithDisplayName("Health checks");
            app.MapGet("/hub", () => Results.Ok()).WithMetadata(new Microsoft.AspNetCore.SignalR.HubMetadata(typeof(Microsoft.AspNetCore.SignalR.Hub)));
            if (app.Configuration["Test:Fallback"] == "true")
            {
                app.MapFallback(() => Results.Ok());
            }
        }
    }
}
