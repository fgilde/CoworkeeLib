using System.Linq.Expressions;
using System.Net;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.OData.Computed;
using Coworkee.OData.Transfer;
using Coworkee.Testing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.OData;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Microsoft.OData;
using Microsoft.OData.Edm;

namespace Coworkee.OData.Tests.RuntimeSets;

/// <summary>
/// The registry, the EDM models and the routes change while the app runs (plan part 1, task 2). Tests with a host start one of their own, so the app
/// of the other tests never gets a set of these; the sets here have no table (<see cref="RuntimeSetSpikeTests"/> reads rows of a runtime set).
/// </summary>
public sealed class RuntimeModelTests(ODataApp app)
{
    /// <summary>The host gets <see cref="ExtraLabel"/>, a computed property of the set <c>Extras</c>.</summary>
    public const string ComputedSetting = "Test:RuntimeComputed";

    private static readonly Dictionary<string, string> None = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ODataEntityRegistration Extras(params (string Name, Type Type)[] properties) =>
        new(SpikeTypes.Emit("Extra", properties.Length == 0 ? [("Number", typeof(string))] : properties), "Extras", ODataApp.ViewGadgets, []);

    [Fact]
    public async Task Replacing_a_set_bumps_the_version_and_keeps_readers_safe()
    {
        var registry = new ODataEntityRegistry();
        registry.Add(new ODataEntityRegistration(typeof(Gadget), "Gadgets", null, []));
        registry.Add(new ODataImportRegistration("Gadgets", typeof(AddGadgetCommand), row => row));
        ODataEntityRegistration[] moves = [new(typeof(Widget), "Moves", "p", []), new(typeof(Pump), "Moves", "p", [])];
        registry.AddOrReplace(moves[1]);
        var name = typeof(Widget).GetProperty(nameof(Widget.Name))!;
        var before = registry.Version;

        var readers = Enumerable.Range(0, 8).Select(reader => Task.Run(() =>
        {
            for (var i = 0; i < 10_000; i++)
            {
                var sets = 0;
                foreach (var entity in registry.Entities)
                {
                    sets++;
                    entity.EntitySet.ShouldBeOneOf("Gadgets", "Moves");
                }

                // never a list between two states: the set is there once, with one of its types
                sets.ShouldBe(2);
                registry.Find("Moves")!.EntityType.ShouldBeOneOf(typeof(Widget), typeof(Pump));
                registry.Find(typeof(Pump))!.EntitySet.ShouldBe("Moves");
                registry.Imports.Count.ShouldBe(1);
                registry.FindImport("Gadgets").ShouldNotBeNull();
                _ = registry.FacetBehavior(typeof(Widget), name);
                _ = registry.EntitySearchFields(typeof(Widget));
            }
        }, Ct)).ToArray();
        var writer = Task.Run(() =>
        {
            for (var i = 0; i < 200; i++)
            {
                registry.AddOrReplace(moves[i % 2], set => set.Facet("Name", f => f.View = FacetView.Buttons).Search("Name"));
            }
        }, Ct);
        await Task.WhenAll([.. readers, writer]);

        registry.Version.ShouldBe(before + 200);
        registry.Entities.Select(e => e.EntitySet).ShouldBe(["Gadgets", "Moves"]);
    }

    [Fact]
    public void A_replaced_type_keeps_its_registration_and_a_type_serves_one_set()
    {
        var registry = new ODataEntityRegistry();
        registry.Add(new ODataEntityRegistration(typeof(Gadget), "Gadgets", null, []));
        var first = new ODataEntityRegistration(typeof(Widget), "Moves", "Moves.View", []);
        var list = registry.Entities;

        registry.AddOrReplace(first);
        registry.AddOrReplace(new ODataEntityRegistration(typeof(Pump), "moves", "Moves.View", []));

        // the list a reader holds is the one it got
        list.Select(e => e.EntitySet).ShouldBe(["Gadgets"]);
        registry.Entities.Select(e => e.EntityType).ShouldBe([typeof(Gadget), typeof(Pump)]);
        // a request in flight on the type before keeps its permission
        registry.Find(typeof(Widget)).ShouldBe(first);
        registry.Find("Moves")!.EntityType.ShouldBe(typeof(Pump));
        Should.Throw<InvalidOperationException>(() => registry.AddOrReplace(new ODataEntityRegistration(typeof(Gadget), "Moves", null, []))).Message.ShouldContain("another entity set");
        Should.Throw<InvalidOperationException>(() => registry.AddOrReplace(new ODataEntityRegistration(typeof(Part), "Parts", null, []) { Key = "Nope" })).Message.ShouldContain("Nope");
        registry.Version.ShouldBe(2);

        registry.Remove("MOVES").ShouldBeTrue();
        registry.Remove("Moves").ShouldBeFalse();
        registry.Version.ShouldBe(3);
        registry.Find("Moves").ShouldBeNull();
        registry.Find(typeof(Pump))!.Permission.ShouldBe("Moves.View");
        // back with the type it had first: that registration is the set's again, not a retired one
        registry.AddOrReplace(first);
        registry.Entities.ShouldContain(first);
    }

