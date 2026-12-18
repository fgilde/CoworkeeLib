using System.Net;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Coworkee.DynamicEntities.Tests.ActivationTests;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>Review focus 1: two replicas on one database. What one publishes, the other serves with its next request, and never with an error.</summary>
public sealed class TwoHostsTests(DynamicApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private DynamicHost _a = null!;
    private DynamicHost _b = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _a = await DynamicHost.StartAsync(app, _setup);
        _b = await DynamicHost.StartAsync(app, _setup);
    }

    public async ValueTask DisposeAsync()
    {
        await _a.DisposeAsync();
        await _b.DisposeAsync();
    }

    [Fact]
    public async Task A_second_host_serves_a_set_published_on_the_first()
    {
        (await _b.Admin.GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        await _a.PublishAsync("Move", "Moves", Definition(Number, Volume));
        await _a.SaveAsync("Move", _setup.TenantId, ("Number", "M-1"), ("Volume", 2m));

        // its first request after the publish: the generation is looked at before the request is routed
        (await _b.JsonAsync("/odata/Moves?$filter=Volume gt 1")).GetProperty("value")[0].GetProperty("Number").GetString().ShouldBe("M-1");
        _b.Runtime.Current.Generation.ShouldBe(1);
        // each host made a type of its own for the same schema
        _b.Runtime.Current.Find("Move")!.ClrType.ShouldNotBe(_a.Runtime.Current.Find("Move")!.ClrType);
        // and writes with it
        await _b.SaveAsync("Move", _setup.TenantId, ("Number", "M-2"));
        (await _a.JsonAsync("/odata/Moves?$count=true")).GetProperty("@odata.count").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task A_second_host_shows_a_property_added_on_the_first()
    {
        await _a.PublishAsync("Move", "Moves", Definition(Number, Volume));
        await _a.SaveAsync("Move", _setup.TenantId, ("Number", "M-1"));
        (await _b.JsonAsync("/odata/Moves")).GetProperty("value").GetArrayLength().ShouldBe(1);

        await _a.PublishAsync("Move", "Moves", Definition(Number, Volume, ActivationTests.Reference));
        await _a.SaveAsync("Move", _setup.TenantId, ("Number", "M-2"), ("Reference", "R-2"));

        (await _b.JsonAsync("/odata/Moves?$select=Reference&$filter=Reference eq 'R-2'")).GetProperty("value").GetArrayLength().ShouldBe(1);

        // one publishes ten times while the other is asked two hundred times: an answer or "send it again", never an error
        var statuses = new System.Collections.Concurrent.ConcurrentBag<(HttpStatusCode Status, string Body)>();
        var asking = Task.Run(async () =>
        {
            for (var i = 0; i < 200; i++)
            {
                using var response = await _b.Admin.GetAsync(i % 2 == 0 ? "/odata/Moves?$orderby=Number" : "/odata/Moves?$select=Reference&$count=true", Ct);
                statuses.Add((response.StatusCode, response.IsSuccessStatusCode ? "" : await response.Content.ReadAsStringAsync(Ct)));
            }
        }, Ct);
        List<DynamicPropertyDefinition> properties = [Number, Volume, ActivationTests.Reference];
        for (var i = 1; i <= 10; i++)
        {
            properties.Add(Property(10 + i, $"Extra{i}", DynamicPropertyType.Text));
            await _a.PublishAsync("Move", "Moves", Definition([.. properties]));
        }

        await asking;
        statuses.Where(s => s.Status is not (HttpStatusCode.OK or HttpStatusCode.Conflict)).Select(s => $"{(int)s.Status} {s.Body[..Math.Min(s.Body.Length, 300)]}").Distinct().ShouldBeEmpty();
        statuses.Count(s => s.Status == HttpStatusCode.OK).ShouldBeGreaterThan(100);
        (await _b.JsonAsync("/odata/Moves?$select=Extra10")).GetProperty("value").GetArrayLength().ShouldBe(2);
        _b.Runtime.Current.Generation.ShouldBe(12);
    }

    [Fact]
    public async Task Two_publishes_at_once_raise_the_generation_by_two()
    {
        var catalog = _a.Services.GetRequiredService<DynamicSchemaCatalog>();
        // no row: generation 0, and nothing to follow
        (await catalog.GenerationAsync(Ct)).ShouldBe(0);
        (await app.WithDbAsync(db => db.Set<Domain.DynamicEntityState>().CountAsync(Ct))).ShouldBe(0);

        for (var round = 1; round <= 3; round++)
        {
            // both are in their transaction before either raises: the first one with no row there yet. SQLite has one writer (two transactions
            // that both want to write refuse each other; a publish holds the lock of the DDL there): the hosts raise one after the other
            var ready = new Barrier(app.Provider == Coworkee.Contracts.Configuration.DatabaseProviders.Sqlite ? 1 : 2);
            using var one = new SemaphoreSlim(ready.ParticipantCount == 1 ? 1 : 2);
            var raised = await Task.WhenAll(new[] { _a, _b }.Select(host => Task.Run(() => host.InScopeAsync(null, async services =>
            {
                await one.WaitAsync(Ct);
                using var done = new Released(one);
                var db = services.GetRequiredService<CoworkeeDbContext>();
                await using var transaction = await db.Database.BeginTransactionAsync(Ct);
                ready.SignalAndWait(TimeSpan.FromSeconds(30), Ct);
                var generation = await host.Runtime.BumpAsync(db, Ct);
                await transaction.CommitAsync(Ct);
                return generation;
            }), Ct)));

            raised.Order().ShouldBe([round * 2L - 1, round * 2L]);
            (await catalog.GenerationAsync(Ct)).ShouldBe(round * 2);
        }

        // rolled back with the transaction of the publish that failed
        await _a.InScopeAsync(null, async services =>
        {
            var db = services.GetRequiredService<CoworkeeDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync(Ct);
            (await _a.Runtime.BumpAsync(db, Ct)).ShouldBe(7);
            await transaction.RollbackAsync(Ct);
            return 0;
        });
        (await catalog.GenerationAsync(Ct)).ShouldBe(6);
        // and without a transaction of the caller
        (await app.WithDbAsync(db => _a.Runtime.BumpAsync(db, Ct))).ShouldBe(7);
    }

    private sealed class Released(SemaphoreSlim semaphore) : IDisposable
    {
        public void Dispose() => semaphore.Release();
    }
}
