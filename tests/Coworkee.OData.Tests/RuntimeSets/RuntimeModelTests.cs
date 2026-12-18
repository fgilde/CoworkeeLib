using System.Linq.Expressions;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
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

    /// <summary>The host gets <see cref="RoutedGate"/> and <see cref="ModelBuildGate"/>: a test runs something inside a routed request, or inside the build of a model.</summary>
    public const string GateSetting = "Test:RuntimeGate";

    private static readonly Dictionary<string, string> None = [];
    private static readonly Dictionary<string, string> Gated = new() { [GateSetting] = "true" };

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

        var reading = 0;
        var done = 0;
        var seen = new System.Collections.Concurrent.ConcurrentDictionary<Type, byte>();
        var readers = Enumerable.Range(0, 8).Select(reader => Task.Run(() =>
        {
            Interlocked.Increment(ref reading);
            // until the writer is through, and 10 000 times at least
            for (var i = 0; i < 10_000 || Volatile.Read(ref done) == 0; i++)
            {
                var sets = 0;
                foreach (var entity in registry.Entities)
                {
                    sets++;
                    entity.EntitySet.ShouldBeOneOf("Gadgets", "Moves");
                }

                // never a list between two states: the set is there once, with one of its types
                sets.ShouldBe(2);
                var type = registry.Find("Moves")!.EntityType;
                type.ShouldBeOneOf(typeof(Widget), typeof(Pump));
                seen[type] = 0;
                registry.Find(typeof(Pump))!.EntitySet.ShouldBe("Moves");
                registry.Imports.Count.ShouldBe(1);
                registry.FindImport("Gadgets").ShouldNotBeNull();
                _ = registry.FacetBehavior(typeof(Widget), name);
                _ = registry.EntitySearchFields(typeof(Widget));
            }
        }, Ct)).ToArray();
        var writer = Task.Run(() =>
        {
            // with every reader running, and spread over their reads
            SpinWait.SpinUntil(() => Volatile.Read(ref reading) == 8);
            for (var i = 0; i < 200; i++)
            {
                registry.AddOrReplace(moves[i % 2], set => set.Facet("Name", f => f.View = FacetView.Buttons).Search("Name"));
                Thread.Sleep(1);
            }

            Volatile.Write(ref done, 1);
        }, Ct);
        await Task.WhenAll([.. readers, writer]);

        registry.Version.ShouldBe(before + 200);
        // the readers read while the set changed: they saw both of its types
        seen.Keys.ShouldBe([typeof(Widget), typeof(Pump)], ignoreOrder: true);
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
    public void A_set_of_the_apps_code_keeps_its_type_and_what_the_startup_configured()
    {
        var services = new ServiceCollection();
        services.AddODataEntity<Widget>("Widgets", "Widgets.View", o => o.SearchFields(w => w.Name));
        services.ConfigureFacet<Widget>(w => w.Active, f => f.View = FacetView.Buttons);
        services.AddODataImport<AddGadgetCommand>("Widgets");
        var registry = services.Registry();
        var active = typeof(Widget).GetProperty(nameof(Widget.Active))!;

        // another type under the name of a compiled set would lose all of that without a word
        Should.Throw<InvalidOperationException>(() => registry.AddOrReplace(new ODataEntityRegistration(typeof(Pump), "widgets", null, []))).Message.ShouldContain("set of the app's code");
        registry.Version.ShouldBe(0);

        // the same type with other rules: the configuration stays
        registry.AddOrReplace(new ODataEntityRegistration(typeof(Widget), "Widgets", "Widgets.Other", [nameof(Widget.Color)]));
        registry.Find("Widgets")!.Permission.ShouldBe("Widgets.Other");
        registry.FacetBehavior(typeof(Widget), active)!.View.ShouldBe(FacetView.Buttons);
        registry.SearchFields<Widget>().Select(f => ((MemberExpression)f.Body).Member.Name).ShouldBe(["Name"]);
        registry.FindImport("Widgets")!.RowType.ShouldBe(typeof(AddGadgetCommand));

        // and what the call configures is added to it or replaces single entries
        var import = new ODataImportRegistration("Widgets", typeof(WidgetRow), row => row);
        registry.AddOrReplace(registry.Find("Widgets")!, set => set.Facet("Kind", f => f.View = FacetView.Buttons).Search("Color").Import(import));
        registry.FacetBehavior(typeof(Widget), active)!.View.ShouldBe(FacetView.Buttons);
        registry.FacetBehavior(typeof(Widget), typeof(Widget).GetProperty(nameof(Widget.Kind))!)!.View.ShouldBe(FacetView.Buttons);
        registry.SearchFields<Widget>().Select(f => ((MemberExpression)f.Body).Member.Name).ShouldBe(["Color"]);
        registry.Imports.ShouldBe([import]);

        // removed, the name is free for any type
        registry.Remove("Widgets").ShouldBeTrue();
        registry.AddOrReplace(new ODataEntityRegistration(typeof(Pump), "Widgets", null, []));
        registry.Find("Widgets")!.EntityType.ShouldBe(typeof(Pump));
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

        // the set gets another type: the property is the new type's, and the type before keeps its own (a request in flight is checked for its permission)
        var next = Extras(("Number", typeof(string)), ("Reference", typeof(string)));
        await ODataRuntime.ApplyAsync(host.Services, r => r.AddOrReplace(next));
        computed.All.Count.ShouldBe(compiled + 1);
        computed.Of(next.EntityType).ShouldHaveSingleItem().Name.ShouldBe("ExtraLabel");
        computed.Of(extras.EntityType).ShouldHaveSingleItem().Name.ShouldBe("ExtraLabel");

        // and it goes with its set
        await ODataRuntime.ApplyAsync(host.Services, r => r.Remove("Extras"));
        computed.All.Count.ShouldBe(compiled);
        computed.Of(next.EntityType).ShouldHaveSingleItem();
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

            // made on a copy: the app sees none of it before the models of all of it are built
            r.ShouldNotBeSameAs(registry);
            r.Find("Extras").ShouldNotBeNull();
            registry.Version.ShouldBe(version);
            registry.Find("Extras").ShouldBeNull();
            registry.Find("Ranks").ShouldNotBeNull();
            host.Services.GetRequiredService<IEdmModel>().ShouldBeSameAs(before);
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
        var version = registry.Version;
        var model = host.Services.GetRequiredService<IEdmModel>();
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

        // nothing happened: the same list, the same version, the same models
        registry.Entities.ShouldBeSameAs(sets);
        registry.Version.ShouldBe(version);
        host.Services.GetRequiredService<IEdmModel>().ShouldBeSameAs(model);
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

    [Fact]
    public async Task A_change_of_the_registry_outside_apply_is_refused_once_the_app_serves_its_sets()
    {
        var setup = await app.SetupAsync();
        await using var host = await app.StartAnotherAsync(None);
        var admin = host.GetTestClient().AsUser(setup.AdminUserId, setup.TenantId);
        var registry = host.Services.GetRequiredService<ODataEntityRegistry>();
        _ = await admin.GetStringAsync("/odata/$metadata", Ct);
        var version = registry.Version;

        // a set that would not build its model (it hides a property the type does not have): on the app's registry it would fail every request
        var broken = new ODataEntityRegistration(SpikeTypes.Emit("Broken", [("Number", typeof(string))]), "Brokens", null, ["Nope"]);
        Should.Throw<InvalidOperationException>(() => registry.AddOrReplace(broken)).Message.ShouldContain("inside ODataRuntime.ApplyAsync");
        Should.Throw<InvalidOperationException>(() => registry.AddOrReplace(Extras())).Message.ShouldContain("inside ODataRuntime.ApplyAsync");
        Should.Throw<InvalidOperationException>(() => registry.Remove("Gadgets")).Message.ShouldContain("inside ODataRuntime.ApplyAsync");
        Should.Throw<InvalidOperationException>(() => registry.Remove("No such set")).Message.ShouldContain("inside ODataRuntime.ApplyAsync");

        registry.Version.ShouldBe(version);
        registry.Find("Extras").ShouldBeNull();
        registry.Find("Gadgets").ShouldNotBeNull();
        (await admin.GetAsync("/odata/Gadgets", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // the registry ApplyAsync hands out takes them
        await ODataRuntime.ApplyAsync(host.Services, r => r.AddOrReplace(Extras()));
        (await admin.GetStringAsync("/odata/$metadata", Ct)).ShouldContain("EntitySet Name=\"Extras\"");
        host.Services.GetRequiredService<IOptions<ODataOptions>>().Value.RouteComponents[CoworkeeODataModule.RoutePrefix].EdmModel.ShouldBeSameAs(host.Services.GetRequiredService<IEdmModel>());

        // also before any model was asked for: the first ApplyAsync is where the app starts to serve
        await using var early = await app.StartAnotherAsync(None);
        var other = early.Services.GetRequiredService<ODataEntityRegistry>();
        await ODataRuntime.ApplyAsync(early.Services, _ => { });
        Should.Throw<InvalidOperationException>(() => other.Remove("Gadgets")).Message.ShouldContain("inside ODataRuntime.ApplyAsync");
    }

    [Fact]
    public async Task A_listener_that_throws_leaves_a_refresh_the_next_apply_makes_up_for()
    {
        var setup = await app.SetupAsync();
        await using var host = await app.StartAnotherAsync(None);
        var admin = host.GetTestClient().AsUser(setup.AdminUserId, setup.TenantId);
        var registry = host.Services.GetRequiredService<ODataEntityRegistry>();
        _ = await admin.GetStringAsync("/odata/$metadata", Ct);
        var signals = 0;
        var fail = true;
        using var listening = ChangeToken.OnChange(registry.ChangeToken, () =>
        {
            Interlocked.Increment(ref signals);
            if (fail)
            {
                throw new InvalidOperationException("a listener fails");
            }
        });

        await Should.ThrowAsync<AggregateException>(() => ODataRuntime.ApplyAsync(host.Services, r => r.AddOrReplace(Extras())));

        // the sets are changed (the doc says so); the call after, which changes nothing, tells the listeners again
        registry.Find("Extras").ShouldNotBeNull();
        signals.ShouldBe(1);
        fail = false;
        await ODataRuntime.ApplyAsync(host.Services, _ => { });
        signals.ShouldBe(2);
        (await admin.GetStringAsync("/odata/$metadata", Ct)).ShouldContain("EntitySet Name=\"Extras\"");
        // and then there is nothing left to make up for
        await ODataRuntime.ApplyAsync(host.Services, _ => { });
        signals.ShouldBe(2);
    }

    [Fact]
    public async Task A_model_is_built_from_one_state_of_the_sets()
    {
        var setup = await app.SetupAsync();
        ODataEntityRegistry? live = null;
        Task? applied = null;
        var adopted = false;
        // while the first model of the host is built (it asks EF for each entity type), another thread adds a set, as an app does: through
        // ApplyAsync. The build goes on once the registry has the set.
        ModelBuildGate.During = services =>
        {
            live = services.GetRequiredService<ODataEntityRegistry>();
            // with a hidden property: the build looks those up in the model, which does not have this set's type
            applied = Task.Run(() => ODataRuntime.ApplyAsync(services, r => r.AddOrReplace(Extras() with { HiddenProperties = ["Number"] })), Ct);
            adopted = SpinWait.SpinUntil(() => live.Find("Extras") is not null || applied.IsCompleted, TimeSpan.FromSeconds(30));
        };
        try
        {
            await using var host = await app.StartAnotherAsync(new Dictionary<string, string>(Gated) { ["Coworkee:OData:ModelFromEntityFramework"] = "true" });
            var admin = host.GetTestClient().AsUser(setup.AdminUserId, setup.TenantId);

            // the model that was being built got the sets it started with, whole: its build did not throw, and what it found holds
            var metadata = await admin.GetStringAsync("/odata/$metadata", Ct);
            live.ShouldBeSameAs(host.Services.GetRequiredService<ODataEntityRegistry>());
            adopted.ShouldBeTrue("the set was to be in the registry while the first model was still being built");
            metadata.ShouldContain("EntitySet Name=\"Gadgets\"");
            (await admin.GetAsync("/odata/Boxes?$filter=Code eq 'B1'", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

            // and the set added meanwhile is served once its apply is through
            await applied!;
            (await admin.GetStringAsync("/odata/$metadata", Ct)).ShouldContain("EntitySet Name=\"Extras\"");
            (await admin.GetAsync("/odata/Boxes?$filter=Code eq 'B1'", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
        finally
        {
            ModelBuildGate.During = null;
        }
    }

    [Fact]
    public async Task A_request_routed_before_its_set_was_removed_keeps_the_rules_of_the_set()
    {
        var setup = await app.SetupAsync();
        await app.InDbAsync(setup.TenantId, async db =>
        {
            db.Add(new Gadget { Name = "Drill", Category = "Tools", Price = 99, TenantId = setup.TenantId });
            return await db.SaveChangesAsync(Ct);
        });
        var viewer = await UserWithAsync(setup, ODataApp.ViewGadgets);
        await using var host = await app.StartAnotherAsync(Gated);
        var client = host.GetTestClient().AsUser(viewer, setup.TenantId);
        (await client.GetFromJsonAsync<JsonElement>("/odata/Gadgets", Ct)).GetProperty("value")[0].TryGetProperty("Category", out _).ShouldBeFalse();

        // routed to the set, then the set goes: the request reads the type its set had
        RoutedGate.During = () => ODataRuntime.ApplyAsync(host.Services, r => r.Remove("Gadgets").ShouldBeTrue());
        using var response = await client.GetAsync("/odata/Gadgets", Ct);

        RoutedGate.During.ShouldBeNull();
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var row = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("value")[0];
        row.GetProperty("Name").GetString().ShouldBe("Drill");
        // Gadgets.Category is HideUnless(Gadgets.Categories), which the viewer does not hold
        row.TryGetProperty("Category", out _).ShouldBeFalse();
        (await client.GetAsync("/odata/Gadgets", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // the same for a query on the property, routed before the set went (another host: the set is there again)
        await using var second = await app.StartAnotherAsync(Gated);
        RoutedGate.During = () => ODataRuntime.ApplyAsync(second.Services, r => r.Remove("Gadgets"));
        (await second.GetTestClient().AsUser(viewer, setup.TenantId).GetAsync("/odata/Gadgets?$filter=Category eq 'Tools'", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        // a type no set has any more keeps its rules for whatever still reaches it: what its set protected, and what it hid (the models built
        // since do not take SerialCode out of a type without a set)
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(viewer, setup.TenantId));
        await using var scope = second.Services.CreateAsyncScope();
        var denied = (await ODataEntityAccess.DeniedByTypeAsync(scope.ServiceProvider, Ct))[typeof(Gadget).FullName!];
        denied.ShouldContain("Category");
        denied.ShouldContain("SerialCode");
    }

    [Fact]
    public async Task A_search_routed_before_its_set_was_removed_does_not_look_in_what_the_user_may_not_read()
    {
        var setup = await app.SetupAsync();
        await app.InDbAsync(setup.TenantId, async db =>
        {
            db.Add(new Gadget { Name = "Drill", Category = "Tools", SerialCode = "SN-77", Price = 99, TenantId = setup.TenantId });
            return await db.SaveChangesAsync(Ct);
        });
        var viewer = await UserWithAsync(setup, ODataApp.ViewGadgets);
        await using var host = await app.StartAnotherAsync(Gated);
        var client = host.GetTestClient().AsUser(viewer, setup.TenantId);
        (await client.GetFromJsonAsync<JsonElement>("/odata/Gadgets?$search=Drill", Ct)).GetProperty("value").GetArrayLength().ShouldBe(1);
        // Category is HideUnless(Gadgets.Categories), which the viewer does not hold: no search finds the row by it
        (await client.GetFromJsonAsync<JsonElement>("/odata/Gadgets?$search=Tools", Ct)).GetProperty("value").GetArrayLength().ShouldBe(0);

        // routed to the set, then the set goes: the search still leaves the property out, so it is no oracle for its values
        RoutedGate.During = () => ODataRuntime.ApplyAsync(host.Services, r => r.Remove("Gadgets").ShouldBeTrue());
        using var response = await client.GetAsync("/odata/Gadgets?$search=Tools", Ct);

        RoutedGate.During.ShouldBeNull();
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("value").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Facets_of_a_request_routed_before_its_set_was_removed_are_read_with_its_model()
    {
        var setup = await app.SetupAsync();
        await app.InDbAsync(setup.TenantId, async db =>
        {
            db.Add(new Pump { Name = "Big", Color = "Red", Price = 80, TenantId = setup.TenantId });
            return await db.SaveChangesAsync(Ct);
        });
        await using var host = await app.StartAnotherAsync(Gated);
        var admin = host.GetTestClient().AsUser(setup.AdminUserId, setup.TenantId);

        async Task<HttpResponseMessage> FacetsAsync(string url)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("Prefer", "odata.include-annotations=\"cn.facets\"");
            return await admin.SendAsync(request, Ct);
        }

        using var before = await FacetsAsync("/odata/Pumps");
        var keys = (await before.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("@cn.facets").EnumerateArray().Select(f => f.GetProperty("key").GetString()).ToList();
        keys.ShouldContain("color");

        // the facet paths are checked with a model: the one of the sets the request was routed by still has the type
        RoutedGate.During = () => ODataRuntime.ApplyAsync(host.Services, r => r.Remove("Pumps").ShouldBeTrue());
        using var response = await FacetsAsync("/odata/Pumps");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("@cn.facets").EnumerateArray().Select(f => f.GetProperty("key").GetString()).ShouldBe(keys);
        (await FacetsAsync("/odata/Pumps")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Requests_never_fail_while_sets_come_go_and_fail()
    {
        var setup = await app.SetupAsync();
        await app.InDbAsync(setup.TenantId, async db =>
        {
            db.AddRange(
                new Gadget { Name = "Drill", Category = "Tools", Price = 99, TenantId = setup.TenantId },
                new Pump { Name = "Big", Color = "Red", Price = 80, TenantId = setup.TenantId });
            return await db.SaveChangesAsync(Ct);
        });
        var viewer = await UserWithAsync(setup, ODataApp.ViewGadgets);
        await using var host = await app.StartAnotherAsync(None);
        var registry = host.Services.GetRequiredService<ODataEntityRegistry>();
        var (gadgets, ranks) = (registry.Find("Gadgets")!, registry.Find("Ranks")!);
        using var stop = new CancellationTokenSource();
        var failures = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var requests = 0;
        // (who, url, with facets, the answers that are right, a text the body must not have)
        (bool Viewer, string Url, bool Facets, HttpStatusCode[] Fine, string? Never)[] reads =
        [
            (true, "/odata/Gadgets?$count=true", false, [HttpStatusCode.OK], "Category"),
            (true, "/odata/Gadgets?$filter=Category eq 'Tools'", false, [HttpStatusCode.Forbidden], "Drill"),
            (false, "/odata/Pumps", true, [HttpStatusCode.OK], null),
            (false, "/odata/$metadata", false, [HttpStatusCode.OK], "Brokens"),
            (false, "/rt/odata/Widgets?$orderby=name", false, [HttpStatusCode.OK], null),
            (false, "/odata/Ranks", false, [HttpStatusCode.OK, HttpStatusCode.NotFound], null),
            (false, "/odata/Boxes?$filter=Code eq 'B1'", false, [HttpStatusCode.Forbidden], null),
            (false, "/odata/Gadgets?$filter=Price gt 5&$orderby=Name", false, [HttpStatusCode.OK], null),
        ];
        var readers = reads.Select(read => Task.Run(async () =>
        {
            var client = host.GetTestClient().AsUser(read.Viewer ? viewer : setup.AdminUserId, setup.TenantId);
            while (!stop.IsCancellationRequested)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, read.Url);
                if (read.Facets)
                {
                    request.Headers.Add("Prefer", "odata.include-annotations=\"cn.facets\"");
                }

                using var response = await client.SendAsync(request, Ct);
                var body = await response.Content.ReadAsStringAsync(Ct);
                Interlocked.Increment(ref requests);
                if (!read.Fine.Contains(response.StatusCode) || (read.Never is not null && body.Contains(read.Never, StringComparison.Ordinal))
                    || (read.Facets && !body.Contains("@cn.facets", StringComparison.Ordinal)))
                {
                    failures.Enqueue($"{read.Url}: {(int)response.StatusCode} {body}");
                }
            }
        })).ToList();

        for (var i = 0; i < 10; i++)
        {
            // a change the models refuse: nobody sees anything of it
            await Should.ThrowAsync<Exception>(() => ODataRuntime.ApplyAsync(host.Services, r =>
            {
                r.Remove("Gadgets");
                r.AddOrReplace(new ODataEntityRegistration(SpikeTypes.Emit("Broken", [("Number", typeof(string))]), "Brokens", null, ["Nope"]));
            }));
            // a set comes, gets another type, a compiled one is replaced with its own rules, one goes and comes back
            await ODataRuntime.ApplyAsync(host.Services, r => r.AddOrReplace(Extras()));
            await ODataRuntime.ApplyAsync(host.Services, r =>
            {
                r.AddOrReplace(Extras(("Number", typeof(string)), ("Reference", typeof(string))));
                r.AddOrReplace(gadgets with { DisplayName = "Gadgets " + i });
                r.Remove("Ranks");
            });
            await Task.Delay(30, Ct);
            await ODataRuntime.ApplyAsync(host.Services, r =>
            {
                r.Remove("Extras");
                r.AddOrReplace(ranks);
            });
            await Task.Delay(30, Ct);
        }

        await stop.CancelAsync();
        await Task.WhenAll(readers);
        failures.Distinct().Take(5).ShouldBeEmpty();
        requests.ShouldBeGreaterThan(80);
    }

    private async Task<Guid> UserWithAsync(SetupResultDto setup, params string[] permissions)
    {
        var admin = app.As(setup.AdminUserId, setup.TenantId);
        var user = await (await admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest($"viewer-{Guid.NewGuid():N}@acme.test", "Passw0rd!x", null, null), Ct))
            .Content.ReadFromJsonAsync<UserDto>(Ct);
        var role = await (await admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest("Viewers " + Guid.NewGuid().ToString("N")[..6], null), Ct)).Content.ReadFromJsonAsync<Guid>(Ct);
        (await admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Role/{role}", new NameListRequest(permissions), Ct)).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync($"/api/v1/identity/users/{user!.Id}/roles", new IdListRequest([role]), Ct)).EnsureSuccessStatusCode();
        return user.Id;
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

/// <summary>Runs <see cref="During"/> once inside a request that is routed to its controller already: what a change of the sets does to a request in flight.</summary>
internal sealed class RoutedGate : Microsoft.AspNetCore.Mvc.Filters.IAsyncResourceFilter
{
    public static Func<Task>? During;

    public async Task OnResourceExecutionAsync(Microsoft.AspNetCore.Mvc.Filters.ResourceExecutingContext context, Microsoft.AspNetCore.Mvc.Filters.ResourceExecutionDelegate next)
    {
        if (Interlocked.Exchange(ref During, null) is { } during)
        {
            await during();
        }

        await next();
    }
}

/// <summary>
/// Runs <see cref="During"/> once when a context is looked up for an entity type, which the build of a model from EF does for every set: a
/// change of the sets in the middle of a build. Knows no type itself.
/// </summary>
internal sealed class ModelBuildGate : Coworkee.Infrastructure.Persistence.IEntityDbContextSource
{
    public static Action<IServiceProvider>? During;

    public DbContext? For(IServiceProvider services, Type entityType)
    {
        Interlocked.Exchange(ref During, null)?.Invoke(services);
        return null;
    }

    public IEnumerable<DbContext> Opened(IServiceProvider services) => [];
}

/// <summary>A computed property of the set <c>Extras</c>, which exists only once a test added it: collected again when the sets change.</summary>
internal sealed class ExtraLabel : IODataComputedPropertySource
{
    public IEnumerable<ODataComputedProperty> Properties(ODataEntityRegistry registry) =>
        registry.Find("Extras") is { } set ? [new(set.EntityType, "ExtraLabel", typeof(string), row => Expression.Property(row, "Number"))] : [];
}
