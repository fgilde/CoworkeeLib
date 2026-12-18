using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Coworkee.Application;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.OData.Tests.RuntimeSets;

/// <summary>
/// Spike of the dynamic entities (plan part 1, task 1; criteria S1 to S9): a type emitted while the app runs is an entity set like a compiled one,
/// without a restart. Each test starts hosts of its own on the shared database, so the app of the other tests never gets a set of these.
/// </summary>
public sealed class RuntimeSetSpikeTests(ODataApp app) : IAsyncLifetime
{
    private static readonly (string Name, Type Type)[] First = [("Number", typeof(string)), ("Volume", typeof(decimal?))];
    private static readonly (string Name, Type Type)[] Second = [.. First, ("Reference", typeof(string))];
    private static readonly Dictionary<string, string> Spike = new() { [SpikeSets.Setting] = "true" };

    private SetupResultDto _setup = null!;
    private WebApplication _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private SpikeSets Sets => _host.Services.GetRequiredService<SpikeSets>();

    private HttpClient Admin => On(_host);

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        await SpikeSets.ResetDatabaseAsync(app.Provider, app.ConnectionString, Ct);
        _host = await app.StartAnotherAsync(Spike);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task An_emitted_type_maps_in_a_generation_keyed_model()
    {
        var one = new SpikeGeneration(1, SpikeTypes.Emit(SpikeSets.TypeName, First), First);
        var two = new SpikeGeneration(2, SpikeTypes.Emit(SpikeSets.TypeName, Second), Second);
        await using var scopeA = _host.Services.CreateAsyncScope();
        await using var scopeB = _host.Services.CreateAsyncScope();

        var a = scopeA.ServiceProvider.GetRequiredService<SpikeContexts>().Get(one);
        var b = scopeB.ServiceProvider.GetRequiredService<SpikeContexts>().Get(one);
        var next = scopeB.ServiceProvider.GetRequiredService<SpikeContexts>().Get(two);

        a.ShouldNotBeSameAs(b);
        a.Model.ShouldBeSameAs(b.Model);
        // one internal service provider of EF for all of them: options built per scope do not multiply it
        a.GetService<Microsoft.EntityFrameworkCore.Infrastructure.IModelSource>().ShouldBeSameAs(next.GetService<Microsoft.EntityFrameworkCore.Infrastructure.IModelSource>());
        next.Model.ShouldNotBeSameAs(a.Model);
        // EF finds entity types by name: asked for the type of another generation, a model answers with its own type of that name
        next.Model.FindEntityType(one.Type)!.ClrType.ShouldBe(two.Type);
        next.Model.GetEntityTypes().ShouldNotContain(t => t.ClrType == one.Type);
        next.Model.FindEntityType(two.Type)!.GetProperties().Count().ShouldBe(a.Model.FindEntityType(one.Type)!.GetProperties().Count() + 1);
        // the filters every compiled entity gets
        a.Model.FindEntityType(one.Type)!.GetDeclaredQueryFilters().Select(f => f.Key).ShouldBe([CoworkeeDbContext.SoftDeleteFilter, CoworkeeDbContext.TenantFilter], ignoreOrder: true);
        one.Type.FullName.ShouldBe(two.Type.FullName);
        one.Type.Assembly.ShouldNotBe(two.Type.Assembly);
    }

