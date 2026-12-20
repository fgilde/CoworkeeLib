using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.Alerts;
using Coworkee.Infrastructure.Outbox;
using Coworkee.OData;
using Coworkee.OData.DataFilters;
using Microsoft.EntityFrameworkCore;
using Coworkee.Contracts.Query;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Alerts.Tests;

/// <summary>Sets added while the app runs (<see cref="ODataRuntime.ApplyAsync"/>) are offered for rules like the sets of the app's code.</summary>
public sealed class RuntimeSetTests(AlertsApp app)
{
    [Fact]
    public async Task A_set_added_at_runtime_is_offered_for_rules()
    {
        var entities = app.App.Services.GetRequiredService<AlertEntities>();
        // asked before the set exists: the list is built
        var compiled = entities.Sets.Select(s => s.EntitySet).ToList();
        compiled.ShouldBe(["Crates", "Pallets", "Parcels"]);

        await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.AddOrReplace(new ODataEntityRegistration(typeof(Drum), "Drums", ParcelPermissions.View, [])));
        try
        {
            entities.Sets.Select(s => s.EntitySet).ShouldBe(["Crates", "Drums", "Pallets", "Parcels"]);
            entities.Find("drums")!.EntityType.ShouldBe(typeof(Drum));
            entities.Find("Drum")!.EntitySet.ShouldBe("Drums");
        }
        finally
        {
            await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.Remove("Drums"));
        }

        // gone with its set: no rule may watch a set the app no longer has
        entities.Sets.Select(s => s.EntitySet).ShouldBe(compiled);
        entities.Find("Drums").ShouldBeNull();
    }

    [Fact]
    public async Task A_save_on_the_type_a_set_had_before_signals_the_rules_of_the_set()
    {
        var setup = await app.SetupAsync();
        await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.AddOrReplace(new ODataEntityRegistration(typeof(Drum), "Drums", ParcelPermissions.View, [])));
        try
        {
            var rule = new AlertRuleRequest("Drum moved", "Drums", Condition: AlertCondition.Changed, DateField: "Eta", Period: TimeSpan.FromDays(1));
            (await app.As(setup.AdminUserId, setup.TenantId).PostAsJsonAsync("/api/v1/alerts/rules", rule, Ct)).EnsureSuccessStatusCode();
            var id = await app.WithDbAsync(setup.AdminUserId, setup.TenantId, async db =>
            {
                var drum = new Drum { Name = "Oil", TenantId = setup.TenantId, Eta = DateTimeOffset.UtcNow };
                db.Add(drum);
                await db.SaveChangesAsync(Ct);
                return drum.Id;
            });

            // the set gets another type while a request still saves rows of the one before
            await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.AddOrReplace(new ODataEntityRegistration(typeof(Keg), "Drums", ParcelPermissions.View, [])));

            var signals = await app.WithDbAsync(setup.AdminUserId, setup.TenantId, async db =>
            {
                // rolled back: only what the save wrote to the outbox is looked at
                await using var transaction = await db.Database.BeginTransactionAsync(Ct);
                (await db.Set<Drum>().SingleAsync(d => d.Id == id, Ct)).Eta = DateTimeOffset.UtcNow.AddDays(3);
                await db.SaveChangesAsync(Ct);
                var key = id.ToString();
                var written = await db.Set<OutboxMessage>().IgnoreQueryFilters().Where(m => m.Payload.Contains(key)).Select(m => m.Payload).ToListAsync(Ct);
                await transaction.RollbackAsync(Ct);
                return written;
            });

            var signal = JsonSerializer.Deserialize<AlertChangeSignal>(signals.ShouldHaveSingleItem())!;
            (signal.EntitySet, signal.EntityId, signal.Property).ShouldBe(("Drums", id, "Eta"));
        }
        finally
        {
            await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.Remove("Drums"));
        }
    }

    [Fact]
    public async Task A_rule_on_a_field_its_set_lost_is_a_problem_and_no_exception()
    {
        var setup = await app.SetupAsync();
        // the rules were stored when the set was of drums, which have an Eta
        await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.AddOrReplace(new ODataEntityRegistration(typeof(Keg), "Drums", ParcelPermissions.View, [])));
        try
        {
            await app.WithServicesAsync(setup.AdminUserId, setup.TenantId, async services =>
            {
                var set = services.GetRequiredService<AlertEntities>().Find("Drums")!;
                var stale = new AlertRule { Name = "r", EntitySet = "Drums", Condition = AlertCondition.Stale, DateField = "Eta", Period = TimeSpan.FromHours(1) };
                var filtered = new AlertRule
                {
                    Name = "r", EntitySet = "Drums",
                    Filter = QueryJson.Serialize(new QueryGroup { Children = [new QueryRule { Field = "Eta", Operator = QueryOperator.Equal, Value = "2026-01-01T00:00:00Z" }] }),
                };
                var labelled = new AlertRule { Name = "r", EntitySet = "Drums", LabelField = "Eta" };

                (await AlertRows.CheckAsync(services, set, stale, [], DateTimeOffset.UtcNow, 10, null, Ct)).Problem.ShouldNotBeNull();
                (await AlertRows.CheckAsync(services, set, filtered, [], DateTimeOffset.UtcNow, 10, null, Ct)).Problem.ShouldNotBeNull();
                // a label that is gone is no label; the rule still reads its rows
                (await AlertRows.CheckAsync(services, set, labelled, [], DateTimeOffset.UtcNow, 10, null, Ct)).Problem.ShouldBeNull();
                (await EntityQueryRules.UnreadableAsync(services, set, ["Eta"], Ct)).ShouldBeNull();
            });
        }
        finally
        {
            await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.Remove("Drums"));
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
