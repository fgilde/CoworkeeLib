using System.Net.Http.Json;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Webhooks;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Outbox;
using Coworkee.OData;
using Coworkee.OData.DataFilters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Coworkee.Contracts.Query;

namespace Coworkee.Webhooks.Tests;

/// <summary>Sets added while the app runs (<see cref="ODataRuntime.ApplyAsync"/>) send events like the sets of the app's code.</summary>
public sealed class RuntimeSetTests(WebhooksApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Fact]
    public async Task A_set_added_at_runtime_is_an_event_source()
    {
        // asked before the set exists: the list of the event sources is built
        (await EventTypesAsync()).ShouldNotContain("crates.created");
        var compiled = (await EventTypesAsync()).ToList();

        await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.AddOrReplace(new ODataEntityRegistration(typeof(Crate), "Crates", GadgetPermissions.View, [])));
        try
        {
            (await EventTypesAsync()).ShouldBe([.. compiled.Concat(["crates.created", "crates.deleted", "crates.updated"]).Order(StringComparer.Ordinal)]);
            var response = await Admin.PostAsJsonAsync("/api/v1/webhooks", new WebhookRequest(app.ReceiverUrl, ["crates.*"], "test"), Ct);
            response.EnsureSuccessStatusCode();

            var id = await AddCrateAsync("Oak");
            await app.SettleAsync();

            var body = JsonDocument.Parse(app.Received.ShouldHaveSingleItem().Body).RootElement;
            body.GetProperty("type").GetString().ShouldBe("crates.created");
            (body.GetProperty("data").GetProperty("id").GetGuid(), body.GetProperty("data").GetProperty("name").GetString()).ShouldBe((id, "Oak"));
        }
        finally
        {
            await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.Remove("Crates"));
        }

        // gone with its set: the sets of the app's code are what they were, and a save sends nothing
        (await EventTypesAsync()).ShouldBe(compiled);
        app.Received.Clear();
        await AddCrateAsync("Pine");
        await app.SettleAsync();
        app.Received.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_save_on_the_type_a_set_had_before_is_an_event_of_the_set()
    {
        await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.AddOrReplace(new ODataEntityRegistration(typeof(Crate), "Crates", GadgetPermissions.View, [])));
        try
        {
            // the set gets another type while a request still saves rows of the one before
            await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.AddOrReplace(new ODataEntityRegistration(typeof(Barrel), "Crates", GadgetPermissions.View, [])));

            var events = await app.WithDbAsync(_setup.AdminUserId, _setup.TenantId, async db =>
            {
                // rolled back: only what the save wrote to the outbox is looked at
                await using var transaction = await db.Database.BeginTransactionAsync(Ct);
                var crate = new Crate { Name = "Elm", TenantId = _setup.TenantId };
                db.Add(crate);
                await db.SaveChangesAsync(Ct);
                var id = crate.Id.ToString();
                var written = await db.Set<OutboxMessage>().IgnoreQueryFilters().Where(m => m.Payload.Contains(id)).Select(m => m.Payload).ToListAsync(Ct);
                await transaction.RollbackAsync(Ct);
                return written;
            });

            var change = JsonSerializer.Deserialize<WebhookEntityChanged>(events.ShouldHaveSingleItem(), JsonSerializerOptions.Web)!;
            (change.EntityType, change.Action).ShouldBe(("Crates", WebhookNames.Created));
        }
        finally
        {
            await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.Remove("Crates"));
        }
    }

    [Fact]
    public async Task A_filter_on_a_property_the_set_lost_lets_nothing_through()
    {
        await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.AddOrReplace(new ODataEntityRegistration(typeof(Barrel), "Crates", GadgetPermissions.View, [])));
        try
        {
            // stored when the set was of crates, which have a name
            var filter = new WebhookRowFilter(
                QueryJson.Serialize(new QueryGroup { Children = [new QueryRule { Field = "Name", Operator = QueryOperator.Equal, Value = "Oak" }] }), WebhookFilterMode.NewStateMatches);
            using var actor = CurrentUserScope.Begin(new ImpersonatedUser(_setup.AdminUserId, _setup.TenantId));
            await using var scope = app.App.Services.CreateAsyncScope();
            var set = scope.ServiceProvider.GetRequiredService<ODataEntityRegistry>().Find("Crates")!;
            var change = new WebhookEntityChanged("Crates", Guid.CreateVersion7().ToString(), WebhookNames.Updated);

            (await WebhookEntityData.ReadAsync(scope.ServiceProvider, set, change, filter, DateTimeOffset.UtcNow, Ct)).ShouldBeNull();
            (await EntityQueryRules.UnreadableAsync(scope.ServiceProvider, set, ["Name"], Ct)).ShouldBeNull();
        }
        finally
        {
            await ODataRuntime.ApplyAsync(app.App.Services, sets => sets.Remove("Crates"));
        }
    }

    [Fact]
    public void A_type_of_an_emitted_assembly_is_not_a_library_type()
    {
        var module = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("DynamicEntities.S1"), AssemblyBuilderAccess.Run).DefineDynamicModule("m");
        var emitted = module.DefineType("Coworkee.Dynamic.Move", TypeAttributes.Public | TypeAttributes.Class).CreateType();

        WebhookEntities.IsLibrary(emitted).ShouldBeFalse();
        WebhookEntities.IsLibrary(typeof(Identity.Domain.User)).ShouldBeTrue();
        WebhookEntities.IsLibrary(typeof(Crate)).ShouldBeFalse();
    }

    private async Task<string[]> EventTypesAsync() =>
        [.. (await Admin.GetFromJsonAsync<WebhookEventTypeDto[]>("/api/v1/webhooks/event-types", Ct))!.Select(t => t.Name)];

    private Task<Guid> AddCrateAsync(string name) =>
        app.WithDbAsync(_setup.AdminUserId, _setup.TenantId, async db =>
        {
            var crate = new Crate { Name = name, TenantId = _setup.TenantId };
            db.Add(crate);
            await db.SaveChangesAsync(Ct);
            return crate.Id;
        });
}
