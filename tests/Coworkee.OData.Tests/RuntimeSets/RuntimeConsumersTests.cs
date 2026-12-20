using System.Net;
using System.Net.Http.Json;
using System.Xml.Linq;
using Coworkee.Application.GlobalSearch;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Search;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData.ClientEntities;
using Coworkee.OData.DataFilters;
using Coworkee.OData.GlobalSearch;
using Coworkee.OData.Transfer;
using Coworkee.OData.Transfer.Import;
using Coworkee.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.OData.Edm;

namespace Coworkee.OData.Tests.RuntimeSets;

/// <summary>
/// What lists the entity sets on its own follows a set added while the app runs (plan part 1, task 4): the AI data tools, export, the local copies,
/// the import wizard and the global search. The set is <c>Labels</c> over <see cref="BinLabel"/>, a mapped type no set of the app's code has. Every
/// test starts a host of its own, so the app of the other tests never gets the set.
/// </summary>
public sealed class RuntimeConsumersTests(ODataApp app)
{
    private static readonly Dictionary<string, string> None = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ODataEntityRegistration Labels => new(typeof(BinLabel), "Labels", ODataApp.ViewGadgets, []);

    [Fact]
    public async Task List_data_sets_names_a_runtime_set_and_survives_a_set_the_model_lacks()
    {
        var setup = await app.SetupAsync();
        await using var host = await app.StartAnotherAsync(None);
        await ODataRuntime.ApplyAsync(host.Services, sets => sets.AddOrReplace(Labels));
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(setup.AdminUserId, setup.TenantId));
        await using var scope = host.Services.CreateAsyncScope();

        var sets = (await scope.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(new ListDataSetsQuery(), Ct)).Value;

        var labels = sets.Single(s => s.Name == "Labels");
        labels.Fields.Keys.ShouldBe(["Id", "Text", "BinId", "TenantId", "CreatedAt", "CreatedBy", "ModifiedAt", "ModifiedBy"], ignoreOrder: true);
        labels.Indexed.ShouldContain("Id");
        sets.ShouldContain(s => s.Name == "Gadgets");

        // the sets changed between the read of the model and the read of the sets: one set is not in the model
        var ahead = host.Services.GetRequiredService<ODataEntityRegistry>().Detach();
        var extras = new ODataEntityRegistration(SpikeTypes.Emit("Extra", [("Number", typeof(string))]), "Extras", ODataApp.ViewGadgets, []);
        ahead.AddOrReplace(extras);
        var listed = await new QueryDataHandler(scope.ServiceProvider, ahead).HandleAsync(new ListDataSetsQuery(), Ct);

