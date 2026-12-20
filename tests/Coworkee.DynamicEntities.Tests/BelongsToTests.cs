using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts;
using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Query;
using Coworkee.DynamicEntities.Records;
using Coworkee.Infrastructure.Auditing;
using Microsoft.Extensions.DependencyInjection;
using static Coworkee.DynamicEntities.Tests.RecordApi;
using static Coworkee.DynamicEntities.Tests.SchemaApi;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>"Belongs to": customers have moves, moves have positions. Versions come from the owner, visibility too, and what belongs to a record leaves with it.</summary>
public sealed class BelongsToTests(DynamicApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private DynamicHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DynamicPropertyDefinition Number => Property(1, "Number", DynamicPropertyType.Text);

    private static DynamicPropertyDefinition OfCustomer => Reference(2, "Customer", "Customer", belongsTo: true);

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _host = await StartAsync(app, _setup);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    private async Task SchemasAsync(DynamicPermissionMode mode = DynamicPermissionMode.Own)
    {
        await _host.PublishedAsync("Customer", "Customers", Definition(Property(1, "Name", DynamicPropertyType.Text)));
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsJsonAsync(Root, Request("Move", "Moves") with { PermissionMode = mode }, Json, Ct));
        await _host.PublishedAsync("Move", "Moves", Definition(Number, OfCustomer));
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsJsonAsync(Root, Request("Position", "Positions") with { PermissionMode = mode }, Json, Ct));
        await _host.PublishedAsync("Position", "Positions", Definition(Property(1, "Title", DynamicPropertyType.Text), Reference(2, "Move", "Move", belongsTo: true)));
    }

    private async Task<DynamicRecordDto> UnderAsync(string set, Guid owner, string name, string value, HttpClient? client = null) =>
        await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync(set, Values((name, value)), client, owner));

    [Fact]
    public async Task The_owner_pins_the_child_versions_and_children_take_them()
    {
        await SchemasAsync();
        var old = await _host.RecordAsync("Customers", ("Name", "Old"));
        old.ChildVersions.ShouldBe(new Dictionary<string, int> { ["Move"] = 1 });

        await _host.PublishedAsync("Move", "Moves", Definition(Number, OfCustomer, Property(3, "Note", DynamicPropertyType.Text)));
        var young = await _host.RecordAsync("Customers", ("Name", "Young"));
        young.ChildVersions.ShouldBe(new Dictionary<string, int> { ["Move"] = 2 });

        // a move has the version its customer pinned, named by the property or by the owner of the request
        (await UnderAsync("Moves", old.Id, "Number", "M-1")).SchemaVersion.ShouldBe(1);
        (await _host.RecordAsync("Moves", ("Number", "M-2"), ("Customer", old.Id))).SchemaVersion.ShouldBe(1);
        var current = await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Moves", Values(("Number", "M-3"), ("Note", "new")), ownerId: young.Id));
        (current.SchemaVersion, current.OwnerId).ShouldBe((2, young.Id));
        current.ChildVersions.ShouldBe(new Dictionary<string, int> { ["Position"] = 1 });
        // and with it the properties of that version only
        await RecordApi.RefusedAsync(await _host.PostRecordAsync("Moves", Values(("Number", "M-4"), ("Note", "new")), ownerId: old.Id), RecordValidation.UnknownProperty, "Note");
    }

    [Fact]
    public async Task A_record_that_belongs_to_another_one_is_a_document_with_its_sample()
    {
        // a move with a date and its customer, the customer with its moves: the navigations go round and a date has static members of its own type
        await _host.PublishedAsync("Customer", "Customers", Definition(Property(1, "Name", DynamicPropertyType.Text)));
        await _host.PublishedAsync("Move", "Moves", Definition(Number, OfCustomer, Property(3, "Day", DynamicPropertyType.Date)));
        var customer = await _host.RecordAsync("Customers", ("Name", "Acme"));
        var move = await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Moves", Values(("Number", "M-1"), ("Day", "2026-12-08")), ownerId: customer.Id));

        var sample = await _host.Admin.GetAsync("/api/v1/pdf/sets/Moves/sample", Ct);
        sample.StatusCode.ShouldBe(HttpStatusCode.OK, await sample.Content.ReadAsStringAsync(Ct));
        var html = await _host.Admin.GetAsync($"/api/v1/documents/Moves/{move.Id}?format=Html", Ct);
        var text = await html.Content.ReadAsStringAsync(Ct);
        html.StatusCode.ShouldBe(HttpStatusCode.OK, text);
        text.ShouldContain("M-1");
    }

    [Fact]
    public async Task Deleting_the_owner_deletes_children_of_all_levels_softly()
    {
        await SchemasAsync();
        var customer = await _host.RecordAsync("Customers", ("Name", "Acme"));
        var kept = await _host.RecordAsync("Customers", ("Name", "Kept"));
        var (first, second) = (await UnderAsync("Moves", customer.Id, "Number", "M-1"), await UnderAsync("Moves", customer.Id, "Number", "M-2"));
        var stays = await UnderAsync("Moves", kept.Id, "Number", "M-3");
        foreach (var (move, title) in new[] { (first, "P-1"), (first, "P-2"), (second, "P-3"), (stays, "P-4") })
        {
            await UnderAsync("Positions", move.Id, "Title", title);
        }

        (await _host.Admin.DeleteAsync($"{RecordsRoot}/Customers/{customer.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // what was under the customer left with it; the rows stay, and each has its audit entry
        ((await _host.CountAsync("Customers"), await _host.CountAsync("Moves"), await _host.CountAsync("Positions"))).ShouldBe((1, 1, 1));
        (await _host.RowAsync("Move", first.Id)).ShouldBeNull();
        var deleted = new List<AuditEntry>();
        foreach (var type in new[] { "Customer", "Move", "Position" })
        {
            deleted.AddRange((await app.AuditAsync(type)).Where(e => e.Action == AuditAction.Deleted));
        }

        deleted.Select(e => e.EntityType).Order().ShouldBe(["Customer", "Move", "Move", "Position", "Position", "Position"]);
        (await _host.RowAsync("Move", stays.Id)).ShouldNotBeNull();
    }

    [Fact]
    public async Task A_child_is_hidden_when_a_data_filter_hides_its_owner()
    {
        await SchemasAsync();
        var open = await _host.RecordAsync("Customers", ("Name", "Open"));
        var secret = await _host.RecordAsync("Customers", ("Name", "Secret"));
        var shown = await UnderAsync("Moves", open.Id, "Number", "M-1");
        var hidden = await UnderAsync("Moves", secret.Id, "Number", "M-2");
        await UnderAsync("Positions", shown.Id, "Title", "P-1");
        var below = await UnderAsync("Positions", hidden.Id, "Title", "P-2");

        var rule = QueryJson.Serialize(new QueryGroup { Children = [new QueryRule { Field = "Name", Operator = QueryOperator.NotEqual, Value = "Secret" }] });
        (await _host.Admin.PutAsJsonAsync("/api/v1/data-filters", new SaveDataFilterRequest("Customers", DataFilterLayer.Tenant, null, rule), CoworkeeJson.Web, Ct)).EnsureSuccessStatusCode();

        // not the administrator: the role skips the data filters of its tenant
        string[] sets = ["Customer", "Move", "Position"];
        var user = _host.As(await _host.UserAsync([.. sets.SelectMany(s => new[] { DynamicEntitiesPermissions.View(s), DynamicEntitiesPermissions.Create(s), DynamicEntitiesPermissions.Edit(s) })]));

        // the filter is on the customers alone: what is under a hidden customer is hidden at every level, in the list, the count and by key
        (await _host.CountAsync("Customers", user)).ShouldBe(1);
        (await _host.JsonAsync("/odata/Moves", user)).GetProperty("value").EnumerateArray().Select(m => m.GetProperty("Number").GetString()).ShouldBe(["M-1"]);
        (await _host.JsonAsync("/odata/Positions?$count=true", user)).GetProperty("@odata.count").GetInt32().ShouldBe(1);
        (await _host.JsonAsync("/odata/Positions", user)).GetProperty("value").EnumerateArray().Select(m => m.GetProperty("Title").GetString()).ShouldBe(["P-1"]);
        (await _host.JsonAsync("/odata/Positions?$apply=groupby((Title),aggregate($count as N))", user)).GetProperty("value").GetArrayLength().ShouldBe(1);
        await SchemaApi.RefusedAsync(await user.GetAsync($"{RecordsRoot}/Moves/{hidden.Id}", Ct), HttpStatusCode.NotFound, RecordHandlers.RecordNotFoundCode);
        await SchemaApi.RefusedAsync(await user.GetAsync($"{RecordsRoot}/Positions/{below.Id}", Ct), HttpStatusCode.NotFound, RecordHandlers.RecordNotFoundCode);
        await SchemaApi.RefusedAsync(await _host.PutRecordAsync("Positions", below.Id, Values(("Title", "changed")), user), HttpStatusCode.NotFound, RecordHandlers.RecordNotFoundCode);
        (await user.GetAsync($"{RecordsRoot}/Moves/{shown.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OkAsync<List<RelatedSetDto>>(await user.GetAsync($"{RecordsRoot}/Customers/{open.Id}/related", Ct))).ShouldBe([new("Moves", "Customer", true, 1)]);
        // and nothing new comes under what the user does not see
        await RecordApi.RefusedAsync(await _host.PostRecordAsync("Moves", Values(("Number", "M-3")), user, secret.Id), RecordValidation.ReferenceNotFound, "Customer");
        await RecordApi.RefusedAsync(await _host.PostRecordAsync("Positions", Values(("Title", "P-3")), user, hidden.Id), RecordValidation.ReferenceNotFound, "Move");
        // the administrator of the tenant skips its filters, here as everywhere
        (await _host.CountAsync("Positions")).ShouldBe(2);
    }

    [Fact]
    public async Task A_child_without_owner_or_with_an_invisible_owner_is_refused()
    {
        await SchemasAsync();
        var customer = await _host.RecordAsync("Customers", ("Name", "Acme"));
        var other = await _host.RecordAsync("Customers", ("Name", "Other"));
        var beta = await _host.OtherTenantAsync(app);
        var theirs = await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Customers", Values(("Name", "Beta")), beta));

        await RecordApi.RefusedAsync(await _host.PostRecordAsync("Moves", Values(("Number", "M-1"))), RecordValidation.Required, "Customer");
        await RecordApi.RefusedAsync(await _host.PostRecordAsync("Moves", Values(("Number", "M-1")), ownerId: Guid.NewGuid()), RecordValidation.ReferenceNotFound, "Customer");
        // the customer of another tenant: not theirs to name, and its pins are not theirs either
        await RecordApi.RefusedAsync(await _host.PostRecordAsync("Moves", Values(("Number", "M-1")), ownerId: theirs.Id), RecordValidation.ReferenceNotFound, "Customer");
        (await _host.CountAsync("Moves")).ShouldBe(0);

        // a record stays with its owner
        var move = await UnderAsync("Moves", customer.Id, "Number", "M-1");
        await RecordApi.RefusedAsync(await _host.PutRecordAsync("Moves", move.Id, Values(("Customer", other.Id))), RecordValidation.ReadOnly, "Customer");
        (await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync("Moves", move.Id, Values(("Number", "M-1b"), ("Customer", customer.Id))))).OwnerId.ShouldBe(customer.Id);
    }

    [Fact]
    public async Task Owner_permission_mode_uses_the_owners_permissions()
    {
        await SchemasAsync(DynamicPermissionMode.Owner);
        var customer = await _host.RecordAsync("Customers", ("Name", "Acme"));
        var move = await UnderAsync("Moves", customer.Id, "Number", "M-1");
        var position = await UnderAsync("Positions", move.Id, "Title", "P-1");

        // the moves and the positions under them have no permissions of their own: those of the customers count, at every level
        var defined = _host.Services.GetRequiredService<Coworkee.Application.Authorization.IPermissionDefinitionManager>();
        (defined.Exists(DynamicEntitiesPermissions.View("Customer")), defined.Exists(DynamicEntitiesPermissions.View("Move"))).ShouldBe((true, false));
        var viewer = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Customer")));
        (await _host.CountAsync("Moves", viewer)).ShouldBe(1);
        (await viewer.GetAsync($"{RecordsRoot}/Positions/{position.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await _host.PostRecordAsync("Moves", Values(("Number", "M-2")), viewer, customer.Id)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await _host.PutRecordAsync("Positions", position.Id, Values(("Title", "P-1b")), viewer)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var editor = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.Create("Customer"), DynamicEntitiesPermissions.Edit("Customer")));
        (await UnderAsync("Moves", customer.Id, "Number", "M-2", editor)).OwnerId.ShouldBe(customer.Id);
        (await _host.PutRecordAsync("Positions", position.Id, Values(("Title", "P-1b")), editor)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await editor.DeleteAsync($"{RecordsRoot}/Moves/{move.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Related_lists_child_and_plain_referrers_with_counts()
    {
        await SchemasAsync();
        await _host.PublishedAsync("Visit", "Visits", Definition(Number, Reference(2, "At", "Customer"),
            Reference(3, "Billed", "Customer") with { ReadPermission = DynamicEntitiesPermissions.Schemas.Manage }));
        var customer = await _host.RecordAsync("Customers", ("Name", "Acme"));
        var other = await _host.RecordAsync("Customers", ("Name", "Other"));
        await UnderAsync("Moves", customer.Id, "Number", "M-1");
        await UnderAsync("Moves", customer.Id, "Number", "M-2");
        await UnderAsync("Moves", other.Id, "Number", "M-3");
        await _host.RecordAsync("Visits", ("Number", "V-1"), ("At", customer.Id), ("Billed", other.Id));

        var url = $"{RecordsRoot}/Customers/{customer.Id}/related";
        (await OkAsync<List<RelatedSetDto>>(await _host.Admin.GetAsync(url, Ct))).ShouldBe(
            [new("Moves", "Customer", true, 2), new("Visits", "At", false, 1), new("Visits", "Billed", false, 0)], ignoreOrder: true);

        // only what the user may see: no set without its view permission, no property without its read permission
        var some = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Customer"), DynamicEntitiesPermissions.View("Visit")));
        (await OkAsync<List<RelatedSetDto>>(await some.GetAsync(url, Ct))).ShouldBe([new("Visits", "At", false, 1)]);
        (await _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Move"))).GetAsync(url, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var beta = await _host.OtherTenantAsync(app);
        await SchemaApi.RefusedAsync(await beta.GetAsync(url, Ct), HttpStatusCode.NotFound, RecordHandlers.RecordNotFoundCode);

        // the schemas say the same without a record
        var described = await OkAsync<List<DynamicSchemaDescriptionDto>>(await some.GetAsync($"{RecordsRoot}/schemas", Ct));
        described.Single(s => s.Key == "Customer").ReferredBy.ShouldBe([new("Visits", "At", false)]);
        (await OkAsync<List<DynamicSchemaDescriptionDto>>(await _host.Admin.GetAsync($"{RecordsRoot}/schemas", Ct))).Single(s => s.Key == "Move").ReferredBy
            .ShouldBe([new("Positions", "Move", true)]);
    }
}
