using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.Identity;
using Coworkee.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.OData.Tests.RuntimeSets;

/// <summary>What compiled sets rely on and a change of the sets at runtime must keep (plan part 1, task 2, step 1).</summary>
public sealed class RegistryRuntimeTests(ODataApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Adding_a_set_twice_at_startup_still_throws()
    {
        var services = new ServiceCollection();
        services.AddODataEntity<Gadget>("Gadgets");

        Should.Throw<InvalidOperationException>(() => services.AddODataEntity<Gadget>("Gadgets")).Message.ShouldContain("registered twice");
        // the same name for another type, and the same type under another name
        Should.Throw<InvalidOperationException>(() => services.AddODataEntity<Widget>("gadgets")).Message.ShouldContain("registered twice");
        Should.Throw<InvalidOperationException>(() => services.AddODataEntity<Gadget>("Others")).Message.ShouldContain("registered twice");
    }

    [Fact]
    public void The_models_of_all_routes_are_the_same_instances_while_nothing_changes()
    {
        var models = app.App.Services.GetRequiredService<ODataModels>();
        var routes = app.App.Services.GetRequiredService<ODataRoutes>();

        foreach (var profile in routes.Profiles)
        {
            models.Of(profile).ShouldBeSameAs(models.Of(profile), profile.Prefix);
        }

        routes.Find("rt/odata")!.LowerCamelCase.ShouldBeTrue();
        models.Of("rt/odata").ShouldBeSameAs(models.Of(routes.Find("rt/odata")!));
        models.Of("rt/odata").ShouldNotBeSameAs(models.Of(routes.Default));
        // what a service gets injected is the model of the default route
        app.App.Services.GetRequiredService<Microsoft.OData.Edm.IEdmModel>().ShouldBeSameAs(models.Of(routes.Default));
    }

    [Fact]
    public async Task Shared_hidden_properties_survive_a_rebuild()
    {
        var setup = await app.SetupAsync();
        await using var host = await app.StartAnotherAsync(new Dictionary<string, string>());
        var admin = host.GetTestClient().AsUser(setup.AdminUserId, setup.TenantId);
        await app.InDbAsync(setup.TenantId, async db =>
        {
            db.Add(new Box { Name = "Box", Note = "fragile", Code = "B1", TenantId = setup.TenantId });
            return await db.SaveChangesAsync(Ct);
        });
        (await admin.GetAsync("/odata/Boxes?$filter=Code eq 'B1'", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var before = host.Services.GetRequiredService<ODataModels>().Of((string?)null);

        await ODataRuntime.ApplyAsync(host.Services, registry =>
            registry.AddOrReplace(new ODataEntityRegistration(SpikeTypes.Emit("Extra", [("Number", typeof(string))]), "Extras", ODataApp.ViewGadgets, [])));

        host.Services.GetRequiredService<ODataModels>().Of((string?)null).ShouldNotBeSameAs(before);
        (await admin.GetStringAsync("/odata/$metadata", Ct)).ShouldContain("EntitySet Name=\"Extras\"");
        foreach (var query in new[] { "$filter=Code eq 'B1'", "$select=Code", "$expand=Stickers" })
        {
            (await admin.GetAsync($"/odata/Boxes?{query}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, query);
        }

        // the same base, another set: bags keep the member
        (await admin.GetAsync("/odata/Bags?$filter=Code eq 'B1'", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.GetFromJsonAsync<System.Text.Json.JsonElement>("/odata/Boxes", Ct)).GetProperty("value")[0].TryGetProperty("Code", out _).ShouldBeFalse();
    }
}