        listed.IsSuccess.ShouldBeTrue();
        listed.Value.Select(s => s.Name).ShouldBe(sets.Select(s => s.Name));
        // and no column of it is exported or copied
        DataExport.Columns(extras.EntityType, scope.ServiceProvider.GetRequiredService<IEdmModel>(), new HashSet<string>()).ShouldBeEmpty();
    }

    [Fact]
    public async Task What_lists_the_sets_survives_sets_that_changed_between_two_reads()
    {
        var setup = await app.SetupAsync();
        await using var host = await app.StartAnotherAsync(None);
        await ODataRuntime.ApplyAsync(host.Services, sets => sets.AddOrReplace(Labels));
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(setup.AdminUserId, setup.TenantId));
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var registry = host.Services.GetRequiredService<ODataEntityRegistry>();

        // one set more than the model has: the local copies offer the others, and it has no field a rule may name
        var ahead = registry.Detach();
        var extras = new ODataEntityRegistration(SpikeTypes.Emit("Extra", [("Number", typeof(string))]), "Extras", ODataApp.ViewGadgets, []);
        ahead.AddOrReplace(extras);
        var copies = host.Services.GetRequiredService<IOptionsMonitor<ClientEntityOptions>>().CurrentValue;
        copies.For<BinLabel>();
        copies.ForService(extras.EntityType, null);
        (await ClientEntityEndpoints.SetsAsync(services, ahead, Ct)).Select(s => s.EntitySet).ShouldBe(
            (await ClientEntityEndpoints.SetsAsync(services, registry, Ct)).Select(s => s.EntitySet));
        (await ClientEntityEndpoints.SetsAsync(services, ahead, Ct)).ShouldContain(s => s.EntitySet == "Labels");
        (await EntityQueryRules.FieldsAsync(services, extras, null, Ct)).ShouldBeEmpty();
        (await EntityQueryRules.FieldsAsync(services, registry.Find("Labels")!, null, Ct)).ShouldContain(f => f.Name == "Text");

        // one set less than the list of the data sets was read with: the transfer page leaves it out
        var behind = registry.Detach();
        behind.Remove("Labels");
        var import = new ImportService(services, services.GetRequiredService<CoworkeeDbContext>(), behind, services.GetRequiredService<ICurrentUser>(), [], TimeProvider.System);
        var listed = (await import.SetsAsync(Ct)).Select(s => s.EntitySet).ToList();
        listed.ShouldNotContain("Labels");
        listed.ShouldContain("Gadgets");
    }

    [Fact]
    public void A_type_keeps_the_registration_of_the_set_it_had_last()
    {
        var registry = new ODataEntityRegistry();
        registry.AddOrReplace(new ODataEntityRegistration(typeof(BinLabel), "Labels", null, []));
        registry.Remove("Labels");
        registry.AddOrReplace(new ODataEntityRegistration(typeof(BinLabel), "Tags", null, []));
        registry.Remove("Tags");
        // the name Labels goes to another type: a late save of a label is no save of that set
        registry.AddOrReplace(new ODataEntityRegistration(typeof(Bin), "Labels", null, []));

        registry.Find(typeof(BinLabel))!.EntitySet.ShouldBe("Tags");
        registry.Retired.Count(r => r.EntityType == typeof(BinLabel)).ShouldBe(1);
    }

    [Fact]
    public async Task An_export_of_a_type_the_model_lacks_is_a_refused_query()
    {
        var setup = await app.SetupAsync();
        await using var host = await app.StartAnotherAsync(None);
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(setup.AdminUserId, setup.TenantId));
        await using var scope = host.Services.CreateAsyncScope();

        // mapped, and no type of the model: what an export meets when its set went between the read of the set and of the model
        var refused = await Should.ThrowAsync<Microsoft.OData.ODataException>(() =>
            DataExport.WriteAsync<Coworkee.Infrastructure.Outbox.OutboxMessage>(scope.ServiceProvider, "Outbox", new Microsoft.AspNetCore.Http.QueryString("?format=csv"), null, null, Ct));
        refused.Message.ShouldContain("Outbox");
    }

    [Fact]
    public async Task The_export_and_the_client_entity_manifest_have_its_columns()
    {
        var setup = await app.SetupAsync();
        await SeedAsync(setup.TenantId);
        await using var host = await app.StartAnotherAsync(None);
        var admin = host.GetTestClient().AsUser(setup.AdminUserId, setup.TenantId);
        (await admin.GetAsync("/api/v1/data/Labels/export?format=csv", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        await ODataRuntime.ApplyAsync(host.Services, sets => sets.AddOrReplace(Labels));
        host.Services.GetRequiredService<IOptionsMonitor<ClientEntityOptions>>().CurrentValue.For<BinLabel>();

        // the row filter of the type applies: the secret label stays in
        var csv = await admin.GetStringAsync("/api/v1/data/Labels/export?format=csv&columns=Text&$orderby=Text", Ct);
        csv.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ShouldBe(["Text", "Fragile", "Heavy"]);
        var manifest = await admin.GetFromJsonAsync<ClientEntityManifest>("/api/v1/client-entities", Ct);
        manifest!.Sets.Single(s => s.EntitySet == "Labels").Fields!.ShouldBe(["Id", "Text", "BinId", "TenantId", "CreatedAt", "CreatedBy", "ModifiedAt", "ModifiedBy"], ignoreOrder: true);
        manifest.Sets.ShouldContain(s => s.EntitySet == "Gadgets");
        var changes = await admin.GetFromJsonAsync<ClientEntityChanges>("/api/v1/client-entities/Labels/changes", Ct);
        changes!.Count.ShouldBe(2);

        // without the permission of the set: neither
        var stranger = host.GetTestClient().AsUser(Guid.CreateVersion7(), setup.TenantId);
        (await stranger.GetAsync("/api/v1/data/Labels/export?format=csv", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await stranger.GetFromJsonAsync<ClientEntityManifest>("/api/v1/client-entities", Ct))!.Sets.ShouldNotContain(s => s.EntitySet == "Labels");

        await ODataRuntime.ApplyAsync(host.Services, sets => sets.Remove("Labels"));
        (await admin.GetAsync("/api/v1/data/Labels/export?format=csv", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await admin.GetFromJsonAsync<ClientEntityManifest>("/api/v1/client-entities", Ct))!.Sets.ShouldNotContain(s => s.EntitySet == "Labels");
    }

    [Fact]
    public async Task The_import_wizard_lists_a_runtime_import()
    {
        var setup = await app.SetupAsync();
        await using var host = await app.StartAnotherAsync(None);
        var admin = host.GetTestClient().AsUser(setup.AdminUserId, setup.TenantId);
        (await admin.GetFromJsonAsync<List<ImportTargetDto>>("/api/v1/data/imports", Ct))!.ShouldNotContain(t => t.EntitySet == "Labels");

        await ODataRuntime.ApplyAsync(host.Services, sets => sets.AddOrReplace(Labels, set => set.Import(new ODataImportRegistration("Labels", typeof(AddLabelCommand), row => row))));

        var target = (await admin.GetFromJsonAsync<List<ImportTargetDto>>("/api/v1/data/imports", Ct))!.Single(t => t.EntitySet == "Labels");
        target.Fields.Select(f => f.Name).ShouldBe(["Text"]);
        var listed = (await admin.GetFromJsonAsync<List<DataTransferSetDto>>("/api/v1/data/sets", Ct))!.Single(s => s.EntitySet == "Labels");
        listed.CanImport.ShouldBeTrue();
        listed.Fields.ShouldContain("Text");
        // a set of the app, not one of the library: the type of a schema is emitted into an assembly that is not named like the library's
        Transfer.Import.ImportService.IsLibrary(SpikeTypes.Emit("Extra", [("Number", typeof(string))])).ShouldBeFalse();
        Transfer.Import.ImportService.IsLibrary(typeof(Coworkee.Identity.Domain.User)).ShouldBeTrue();
        (await admin.GetFromJsonAsync<ImportTargetDto>("/api/v1/data/Labels/import", Ct))!.EntitySet.ShouldBe("Labels");

        await ODataRuntime.ApplyAsync(host.Services, sets => sets.Remove("Labels"));
        (await admin.GetFromJsonAsync<List<ImportTargetDto>>("/api/v1/data/imports", Ct))!.ShouldNotContain(t => t.EntitySet == "Labels");
        (await admin.GetFromJsonAsync<List<DataTransferSetDto>>("/api/v1/data/sets", Ct))!.ShouldNotContain(s => s.EntitySet == "Labels");
    }

    [Fact]
    public async Task A_provider_source_puts_a_runtime_set_into_the_global_search()
    {
        var setup = await app.SetupAsync();
        await SeedAsync(setup.TenantId);
        await using var host = await app.StartAnotherAsync(None);
        var admin = host.GetTestClient().AsUser(setup.AdminUserId, setup.TenantId);
        var source = host.Services.GetRequiredService<RuntimeSearch>();
        (await admin.GetFromJsonAsync<GlobalSearchResult>("/api/v1/search?types=labels&q=frag", Ct))!.Hits.ShouldBeEmpty();
        // a set without declared search fields has no provider
        await ODataRuntime.ApplyAsync(host.Services, sets => sets.AddOrReplace(Labels));
        Should.Throw<InvalidOperationException>(() => ODataGlobalSearch.Provider(host.Services, typeof(BinLabel), "Labels", "Label", "/labels")).Message.ShouldContain("field");

        await ODataRuntime.ApplyAsync(host.Services, sets => sets.AddOrReplace(Labels, set => set.Search(nameof(BinLabel.Text))));
        source.Providers = [ODataGlobalSearch.Provider(host.Services, typeof(BinLabel), "Labels", "Label", "/labels")];

        var result = (await admin.GetFromJsonAsync<GlobalSearchResult>("/api/v1/search?types=labels&q=frag", Ct))!;
        var hit = result.Hits.ShouldHaveSingleItem();
        (hit.Title, hit.Group, hit.Icon, hit.EntitySet).ShouldBe(("Fragile", "Labels", "Label", "Labels"));
        hit.Url!.ShouldStartWith("/labels?");
        result.Providers.ShouldBe([new GlobalSearchProviderStatus("labels", "Labels", GlobalSearchProviderState.Done, 1)]);
        // the row filter of the type applies, and the providers of the app's code are searched as before
        (await admin.GetFromJsonAsync<GlobalSearchResult>("/api/v1/search?types=labels&q=secret", Ct))!.Hits.ShouldBeEmpty();
        (await admin.GetFromJsonAsync<GlobalSearchResult>("/api/v1/search?q=frag", Ct))!.Providers.Select(p => p.Name).ShouldBe(["users", "roles", "groups", "gadgets", "crates", "trays", "countries", "parcels", "labels"], ignoreOrder: true);

        // without the permission of the set the provider is not the user's
        var stranger = host.GetTestClient().AsUser(Guid.CreateVersion7(), setup.TenantId);
        var none = (await stranger.GetFromJsonAsync<GlobalSearchResult>("/api/v1/search?types=labels&q=frag", Ct))!;
        (none.Hits.Count, none.Providers.Count).ShouldBe((0, 0));

        source.Providers = [];
        (await admin.GetFromJsonAsync<GlobalSearchResult>("/api/v1/search?types=labels&q=frag", Ct))!.Hits.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_provider_older_than_the_sets_finds_nothing_the_set_hides_now_and_nothing_once_the_set_is_gone()
    {
        var setup = await app.SetupAsync();
        await SeedAsync(setup.TenantId);
        await using var host = await app.StartAnotherAsync(None);
        var admin = host.GetTestClient().AsUser(setup.AdminUserId, setup.TenantId);
        await ODataRuntime.ApplyAsync(host.Services, sets => sets.AddOrReplace(Labels, set => set.Search(nameof(BinLabel.Text))));
        // built once and kept, as a source that missed a change of the sets would
        host.Services.GetRequiredService<RuntimeSearch>().Providers = [ODataGlobalSearch.Provider(host.Services, typeof(BinLabel), "Labels", "Label", "/labels")];
        (await FoundAsync(admin)).ShouldBe((1, 1));

        // the set hides the field the provider searches
        await ODataRuntime.ApplyAsync(host.Services, sets => sets.AddOrReplace(new ODataEntityRegistration(typeof(BinLabel), "Labels", ODataApp.ViewGadgets, [nameof(BinLabel.Text)])));
        (await FoundAsync(admin)).ShouldBe((0, 0));

        await ODataRuntime.ApplyAsync(host.Services, sets => sets.AddOrReplace(Labels));
        (await FoundAsync(admin)).ShouldBe((1, 1));

        // the set is gone: its type has no permission, organisation or row filter of a set any more
        await ODataRuntime.ApplyAsync(host.Services, sets => sets.Remove("Labels"));
        (await FoundAsync(admin)).ShouldBe((0, 0));
    }

    private static async Task<(int Hits, long? Total)> FoundAsync(HttpClient client)
    {
        var result = (await client.GetFromJsonAsync<GlobalSearchResult>("/api/v1/search?types=labels&q=frag&totals=true", Ct))!;
        return (result.Hits.Count, result.Providers.Single().Total);
    }

    [Fact]
    public async Task A_removed_set_whose_type_a_navigation_still_reaches_keeps_its_hidden_names_out_of_the_metadata()
    {
        var setup = await app.SetupAsync();
        await using var host = await app.StartAnotherAsync(None);
        var admin = host.GetTestClient().AsUser(setup.AdminUserId, setup.TenantId);
        (await BinPropertiesAsync(admin, "odata")).ShouldContain("Size");

        // the set of the bins hides Size, as a schema hides a property
        await ODataRuntime.ApplyAsync(host.Services, sets =>
        {
            sets.Remove("Bins");
            sets.AddOrReplace(new ODataEntityRegistration(typeof(Bin), "Bins", ODataApp.ViewBins, [nameof(Bin.Size)]));
        });
        (await BinPropertiesAsync(admin, "odata")).ShouldNotContain("Size");

        // the set goes, a shelf still leads to bins (Shelf.Featured): the type stays in the model (as a type without a set) without what its set hid
        await ODataRuntime.ApplyAsync(host.Services, sets => sets.Remove("Bins"));

        foreach (var route in new[] { "odata", "rt/odata", "alias/odata" })
        {
            var properties = await BinPropertiesAsync(admin, route);
            properties.ShouldContain(route == "rt/odata" ? "name" : "Name");
            properties.ShouldNotContain(p => string.Equals(p, "Size", StringComparison.OrdinalIgnoreCase));
            properties.ShouldNotContain("Capacity");
        }
    }

    private static async Task<List<string>> BinPropertiesAsync(HttpClient client, string route)
    {
        var metadata = XDocument.Parse(await client.GetStringAsync($"/{route}/$metadata", Ct));
        return [.. metadata.Descendants().Where(e => e.Name.LocalName is "EntityType" or "ComplexType" && (string?)e.Attribute("Name") == nameof(Bin))
            .Elements().Where(e => e.Name.LocalName is "Property" or "NavigationProperty").Select(e => (string)e.Attribute("Name")!)];
    }

    private Task<int> SeedAsync(Guid tenant) => app.InDbAsync(tenant, async db =>
    {
        db.Add(new Shelf
        {
            Name = "Top", TenantId = tenant,
            Bins =
            [
                new Bin
                {
                    Name = "Left", TenantId = tenant,
                    Labels = [new BinLabel { Text = "Fragile", TenantId = tenant }, new BinLabel { Text = "Heavy", TenantId = tenant }, new BinLabel { Text = "Secret", TenantId = tenant }],
                },
            ],
        });
        return await db.SaveChangesAsync(Ct);
    });
}

/// <summary>The command of the import a test gives the runtime set <c>Labels</c>; only its fields are listed, nothing is imported.</summary>
public sealed record AddLabelCommand(string Text) : ICommand<Coworkee.Core.Results.Result<Guid>>;

/// <summary>The global search providers a test names while the app runs.</summary>
public sealed class RuntimeSearch : IGlobalSearchProviderSource
{
    public IReadOnlyList<IGlobalSearchProvider> Providers { get; set; } = [];
}