    [Fact]
    public async Task The_migration_sql_generator_creates_and_alters_the_table()
    {
        var one = new SpikeGeneration(1, SpikeTypes.Emit(SpikeSets.TypeName, First), First);
        var two = new SpikeGeneration(2, SpikeTypes.Emit(SpikeSets.TypeName, Second), Second);
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, _setup.TenantId));
        await using var scope = _host.Services.CreateAsyncScope();
        var contexts = scope.ServiceProvider.GetRequiredService<SpikeContexts>();
        var (before, after) = (contexts.Get(one), contexts.Get(two));
        var (table, schema) = SpikeDbContext.Table(app.Provider);

        var create = SpikeDdl.Operations(null, SpikeDdl.DesignModel(before), before);
        var alter = SpikeDdl.Operations(SpikeDdl.DesignModel(before), SpikeDdl.DesignModel(after), after);

        // the library's own tables of the model (audit trail, outbox, snapshots) are in no statement
        create.OfType<CreateTableOperation>().ShouldHaveSingleItem().Name.ShouldBe(table);
        create.Where(o => o is not CreateTableOperation).ShouldAllBe(o => o is EnsureSchemaOperation && ((EnsureSchemaOperation)o).Name == SpikeDbContext.Schema);
        create.Count.ShouldBe(schema is null ? 1 : 2);
        alter.ShouldHaveSingleItem().ShouldBeOfType<AddColumnOperation>().Name.ShouldBe("Reference");

        foreach (var statement in SpikeDdl.Sql(null, SpikeDdl.DesignModel(before), before))
        {
            await SpikeSets.ExecuteAsync(before, statement, Ct);
        }

        before.Add(Row(one.Type, "M-1", 2));
        await before.SaveChangesAsync(Ct);
        (await ColumnsAsync(before, "Reference")).ShouldBe(0);

        foreach (var statement in SpikeDdl.Sql(SpikeDdl.DesignModel(before), SpikeDdl.DesignModel(after), after))
        {
            await SpikeSets.ExecuteAsync(after, statement, Ct);
        }

        (await ColumnsAsync(after, "Reference")).ShouldBe(1);
        (await RowsAsync(after, two.Type)).Select(r => Value(r, "Number")).ShouldBe(["M-1"]);
        // the same model again: nothing to do
        SpikeDdl.Operations(SpikeDdl.DesignModel(after), SpikeDdl.DesignModel(after), after).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_set_added_at_runtime_answers_the_real_pipeline()
    {
        (await Admin.GetAsync("/odata/SpikeMoves", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var gadgets = await Admin.GetStringAsync("/odata/Gadgets?$count=true", Ct);

        await PublishAndSeedAsync();

        await AnswersTheFirstGenerationAsync(Admin);
        (await Admin.GetStringAsync("/odata/Gadgets?$count=true", Ct)).ShouldBe(gadgets);
        // every route of the app got the set, with the names of the route
        var camel = await JsonAsync(Admin, "/rt/odata/SpikeMoves?$filter=volume gt 5&$orderby=number desc&$select=number");
        camel.GetProperty("value").EnumerateArray().Select(r => r.GetProperty("number").GetString()).ShouldBe(["M-3", "M-2"]);
        // a single record by its key
        var id = (await JsonAsync(Admin, "/odata/SpikeMoves?$filter=Number eq 'M-2'")).GetProperty("value")[0].GetProperty("Id").GetGuid();
        (await JsonAsync(Admin, $"/odata/SpikeMoves({id})")).GetProperty("Number").GetString().ShouldBe("M-2");
    }

    [Fact]
    public async Task A_set_added_at_runtime_needs_its_permission()
    {
        await PublishAndSeedAsync();
        var email = $"viewer-{Guid.NewGuid():N}@acme.test";
        var user = await (await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest(email, "Passw0rd!x", null, null), Ct)).Content.ReadFromJsonAsync<UserDto>(Ct);

        (await _host.GetTestClient().AsUser(user!.Id, _setup.TenantId).GetAsync("/odata/SpikeMoves", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await _host.GetTestClient().GetAsync("/odata/SpikeMoves", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_property_added_at_runtime_is_queryable()
    {
        await PublishAndSeedAsync();
        (await Admin.GetAsync("/odata/SpikeMoves?$filter=Reference eq 'R-1'", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        await AddReferenceAsync();

        await AnswersTheSecondGenerationAsync(Admin);
        // the rows of the first generation are the rows of the second
        await AnswersTheFirstGenerationAsync(Admin);
    }

    [Fact]
    public async Task A_save_through_the_unit_of_work_writes_audit_and_realtime()
    {
        var generation = await PublishAndSeedAsync();
        var realtime = _host.Services.GetRequiredService<SpikeRealtime>();
        // the seed went through the unit of work without a transaction: three audit entries, the messages sent after each save
        (await AuditAsync()).Count(e => e.Action == AuditAction.Created).ShouldBe(3);
        realtime.Published.Count(m => m.Topic == RealtimeTopics.Type(SpikeSets.TypeName) && m.Type == RealtimeEventTypes.EntityChanged).ShouldBe(3);
        realtime.Published.Clear();

        // rolled back: the row, its audit entry and the change of the app's context are gone together, and nothing was sent
        var lost = await SaveBothAsync(generation, "M-4", commit: false);

        (await InScopeAsync(_setup.TenantId, s => RowsAsync(s.DbContextFor(generation.Type), generation.Type))).Count.ShouldBe(3);
        (await AuditAsync()).ShouldNotContain(e => e.EntityId == lost.ToString());
        (await app.InDbAsync(_setup.TenantId, db => db.Set<Gadget>().CountAsync(g => g.Name == "with M-4", Ct))).ShouldBe(0);
        realtime.Published.ShouldBeEmpty();

        // committed: one audit entry in the library's table, written by the spike context in the transaction of the app's context
        var kept = await SaveBothAsync(generation, "M-5", commit: true);

        var entry = (await AuditAsync()).Single(e => e.EntityId == kept.ToString());
        (entry.EntityType, entry.Action, entry.TenantId).ShouldBe((SpikeSets.TypeName, AuditAction.Created, _setup.TenantId));
        entry.Changes.Select(c => c.Property).ShouldBe(["Number", "TenantId", "Volume"], ignoreOrder: true);
        (await app.InDbAsync(_setup.TenantId, db => db.Set<Gadget>().CountAsync(g => g.Name == "with M-5", Ct))).ShouldBe(1);
        var sent = realtime.Published.Where(m => m.Type == RealtimeEventTypes.EntityChanged).ToList();
        sent.Select(m => m.Topic).ShouldBe([RealtimeTopics.Type(SpikeSets.TypeName), RealtimeTopics.Entity(SpikeSets.TypeName, kept.ToString())], ignoreOrder: true);
        sent.ShouldAllBe(m => m.TenantId == _setup.TenantId);
    }

    [Fact]
    public async Task A_second_host_on_the_same_database_picks_the_change_up()
    {
        await using var other = await app.StartAnotherAsync(Spike);
        var there = On(other);
        (await there.GetAsync("/odata/SpikeMoves", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        await PublishAndSeedAsync();

        // its first request after the publish on the first host: the middleware before routing found the generation, the request is routed by it
        await AnswersTheFirstGenerationAsync(there);
        other.Services.GetRequiredService<SpikeSets>().Followed.ShouldBe(1);

        await AddReferenceAsync();

        await AnswersTheSecondGenerationAsync(there);
        other.Services.GetRequiredService<SpikeSets>().Followed.ShouldBe(2);
        // each host emitted a type of its own for the same generation
        other.Services.GetRequiredService<SpikeSets>().Current!.Type.ShouldNotBe(Sets.Current!.Type);
        other.Services.GetRequiredService<SpikeSets>().Current!.Number.ShouldBe(Sets.Current!.Number);
    }

    [Fact]
    public async Task Tenant_and_soft_delete_filters_apply()
    {
        var generation = await PublishAndSeedAsync();
        var elsewhere = Guid.NewGuid();
        await InScopeAsync(elsewhere, async services =>
        {
            services.DbContextFor(generation.Type).Add(Row(generation.Type, "M-other", 50, elsewhere));
            await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
            return 0;
        });
        await InScopeAsync(_setup.TenantId, async services =>
        {
            var db = services.DbContextFor(generation.Type);
            var gone = Row(generation.Type, "M-gone", 60);
            db.Add(gone);
            await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
            // Remove on an ISoftDelete row: the interceptor of the app's context turns it into IsDeleted
            db.Remove(gone);
            await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
            return 0;
        });

        var page = await JsonAsync(Admin, "/odata/SpikeMoves?$orderby=Number&$count=true");

        page.GetProperty("value").EnumerateArray().Select(r => r.GetProperty("Number").GetString()).ShouldBe(["M-1", "M-2", "M-3"]);
        page.GetProperty("@odata.count").GetInt32().ShouldBe(3);
        // both rows are in the table
        var all = await InScopeAsync(_setup.TenantId, s => RowsAsync(s.DbContextFor(generation.Type), generation.Type, ignoreFilters: true));
        all.Select(r => Value(r, "Number")).ShouldBe(["M-1", "M-2", "M-3", "M-gone", "M-other"], ignoreOrder: true);
        all.Single(r => (string?)Value(r, "Number") == "M-gone").ShouldSatisfyAllConditions(
            r => Value(r, "IsDeleted").ShouldBe(true),
            r => Value(r, "DeletedAt").ShouldNotBeNull(),
            r => Value(r, "TenantId").ShouldBe(_setup.TenantId));
        (await AuditAsync()).Where(e => e.Action == AuditAction.Deleted).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_request_on_the_old_type_still_answers_after_the_alter()
    {
        var old = await PublishAndSeedAsync();
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, _setup.TenantId));
        await using var scope = _host.Services.CreateAsyncScope();
        // a request that began before the publish: its scope, its context and its query are of the first generation
        var before = scope.ServiceProvider.DbContextFor(old.Type);
        _ = await RowsAsync(before, old.Type);

        var current = await AddReferenceAsync();

        (await RowsAsync(before, old.Type)).Select(r => Value(r, "Number")).ShouldBe(["M-1", "M-2", "M-3"], ignoreOrder: true);
        // asked again in that scope, the old type still gets a context that maps it, and the new type one of its own
        scope.ServiceProvider.DbContextFor(old.Type).ShouldBeSameAs(before);
        scope.ServiceProvider.DbContextFor(current.Type).ShouldNotBeSameAs(before);
        // its rules stay: the registry still answers for the replaced type, so the permission and the protected properties of its set are checked
        var registry = _host.Services.GetRequiredService<ODataEntityRegistry>();
        registry.Find(old.Type)!.Permission.ShouldBe(ODataApp.ViewGadgets);
        registry.Find(SpikeSets.EntitySet)!.EntityType.ShouldBe(current.Type);
        registry.Entities.ShouldNotContain(e => e.EntityType == old.Type);
        using (CurrentUserScope.Begin(new ImpersonatedUser(Guid.NewGuid(), _setup.TenantId)))
        {
            await using var stranger = _host.Services.CreateAsyncScope();
            (await ODataEntityAccess.IsGrantedAsync(stranger.ServiceProvider, old.Type, Ct)).ShouldBeFalse();
        }

        // and it still writes: the column it does not know is nullable
        before.Add(Row(old.Type, "M-late", 1));
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
        (await JsonAsync(Admin, "/odata/SpikeMoves?$filter=Number eq 'M-late'")).GetProperty("value").GetArrayLength().ShouldBe(1);
    }

    /// <summary>Review focus 5 ahead of task 9: readers of the set and of a compiled set while the set is replaced ten times.</summary>
    [Fact]
    public async Task Requests_never_fail_while_the_set_is_replaced()
    {
        await PublishAndSeedAsync();
        using var stop = new CancellationTokenSource();
        var failures = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var requests = 0;
        var readers = Enumerable.Range(0, 8).Select(i => Task.Run(async () =>
        {
            var client = Admin;
            var url = (i % 4) switch { 0 => "/odata/Gadgets?$count=true", 1 => "/rt/odata/SpikeMoves?$orderby=number", 2 => "/odata/$metadata", _ => "/odata/SpikeMoves?$filter=Volume gt 5&$orderby=Number" };
            while (!stop.IsCancellationRequested)
            {
                using var response = await client.GetAsync(url, Ct);
                Interlocked.Increment(ref requests);
                if (!response.IsSuccessStatusCode)
                {
                    failures.Enqueue($"{url}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}");
                }
            }
        })).ToList();
        List<(string Name, Type Type)> properties = [.. First];

        for (var i = 1; i <= 10; i++)
        {
            properties.Add(($"Extra{i}", typeof(string)));
            await Sets.PublishAsync([.. properties], Ct);
            await Task.Delay(50, Ct);
        }

        await stop.CancelAsync();
        await Task.WhenAll(readers);
        failures.Distinct().ShouldBeEmpty();
        requests.ShouldBeGreaterThan(50);
    }

    /// <summary>R3: what a collectible assembly (<c>RunAndCollect</c>) gives. EF Core and OData work with it, and nothing ever unloads it.</summary>
    [Fact]
    public async Task A_collectible_type_works_and_is_never_unloaded()
    {
        var type = await ServeACollectibleTypeAndReplaceItAsync();

        for (var i = 0; i < 10; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        // the spike's catalog and the registry let go of it; EF's model and query caches, MVC and OData hold the type for the life of the process
        type.IsAlive.ShouldBeTrue();
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private async Task<WeakReference> ServeACollectibleTypeAndReplaceItAsync()
    {
        var collectible = (await Sets.PublishAsync(First, Ct, collectible: true)).Generation;
        collectible.Type.Assembly.IsCollectible.ShouldBeTrue();
        await InScopeAsync(_setup.TenantId, async services =>
        {
            services.DbContextFor(collectible.Type).Add(Row(collectible.Type, "M-1", 2));
            await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
            return 0;
        });
        (await JsonAsync(Admin, "/odata/SpikeMoves?$filter=Volume gt 1&$orderby=Number desc&$select=Number")).GetProperty("value").GetArrayLength().ShouldBe(1);

        await Sets.PublishAsync(Second, Ct);
        (await JsonAsync(Admin, "/odata/SpikeMoves?$filter=Reference eq null")).GetProperty("value").GetArrayLength().ShouldBe(1);
        Sets.Forget(collectible);
        var registry = _host.Services.GetRequiredService<ODataEntityRegistry>();
        // the registry keeps the registration of a replaced type for good; drop it, so the test shows what else holds the type
        var state = typeof(ODataEntityRegistry).GetField("_state", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(registry)!;
        state.GetType().GetField("<Retired>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(state, Array.Empty<ODataEntityRegistration>());
        registry.Find(collectible.Type).ShouldBeNull();
        return new WeakReference(collectible.Type);
    }

    /// <summary>
    /// S9: a hundred shape changes, each a new type, model, column, EDM models and routes. Writes what it measured to a file in the temp folder;
    /// run it with COWORKEE_SPIKE_S9=1.
    /// </summary>
    [Fact]
    public async Task Hundred_publishes_do_not_grow_without_bound()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("COWORKEE_SPIKE_S9") == "1", "Measures memory and time of 100 publishes; set COWORKEE_SPIKE_S9=1 to run it.");
        await PublishAndSeedAsync();
        _ = await Admin.GetStringAsync("/odata/SpikeMoves", Ct);
        var before = Memory();
        var publishes = new List<(SpikePublish Publish, TimeSpan Request)>();
        List<(string Name, Type Type)> properties = [.. First];

        for (var i = 1; i <= 100; i++)
        {
            properties.Add(($"Extra{i}", typeof(string)));
            var publish = await Sets.PublishAsync([.. properties], Ct);
            var watch = Stopwatch.StartNew();
            (await JsonAsync(Admin, $"/odata/SpikeMoves?$filter=Extra{i} eq null&$count=true")).GetProperty("@odata.count").GetInt32().ShouldBe(3);
            publishes.Add((publish, watch.Elapsed));
        }

        var after = Memory();
        static string Grown(long before, long after) => $"{before / 1048576} MB -> {after / 1048576} MB (+{(after - before) / 1048576} MB, {(after - before) / 100 / 1024} KB per publish)";
        static double Ms(TimeSpan time) => Math.Round(time.TotalMilliseconds, 1);
        static TimeSpan Total(SpikePublish p) => p.Emit + p.Model + p.Ddl + p.Routes;
        string Line(string name, Func<(SpikePublish Publish, TimeSpan Request), TimeSpan> of) =>
            $"{name}: first {Ms(of(publishes[0]))} ms, median {Ms(publishes.Select(of).Order().ElementAt(50))} ms, max {Ms(publishes.Max(of))} ms, last {Ms(of(publishes[^1]))} ms";
        string[] report =
        [
            $"provider {app.Provider}, 100 publishes of one set with 2 to 102 columns, 4 OData routes, {_host.Services.GetRequiredService<ODataEntityRegistry>().Entities.Count} sets",
            $"working set: {Grown(before.WorkingSet, after.WorkingSet)}",
            $"private bytes: {Grown(before.Private, after.Private)}",
            $"committed by the GC: {Grown(before.Committed, after.Committed)}",
            $"managed heap, alive: {Grown(before.Managed, after.Managed)}",
            $"queries EF compiled: {_host.Services.GetRequiredService<SpikeCompilations>().Count}",
            Line("publish total", p => Total(p.Publish)),
            Line("  emit type", p => p.Publish.Emit),
            Line("  EF model + DDL diff", p => p.Publish.Model),
            Line("  run DDL", p => p.Publish.Ddl),
            Line("  registry + EDM + routes", p => p.Publish.Routes),
            Line("first request after", p => p.Request),
        ];
        await File.WriteAllLinesAsync(Path.Combine(Path.GetTempPath(), $"coworkee-spike-s9-{app.Provider}.txt"), report, Ct);

        publishes.Max(p => Total(p.Publish)).ShouldBeLessThan(TimeSpan.FromSeconds(2));
        (after.WorkingSet - before.WorkingSet).ShouldBeLessThan(150L * 1048576);
    }

    /// <summary>S9 taken apart: what each part of a publish keeps in memory, fifty times each with the same twenty columns. Run with COWORKEE_SPIKE_S9=1.</summary>
    [Fact]
    public async Task What_each_part_of_a_publish_keeps_in_memory()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("COWORKEE_SPIKE_S9") == "1", "Measures the memory of the parts of a publish; set COWORKEE_SPIKE_S9=1 to run it.");
        const int Times = 50;
        (string Name, Type Type)[] columns = [.. First, .. Enumerable.Range(1, 18).Select(i => ($"Extra{i}", typeof(string)))];
        var current = (await Sets.PublishAsync(columns, Ct)).Generation;
        await InScopeAsync(_setup.TenantId, async services =>
        {
            services.DbContextFor(current.Type).Add(Row(current.Type, "M-1", 2));
            await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
            return 0;
        });
        _ = await Admin.GetStringAsync("/odata/SpikeMoves", Ct);
        var kept = new List<object>();
        var report = new List<string> { $"provider {app.Provider}, {Times} times each, a type of {columns.Length} columns, KB kept per time (managed heap alive / committed by the GC / private bytes / working set)" };

        var compilations = _host.Services.GetRequiredService<SpikeCompilations>();
        async Task MeasureAsync(string name, Func<Task> part)
        {
            await part();
            var before = Memory();
            var compiled = compilations.Count;
            for (var i = 0; i < Times; i++)
            {
                await part();
            }

            var after = Memory();
            static long Each(long before, long after) => (after - before) / Times / 1024;
            report.Add($"{name}: {Each(before.Managed, after.Managed)} / {Each(before.Committed, after.Committed)} / {Each(before.Private, after.Private)} / {Each(before.WorkingSet, after.WorkingSet)}, {(compilations.Count - compiled) / (double)Times} queries compiled");
        }

        await MeasureAsync("emit a type", () =>
        {
            kept.Add(SpikeTypes.Emit(SpikeSets.TypeName, columns));
            return Task.CompletedTask;
        });
        await MeasureAsync("emit + EF model (runtime and design time)", () => InScopeAsync(_setup.TenantId, services =>
        {
            var context = services.GetRequiredService<SpikeContexts>().Get(new SpikeGeneration(0, SpikeTypes.Emit(SpikeSets.TypeName, columns), columns));
            kept.Add(context.Model);
            kept.Add(SpikeDdl.DesignModel(context));
            return Task.FromResult(0);
        }));
        await MeasureAsync("emit + EF model + one query and one save", () => InScopeAsync(_setup.TenantId, async services =>
        {
            var generation = new SpikeGeneration(0, SpikeTypes.Emit(SpikeSets.TypeName, columns), columns);
            var context = services.GetRequiredService<SpikeContexts>().Get(generation);
            var row = (await RowsAsync(context, generation.Type, tracked: true)).First();
            generation.Type.GetProperty("Volume")!.SetValue(row, (decimal?)Random.Shared.Next(1, 1000));
            await context.SaveChangesAsync(Ct);
            return 0;
        }));
        var registration = _host.Services.GetRequiredService<ODataEntityRegistry>().Find(SpikeSets.EntitySet)!;
        await MeasureAsync("registry + EDM models + routes again, same type", () =>
        {
            return ODataRuntime.ApplyAsync(_host.Services, registry => registry.AddOrReplace(registration));
        });
        await MeasureAsync("the same + one request", async () =>
        {
            await ODataRuntime.ApplyAsync(_host.Services, registry => registry.AddOrReplace(registration));
            _ = await Admin.GetStringAsync("/odata/SpikeMoves?$filter=Volume gt 1&$orderby=Number", Ct);
        });
        await MeasureAsync("the same + one request to a compiled set", async () =>
        {
            await ODataRuntime.ApplyAsync(_host.Services, registry => registry.AddOrReplace(registration));
            _ = await Admin.GetStringAsync("/odata/Gadgets?$filter=Price gt 1&$orderby=Name", Ct);
        });
        await MeasureAsync("a whole publish (new type, no new column) + one request", async () =>
        {
            await Sets.PublishAsync(columns, Ct);
            _ = await Admin.GetStringAsync("/odata/SpikeMoves?$filter=Volume gt 1&$orderby=Number", Ct);
        });
        await MeasureAsync("one request, nothing changed", async () => _ = await Admin.GetStringAsync("/odata/SpikeMoves?$filter=Volume gt 1&$orderby=Number", Ct));

        await File.WriteAllLinesAsync(Path.Combine(Path.GetTempPath(), $"coworkee-spike-s9-parts-{app.Provider}.txt"), report, Ct);
    }

    /// <summary>After a collection that gives memory back to the system: the working set, the private bytes, what the GC has committed and what is alive.</summary>
    private static (long WorkingSet, long Private, long Committed, long Managed) Memory()
    {
        for (var i = 0; i < 3; i++)
        {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
        }

        using var process = Process.GetCurrentProcess();
        return (process.WorkingSet64, process.PrivateMemorySize64, GC.GetGCMemoryInfo().TotalCommittedBytes, GC.GetTotalMemory(forceFullCollection: true));
    }

    private static async Task AnswersTheFirstGenerationAsync(HttpClient client)
    {
        var page = await JsonAsync(client, "/odata/SpikeMoves?$filter=Volume gt 5&$orderby=Number desc&$select=Number");
        page.GetProperty("value").EnumerateArray().Select(r => r.GetProperty("Number").GetString()).ShouldBe(["M-3", "M-2"]);
        page.GetProperty("value")[0].TryGetProperty("Volume", out _).ShouldBeFalse();

        var groups = await JsonAsync(client, "/odata/SpikeMoves?$apply=groupby((Number),aggregate($count as N))");
        groups.GetProperty("value").EnumerateArray().Select(g => (g.GetProperty("Number").GetString(), g.GetProperty("N").GetInt32()))
            .ShouldBe([("M-1", 1), ("M-2", 1), ("M-3", 1)], ignoreOrder: true);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/odata/SpikeMoves");
        request.Headers.Add("Prefer", "odata.include-annotations=\"cn.facets\"");
        var faceted = await (await client.SendAsync(request, Ct)).Content.ReadFromJsonAsync<JsonElement>(Ct);
        var facets = faceted.GetProperty("@cn.facets").Deserialize<List<FacetGroupDto>>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        facets.Single(f => f.Key == "number").Options.Select(o => (o.Label, o.Count)).ShouldBe([("M-1", 1), ("M-2", 1), ("M-3", 1)], ignoreOrder: true);

        (await client.GetStringAsync("/odata/$metadata", Ct)).ShouldContain("EntitySet Name=\"SpikeMoves\"");
    }

    private static async Task AnswersTheSecondGenerationAsync(HttpClient client)
    {
        var page = await JsonAsync(client, "/odata/SpikeMoves?$filter=Reference eq 'R-1'");
        page.GetProperty("value").EnumerateArray().Select(r => r.GetProperty("Number").GetString()).ShouldBe(["M-1"]);
        (await client.GetStringAsync("/odata/$metadata", Ct)).ShouldContain("Property Name=\"Reference\"");
    }

    private static async Task<JsonElement> JsonAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        response.IsSuccessStatusCode.ShouldBeTrue($"{url}: {(int)response.StatusCode} {body}");
        return JsonDocument.Parse(body).RootElement;
    }

    private HttpClient On(WebApplication host) => host.GetTestClient().AsUser(_setup.AdminUserId, _setup.TenantId);

    /// <summary>The first generation and its three rows, saved through the unit of work like a command's.</summary>
    private async Task<SpikeGeneration> PublishAndSeedAsync()
    {
        var generation = (await Sets.PublishAsync(First, Ct)).Generation;
        foreach (var (number, volume) in new[] { ("M-1", 2m), ("M-2", 7m), ("M-3", 9m) })
        {
            await InScopeAsync(_setup.TenantId, async services =>
            {
                services.DbContextFor(generation.Type).Add(Row(generation.Type, number, volume));
                await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
                return 0;
            });
        }

        return generation;
    }

    /// <summary>The second generation (one more column) and a value in it for M-1.</summary>
    private async Task<SpikeGeneration> AddReferenceAsync()
    {
        var generation = (await Sets.PublishAsync(Second, Ct)).Generation;
        await InScopeAsync(_setup.TenantId, async services =>
        {
            var row = (await RowsAsync(services.DbContextFor(generation.Type), generation.Type, tracked: true)).Single(r => (string?)Value(r, "Number") == "M-1");
            generation.Type.GetProperty("Reference")!.SetValue(row, "R-1");
            await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
            return 0;
        });
        return generation;
    }

    /// <summary>A row of the set and a gadget of the app's context in one transaction of the app's context, begun after the spike context was opened.</summary>
    private Task<Guid> SaveBothAsync(SpikeGeneration generation, string number, bool commit) => InScopeAsync(_setup.TenantId, async services =>
    {
        var moves = services.DbContextFor(generation.Type);
        var gadgets = services.GetRequiredService<CoworkeeDbContext>();
        await using var transaction = await gadgets.Database.BeginTransactionAsync(Ct);
        var row = Row(generation.Type, number, 1);
        moves.Add(row);
        gadgets.Add(new Gadget { Name = "with " + number, Category = "Spike", TenantId = _setup.TenantId });
        await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct);
        if (commit)
        {
            await transaction.CommitAsync(Ct);
        }
        else
        {
            await transaction.RollbackAsync(Ct);
        }

        return (Guid)Value(row, "Id")!;
    });

    private Task<List<AuditEntry>> AuditAsync() => app.InDbAsync(_setup.TenantId, db =>
        db.Set<AuditEntry>().AsNoTracking().IgnoreQueryFilters().Where(e => e.EntityType == SpikeSets.TypeName).ToListAsync(Ct));

    private async Task<T> InScopeAsync<T>(Guid tenantId, Func<IServiceProvider, Task<T>> action)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, tenantId));
        await using var scope = _host.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    private object Row(Type type, string number, decimal volume, Guid? tenantId = null)
    {
        var row = Activator.CreateInstance(type)!;
        type.GetProperty("Number")!.SetValue(row, number);
        type.GetProperty("Volume")!.SetValue(row, volume);
        type.GetProperty("TenantId")!.SetValue(row, tenantId ?? _setup.TenantId);
        return row;
    }

    private static object? Value(object row, string property) => row.GetType().GetProperty(property)!.GetValue(row);

    private static Task<List<object>> RowsAsync(DbContext context, Type type, bool ignoreFilters = false, bool tracked = false) =>
        (Task<List<object>>)typeof(RuntimeSetSpikeTests).GetMethod(nameof(RowsOfAsync), BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(type)
            .Invoke(null, [context, ignoreFilters, tracked])!;

    private static async Task<List<object>> RowsOfAsync<T>(DbContext context, bool ignoreFilters, bool tracked)
        where T : class
    {
        var rows = tracked ? context.Set<T>() : context.Set<T>().AsNoTracking();
        return [.. await (ignoreFilters ? rows.IgnoreQueryFilters() : rows).ToListAsync(Ct)];
    }

    private async Task<int> ColumnsAsync(DbContext context, string column)
    {
        var (table, schema) = SpikeDbContext.Table(app.Provider);
        var sql = app.Provider == DatabaseProviders.Sqlite
            ? $"SELECT count(*) FROM pragma_table_info('{table}') WHERE name = '{column}'"
            : $"SELECT count(*) FROM information_schema.columns WHERE table_schema = '{schema}' AND table_name = '{table}' AND column_name = '{column}'";
        return Convert.ToInt32(await SpikeSets.ExecuteAsync(context, sql, Ct, scalar: true), System.Globalization.CultureInfo.InvariantCulture);
    }
}
