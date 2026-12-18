using System.Net.Http.Json;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Webhooks;
using Coworkee.OData;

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
