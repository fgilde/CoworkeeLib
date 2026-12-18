using System.Data.Common;
using System.Diagnostics;
using System.Net;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.OData;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Coworkee.DynamicEntities.Tests.ActivationTests;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>
/// What following the generation costs and whom it holds up: the sets of the app's code pay nothing per request and wait for nothing, a change is
/// made once, and what fails on the way is made up for.
/// </summary>
public sealed class FollowTests(DynamicApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private DynamicHost _a = null!;
    private DynamicHost _b = null!;
    private Flaky _flaky = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _a = await DynamicHost.StartAsync(app, _setup);
        _b = await DynamicHost.StartAsync(app, _setup, configure: builder =>
        {
            builder.Services.AddODataEntity<DynamicSchemaJob>("Blocked", null);
            // the cache of the host, failing when a test says so
            builder.Services.AddHybridCache();
            var cache = builder.Services.Last(d => d.ServiceType == typeof(HybridCache));
            builder.Services.AddSingleton<Flaky>();
            builder.Services.Replace(ServiceDescriptor.Singleton<HybridCache>(provider => new FlakyCache(
                (HybridCache)(cache.ImplementationInstance ?? cache.ImplementationFactory?.Invoke(provider) ?? ActivatorUtilities.CreateInstance(provider, cache.ImplementationType!)),
                provider.GetRequiredService<Flaky>())));
        });
        _flaky = _b.Services.GetRequiredService<Flaky>();
    }

    public async ValueTask DisposeAsync()
    {
        await _a.DisposeAsync();
        await _b.DisposeAsync();
    }

    /// <summary>Finding 1: the cost of a set of the app's code does not change, and nobody makes the host read by asking.</summary>
    [Fact]
    public async Task Requests_for_the_apps_own_sets_and_of_nobody_do_not_read_the_generation_each()
    {
        await _b.PublishAsync("Move", "Moves", Definition(Number));
        (await _b.JsonAsync("/odata/Moves")).GetProperty("value").GetArrayLength().ShouldBe(0);
        var catalog = _b.Services.GetRequiredService<DynamicSchemaCatalog>();
        var nobody = _b.App.GetTestClient();

        var before = catalog.Reads.State;
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 30; i++)
        {
            (await _b.Admin.GetAsync("/odata/Blocked?$top=1", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await nobody.GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            (await nobody.GetAsync("/odata/Nothing", Ct)).StatusCode.ShouldBeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.NotFound);
            (await nobody.GetAsync("/api/v1/dynamic/schemas", Ct)).StatusCode.ShouldBeOneOf(HttpStatusCode.Unauthorized, HttpStatusCode.NotFound);
        }

        // 120 requests: the remembered number, read once and again after each second that passed
        (catalog.Reads.State - before).ShouldBeLessThanOrEqualTo(2 + (int)watch.Elapsed.TotalSeconds);

        // who is signed in and asks for records has the number of now
        before = catalog.Reads.State;
        for (var i = 0; i < 5; i++)
        {
            (await _b.Admin.GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        (catalog.Reads.State - before).ShouldBe(5);

        // and a set of the app's code still notices a publish of another host, behind the request
        await _a.PublishAsync("Trip", "Trips", Definition(Number));
        await Task.Delay(DynamicGenerationFilter.Remembered + TimeSpan.FromMilliseconds(200), Ct);
        (await _b.Admin.GetAsync("/odata/Blocked?$top=1", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await WaitAsync(() => _b.Runtime.Served("Trip") is not null);
        _b.Runtime.Served("Trip").ShouldNotBeNull();
    }

    /// <summary>Finding 3.</summary>
    [Fact]
    public async Task A_change_under_way_is_made_once_and_holds_no_request_for_the_apps_sets()
    {
        await _a.PublishAsync("Move", "Moves", Definition(Number));
        (await _b.JsonAsync("/odata/Moves")).GetProperty("value").GetArrayLength().ShouldBe(0);
        var catalog = _b.Services.GetRequiredService<DynamicSchemaCatalog>();

        // a change of the sets is under way on this host, and the schemas changed again
        await _b.Runtime.Gate.WaitAsync(Ct);
        var held = true;
        try
        {
            await _a.PublishAsync("Move", "Moves", Definition(Number, Volume));
            using var soon = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            soon.CancelAfter(TimeSpan.FromSeconds(5));

            // a set of the app's code does not wait for it
            (await _b.Admin.GetAsync("/odata/Blocked?$top=1", soon.Token)).StatusCode.ShouldBe(HttpStatusCode.OK);

            // a set of records waits, not for ever, and answers with what the host has
            _b.Runtime.Wait = TimeSpan.FromMilliseconds(300);
            (await _b.Admin.GetAsync("/odata/Moves", soon.Token)).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await _b.Admin.GetAsync("/odata/Moves?$select=Volume", soon.Token)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            _b.Runtime.Current.Generation.ShouldBe(1);

            // many wait; the schemas change once more while they do
            _b.Runtime.Wait = TimeSpan.FromSeconds(60);
            var before = catalog.Reads.Schemas;
            var waiting = Enumerable.Range(0, 10).Select(_ => _b.Admin.GetAsync("/odata/Moves?$select=Volume", Ct)).ToList();
            await Task.Delay(500, Ct);
            waiting.ShouldAllBe(w => !w.IsCompleted);
            await _a.PublishAsync("Move", "Moves", Definition(Number, Volume, ActivationTests.Reference));

            _b.Runtime.Gate.Release();
            held = false;

            (await Task.WhenAll(waiting)).Select(r => r.StatusCode).Distinct().ShouldBe([HttpStatusCode.OK]);
            _b.Runtime.Current.Generation.ShouldBe(3);
            // the first one read the schemas and built the sets, the others found it done
            (catalog.Reads.Schemas - before).ShouldBe(1);
        }
        finally
        {
            if (held)
            {
                _b.Runtime.Gate.Release();
            }
        }
    }

    /// <summary>Finding 4.</summary>
    [Fact]
    public async Task Remembered_permissions_are_dropped_by_the_next_try_when_dropping_them_failed()
    {
        // the administrator's permissions are remembered, without those of a schema nobody published yet
        (await _b.Admin.GetAsync("/api/v1/identity/roles", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        _b.Runtime.RetryAfter = TimeSpan.Zero;

        _flaky.FailRemoveByTag = "coworkee:permissions";
        await _b.PublishAsync("Move", "Moves", Definition(Number));
        _b.Runtime.IsBehind.ShouldBeTrue();
        _b.Logs.Lines.ShouldContain(l => l.Contains("Following the schemas to generation 1 failed"));

        _flaky.FailRemoveByTag = null;
        await _b.Runtime.EnsureCurrentAsync(Ct);

        _b.Runtime.IsBehind.ShouldBeFalse();
        (await _b.Admin.GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>Finding 5.</summary>
    [Fact]
    public async Task A_missing_column_in_a_set_of_the_apps_code_stays_an_error()
    {
        await _a.PublishAsync("Move", "Moves", Definition(Number));
        (await _b.JsonAsync("/odata/Moves")).GetProperty("value").GetArrayLength().ShouldBe(0);
        // the host is behind, as it is when a column of a schema was removed elsewhere
        await _a.PublishAsync("Move", "Moves", Definition(Number, Volume));

        (_b.Hold.Compiled, _b.Hold.Throw) = (true, new MissingColumn());
        (await _b.Admin.GetAsync("/odata/Blocked?$top=1", Ct)).StatusCode.ShouldBe(HttpStatusCode.InternalServerError);

        // the same on a set of records is "send it again"
        await _a.PublishAsync("Move", "Moves", Definition(Number, Volume, ActivationTests.Reference));
        _b.Hold.Throw = new MissingColumn();
        _b.Runtime.Wait = TimeSpan.Zero;
        await _b.Runtime.Gate.WaitAsync(Ct);
        var response = _b.Admin.GetAsync("/odata/Moves", Ct);
        await Task.Delay(300, Ct);
        _b.Runtime.Gate.Release();
        (await response).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    /// <summary>Finding 6.</summary>
    [Fact]
    public async Task A_database_that_does_not_answer_is_not_asked_by_every_request()
    {
        await _b.PublishAsync("Move", "Moves", Definition(Number));
        var catalog = _b.Services.GetRequiredService<DynamicSchemaCatalog>();
        var table = await app.WithDbAsync(db => Task.FromResult(db.Model.FindEntityType(typeof(DynamicEntityState))!.GetTableName()!));
        string Rename(string from, string to) => app.Provider == Coworkee.Contracts.Configuration.DatabaseProviders.SqlServer
            ? $"EXEC sp_rename 'cw.{from}', '{to}'"
            : app.Provider == Coworkee.Contracts.Configuration.DatabaseProviders.Sqlite ? $"ALTER TABLE \"{from}\" RENAME TO \"{to}\"" : $"ALTER TABLE cw.\"{from}\" RENAME TO \"{to}\"";
        _b.Runtime.RetryAfter = TimeSpan.FromSeconds(60);
        await app.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(Rename(table, "Gone")));
        try
        {
            var before = catalog.Reads.State;
            for (var i = 0; i < 10; i++)
            {
                (await _b.Admin.GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
            }

            (catalog.Reads.State - before).ShouldBe(1);
        }
        finally
        {
            await app.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(Rename("Gone", table)));
        }

        // asked again once the time is over
        _b.Runtime.RetryAfter = TimeSpan.Zero;
        await _a.PublishAsync("Trip", "Trips", Definition(Number));
        (await _b.Admin.GetAsync("/odata/Trips", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>Finding 13: a set the library refuses is left out, the others are served, and nothing leads to it (finding 7).</summary>
    [Fact]
    public async Task A_set_the_library_refuses_is_left_out_and_the_others_serve()
    {
        _b.Runtime.Registering = key =>
        {
            if (key == "Tour")
            {
                throw new InvalidOperationException("No tours today.");
            }
        };
        await _b.PublishAsync("Move", "Moves", Definition(Number));
        await _b.PublishAsync("Tour", "Tours", Definition(Number));
        // points to the refused one and comes before it by its key
        await _b.PublishAsync("Stop", "Stops", Definition(Number, Reference(5, "Tour", "Tour"), Reference(6, "Move", "Move")));
        var move = await _b.SaveAsync("Move", _setup.TenantId, ("Number", "M-1"));
        await _b.SaveAsync("Stop", _setup.TenantId, ("Number", "S-1"), ("Move", move));

        (await _b.Admin.GetAsync("/odata/Tours", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await _b.Admin.GetAsync("/odata/$metadata", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var stop = (await _b.JsonAsync("/odata/Stops?$expand=Move")).GetProperty("value")[0];
        stop.GetProperty("Move").GetProperty("Number").GetString().ShouldBe("M-1");
        stop.TryGetProperty("TourId", out _).ShouldBeTrue();
        (await _b.Admin.GetAsync("/odata/Stops?$expand=Tour", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        _b.Runtime.IsBehind.ShouldBeFalse();
        _b.Logs.Lines.ShouldContain(l => l.Contains("could not be changed in one step"));
        _b.Logs.Lines.ShouldContain(l => l.Contains("'Tour' is not served") && l.Contains("No tours today."));
        _b.Logs.Lines.ShouldNotContain(l => l.Contains("'Stop' is not served") || l.Contains("'Move' is not served"));

        // the library takes it again: with the next change it is a set, and the way to it shows
        _b.Runtime.Registering = null;
        await _b.PublishAsync("Tour", "Tours", Definition(Number, Volume));
        (await _b.Admin.GetAsync("/odata/Tours", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await _b.Admin.GetAsync("/odata/Stops?$expand=Tour", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>Finding 13: the stored number is compared, not ordered (a restored backup).</summary>
    [Fact]
    public async Task A_generation_that_went_back_is_followed()
    {
        await _b.PublishAsync("Move", "Moves", Definition(Number));
        await _b.PublishAsync("Move", "Moves", Definition(Number, Volume));
        _b.Runtime.Current.Generation.ShouldBe(2);

        await _b.ChangeAsync("Move", schema => schema.ArchivedAt = DateTimeOffset.UtcNow, follow: false);
        await app.WithDbAsync(db => db.Set<DynamicEntityState>().ExecuteUpdateAsync(s => s.SetProperty(x => x.Generation, 1L), Ct));

        (await _b.Admin.GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        _b.Runtime.Current.Generation.ShouldBe(1);
    }

    /// <summary>Finding 13, as S9 of the spike: the snapshots of earlier publishes, with their models, do not stay.</summary>
    [Fact]
    public async Task Fifty_publishes_leave_no_snapshot_behind()
    {
        var earlier = new List<WeakReference>();
        List<DynamicPropertyDefinition> properties = [Number];
        async Task PublishAsync(int i)
        {
            properties.Add(Property(10 + i, $"Extra{i}", i % 2 == 0 ? DynamicPropertyType.Text : DynamicPropertyType.Number));
            await _b.PublishAsync("Move", "Moves", Definition([.. properties]));
            // served, so the models of the contexts and of OData were built for it
            await _b.SaveAsync("Move", _setup.TenantId, ("Number", $"M-{i}"));
            (await _b.Admin.GetAsync($"/odata/Moves?$filter=Extra{i} ne null&$top=1", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
            earlier.Add(new WeakReference(_b.Runtime.Current));
        }

        for (var i = 1; i <= 50; i++)
        {
            await PublishAsync(i);
        }

        for (var i = 0; i < 5; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        // the current one and the few a request under way may still use
        earlier.Count(e => e.IsAlive).ShouldBeLessThanOrEqualTo(6);
        _b.Runtime.Current.Generation.ShouldBe(50);
    }

    private sealed class MissingColumn : DbException
    {
        public override string? SqlState => "42703";
    }

    internal sealed class Flaky
    {
        public string? FailRemoveByTag { get; set; }
    }

    private sealed class FlakyCache(HybridCache inner, Flaky flaky) : HybridCache
    {
        public override ValueTask<T> GetOrCreateAsync<TState, T>(string key, TState state, Func<TState, CancellationToken, ValueTask<T>> factory,
            HybridCacheEntryOptions? options = null, IEnumerable<string>? tags = null, CancellationToken cancellationToken = default) =>
            inner.GetOrCreateAsync(key, state, factory, options, tags, cancellationToken);

        public override ValueTask SetAsync<T>(string key, T value, HybridCacheEntryOptions? options = null, IEnumerable<string>? tags = null, CancellationToken cancellationToken = default) =>
            inner.SetAsync(key, value, options, tags, cancellationToken);

        public override ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default) => inner.RemoveAsync(key, cancellationToken);

        public override ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default) =>
            tag == flaky.FailRemoveByTag ? throw new IOException("The cache is away.") : inner.RemoveByTagAsync(tag, cancellationToken);
    }
}
