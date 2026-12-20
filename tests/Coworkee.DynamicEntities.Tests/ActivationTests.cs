using System.Net;
using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>
/// A published schema is an entity set of the library on the host that published it, without a restart (the spike's S3, S4, S5, S7 and S8 on the
/// real types), and nothing a schema can be stops the app or the other schemas.
/// </summary>
public sealed class ActivationTests(DynamicApp app) : IAsyncLifetime
{
    private static readonly string[] BaseMembers =
        ["Id", "CreatedAt", "CreatedBy", "ModifiedAt", "ModifiedBy", "TenantId", "IsDeleted", "DeletedAt", "DeletedBy", "Version", "SchemaVersion", "OwnerId", "Display"];

    private SetupResultDto _setup = null!;
    private DynamicHost _host = null!;

    internal static DynamicPropertyDefinition Number => Property(1, "Number", DynamicPropertyType.Text);

    internal static DynamicPropertyDefinition Volume => Property(2, "Volume", DynamicPropertyType.Number);

    internal static DynamicPropertyDefinition Reference => Property(3, "Reference", DynamicPropertyType.Text);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _host = await DynamicHost.StartAsync(app, _setup, configure: builder =>
        {
            // names the app's code took after schemas of these names were made
            builder.Services.AddODataEntity<DynamicSchemaJob>("Blocked", null);
            builder.Services.AddSingleton<IEntitySetNameReservation>(new Reserved("Ledger"));
        });
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_published_schema_answers_the_real_pipeline()
    {
        (await _host.Admin.GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        await PublishAndSeedAsync();

        var page = await _host.JsonAsync("/odata/Moves?$filter=Volume gt 5&$orderby=Number desc&$select=Number");
        page.GetProperty("value").EnumerateArray().Select(r => r.GetProperty("Number").GetString()).ShouldBe(["M-3", "M-2"]);
        (await _host.JsonAsync("/odata/Moves?$apply=groupby((Number),aggregate($count as N))")).GetProperty("value").GetArrayLength().ShouldBe(3);
        (await _host.JsonAsync("/odata/Moves?$search=M-2")).GetProperty("value").GetArrayLength().ShouldBe(1);
        var id = (await _host.JsonAsync("/odata/Moves?$filter=Number eq 'M-2'")).GetProperty("value")[0].GetProperty("Id").GetGuid();
        var one = await _host.JsonAsync($"/odata/Moves({id})");
        one.GetProperty("Number").GetString().ShouldBe("M-2");

        // the record shows the members of its schema and the base members of a record, nothing of the type's own machinery
        one.EnumerateObject().Select(p => p.Name).Where(n => !n.StartsWith('@')).ShouldBe([.. BaseMembers, "Number", "Volume"], ignoreOrder: true);
        var metadata = await (await _host.Admin.GetAsync("/odata/$metadata", Ct)).Content.ReadAsStringAsync(Ct);
        metadata.ShouldContain("EntitySet Name=\"Moves\"");
        var type = System.Xml.Linq.XDocument.Parse(metadata).Descendants().Single(e => e.Name.LocalName == "EntityType" && e.Attribute("Name")!.Value == "Move");
        type.Elements().Where(e => e.Name.LocalName is "Property" or "NavigationProperty").Select(e => e.Attribute("Name")!.Value)
            .ShouldBe([.. BaseMembers, "Number", "Volume"], ignoreOrder: true);

        var registration = _host.Services.GetRequiredService<ODataEntityRegistry>().Find("Moves")!;
        (registration.Permission, registration.DisplayName).ShouldBe((DynamicEntitiesPermissions.View("Move"), "Moves of goods"));
        registration.HiddenProperties.ShouldBe(["ChildVersions"]);
    }

    [Fact]
    public async Task A_property_added_by_a_publish_is_queryable()
    {
        await PublishAndSeedAsync();
        (await _host.Admin.GetAsync("/odata/Moves?$filter=Reference eq 'R-1'", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var before = _host.Runtime.Current.Find("Move")!.ClrType;

        await _host.PublishAsync("Move", "Moves", Definition(Number, Volume, Reference));
        await _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-4"), ("Reference", "R-1"));

        (await _host.JsonAsync("/odata/Moves?$filter=Reference eq 'R-1'&$select=Reference")).GetProperty("value").GetArrayLength().ShouldBe(1);
        (await _host.JsonAsync("/odata/Moves?$count=true")).GetProperty("@odata.count").GetInt32().ShouldBe(4);
        _host.Runtime.Current.Find("Move")!.ClrType.ShouldNotBe(before);
        // a publish that changes no shape keeps the type and the registry: nothing is built again
        var version = _host.Services.GetRequiredService<ODataEntityRegistry>().Version;
        await _host.PublishAsync("Move", "Moves", Definition(Number, Volume, Reference with { MaxLength = 20 }));
        _host.Services.GetRequiredService<ODataEntityRegistry>().Version.ShouldBe(version);
        _host.Runtime.Current.Generation.ShouldBe(3);
    }

    [Fact]
    public async Task A_save_writes_audit_and_realtime_and_a_publish_signals_every_tenant()
    {
        await _host.PublishAsync("Move", "Moves", Definition(Number, Volume with { ReadPermission = "Prices.See" }));
        // schemas belong to the installation: the signal has no tenant in its group, whoever published
        _host.Realtime.Published.ShouldContain(m => m.Topic == DynamicEntitiesTopics.Schemas && m.Type == RealtimeEventTypes.Signal);
        Coworkee.Realtime.RealtimeGroups.For(Guid.NewGuid(), DynamicEntitiesTopics.Schemas).ShouldBe(DynamicEntitiesTopics.Schemas);
        _host.Realtime.Published.Clear();

        var id = await _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-1"), ("Volume", 2m));

        var entry = (await app.WithDbAsync(db => db.Set<AuditEntry>().AsNoTracking().IgnoreQueryFilters().Where(e => e.EntityType == "Move").ToListAsync(Ct))).ShouldHaveSingleItem();
        (entry.EntityId, entry.Action, entry.TenantId).ShouldBe((id.ToString(), AuditAction.Created, _setup.TenantId));
        var sent = _host.Realtime.Published.Where(m => m.Type == RealtimeEventTypes.EntityChanged).ToList();
        sent.Select(m => m.Topic).ShouldBe([RealtimeTopics.Type("Move"), RealtimeTopics.Entity("Move", id.ToString())], ignoreOrder: true);
        sent.ShouldAllBe(m => m.TenantId == _setup.TenantId);
        // as for compiled entities: the id and names, never a value, so a property behind a read permission is not sent to anyone
        sent.ShouldAllBe(m => !JsonSerializer.Serialize(m.Payload, JsonSerializerOptions.Web).Contains("M-1") && m.Payload is EntityChangedPayload);
    }

    [Fact]
    public async Task Tenant_and_soft_delete_filters_apply()
    {
        await PublishAndSeedAsync();
        var elsewhere = Guid.NewGuid();
        await _host.SaveAsync("Move", elsewhere, ("Number", "M-other"));
        var gone = await _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-gone"));
        await _host.InScopeAsync(_setup.TenantId, async services =>
        {
            var set = _host.Runtime.Current.Find("Move")!;
            var db = services.DbContextFor(set.ClrType);
            db.Remove(await db.FindAsync(set.ClrType, [gone], Ct) ?? throw new InvalidOperationException());
            await services.GetRequiredService<Coworkee.Application.IUnitOfWork>().SaveChangesAsync(Ct);
            return 0;
        });

        var page = await _host.JsonAsync("/odata/Moves?$orderby=Number&$count=true");

        page.GetProperty("value").EnumerateArray().Select(r => r.GetProperty("Number").GetString()).ShouldBe(["M-1", "M-2", "M-3"]);
        page.GetProperty("@odata.count").GetInt32().ShouldBe(3);
        (await CountAsync("Moves")).ShouldBe(5);
    }

    /// <summary>Review focus 5.</summary>
    [Fact]
    public async Task A_request_in_flight_on_the_old_type_completes_after_a_publish()
    {
        await PublishAndSeedAsync();
        (_host.Hold.Entered, _host.Hold.Release) = (new(), new());
        var flying = _host.JsonAsync("/odata/Moves?$orderby=Number");
        await _host.Hold.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        var release = _host.Hold.Release;
        _host.Hold.Release = null;

        await _host.PublishAsync("Move", "Moves", Definition(Number, Volume, Reference));
        release.SetResult();

        // routed before the publish: its type, its model, its rows
        var rows = (await flying).GetProperty("value").EnumerateArray().ToList();
        rows.Select(r => r.GetProperty("Number").GetString()).ShouldBe(["M-1", "M-2", "M-3"]);
        rows.Any(r => r.EnumerateObject().Any(p => p.Name == "Reference")).ShouldBeFalse();
        (await _host.JsonAsync("/odata/Moves?$orderby=Number")).GetProperty("value")[0].TryGetProperty("Reference", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task An_archived_schema_leaves_the_registry_and_keeps_its_table()
    {
        await PublishAndSeedAsync();
        await _host.PublishAsync("Trip", "Trips", Definition(Number, Reference(5, "Move", "Move")));
        var move = (await _host.JsonAsync("/odata/Moves?$filter=Number eq 'M-1'")).GetProperty("value")[0].GetProperty("Id").GetGuid();
        await _host.SaveAsync("Trip", _setup.TenantId, ("Number", "T-1"), ("Move", move));
        (await _host.JsonAsync("/odata/Trips?$expand=Move")).GetProperty("value")[0].GetProperty("Move").GetProperty("Number").GetString().ShouldBe("M-1");
        var trip = _host.Runtime.Current.Find("Trip")!.ClrType;

        await _host.ChangeAsync("Move", schema => schema.ArchivedAt = DateTimeOffset.UtcNow);

        (await _host.Admin.GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CountAsync("Moves")).ShouldBe(3);
        (await (await _host.Admin.GetAsync("/odata/$metadata", Ct)).Content.ReadAsStringAsync(Ct)).ShouldNotContain("EntitySet Name=\"Moves\"");
        // what refers to it keeps its type, its key and the value in it; the way to the archived records is gone
        _host.Runtime.Current.Find("Trip")!.ClrType.ShouldBe(trip);
        (await _host.JsonAsync("/odata/Trips")).GetProperty("value")[0].GetProperty("MoveId").GetGuid().ShouldBe(move);
        (await _host.Admin.GetAsync("/odata/Trips?$expand=Move", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        _host.Services.GetRequiredService<Coworkee.Application.Authorization.IPermissionDefinitionManager>().Exists(DynamicEntitiesPermissions.View("Move")).ShouldBeFalse();

        // and back
        await _host.ChangeAsync("Move", schema => schema.ArchivedAt = null);
        (await _host.JsonAsync("/odata/Trips?$expand=Move")).GetProperty("value")[0].GetProperty("Move").GetProperty("Number").GetString().ShouldBe("M-1");
    }

    [Fact]
    public async Task One_schema_that_cannot_be_read_never_stops_the_others()
    {
        await PublishAndSeedAsync();
        await _host.PublishAsync("Trip", "Trips", Definition(Number));
        await _host.PublishAsync("Tour", "Tours", Definition(Number));
        await _host.PublishAsync("Load", "Loads", Definition(Number));
        await _host.SaveAsync("Trip", _setup.TenantId, ("Number", "T-1"));

        // written by a newer library (a format and a type this one does not know), and text that is none
        await BreakAsync("Trip", definition: """{"format":2,"properties":[{"id":"00000001-0000-0000-0000-000000000001","name":"Number","type":"Hologram"}]}""");
        await BreakAsync("Tour", definition: "{ no json");
        await BreakAsync("Load", columns: "[{]");
        await BumpAsync();
        await _host.Runtime.EnsureCurrentAsync(Ct);

        // this host had them: they stay as they were, the others are untouched
        (await _host.JsonAsync("/odata/Trips")).GetProperty("value").GetArrayLength().ShouldBe(1);
        (await _host.JsonAsync("/odata/Moves")).GetProperty("value").GetArrayLength().ShouldBe(3);
        _host.Logs.Lines.Count(l => l.Contains("cannot be built as it is stored")).ShouldBe(3);
        foreach (var key in new[] { "Trip", "Tour", "Load" })
        {
            _host.Logs.Lines.ShouldContain(l => l.Contains($"'{key}' cannot be built") && l.Contains("it stays as it was"));
        }

        // a host that starts with them: they are not served, the others are, and the app starts
        await using var fresh = await DynamicHost.StartAsync(app, _setup);
        (await fresh.JsonAsync("/odata/Moves")).GetProperty("value").GetArrayLength().ShouldBe(3);
        foreach (var set in new[] { "Trips", "Tours", "Loads" })
        {
            (await fresh.Admin.GetAsync("/odata/" + set, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        fresh.Logs.Lines.ShouldContain(l => l.Contains("'Trip' cannot be built") && l.Contains("it is not served") && l.Contains(DynamicDefinitionJson.NewerCode));
        fresh.Logs.Lines.ShouldContain(l => l.Contains("'Load' cannot be built") && l.Contains("it is not served"));
    }

    [Fact]
    public async Task A_name_the_apps_code_took_meanwhile_isolates_that_schema()
    {
        await _host.PublishAsync("Move", "Moves", Definition(Number));
        // made when the names were free (rows as an older deployment left them)
        await _host.PublishAsync("Block", "Blocked", Definition(Number));
        await _host.PublishAsync("DynamicSchemaJob", "Jobs", Definition(Number));
        await _host.PublishAsync("Ledger", "Ledgers", Definition(Number));
        await _host.PublishAsync("Role", "DynamicRoles", Definition(Number));
        // points to one of them
        await _host.PublishAsync("Trip", "Trips", Definition(Number, Reference(5, "Ledger", "Ledger")));

        (await _host.JsonAsync("/odata/Moves")).GetProperty("value").GetArrayLength().ShouldBe(0);
        _host.Services.GetRequiredService<ODataEntityRegistry>().Find("Blocked")!.EntityType.ShouldBe(typeof(DynamicSchemaJob));
        _host.Services.GetRequiredService<ODataEntityRegistry>().Find("Jobs").ShouldBeNull();
        _host.Services.GetRequiredService<ODataEntityRegistry>().Find("Ledgers").ShouldBeNull();
        _host.Logs.Lines.ShouldContain(l => l.Contains("'Block' is not served") && l.Contains("the app's code has an entity set 'Blocked'"));
        _host.Logs.Lines.ShouldContain(l => l.Contains("'DynamicSchemaJob' is not served") && l.Contains("the app's code has an entity 'DynamicSchemaJob'"));
        _host.Logs.Lines.ShouldContain(l => l.Contains("'Ledger' is not served") && l.Contains("reads the name 'Ledger'"));
        // nobody follows a schema that is not served
        (await AllowedAsync(_host, _setup.AdminUserId, "type:Ledger")).ShouldBeFalse();
        (await AllowedAsync(_host, _setup.AdminUserId, "type:Move")).ShouldBeTrue();
        // but the topic of an entity of the app's code stays that entity's: the schema of its name takes nothing from it
        _host.Logs.Lines.ShouldContain(l => l.Contains("'Role' is not served") && l.Contains("the app's code has an entity 'Role'"));
        (await AllowedAsync(_host, _setup.AdminUserId, "type:Role")).ShouldBeTrue();
        (await AllowedAsync(_host, _setup.AdminUserId, $"entity:Role:{Guid.NewGuid()}")).ShouldBeTrue();
        // and nothing leads to a schema that is no set
        (await _host.Admin.GetAsync("/odata/$metadata", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await _host.JsonAsync("/odata/Trips")).GetProperty("value").GetArrayLength().ShouldBe(0);
        (await _host.Admin.GetAsync("/odata/Trips?$expand=Ledger", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        _host.Services.GetRequiredService<ODataEntityRegistry>().Find("Trips")!.HiddenProperties.ShouldContain("Ledger");
    }

    [Fact]
    public async Task The_app_starts_and_serves_while_the_tables_cannot_be_read()
    {
        await PublishAndSeedAsync();
        var table = await app.WithDbAsync(db => Task.FromResult(db.Model.FindEntityType(typeof(DynamicEntityState))!.GetTableName()!));
        string Rename(string from, string to) => app.Provider == Coworkee.Contracts.Configuration.DatabaseProviders.SqlServer
            ? $"EXEC sp_rename 'cw.{from}', '{to}'"
            : app.Provider == Coworkee.Contracts.Configuration.DatabaseProviders.Sqlite ? $"ALTER TABLE \"{from}\" RENAME TO \"{to}\"" : $"ALTER TABLE cw.\"{from}\" RENAME TO \"{to}\"";
        await app.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(Rename(table, "Away")));
        try
        {
            // as before the migration that adds the tables: the host starts, serves the app's own sets and says so once
            await using var fresh = await DynamicHost.StartAsync(app, _setup, poll: 0.1);
            (await fresh.Admin.GetAsync("/odata/$metadata", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await fresh.Admin.GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
            await Task.Delay(500, Ct);
            fresh.Logs.Lines.Count(l => l.Contains("The schemas of the dynamic entities cannot be read")).ShouldBe(1);

            // a host that has its sets keeps them while the database does not answer for the schemas
            (await _host.JsonAsync("/odata/Moves")).GetProperty("value").GetArrayLength().ShouldBe(3);

            // the tables are there again: the host follows by itself
            await app.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(Rename("Away", table)));
            await WaitAsync(() => fresh.Runtime.Current.Generation == 1);
            (await fresh.JsonAsync("/odata/Moves")).GetProperty("value").GetArrayLength().ShouldBe(3);
        }
        finally
        {
            await app.WithDbAsync(async db => await db.Database.SqlQueryRaw<int>(app.Provider == Coworkee.Contracts.Configuration.DatabaseProviders.SqlServer
                    ? "SELECT COUNT(*) AS Value FROM sys.tables WHERE name = 'Away'"
                    : app.Provider == Coworkee.Contracts.Configuration.DatabaseProviders.Sqlite ? "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE name = 'Away'"
                    : "SELECT COUNT(*)::int AS \"Value\" FROM information_schema.tables WHERE table_name = 'Away'").SingleAsync(Ct) == 1
                ? await db.Database.ExecuteSqlRawAsync(Rename("Away", table))
                : 0);
        }
    }

    [Fact]
    public async Task A_request_that_meets_a_change_of_the_schemas_is_a_conflict_never_an_error()
    {
        await PublishAndSeedAsync();
        await _host.PublishAsync("Move", "Moves", Definition(Number, Volume, Reference));

        // a record type no snapshot of the host has any more
        _host.Hold.Throw = new DynamicSchemaChangedException();
        await ConflictAsync(await _host.Admin.GetAsync("/odata/Moves", Ct));

        // another host removed a column this one still maps, after the request was routed
        (_host.Hold.Entered, _host.Hold.Release) = (new(), new());
        var flying = _host.Admin.GetAsync("/odata/Moves?$orderby=Number", Ct);
        await _host.Hold.Entered.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        var release = _host.Hold.Release;
        _host.Hold.Release = null;
        // what "remove unused columns" on another host leaves: the column is gone, the generation raised
        await app.WithDbAsync(db => db.Database.ExecuteSqlRawAsync($"ALTER TABLE {app.RecordTable("Moves")} DROP COLUMN \"Reference\""));
        var columns = DynamicDefinitionJson.SerializeColumns([.. _host.Runtime.Current.Find("Move")!.Columns.Where(c => c.Name != "Reference")]);
        await BreakAsync("Move", columns: columns);
        await BumpAsync();

        release.SetResult();
        await ConflictAsync(await flying);
        // sent again, it is answered
        (await _host.JsonAsync("/odata/Moves")).GetProperty("value").GetArrayLength().ShouldBe(3);

        // a column that is missing while the host is not behind is an error of its own, not a conflict
        _host.Hold.Throw = new InvalidOperationException("boom");
        (await _host.Admin.GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
    }

    [Fact]
    public async Task A_host_follows_a_publish_without_a_request()
    {
        await using var other = await DynamicHost.StartAsync(app, _setup, poll: 0.2);

        await PublishAndSeedAsync();

        await WaitAsync(() => other.Runtime.Served("Move") is not null);
        other.Services.GetRequiredService<ODataEntityRegistry>().Find("Moves").ShouldNotBeNull();
        (await AllowedAsync(other, _setup.AdminUserId, "type:Move")).ShouldBeTrue();
    }

    internal static async Task<bool> AllowedAsync(DynamicHost host, Guid userId, string topic, Guid? tenantId = null)
    {
        using var actor = Coworkee.Core.Security.CurrentUserScope.Begin(new Coworkee.Core.Security.ImpersonatedUser(userId, tenantId ?? host.TenantId));
        await using var scope = host.Services.CreateAsyncScope();
        // as the hub asks: the first authorizer that handles the topic
        return scope.ServiceProvider.GetServices<Coworkee.Realtime.IRealtimeTopicAuthorizer>().FirstOrDefault(a => a.Handles(topic)) is { } authorizer
            && await authorizer.AuthorizeAsync(topic, Ct);
    }

    internal static async Task WaitAsync(Func<bool> done)
    {
        for (var i = 0; i < 300 && !done(); i++)
        {
            await Task.Delay(100, Ct);
        }

        done().ShouldBeTrue();
    }

    private static async Task ConflictAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict, body);
        JsonDocument.Parse(body).RootElement.GetProperty("code").GetString().ShouldBe(DynamicSchemaChangedException.Code);
    }

    private async Task PublishAndSeedAsync()
    {
        await _host.PublishAsync("Move", "Moves", Definition(Number with { Searchable = true }, Volume), schema => schema.Titles = """{"en":"Moves of goods"}""");
        foreach (var (number, volume) in new[] { ("M-1", 2m), ("M-2", 7m), ("M-3", 9m) })
        {
            await _host.SaveAsync("Move", _setup.TenantId, ("Number", number), ("Volume", volume));
        }
    }

    private Task<int> CountAsync(string set) => app.WithDbAsync(db => db.Database.SqlQueryRaw<int>($"SELECT COUNT(*) AS \"Value\" FROM {app.RecordTable(set)}").SingleAsync(Ct));

    private Task<int> BreakAsync(string key, string? definition = null, string? columns = null) => app.WithDbAsync(async db =>
    {
        var schema = await db.Set<DynamicSchema>().SingleAsync(s => s.Key == key, Ct);
        return definition is not null
            ? await db.Set<DynamicSchemaVersion>().Where(v => v.SchemaId == schema.Id).ExecuteUpdateAsync(v => v.SetProperty(x => x.Definition, definition), Ct)
            : await db.Set<DynamicSchema>().Where(s => s.Id == schema.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.Columns, columns), Ct);
    });

    private Task<long> BumpAsync() => app.WithDbAsync(db => _host.Runtime.BumpAsync(db, Ct));

    private sealed class Reserved(string name) : IEntitySetNameReservation
    {
        public bool IsTaken(string candidate) => string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase);
    }
}