    [Fact]
    public void A_runtime_set_takes_its_facets_search_fields_and_import()
    {
        var registry = new ODataEntityRegistry();
        var moves = new ODataEntityRegistration(typeof(Widget), "Moves", null, []);
        var import = new ODataImportRegistration("moves", typeof(WidgetRow), row => row);
        var active = typeof(Widget).GetProperty(nameof(Widget.Active))!;

        registry.AddOrReplace(moves, set => set.Facet("Active", f => f.View = FacetView.Buttons).Search("Name", "Color").Import(import));

        registry.FacetBehavior(typeof(Widget), active)!.View.ShouldBe(FacetView.Buttons);
        registry.SearchFields<Widget>().Select(f => ((MemberExpression)f.Body).Member.Name).ShouldBe(["Name", "Color"]);
        registry.FindImport("Moves").ShouldBe(import);
        registry.Imports.ShouldBe([import]);

        // names the type does not have, and what $search cannot read, are refused and change nothing
        Should.Throw<ArgumentException>(() => registry.AddOrReplace(moves, set => set.Facet("Nope", _ => { })));
        Should.Throw<ArgumentException>(() => registry.AddOrReplace(moves, set => set.Search("TenantId")));
        Should.Throw<ArgumentException>(() => registry.AddOrReplace(moves, set => set.Import(import with { EntitySet = "Others" })));
        registry.Version.ShouldBe(1);

        // the set is replaced as a whole
        registry.AddOrReplace(moves, set => set.Search("Color"));
        registry.FacetBehavior(typeof(Widget), active).ShouldBeNull();
        registry.SearchFields<Widget>().Select(f => ((MemberExpression)f.Body).Member.Name).ShouldBe(["Color"]);
        registry.Imports.ShouldBeEmpty();

        registry.AddOrReplace(moves, set => set.Import(import));
        registry.Remove("Moves").ShouldBeTrue();
        registry.Imports.ShouldBeEmpty();
    }

