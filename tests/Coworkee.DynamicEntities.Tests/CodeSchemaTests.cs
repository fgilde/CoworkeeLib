using System.Net;
using Coworkee.Application.Setup;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.DynamicEntities.Schemas;
using Coworkee.Identity.Setup;
using Microsoft.AspNetCore.Builder;
using static Coworkee.DynamicEntities.Tests.RecordApi;
using static Coworkee.DynamicEntities.Tests.SchemaApi;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>Schemas declared in code (<c>AddDynamicEntities(o => o.Schema(...))</c>): published by the seed, extended in the UI.</summary>
public sealed class CodeSchemaTests(DynamicApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    // the two demo schemas of the template: a customer, and moves that belong to one
    private static void Customer(DynamicSchemaBuilder s)
    {
        s.EntitySet("Customers").Title("en", "Customer").Title("de", "Kunde").Icon("person").DisplayTemplate("{{Name}}");
        s.Text("Name").Required().MaxLength(100).Searchable();
    }

    private static void MoveV1(DynamicSchemaBuilder s)
    {
        s.EntitySet("Moves").Title("en", "Move").DisplayTemplate("{{Number}} - {{Customer.Name}}").GroupingStyle(DynamicGroupingStyle.Tabs).PermissionMode(DynamicPermissionMode.Owner);
        s.Group("Main", ("en", "Main"), ("de", "Allgemein")).Group("Cargo");
        s.Text("Number").Required().Unique().InGroup("Main").FromDocuments("top right", formatHint: "M- and digits", aliases: ["Move no."]);
        s.Reference("Customer", "Customer").BelongsTo().Required().InGroup("Main");
        s.Choice("Status", "Open", "Done").Default("Open").Facet(FacetMode.Values).InGroup("Main");
        s.Number("Volume").Min(0).InGroup("Cargo").Title("de", "Volumen");
    }

    private static async Task<DynamicHost> HostAsync(DynamicApp app, SetupResultDto setup, params (string Key, Action<DynamicSchemaBuilder> Build)[] schemas) =>
        await DynamicHost.StartAsync(app, setup, configure: builder => builder.Services.AddDynamicEntities(o =>
        {
            foreach (var (key, build) in schemas)
            {
                o.Schema(key, build);
            }
        }));

    private static Task SeedAsync(DynamicHost host) => host.Services.RunSeedContributorAsync<CodeSchemaSync>(new SeedContext(null, false, false), Ct);

    [Fact]
    public async Task A_schema_declared_in_code_is_published_at_seed_time()
    {
        await using var host = await HostAsync(app, _setup, ("Customer", Customer), ("Move", MoveV1));
        await SeedAsync(host);

        var move = await host.SchemaAsync("Move");
        (move.Schema.Source, move.Schema.CurrentVersion, move.Schema.EntitySet, move.Schema.GroupingStyle).ShouldBe((DynamicSchemaSource.Code, 1, "Moves", DynamicGroupingStyle.Tabs));
        move.Schema.DisplayTemplate.ShouldBe("{{Number}} - {{Customer.Name}}");
        move.Schema.PermissionMode.ShouldBe(DynamicPermissionMode.Owner);
        var definition = move.Versions.Single().Definition;
        definition.Groups.Select(g => g.Name).ShouldBe(["Main", "Cargo"]);
        definition.Groups[0].Titles["de"].ShouldBe("Allgemein");
        var customer = definition.Properties.Single(p => p.Name == "Customer");
        (customer.Reference!.Target, customer.Reference.BelongsTo, customer.Required).ShouldBe(("Customer", true, RequiredMode.Block));
        definition.Properties.Single(p => p.Name == "Status").Choices!.Select(c => c.Value).ShouldBe(["Open", "Done"]);
        // read by the import from documents, with what tells the AI where and how
        var ai = definition.Properties.Single(p => p.Name == "Number").Ai.ShouldNotBeNull();
        (ai.FromDocuments, ai.Description, ai.FormatHint).ShouldBe((true, "top right", "M- and digits"));
        ai.Aliases.ShouldBe(["Move no."]);
        // ids are the same wherever the code runs: a hash of key and name
        customer.Id.ShouldBe(DynamicSchemaBuilder.PropertyId("Move", "Customer"));
        (await host.SchemaAsync("Customer")).Schema.Titles["de"].ShouldBe("Kunde");

        // the sets answer and take records, the display as declared
        var acme = await host.RecordAsync("Customers", ("Name", "Acme"));
        var created = await host.RecordAsync("Moves", ("Number", "M-1"), ("Customer", acme.Id));
        (created.Display, created.Values["Status"].GetString()).ShouldBe(("M-1 - Acme", "Open"));
        (await host.CountAsync("Moves")).ShouldBe(1);

        // a second run changes nothing
        await SeedAsync(host);
        (await host.SchemaAsync("Move")).Versions.Count.ShouldBe(1);

        // a seed of records after the sync, in the same run: the system actor holds the permissions of the sets just published
        await host.Services.RunSeedContributorAsync<DemoRecords>(new SeedContext(_setup.TenantId, true, true), Ct);
        (await host.CountAsync("Moves")).ShouldBe(2);
    }

    private sealed class DemoRecords(Api.IDynamicEntities dynamicEntities) : ISeedContributor
    {
        public async Task SeedAsync(SeedContext context, CancellationToken cancellationToken)
        {
            var customer = await dynamicEntities.Set("Customers").CreateAsync(new { Name = "Seeded" }, cancellationToken);
            await dynamicEntities.Set("Moves").CreateAsync(new { Number = "M-2", Customer = customer }, cancellationToken);
        }
    }

    [Fact]
    public async Task An_additive_code_change_publishes_a_new_version_and_a_breaking_one_fails_the_seed()
    {
        await using (var first = await HostAsync(app, _setup, ("Customer", Customer), ("Move", MoveV1)))
        {
            await SeedAsync(first);
        }

        await using (var second = await HostAsync(app, _setup, ("Customer", Customer), ("Move", s =>
        {
            MoveV1(s);
            s.Group("Dates");
            s.Date("Day").InGroup("Dates");
        })))
        {
            await SeedAsync(second);
            var move = await second.SchemaAsync("Move");
            move.Schema.CurrentVersion.ShouldBe(2);
            move.Versions[1].Definition.Properties.Select(p => p.Name).ShouldBe(["Number", "Customer", "Status", "Volume", "Day"]);
            await SeedAsync(second);
            (await second.SchemaAsync("Move")).Schema.CurrentVersion.ShouldBe(2);
        }

        // Volume left out of the code, or a text now: the seed stops and names the schema and the property
        await using (var removed = await HostAsync(app, _setup, ("Customer", Customer), ("Move", s =>
        {
            s.EntitySet("Moves").Group("Main").Group("Cargo").Group("Dates");
            s.Text("Number").Required().Unique().InGroup("Main");
            s.Reference("Customer", "Customer").BelongsTo().Required().InGroup("Main");
            s.Choice("Status", "Open", "Done").Default("Open").InGroup("Main");
            s.Date("Day").InGroup("Dates");
        })))
        {
            var failure = await Should.ThrowAsync<InvalidOperationException>(() => SeedAsync(removed));
            failure.ToString().ShouldContain("'Move'");
            failure.ToString().ShouldContain("'Volume'");
        }

        await using (var retyped = await HostAsync(app, _setup, ("Customer", Customer), ("Move", s =>
        {
            MoveV1(s);
            s.Group("Dates");
            s.Text("Day").InGroup("Dates");
        })))
        {
            var failure = await Should.ThrowAsync<InvalidOperationException>(() => SeedAsync(retyped));
            failure.ToString().ShouldContain("'Day'");
            (await retyped.SchemaAsync("Move")).Schema.CurrentVersion.ShouldBe(2);
        }
    }

    [Fact]
    public async Task The_ui_may_extend_a_code_schema_but_not_remove_declared_properties()
    {
        await using var host = await HostAsync(app, _setup, ("Customer", Customer), ("Move", MoveV1));
        await SeedAsync(host);
        var current = (await host.SchemaAsync("Move")).Versions.Single().Definition;

        // a property of its own beside those of the code: saved and published
        var note = new DynamicPropertyDefinition(Guid.NewGuid(), "Note", DynamicPropertyType.Text);
        (await host.DraftAsync("Move", current with { Properties = [.. current.Properties, note] })).EnsureSuccessStatusCode();
        (await host.PublishDraftAsync("Move")).EnsureSuccessStatusCode();
        current = (await host.SchemaAsync("Move")).Versions.Last().Definition;
        current.Properties.Select(p => p.Name).ShouldContain("Note");

        // one the code declares: neither removed nor retyped
        await RefusedAsync(await host.DraftAsync("Move", current with { Properties = [.. current.Properties.Where(p => p.Name != "Volume")] }),
            HttpStatusCode.BadRequest, CodeSchemaSync.DeclaredInCode);
        await RefusedAsync(await host.DraftAsync("Move", current with
        {
            Properties = [.. current.Properties.Select(p => p.Name == "Volume" ? p with { Type = DynamicPropertyType.Text } : p)],
        }), HttpStatusCode.BadRequest, CodeSchemaSync.DeclaredInCode);
        // the UI's own one may go again
        (await host.DraftAsync("Move", current with { Properties = [.. current.Properties.Where(p => p.Name != "Note")] })).EnsureSuccessStatusCode();

        // the code still syncs over what the UI added
        await SeedAsync(host);
        (await host.SchemaAsync("Move")).Versions.Last().Definition.Properties.Select(p => p.Name).ShouldContain("Note");
    }
}
