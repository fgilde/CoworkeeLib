using System.Net;
using System.Net.Sockets;
using Coworkee.AspNetCore;
using Coworkee.AspNetCore.RateLimiting;
using Coworkee.Contracts.RateLimiting;
using Coworkee.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace Coworkee.Realtime.Tests;

/// <summary>Two instances behind one Redis count one budget per caller; without Redis answering, each instance counts on its own and nothing fails.</summary>
public sealed class RedisRateLimitTests(RealtimeApp fixture) : IAsyncLifetime
{
    private static readonly RateLimitRuleDto Sliding = new(Guid.NewGuid(), null, RateLimitRuleSource.Rule, RateLimitTarget.Route, null, "/sliding", null, 3,
        TimeSpan.FromMinutes(1), RateLimitAlgorithm.SlidingWindow, RateLimitPartition.Caller, [], [], true, null);

    private readonly RedisContainer _redis = new RedisBuilder("redis:7-alpine").Build();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _redis.StartAsync();

    public async ValueTask DisposeAsync() => await _redis.DisposeAsync();

    [Fact]
    public async Task Two_instances_share_one_budget_per_caller_with_fixed_and_sliding_windows()
    {
        await using var first = await StartAsync(_redis.GetConnectionString());
        await using var second = await StartAsync(_redis.GetConnectionString());
        HttpClient[] clients = [first.GetTestClient(), second.GetTestClient()];

        foreach (var path in new[] { "/limited", "/sliding" })
        {
            for (var i = 0; i < 3; i++)
            {
                (await clients[i % 2].GetAsync(path, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
            }

            foreach (var client in clients)
            {
                var refused = await client.GetAsync(path, Ct);
                refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
                // a sliding window may ask for more than its length: after it turns, the previous window still has to fade
                refused.Headers.RetryAfter!.Delta!.Value.TotalSeconds.ShouldBeInRange(1, 120);
                refused.Headers.GetValues("RateLimit").Single().ShouldContain(";r=0;");
            }
        }
    }

    [Fact]
    public async Task Without_Redis_answering_each_instance_counts_on_its_own_and_warns()
    {
        var logs = new CapturedLogs();
        await using var app = await StartAsync($"127.0.0.1:{FreePort()},connectTimeout=500", logs);
        var client = app.GetTestClient();

        for (var i = 0; i < 3; i++)
        {
            (await client.GetAsync("/limited", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (await client.GetAsync("/limited", Ct)).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        logs.Lines.Count(l => l.Contains("Redis does not answer the rate limit counters", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Fact]
    public async Task After_the_pause_one_request_asks_Redis_again_while_the_others_count_on_this_instance()
    {
        var clock = new FakeTimeProvider();
        var calls = 0;
        TaskCompletionSource<RedisResult>? answer = null;
        var database = Substitute.For<IDatabase>();
        database.ScriptEvaluateAsync(Arg.Any<string>(), Arg.Any<RedisKey[]>(), Arg.Any<RedisValue[]>(), Arg.Any<CommandFlags>()).Returns(_ =>
        {
            calls++;
            return answer?.Task ?? Task.FromException<RedisResult>(new RedisConnectionException(ConnectionFailureType.UnableToConnect, "down"));
        });
        var redis = Substitute.For<IConnectionMultiplexer>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object>()).Returns(database);
        var logs = new CapturedLogs();
        using var loggers = LoggerFactory.Create(b => b.AddProvider(logs));
        var counters = new RedisRateLimitCounters(redis, clock, Options.Create(new CoworkeeRateLimitOptions()), loggers.CreateLogger<RedisRateLimitCounters>());
        var rule = Sliding with { Algorithm = RateLimitAlgorithm.FixedWindow, PermitLimit = 100 };

        for (var i = 0; i < 4; i++)
        {
            (await counters.AcquireAsync("k", rule, Ct)).Allowed.ShouldBeTrue();
        }

        calls.ShouldBe(1);
        clock.Advance(TimeSpan.FromSeconds(31));
        answer = new TaskCompletionSource<RedisResult>();
        var probe = counters.AcquireAsync("k", rule, Ct);
        (await counters.AcquireAsync("k", rule, Ct)).Allowed.ShouldBeTrue();
        calls.ShouldBe(2);

        answer.SetResult(RedisResult.Create([RedisResult.Create(1), RedisResult.Create(60_000)]));
        (await probe).ShouldBe(new RateLimitLease(true, 99, TimeSpan.FromMinutes(1)));
        await counters.AcquireAsync("k", rule, Ct);
        calls.ShouldBe(3);
        logs.Lines.Count(l => l.Contains("Redis does not answer", StringComparison.Ordinal)).ShouldBe(1);
        logs.Lines.Count(l => l.Contains("Redis answers the rate limit counters again", StringComparison.Ordinal)).ShouldBe(1);
    }

    private async Task<WebApplication> StartAsync(string redis, CapturedLogs? logs = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        if (logs is not null)
        {
            builder.Logging.AddProvider(logs);
        }

        builder.Configuration["ConnectionStrings:test"] = fixture.ConnectionString;
        builder.Configuration["Coworkee:Database:Provider"] = fixture.Provider;
        builder.Configuration["ConnectionStrings:redis"] = redis;
        builder.Configuration["Coworkee:RateLimiting:Policies:ai:PermitLimit"] = "3";
        builder.AddCoworkee<TestRealtimeModule>();
        builder.Services.AddSingleton<IRateLimitRuleSource>(provider =>
            new FixedRules(new RateLimitRuleSet([.. provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<CoworkeeRateLimitOptions>>().Value.BuiltInRules(), Sliding])));
        var app = builder.Build();
        app.UseCoworkee();
        app.MapGet("/limited", () => Results.Ok()).RequireCoworkeeRateLimit(CoworkeeRateLimitOptions.Ai);
        app.MapGet("/sliding", () => Results.Ok());
        await app.StartAsync(Ct);
        return app;
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private sealed class FixedRules(RateLimitRuleSet rules) : IRateLimitRuleSource
    {
        public ValueTask<RateLimitRuleSet> GetAsync(CancellationToken cancellationToken) => ValueTask.FromResult(rules);
    }
}
