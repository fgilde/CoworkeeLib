using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Records;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.DynamicEntities.Schemas;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Coworkee.DynamicEntities.Tests.RecordApi;
using static Coworkee.DynamicEntities.Tests.SchemaApi;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>Create, read, change and delete records over REST: permissions, tenants, the version a record is written with, and what follows a save.</summary>
public sealed class RecordCommandTests(DynamicApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private DynamicHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DynamicPropertyDefinition Number => Property(1, "Number", DynamicPropertyType.Text) with { Unique = true };

    private static DynamicPropertyDefinition Volume => Property(2, "Volume", DynamicPropertyType.Number);

    private static DynamicPropertyDefinition Secret => Property(4, "Secret", DynamicPropertyType.Text) with { Sensitive = true };

    // a permission that exists and only the administrator holds
    private static DynamicPropertyDefinition Price => Property(5, "Price", DynamicPropertyType.Money) with { WritePermission = DynamicEntitiesPermissions.Schemas.Manage };

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _host = await StartAsync(app, _setup);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    private async Task MovesAsync(params DynamicPropertyDefinition[] properties)
    {
        await _host.PublishedAsync("Customer", "Customers", Definition(Property(1, "Name", DynamicPropertyType.Text)));
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsJsonAsync(Root, Request("Move", "Moves") with { DisplayTemplate = "{{Number}} - {{Customer.Name}}" }, Json, Ct));
        await _host.PublishedAsync("Move", "Moves", Definition([Number, Volume, Reference(3, "Customer", "Customer"), .. properties]));
    }

    [Fact]
    public async Task A_record_is_created_on_the_current_version_with_audit_and_display()
    {
        await MovesAsync(Secret, Property(6, "Day", DynamicPropertyType.Date) with { Default = JsonSerializer.SerializeToElement("2026-01-02") });
        var acme = await _host.RecordAsync("Customers", ("Name", "Acme"));
        _host.Realtime.Published.Clear();

        var created = await _host.RecordAsync("Moves", ("number", "M-1"), ("Volume", 2.5), ("Customer", acme.Id), ("Secret", "hidden"));

        (created.SchemaVersion, created.Display, created.OwnerId).ShouldBe((1, "M-1 - Acme", null));
        created.Values["Number"].GetString().ShouldBe("M-1");
        created.Values["Volume"].GetDecimal().ShouldBe(2.5m);
        created.Values["Customer"].GetGuid().ShouldBe(acme.Id);
        // a property that was not named has its default
        created.Values["Day"].GetString().ShouldBe("2026-01-02");
        var row = (await _host.RowAsync("Move", created.Id))!;
        (row.SchemaVersion, row.TenantId, row.Display, row.CreatedBy).ShouldBe((1, _setup.TenantId, "M-1 - Acme", _setup.AdminUserId));

        // the save went the way of every entity: one audit entry with the sensitive value masked, and the clients of the tenant are told
        var entry = (await app.AuditAsync("Move")).ShouldHaveSingleItem();
        entry.Changes.Single(c => c.Property == "Secret").NewValue!.Trim((char)34).ShouldBe("***");
        entry.Changes.Single(c => c.Property == "Number").NewValue!.Trim((char)34).ShouldBe("M-1");
        _host.Realtime.Published.ShouldContain(m => m.Topic == "type:Move" && m.TenantId == _setup.TenantId);

        // read again: the same record, by the set or by the key of the schema; what a record is in code is no part of any answer
        var read = await _host.JsonAsync($"{RecordsRoot}/Move/{created.Id}");
        read.GetProperty("concurrencyToken").GetUInt32().ShouldBe(created.ConcurrencyToken);
        read.EnumerateObject().Select(p => p.Name).ShouldBe(["id", "schemaVersion", "concurrencyToken", "display", "ownerId", "values", "warnings", "childVersions", "behind"]);
        var listed = (await _host.JsonAsync("/odata/Moves")).GetProperty("value")[0];
        listed.EnumerateObject().Select(p => p.Name).ShouldNotContain(name => name.Equals("Schema", StringComparison.OrdinalIgnoreCase) || name.Equals("Values", StringComparison.OrdinalIgnoreCase));

        // a change renders the display again
        var changed = await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync("Moves", created.Id, Values(("Number", "M-2"))));
        (changed.Display, changed.Values["Volume"].GetDecimal()).ShouldBe(("M-2 - Acme", 2.5m));
        (await app.AuditAsync("Move")).Count.ShouldBe(2);

        // what is no record, no set, no value
        await SchemaApi.RefusedAsync(await _host.Admin.GetAsync($"{RecordsRoot}/Moves/{Guid.NewGuid()}", Ct), HttpStatusCode.NotFound, RecordHandlers.RecordNotFoundCode);
        await SchemaApi.RefusedAsync(await _host.PostRecordAsync("Nothing", Values(("Number", "M-3"))), HttpStatusCode.NotFound, RecordHandlers.SetNotFoundCode);
        await RecordApi.RefusedAsync(await _host.PostRecordAsync("Moves", Values(("Number", "M-3"), ("Customer", Guid.NewGuid()))), RecordValidation.ReferenceNotFound, "Customer");
        await RecordApi.RefusedAsync(await _host.PostRecordAsync("Moves", Values(("Number", "M-3")), ownerId: acme.Id), RecordValidation.UnknownProperty, "OwnerId");
        (await _host.CountAsync("Moves")).ShouldBe(1);
    }

    [Fact]
    public async Task Without_the_permission_create_edit_and_delete_are_forbidden()
    {
        await MovesAsync();
        var id = (await _host.RecordAsync("Moves", ("Number", "M-1"))).Id;
        var viewer = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Move")));
        var nobody = _host.As(await _host.UserAsync());

        (await _host.PostRecordAsync("Moves", Values(("Number", "M-2")), viewer)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await _host.PutRecordAsync("Moves", id, Values(("Number", "M-2")), viewer)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.DeleteAsync($"{RecordsRoot}/Moves/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.GetAsync($"{RecordsRoot}/Moves/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await nobody.GetAsync($"{RecordsRoot}/Moves/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Microsoft.AspNetCore.TestHost.HostBuilderTestServerExtensions.GetTestClient(_host.App).GetAsync($"{RecordsRoot}/Moves/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await _host.RowAsync("Move", id))!.GetValue("Number").ShouldBe("M-1");

        // each permission opens its own request
        var editor = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.Edit("Move")));
        (await _host.PutRecordAsync("Moves", id, Values(("Number", "M-2")), editor)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await editor.DeleteAsync($"{RecordsRoot}/Moves/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // a schema limited to other tenants has no records here, whatever the permissions say (R16)
        await _host.ChangeAsync("Move", schema => schema.TenantIds = $"[\"{Guid.NewGuid()}\"]");
        (await _host.PostRecordAsync("Moves", Values(("Number", "M-3")))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await _host.Admin.GetAsync($"{RecordsRoot}/Moves/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_property_with_a_write_permission_is_refused_without_it()
    {
        var cost = Property(7, "Cost", DynamicPropertyType.Number) with { ReadPermission = DynamicEntitiesPermissions.Schemas.Manage, WritePermission = DynamicEntitiesPermissions.Schemas.Manage };
        await MovesAsync(Price, cost);
        var user = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.Create("Move"), DynamicEntitiesPermissions.Edit("Move")));

        await RecordApi.RefusedAsync(await _host.PostRecordAsync("Moves", Values(("Number", "M-1"), ("Price", 5)), user), RecordValidation.Forbidden, "Price");
        await RecordApi.RefusedAsync(await _host.PostRecordAsync("Moves", Values(("Number", "M-1"), ("PriceCurrency", "EUR")), user), RecordValidation.Forbidden, "Price");
        (await _host.CountAsync("Moves")).ShouldBe(0);

        // the other values are theirs to write, and the administrator's price stays
        var id = (await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Moves", Values(("Number", "M-1")), user))).Id;
        var priced = await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync("Moves", id, Values(("Price", 5), ("PriceCurrency", "EUR"))));
        (priced.Values["Price"].GetDecimal(), priced.Values["PriceCurrency"].GetString()).ShouldBe((5m, "EUR"));
        await RecordApi.RefusedAsync(await _host.PutRecordAsync("Moves", id, Values(("Volume", 2), ("Price", 6)), user), RecordValidation.Forbidden, "Price");
        (await _host.RowAsync("Move", id))!.GetValue("Volume").ShouldBeNull();
        // the value it has is no write: a form sends every value
        var kept = await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync("Moves", id, Values(("Volume", 2), ("Price", 5)), user));
        (kept.Values["Volume"].GetDecimal(), kept.Values["Price"].GetDecimal()).ShouldBe((2m, 5m));

        // a value they may not see is no part of their answer, and a guess of it is refused like any write: the answer never tells it
        (await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync("Moves", id, Values(("Cost", 9))))).Values["Cost"].GetDecimal().ShouldBe(9m);
        (await OkAsync<DynamicRecordDto>(await user.GetAsync($"{RecordsRoot}/Moves/{id}", Ct))).Values.Keys.ShouldBe(["Number", "Volume", "Customer", "Price", "PriceCurrency"], ignoreOrder: true);
        await RecordApi.RefusedAsync(await _host.PutRecordAsync("Moves", id, Values(("Cost", 9)), user), RecordValidation.Forbidden, "Cost");
    }

    [Fact]
    public async Task Records_of_another_tenant_are_invisible_and_not_writable()
    {
        await MovesAsync();
        var acme = await _host.RecordAsync("Customers", ("Name", "Acme"));
        var id = (await _host.RecordAsync("Moves", ("Number", "M-1"), ("Customer", acme.Id))).Id;
        var beta = await _host.OtherTenantAsync(app);

        await SchemaApi.RefusedAsync(await beta.GetAsync($"{RecordsRoot}/Moves/{id}", Ct), HttpStatusCode.NotFound, RecordHandlers.RecordNotFoundCode);
        await SchemaApi.RefusedAsync(await _host.PutRecordAsync("Moves", id, Values(("Number", "M-9")), beta), HttpStatusCode.NotFound, RecordHandlers.RecordNotFoundCode);
        await SchemaApi.RefusedAsync(await beta.DeleteAsync($"{RecordsRoot}/Moves/{id}", Ct), HttpStatusCode.NotFound, RecordHandlers.RecordNotFoundCode);
        (await _host.CountAsync("Moves", beta)).ShouldBe(0);
        (await _host.RowAsync("Move", id))!.GetValue("Number").ShouldBe("M-1");

        // a reference names a record of the own tenant only; the same unique value is free in another tenant
        await RecordApi.RefusedAsync(await _host.PostRecordAsync("Moves", Values(("Number", "M-1"), ("Customer", acme.Id)), beta), RecordValidation.ReferenceNotFound, "Customer");
        var theirs = await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Moves", Values(("Number", "M-1")), beta));
        (await _host.CountAsync("Moves", beta)).ShouldBe(1);
        (await _host.CountAsync("Moves")).ShouldBe(1);
        (await _host.Admin.GetAsync($"{RecordsRoot}/Moves/{theirs.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await _host.RowAsync("Move", theirs.Id))!.ShouldBeNull();
    }

    [Fact]
    public async Task Delete_is_soft_and_the_record_leaves_the_set()
    {
        await MovesAsync();
        var id = (await _host.RecordAsync("Moves", ("Number", "M-1"))).Id;

        (await _host.Admin.DeleteAsync($"{RecordsRoot}/Moves/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await _host.CountAsync("Moves")).ShouldBe(0);
        (await _host.Admin.GetAsync($"{RecordsRoot}/Moves/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await _host.Admin.DeleteAsync($"{RecordsRoot}/Moves/{id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        // the row stays, and its number is free again
        (await app.WithDbAsync(db => Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions
            .SqlQueryRaw<int>(db.Database, $"SELECT COUNT(*) AS \"Value\" FROM {app.RecordTable("Moves")}").ToListAsync(Ct))).Single().ShouldBe(1);
        (await app.AuditAsync("Move")).Count.ShouldBe(2);
        await _host.RecordAsync("Moves", ("Number", "M-1"));
    }

    [Fact]
    public async Task A_concurrent_edit_is_a_conflict()
    {
        await MovesAsync();
        var created = await _host.RecordAsync("Moves", ("Number", "M-1"));

        var first = await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync("Moves", created.Id, Values(("Volume", 1)), token: created.ConcurrencyToken));
        first.ConcurrencyToken.ShouldNotBe(created.ConcurrencyToken);

        // the second editor still has what they read before the first one saved
        await SchemaApi.RefusedAsync(await _host.PutRecordAsync("Moves", created.Id, Values(("Volume", 2)), token: created.ConcurrencyToken), HttpStatusCode.Conflict, SchemaStore.ConflictCode);
        (await _host.RowAsync("Move", created.Id))!.GetValue("Volume").ShouldBe(1m);
        (await _host.PutRecordAsync("Moves", created.Id, Values(("Volume", 2)), token: first.ConcurrencyToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }


    [Fact]
    public async Task The_display_shows_nothing_that_only_some_may_read()
    {
        var limit = Property(2, "Limit", DynamicPropertyType.Integer) with { ReadPermission = DynamicEntitiesPermissions.Schemas.Manage };
        await _host.PublishedAsync("Customer", "Customers", Definition(Property(1, "Name", DynamicPropertyType.Text), limit));
        const string leaking = "{{Number}}|{{Secret}}|{{Customer.Limit}}|{{Customer.Name}}|{{Price}} {{PriceCurrency}}";
        var price = Property(5, "Price", DynamicPropertyType.Money) with { ReadPermission = DynamicEntitiesPermissions.Schemas.Manage };
        var definition = Definition(Number, Reference(3, "Customer", "Customer"), Secret, price);

        // a schema says so before it is stored: by its draft, and once published by its current version
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsJsonAsync(Root, Request("Move", "Moves") with { DisplayTemplate = leaking }, Json, Ct));
        var refused = await _host.DraftAsync("Move", definition);
        var body = await refused.Content.ReadAsStringAsync(Ct);
        await SchemaApi.RefusedAsync(refused, HttpStatusCode.BadRequest, DynamicDefinitionRules.DisplayRestricted);
        foreach (var name in new[] { "Secret", "Customer.Limit", "PriceCurrency" })
        {
            body.ShouldContain(name);
        }

        body.ShouldNotContain("Customer.Name");
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PutAsJsonAsync($"{Root}/Move", Request("Move", "Moves") with { DisplayTemplate = "{{Number}}" }, Json, Ct));
        await _host.PublishedAsync("Move", "Moves", definition);
        await SchemaApi.RefusedAsync(
            await _host.Admin.PutAsJsonAsync($"{Root}/Move", Request("Move", "Moves") with { DisplayTemplate = "{{Customer.Limit}}" }, Json, Ct),
            HttpStatusCode.BadRequest, DynamicDefinitionRules.DisplayRestricted);

        // a template that was stored before the rule (or past it) renders without them
        await _host.ChangeAsync("Move", schema => schema.DisplayTemplate = leaking);
        var acme = await _host.RecordAsync("Customers", ("Name", "Acme"), ("Limit", 98765));
        var created = await _host.RecordAsync("Moves", ("Number", "M-1"), ("Customer", acme.Id), ("Secret", "s3cr3t"), ("Price", 4321), ("PriceCurrency", "XTS"));

        created.Display.ShouldBe("M-1|||Acme|");
        (await _host.RowAsync("Move", created.Id))!.Display.ShouldBe("M-1|||Acme|");
        (await _host.JsonAsync("/odata/Moves")).GetProperty("value")[0].GetProperty("Display").GetString().ShouldBe("M-1|||Acme|");
        var audited = string.Join(' ', (await app.AuditAsync("Move")).SelectMany(e => e.Changes).Where(c => c.Property == "Display").Select(c => c.NewValue));
        audited.ShouldContain("Acme");
        foreach (var value in new[] { "s3cr3t", "98765", "4321", "XTS" })
        {
            audited.ShouldNotContain(value);
        }
    }

    [Fact]
    public async Task A_default_and_the_display_take_only_records_the_tenant_has()
    {
        await _host.PublishedAsync("Customer", "Customers", Definition(Property(1, "Name", DynamicPropertyType.Text)));
        var acme = await _host.RecordAsync("Customers", ("Name", "Acme"));
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsJsonAsync(Root, Request("Move", "Moves") with { DisplayTemplate = "{{Number}} - {{Customer.Name}}" }, Json, Ct));
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Reference(3, "Customer", "Customer") with { Default = JsonSerializer.SerializeToElement(acme.Id) }));

        // where the record is someone's the user may name, the default names it
        var ours = await _host.RecordAsync("Moves", ("Number", "M-1"));
        (ours.Values["Customer"].GetGuid(), ours.Display).ShouldBe((acme.Id, "M-1 - Acme"));

        // the default is the schema's, the customer one tenant's: another tenant gets neither the reference nor its name
        var beta = await _host.OtherTenantAsync(app);
        var theirs = await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Moves", Values(("Number", "M-1")), beta));
        theirs.Values.GetValueOrDefault("Customer").ValueKind.ShouldBeOneOf(JsonValueKind.Undefined, JsonValueKind.Null);
        theirs.Display.ShouldBe("M-1 -");

        // a customer that is deleted since is no part of a display rendered after
        (await _host.Admin.DeleteAsync($"{RecordsRoot}/Customers/{acme.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync("Moves", ours.Id, Values(("Number", "M-2"))))).Display.ShouldBe("M-2 -");

        // also when the scope that saves still holds the customer as it was before
        var bolt = await _host.RecordAsync("Customers", ("Name", "Bolt"));
        var held = await _host.RecordAsync("Moves", ("Number", "M-5"), ("Customer", bolt.Id));
        held.Display.ShouldBe("M-5 - Bolt");
        using (CurrentUserScope.Begin(new ImpersonatedUser(_setup.AdminUserId, _setup.TenantId)))
        {
            await using var scope = _host.Services.CreateAsyncScope();
            var customers = _host.Runtime.Current.Find("Customer")!.ClrType;
            (await scope.ServiceProvider.DbContextFor(customers).FindAsync(customers, [bolt.Id], Ct)).ShouldNotBeNull();
            (await _host.Admin.DeleteAsync($"{RecordsRoot}/Customers/{bolt.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
            var changed = await scope.ServiceProvider.GetRequiredService<IDispatcher>().SendAsync(
                new UpdateDynamicRecordCommand("Moves", held.Id, new Dictionary<string, JsonElement> { ["Number"] = JsonSerializer.SerializeToElement("M-6") }), Ct);
            changed.Error.ShouldBeNull();
        }

        (await _host.RowAsync("Move", held.Id))!.Display.ShouldBe("M-6 -");
    }

    [Fact]
    public async Task Two_saves_of_one_unique_value_at_once_are_refused_as_the_check_refuses_them()
    {
        await MovesAsync();
        var after = _host.Services.GetRequiredService<AfterHandler>();

        // another save takes the number after the check of this one and before its save
        after.Then = () => _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-1"));
        await RecordApi.RefusedAsync(await _host.PostRecordAsync("Moves", Values(("Number", "M-1"), ("Volume", 1))), RecordValidation.Unique, "Number");
        (await _host.CountAsync("Moves")).ShouldBe(1);

        // and a change
        var other = await _host.RecordAsync("Moves", ("Number", "M-2"));
        after.Then = () => _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-3"));
        await RecordApi.RefusedAsync(await _host.PutRecordAsync("Moves", other.Id, Values(("Number", "M-3"))), RecordValidation.Unique, "Number");
        (await _host.RowAsync("Move", other.Id))!.GetValue("Number").ShouldBe("M-2");
        (await _host.PutRecordAsync("Moves", other.Id, Values(("Number", "M-4")))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
