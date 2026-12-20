using System.Collections.Concurrent;
using System.Text.Json;
using Coworkee.Application.Events;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Api;
using Coworkee.Contracts.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Coworkee.DynamicEntities.Tests.RecordApi;
using static Coworkee.DynamicEntities.Tests.SchemaApi;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>The developer API: <see cref="IDynamicEntities"/> in code of the app, as the spec shows it.</summary>
public sealed class DeveloperApiTests(DynamicApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private DynamicHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public sealed record Move(string Number, DateOnly? Date, decimal? Volume);

    public sealed record HeavyMove(string Number, decimal? Weight);

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _host = await StartAsync(app, _setup);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    private async Task<Guid> MovesAsync()
    {
        await _host.PublishedAsync("Customer", "Customers", Definition(Property(1, "Name", DynamicPropertyType.Text)));
        var status = Property(5, "Status", DynamicPropertyType.Choice) with
        {
            Choices = [new("Open", new Dictionary<string, string> { ["en"] = "Open" }), new("Done", new Dictionary<string, string> { ["en"] = "Done" })],
        };
        await _host.PublishedAsync("Move", "Moves", Definition(
            Property(1, "Number", DynamicPropertyType.Text) with { Required = RequiredMode.Block }, Property(2, "Date", DynamicPropertyType.Date),
            Property(3, "Volume", DynamicPropertyType.Number), Reference(4, "Customer", "Customer"), status));
        return (await _host.RecordAsync("Customers", ("Name", "Acme"))).Id;
    }

    // as the administrator in a scope of the host, as code of the app runs in a request
    private async Task<T> AsAdminAsync<T>(Func<IDynamicEntities, Task<T>> action)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(_setup.AdminUserId, _setup.TenantId));
        await using var scope = _host.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IDynamicEntities>());
    }

    [Fact]
    public async Task The_calls_of_the_spec_work()
    {
        var customerId = await MovesAsync();
        var id = (await _host.RecordAsync("Moves", ("Number", "M-1"), ("Status", "Open"))).Id;

        await AsAdminAsync(async dynamicEntities =>
        {
            var moves = dynamicEntities.Set("Moves");
            var move = (await moves.FindAsync(id, Ct))!;
            move.GetValue<string>("Number").ShouldBe("M-1");
            await moves.UpdateAsync(id, r => r.SetValue("Status", "Done"), Ct);
            var created = await moves.CreateAsync(new { Number = "M-2", Customer = customerId, Status = "Open" }, Ct);

            var open = await moves.Query().Where("Status == @0", "Open").ToListAsync(Ct);
            open.ShouldHaveSingleItem().GetValue<string>("Number").ShouldBe("M-2");
            open[0].GetValue<Guid?>("Customer").ShouldBe(customerId);
            (await moves.FindAsync(id, Ct))!.GetValue<string>("Status").ShouldBe("Done");
            (await moves.Query().CountAsync(Ct)).ShouldBe(2);
            (await moves.Query().OrderBy("Number desc").Take(1).ToListAsync(Ct)).Single().GetValue<string>("Number").ShouldBe("M-2");
            // by the key of the schema too; a name that is no set is null, its records are not there
            (await dynamicEntities.Set("Move").FindAsync(created, Ct)).ShouldNotBeNull();
            dynamicEntities.Schema("Moves")!.Key.ShouldBe("Move");
            dynamicEntities.Schema("Nothing").ShouldBeNull();

            await moves.DeleteAsync(created, Ct);
            (await moves.FindAsync(created, Ct)).ShouldBeNull();
            return 0;
        });
    }

    [Fact]
    public async Task A_typed_view_queries_with_linq_in_sql()
    {
        await MovesAsync();
        await _host.RecordAsync("Moves", ("Number", "M-1"), ("Volume", 12), ("Date", "2026-03-04"));
        await _host.RecordAsync("Moves", ("Number", "M-2"), ("Volume", 5));

        await AsAdminAsync(async dynamicEntities =>
        {
            var query = dynamicEntities.Set<Move>("Moves").Query().Where(m => m.Volume > 10);
            // translated, not evaluated in memory: the comparison is in the statement
            var sql = query.ToQueryString();
            sql.ShouldContain(app.Provider == DatabaseProviders.SqlServer ? "[Volume] > " : "\"Volume\"", Case.Sensitive, sql);
            if (app.Provider != DatabaseProviders.Sqlite)
            {
                sql.ShouldContain(app.Provider == DatabaseProviders.SqlServer ? "[Volume] > " : "\"Volume\" > ", Case.Sensitive, sql);
            }

            (await query.ToListAsync(Ct)).ShouldHaveSingleItem().ShouldBe(new Move("M-1", new DateOnly(2026, 3, 4), 12m));
            (await dynamicEntities.Set<Move>("Moves").Query().OrderBy(m => m.Number).Select(m => m.Number).ToListAsync(Ct)).ShouldBe(["M-1", "M-2"]);

            var typed = dynamicEntities.Set<Move>("Moves");
            var id = await typed.CreateAsync(new Move("M-3", null, 1m), Ct);
            (await typed.FindAsync(id, Ct)).ShouldBe(new Move("M-3", null, 1m));
            return 0;
        });
    }

    [Fact]
    public async Task A_typed_view_with_a_property_the_schema_lacks_fails_at_first_use()
    {
        await MovesAsync();

        await AsAdminAsync(dynamicEntities =>
        {
            var set = dynamicEntities.Set<HeavyMove>("Moves");
            var failure = Should.Throw<InvalidOperationException>(() => set.Query());
            failure.Message.ShouldContain("Weight");
            failure.Message.ShouldNotContain("Number");
            return Task.FromResult(0);
        });
    }

    [Fact]
    public async Task Writes_through_the_api_are_validated_and_audited()
    {
        await MovesAsync();

        await AsAdminAsync(async dynamicEntities =>
        {
            var moves = dynamicEntities.Set("Moves");
            var refused = await Should.ThrowAsync<DynamicRecordException>(() => moves.CreateAsync(new { Volume = 3 }, Ct));
            refused.Errors.ShouldContain(e => e.Code == "dynamic.required");
            await moves.CreateAsync(new { Number = "M-1" }, Ct);
            return 0;
        });

        (await app.AuditAsync("Move")).ShouldHaveSingleItem();

        // as a user without Create: the command's permission applies
        var viewer = await _host.UserAsync(DynamicEntitiesPermissions.View("Move"));
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(viewer, _setup.TenantId));
        await using var scope = _host.Services.CreateAsyncScope();
        var forbidden = await Should.ThrowAsync<DynamicRecordException>(() =>
            scope.ServiceProvider.GetRequiredService<IDynamicEntities>().Set("Moves").CreateAsync(new { Number = "M-2" }, Ct));
        forbidden.Errors.ShouldHaveSingleItem().Kind.ShouldBe(Coworkee.Core.Results.ErrorKind.Forbidden);
    }

    [Fact]
    public async Task AsDynamic_reads_and_writes()
    {
        await MovesAsync();
        var id = (await _host.RecordAsync("Moves", ("Number", "M-1"))).Id;

        await AsAdminAsync(async dynamicEntities =>
        {
            var moves = dynamicEntities.Set("Moves");
            await moves.UpdateAsync(id, record =>
            {
                dynamic d = record.AsDynamic();
                ((string)d.Number).ShouldBe("M-1");
                d.Volume = 7m;
            }, Ct);
            (await moves.FindAsync(id, Ct))!.GetValue<decimal?>("Volume").ShouldBe(7m);
            return 0;
        });
    }

    [Fact]
    public async Task From_takes_an_anonymous_object_and_a_dictionary()
    {
        var customerId = await MovesAsync();
        var schema = await AsAdminAsync(dynamicEntities => Task.FromResult(dynamicEntities.Schema("Moves")!));

        DynamicRecords.From(schema, new { Number = "M-1", Customer = customerId }).ShouldBe(new Dictionary<string, object?> { ["Number"] = "M-1", ["Customer"] = customerId });
        DynamicRecords.From(schema, new Dictionary<string, object?> { ["number"] = "M-1", ["Volume"] = 2m })
            .ShouldBe(new Dictionary<string, object?> { ["Number"] = "M-1", ["Volume"] = 2m });
        var json = JsonSerializer.Deserialize<JsonElement>("""{"Number":"M-1","Volume":2}""");
        DynamicRecords.From(schema, json)["Volume"].ShouldBeOfType<JsonElement>().GetDecimal().ShouldBe(2m);
    }

    [Fact]
    public async Task From_refuses_an_unknown_name()
    {
        await MovesAsync();
        var schema = await AsAdminAsync(dynamicEntities => Task.FromResult(dynamicEntities.Schema("Moves")!));

        Should.Throw<ArgumentException>(() => DynamicRecords.From(schema, new { Number = "M-1", Weight = 3 })).Message.ShouldContain("Weight");
    }

    [Fact]
    public async Task Subscribe_by_set_name_gets_only_that_sets_changes()
    {
        await MovesAsync();
        var heard = new ConcurrentQueue<EntityChange>();
        using var subscription = _host.Services.GetRequiredService<IEntityEvents>().Subscribe("Moves", (change, _) =>
        {
            heard.Enqueue(change);
            return Task.CompletedTask;
        });

        await _host.RecordAsync("Customers", ("Name", "Beta"));
        var id = (await _host.RecordAsync("Moves", ("Number", "M-1"))).Id;

        for (var i = 0; i < 50 && heard.IsEmpty; i++)
        {
            await Task.Delay(100, Ct);
        }

        var change = heard.ShouldHaveSingleItem();
        (change.EntityType, change.EntityId, change.Action).ShouldBe(("Move", id.ToString(), ChangeAction.Created));
    }
}