    [Fact]
    public void An_import_that_updates_by_guid_is_refused_for_a_runtime_set_keyed_otherwise()
    {
        var registry = new ODataEntityRegistry();
        var ranks = new ODataEntityRegistration(typeof(Rank), "Ranks", null, []) { Key = nameof(Rank.Number) };
        var updating = new ODataImportRegistration("Ranks", typeof(Rank), row => row, (_, row) => row);

        Should.Throw<InvalidOperationException>(() => registry.AddOrReplace(ranks, set => set.Import(updating))).Message.ShouldContain("updates rows by a Guid key");

        // refused before anything changed
        registry.Entities.ShouldBeEmpty();
        registry.Imports.ShouldBeEmpty();
        registry.Version.ShouldBe(0);

        // an import that only creates rows is fine, and so is the updating one for a set keyed by a Guid
        registry.AddOrReplace(ranks, set => set.Import(updating with { Update = null }));
        registry.AddOrReplace(new ODataEntityRegistration(typeof(Widget), "Widgets", null, []), set => set.Import(updating with { EntitySet = "Widgets" }));

        // the import of the startup, the set at runtime
        var early = new ODataEntityRegistry();
        early.Add(updating);
        Should.Throw<InvalidOperationException>(() => early.AddOrReplace(ranks, set => set.Import(updating))).Message.ShouldContain("updates rows by a Guid key");
        early.Entities.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_removed_set_answers_404_and_leaves_the_metadata()
    {
        var setup = await app.SetupAsync();
        await using var host = await app.StartAnotherAsync(None);
        var admin = host.GetTestClient().AsUser(setup.AdminUserId, setup.TenantId);
        var registry = host.Services.GetRequiredService<ODataEntityRegistry>();
        (await admin.GetAsync("/odata/Ranks", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.GetStringAsync("/odata/$metadata", Ct)).ShouldContain("EntitySet Name=\"Ranks\"");

        await ODataRuntime.ApplyAsync(host.Services, r => r.Remove("Ranks").ShouldBeTrue());

        (await admin.GetAsync("/odata/Ranks", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await admin.GetAsync("/rt/odata/Ranks", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        foreach (var route in new[] { "odata", "rt/odata", "alias/odata" })
        {
            var metadata = await admin.GetStringAsync($"/{route}/$metadata", Ct);
            metadata.ShouldNotContain("Ranks");
            metadata.ShouldContain("EntitySet Name=\"Gadgets\"");
        }

        (await admin.GetAsync("/odata/Gadgets", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        registry.Find("Ranks").ShouldBeNull();
        // a request that was routed to the set before it went keeps the set's permission
        registry.Find(typeof(Rank))!.Permission.ShouldBe(ODataApp.ViewGadgets);
        // the app of the other tests is another registry
        app.App.Services.GetRequiredService<ODataEntityRegistry>().Find("Ranks").ShouldNotBeNull();
    }

    [Fact]
    public async Task A_computed_property_of_a_runtime_set_is_collected_again()
    {
        var setup = await app.SetupAsync();
        await using var host = await app.StartAnotherAsync(new Dictionary<string, string> { [ComputedSetting] = "true" });
        var admin = host.GetTestClient().AsUser(setup.AdminUserId, setup.TenantId);
        var computed = host.Services.GetRequiredService<ODataComputedProperties>();
        var compiled = computed.All.Count;
        (await admin.GetStringAsync("/odata/$metadata", Ct)).ShouldNotContain("Property Name=\"ExtraLabel\"");
        var extras = Extras();

        await ODataRuntime.ApplyAsync(host.Services, r => r.AddOrReplace(extras));

        computed.All.Count.ShouldBe(compiled + 1);
        computed.Of(extras.EntityType).ShouldHaveSingleItem().Name.ShouldBe("ExtraLabel");
        (await admin.GetStringAsync("/odata/$metadata", Ct)).ShouldContain("Property Name=\"ExtraLabel\"");
        // on a route with lower camel case names too
        (await admin.GetStringAsync("/rt/odata/$metadata", Ct)).ShouldContain("Property Name=\"extraLabel\"");
        // the computed properties of the compiled sets are still there
        (await admin.GetStringAsync("/odata/$metadata", Ct)).ShouldContain("Property Name=\"Size\"");

        // and it goes with its set
        await ODataRuntime.ApplyAsync(host.Services, r => r.Remove("Extras"));
        computed.All.Count.ShouldBe(compiled);
        (await admin.GetStringAsync("/odata/$metadata", Ct)).ShouldNotContain("Property Name=\"ExtraLabel\"");
    }

    [Fact]
    public async Task Several_changes_are_one_refresh_and_every_reader_of_the_model_follows()
    {
        var setup = await app.SetupAsync();
        await using var host = await app.StartAnotherAsync(None);
        var admin = host.GetTestClient().AsUser(setup.AdminUserId, setup.TenantId);
        var registry = host.Services.GetRequiredService<ODataEntityRegistry>();
        _ = await admin.GetStringAsync("/odata/$metadata", Ct);
        var before = host.Services.GetRequiredService<IEdmModel>();
        var version = registry.Version;
        var signals = 0;
        using var listening = ChangeToken.OnChange(registry.ChangeToken, () => Interlocked.Increment(ref signals));

        await ODataRuntime.ApplyAsync(host.Services, r =>
        {
            r.AddOrReplace(Extras());
            r.AddOrReplace(new ODataEntityRegistration(SpikeTypes.Emit("Other", [("Number", typeof(string))]), "Others", ODataApp.ViewGadgets, []));
            r.Remove("Ranks");
        });

        registry.Version.ShouldBe(version + 3);
        signals.ShouldBe(1);
        var metadata = await admin.GetStringAsync("/odata/$metadata", Ct);
        metadata.ShouldContain("EntitySet Name=\"Extras\"");
        metadata.ShouldContain("EntitySet Name=\"Others\"");
        metadata.ShouldNotContain("Ranks");
        // one model per version for everyone: the route, what a scoped service gets, what a singleton asks for
        var model = host.Services.GetRequiredService<IEdmModel>();
        model.ShouldNotBeSameAs(before);
        model.EntityContainer.FindEntitySet("Extras").ShouldNotBeNull();
        host.Services.GetRequiredService<Func<IEdmModel>>()().ShouldBeSameAs(model);
        host.Services.GetRequiredService<IOptions<ODataOptions>>().Value.RouteComponents[CoworkeeODataModule.RoutePrefix].EdmModel.ShouldBeSameAs(model);
        host.Services.GetRequiredService<IOptions<ODataOptions>>().Value.RouteComponents["rt/odata"].EdmModel.ShouldBeSameAs(host.Services.GetRequiredService<ODataModels>().Of("rt/odata"));

        // a change that changes nothing builds nothing
        await ODataRuntime.ApplyAsync(host.Services, r => r.Remove("Ranks").ShouldBeFalse());
        signals.ShouldBe(1);
        host.Services.GetRequiredService<IEdmModel>().ShouldBeSameAs(model);
    }

    [Fact]
    public async Task A_change_the_model_refuses_changes_nothing()
    {
        var setup = await app.SetupAsync();
        await using var host = await app.StartAnotherAsync(None);
        var admin = host.GetTestClient().AsUser(setup.AdminUserId, setup.TenantId);
        var registry = host.Services.GetRequiredService<ODataEntityRegistry>();
        var sets = registry.Entities;
        var signals = 0;
        using var listening = ChangeToken.OnChange(registry.ChangeToken, () => Interlocked.Increment(ref signals));

        // the registry takes it, the model does not: a hidden property the type does not have
        await Should.ThrowAsync<Exception>(() => ODataRuntime.ApplyAsync(host.Services, r =>
        {
            r.AddOrReplace(Extras());
            r.AddOrReplace(new ODataEntityRegistration(SpikeTypes.Emit("Broken", [("Number", typeof(string))]), "Brokens", null, ["Nope"]));
        }));
        // and a change that throws itself
        await Should.ThrowAsync<InvalidOperationException>(() => ODataRuntime.ApplyAsync(host.Services, r =>
        {
            r.AddOrReplace(Extras());
            throw new InvalidOperationException("no");
        }));

        registry.Entities.ShouldBe(sets);
        registry.Find("Extras").ShouldBeNull();
        signals.ShouldBe(0);
        (await admin.GetAsync("/odata/Gadgets", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.GetStringAsync("/odata/$metadata", Ct)).ShouldNotContain("EntitySet Name=\"Extras\"");
        host.Services.GetRequiredService<IEdmModel>().EntityContainer.FindEntitySet("Brokens").ShouldBeNull();

        // the next change works
        await ODataRuntime.ApplyAsync(host.Services, r => r.AddOrReplace(Extras()));
        (await admin.GetStringAsync("/odata/$metadata", Ct)).ShouldContain("EntitySet Name=\"Extras\"");
        signals.ShouldBe(1);
    }

    [Fact]
    public async Task A_rebuild_does_not_repeat_the_warning_of_a_shared_hidden_property()
    {
        await app.SetupAsync();
        await using var host = await app.StartAnotherAsync(None);
        _ = host.Services.GetRequiredService<IEdmModel>();
        int Warned() => app.Logs.Warnings.Count(w => w.Contains("Hide cannot remove it", StringComparison.Ordinal));
        var warned = Warned();
        warned.ShouldBeGreaterThan(0);

        await ODataRuntime.ApplyAsync(host.Services, r => r.AddOrReplace(Extras()));
        await ODataRuntime.ApplyAsync(host.Services, r => r.Remove("Extras"));

        Warned().ShouldBe(warned);
        host.Services.GetRequiredService<ODataEntityRegistry>().Find("Boxes")!.SharedHidden.ShouldContain("Code");
    }

    [Fact]
    public async Task The_guard_reads_a_filter_with_the_model_it_is_given()
    {
        await app.SetupAsync();
        await using var host = await app.StartAnotherAsync(None);
        var one = Extras();
        await ODataRuntime.ApplyAsync(host.Services, r => r.AddOrReplace(one));
        var old = host.Services.GetRequiredService<IEdmModel>();
        var two = Extras(("Number", typeof(string)), ("Reference", typeof(string)));
        await ODataRuntime.ApplyAsync(host.Services, r => r.AddOrReplace(two));
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var denied = new Dictionary<string, IReadOnlySet<string>> { [two.EntityType.FullName!] = new HashSet<string> { "Number" } };

        // a request routed before the second publish holds the model without Reference: its facet filters are read with that model
        ODataQueryGuard.Denies(services, one.EntityType, "Number eq 'x'", denied, null, old).ShouldBeTrue();
        ODataQueryGuard.Denies(services, one.EntityType, "Id ne null", denied, null, old).ShouldBeFalse();
        Should.Throw<ODataException>(() => ODataQueryGuard.Denies(services, one.EntityType, "Reference eq 'x'", denied, null, old));
        // without a model: the route's current one
        ODataQueryGuard.Denies(services, two.EntityType, "Reference eq 'x'", denied).ShouldBeFalse();
        ODataQueryGuard.Denies(services, two.EntityType, "Number eq 'x'", denied).ShouldBeTrue();
    }

    [Fact]
    public async Task The_child_filter_is_a_call_for_types_found_at_runtime()
    {
        var setup = await app.SetupAsync();
        await app.InDbAsync(setup.TenantId, async db =>
        {
            var open = new Widget { Name = "Vise", Color = "Red", TenantId = setup.TenantId };
            var secret = new Widget { Name = "Safe", Color = "Secret", TenantId = setup.TenantId };
            db.AddRange(
                new Pump { Name = "Of the vise", Maker = open, TenantId = setup.TenantId },
                new Pump { Name = "Of the safe", Maker = secret, TenantId = setup.TenantId },
                new Pump { Name = "Of nobody", TenantId = setup.TenantId });
            return await db.SaveChangesAsync(Ct);
        });
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, setup.TenantId));
        await using var scope = app.App.Services.CreateAsyncScope();
        var pumps = scope.ServiceProvider.GetRequiredService<GadgetDbContext>().Set<Pump>();

        // pumps have no child filter of their own: the call narrows them to the makers the widgets' row filter shows
        var visible = await ODataChildFilters.ApplyAsync<Pump, Widget>(scope.ServiceProvider, pumps, p => p.Maker, Ct);

        (await visible.Select(p => p.Name).ToListAsync(Ct)).ShouldBe(["Of the vise"]);
    }

    /// <summary>
    /// What a refresh costs with many sets: 300 sets added in one change, then one more set (the spike left it open: a refresh grows with sets times
    /// routes). Writes what it measured to a file in the temp folder; run it with COWORKEE_SPIKE_S9=1.
    /// </summary>
    [Fact]
    public async Task A_refresh_with_three_hundred_sets()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("COWORKEE_SPIKE_S9") == "1", "Measures the time of a refresh with 300 runtime sets; set COWORKEE_SPIKE_S9=1 to run it.");
        var setup = await app.SetupAsync();
        await using var host = await app.StartAnotherAsync(None);
        var admin = host.GetTestClient().AsUser(setup.AdminUserId, setup.TenantId);
        _ = await admin.GetStringAsync("/odata/$metadata", Ct);
        var registry = host.Services.GetRequiredService<ODataEntityRegistry>();
        var compiled = registry.Entities.Count;
        var many = Enumerable.Range(0, 300)
            .Select(i => new ODataEntityRegistration(SpikeTypes.Emit("Many" + i, [("Number", typeof(string)), ("Volume", typeof(decimal?))]), "Many" + i, ODataApp.ViewGadgets, [])).ToList();

        var watch = System.Diagnostics.Stopwatch.StartNew();
        await ODataRuntime.ApplyAsync(host.Services, r => many.ForEach(m => r.AddOrReplace(m)));
        var all = watch.Elapsed;
        watch.Restart();
        await ODataRuntime.ApplyAsync(host.Services, r => r.AddOrReplace(Extras()));
        var one = watch.Elapsed;
        watch.Restart();
        (await admin.GetAsync("/odata/Gadgets", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var request = watch.Elapsed;

        var routes = host.Services.GetRequiredService<ODataRoutes>().Profiles.Count;
        var file = Path.Combine(Path.GetTempPath(), $"coworkee-refresh-300-{app.Provider}.txt");
        await File.WriteAllLinesAsync(file,
        [
            $"provider {app.Provider}, {routes} routes, {compiled} compiled sets",
            $"300 sets in one change, one refresh: {all.TotalMilliseconds:F0} ms",
            $"one more set with {registry.Entities.Count} sets: {one.TotalMilliseconds:F0} ms",
            $"first request after: {request.TotalMilliseconds:F0} ms",
        ], Ct);
        registry.Entities.Count.ShouldBe(compiled + 301);
        (await admin.GetStringAsync("/odata/$metadata", Ct)).ShouldContain("EntitySet Name=\"Many299\"");
    }
}

/// <summary>A computed property of the set <c>Extras</c>, which exists only once a test added it: collected again when the sets change.</summary>
internal sealed class ExtraLabel : IODataComputedPropertySource
{
    public IEnumerable<ODataComputedProperty> Properties(ODataEntityRegistry registry) =>
        registry.Find("Extras") is { } set ? [new(set.EntityType, "ExtraLabel", typeof(string), row => Expression.Property(row, "Number"))] : [];
}
