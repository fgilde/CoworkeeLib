using System.Net;
using System.Net.Http.Json;
using Coworkee.Application.Authorization;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.DynamicEntities.Domain;
using Coworkee.OData;
using Microsoft.Extensions.DependencyInjection;
using static Coworkee.DynamicEntities.Tests.ActivationTests;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>Who sees the records of a schema: its permissions come and go with it while the app runs, per property and per tenant too.</summary>
public sealed class PermissionTests(DynamicApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private DynamicHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IPermissionDefinitionManager Definitions => _host.Services.GetRequiredService<IPermissionDefinitionManager>();

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _host = await DynamicHost.StartAsync(app, _setup);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_published_schema_defines_its_permissions()
    {
        Definitions.Exists(DynamicEntitiesPermissions.View("Move")).ShouldBeFalse();
        var (viewer, role) = await ViewerAsync();
        // a name no schema defines is granted to nobody (and the administrator's permissions are remembered from here on)
        (await GrantAsync(role, DynamicEntitiesPermissions.View("Move"))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        await _host.PublishAsync("Move", "Moves", Definition(Number), schema => schema.Titles = """{"en":"Moves of goods"}""");
        var id = await _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-1"));

        string[] names = [DynamicEntitiesPermissions.View("Move"), DynamicEntitiesPermissions.Create("Move"), DynamicEntitiesPermissions.Edit("Move"),
            DynamicEntitiesPermissions.Delete("Move"), DynamicEntitiesPermissions.Import("Move"), DynamicEntitiesPermissions.Export("Move")];
        Definitions.All.Where(d => d.Group == DynamicEntitiesPermissions.Group("Move")).Select(d => d.Name).ShouldBe(names, ignoreOrder: true);
        Definitions.Groups.ShouldContain((DynamicEntitiesPermissions.Group("Move"), "Moves of goods"));
        Definitions.Expand([DynamicEntitiesPermissions.Edit("Move")]).ShouldBe([DynamicEntitiesPermissions.Edit("Move"), DynamicEntitiesPermissions.View("Move")], ignoreOrder: true);
        (await _host.As(viewer).GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Microsoft.AspNetCore.TestHost.HostBuilderTestServerExtensions.GetTestClient(_host.App).GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await AllowedAsync(_host, viewer, "type:Move")).ShouldBeFalse();
        (await AllowedAsync(_host, viewer, $"entity:Move:{id}")).ShouldBeFalse();
        // what is no schema is left to the library, which knows no such entity
        (await AllowedAsync(_host, _setup.AdminUserId, "type:Nope")).ShouldBeFalse();
        (await AllowedAsync(_host, _setup.AdminUserId, "entity:Move:")).ShouldBeFalse();

        // granted after the publish, without a restart
        (await GrantAsync(role, DynamicEntitiesPermissions.View("Move"))).EnsureSuccessStatusCode();

        (await _host.JsonAsync("/odata/Moves", _host.As(viewer))).GetProperty("value").GetArrayLength().ShouldBe(1);
        (await AllowedAsync(_host, viewer, "type:Move")).ShouldBeTrue();
        (await AllowedAsync(_host, viewer, $"entity:Move:{id}")).ShouldBeTrue();

        // a second host defines them once it followed, and the grant counts there
        await using var other = await DynamicHost.StartAsync(app, _setup);
        (await other.JsonAsync("/odata/Moves", other.As(viewer))).GetProperty("value").GetArrayLength().ShouldBe(1);
        other.Services.GetRequiredService<IPermissionDefinitionManager>().Exists(DynamicEntitiesPermissions.Export("Move")).ShouldBeTrue();

        // archived: the permissions go with the set
        await _host.ChangeAsync("Move", schema => schema.ArchivedAt = DateTimeOffset.UtcNow);
        Definitions.All.ShouldNotContain(d => d.Group == DynamicEntitiesPermissions.Group("Move"));
        (await AllowedAsync(_host, viewer, "type:Move")).ShouldBeFalse();
        (await AllowedAsync(_host, _setup.AdminUserId, "type:Move")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_schema_that_takes_the_permissions_of_its_owner_defines_none()
    {
        var (viewer, role) = await ViewerAsync();
        await _host.PublishAsync("Move", "Moves", Definition(Number));
        await _host.PublishAsync("Stop", "Stops", Definition(Number, Reference(5, "Move", "Move", belongsTo: true)), schema => schema.PermissionMode = DynamicPermissionMode.Owner);

        Definitions.All.ShouldNotContain(d => d.Group == DynamicEntitiesPermissions.Group("Stop"));
        _host.Services.GetRequiredService<ODataEntityRegistry>().Find("Stops")!.Permission.ShouldBe(DynamicEntitiesPermissions.View("Move"));
        (await _host.As(viewer).GetAsync("/odata/Stops", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await GrantAsync(role, DynamicEntitiesPermissions.View("Move"))).EnsureSuccessStatusCode();

        (await _host.As(viewer).GetAsync("/odata/Stops", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await AllowedAsync(_host, viewer, "type:Stop")).ShouldBeTrue();

        // the owner is archived: its permissions stay defined while a served set uses them
        await _host.ChangeAsync("Move", schema => schema.ArchivedAt = DateTimeOffset.UtcNow);
        Definitions.Exists(DynamicEntitiesPermissions.View("Move")).ShouldBeTrue();
        (await _host.As(viewer).GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await _host.As(viewer).GetAsync("/odata/Stops", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await AllowedAsync(_host, viewer, "type:Stop")).ShouldBeTrue();
    }

    [Fact]
    public async Task A_property_with_a_read_permission_is_denied_without_it()
    {
        var (viewer, role) = await ViewerAsync();
        var price = Property(4, "Price", DynamicPropertyType.Money) with { ReadPermission = DynamicEntitiesPermissions.Schemas.Manage };
        await _host.PublishAsync("Move", "Moves", Definition(Number, price));
        await _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-1"), ("Price", 12.5m), ("PriceCurrency", "EUR"));
        (await GrantAsync(role, DynamicEntitiesPermissions.View("Move"))).EnsureSuccessStatusCode();

        (await _host.As(viewer).GetAsync("/odata/Moves?$select=Price", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await _host.As(viewer).GetAsync("/odata/Moves?$filter=PriceCurrency eq 'EUR'", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var row = (await _host.JsonAsync("/odata/Moves", _host.As(viewer))).GetProperty("value")[0];
        row.GetProperty("Number").GetString().ShouldBe("M-1");
        row.EnumerateObject().Select(p => p.Name).ShouldNotContain(n => n.StartsWith("Price", StringComparison.Ordinal));
        (await _host.JsonAsync("/odata/Moves?$select=Price,PriceCurrency")).GetProperty("value")[0].GetProperty("PriceCurrency").GetString().ShouldBe("EUR");

        // the property left the schema, the column holds the values of the records before: it stays behind its permission
        await _host.PublishAsync("Move", "Moves", Definition(Number));

        var later = (await _host.JsonAsync("/odata/Moves", _host.As(viewer))).GetProperty("value")[0];
        later.EnumerateObject().Select(p => p.Name).ShouldNotContain(n => n.StartsWith("Price", StringComparison.Ordinal));
        (await _host.As(viewer).GetAsync("/odata/Moves?$select=Price_Old", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await _host.JsonAsync("/odata/Moves")).GetProperty("value")[0].GetProperty("Price_Old").GetDecimal().ShouldBe(12.5m);
    }

    [Fact]
    public async Task A_schema_limited_to_another_tenant_shows_no_rows()
    {
        await _host.PublishAsync("Move", "Moves", Definition(Number));
        await _host.PublishAsync("Trip", "Trips", Definition(Number, Reference(5, "Move", "Move")));
        var move = await _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-1"));
        await _host.SaveAsync("Trip", _setup.TenantId, ("Number", "T-1"), ("Move", move));

        await _host.ChangeAsync("Move", schema => schema.TenantIds = $"[\"{Guid.NewGuid()}\"]");

        (await _host.JsonAsync("/odata/Moves")).GetProperty("value").GetArrayLength().ShouldBe(0);
        (await _host.Admin.GetAsync($"/odata/Moves({move})", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await AllowedAsync(_host, _setup.AdminUserId, "type:Move")).ShouldBeFalse();
        // nor through a set the tenant has
        (await _host.JsonAsync("/odata/Trips?$expand=Move")).GetProperty("value")[0].GetProperty("Move").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);

        await _host.ChangeAsync("Move", schema => schema.TenantIds = $"[\"{_setup.TenantId}\"]");
        (await _host.JsonAsync("/odata/Moves")).GetProperty("value").GetArrayLength().ShouldBe(1);
        (await AllowedAsync(_host, _setup.AdminUserId, "type:Move")).ShouldBeTrue();

        // a list that cannot be read, and a feature in an app that has no features: nobody
        await _host.ChangeAsync("Move", schema => schema.TenantIds = "nonsense");
        (await _host.JsonAsync("/odata/Moves")).GetProperty("value").GetArrayLength().ShouldBe(0);
        await _host.ChangeAsync("Move", schema => (schema.TenantIds, schema.Feature) = (null, "Logistics"));
        (await _host.JsonAsync("/odata/Moves")).GetProperty("value").GetArrayLength().ShouldBe(0);
        (await AllowedAsync(_host, _setup.AdminUserId, "type:Move")).ShouldBeFalse();
    }

    private async Task<(Guid User, Guid Role)> ViewerAsync()
    {
        var role = (await (await _host.Admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest($"Viewers {Guid.NewGuid():N}", null), Ct)).Content.ReadFromJsonAsync<Guid>(Ct));
        var user = (await (await _host.Admin.PostAsJsonAsync("/api/v1/identity/users",
            new CreateUserRequest($"viewer-{Guid.NewGuid():N}@acme.test", "Passw0rd!x", null, null, RoleIds: [role]), Ct)).Content.ReadFromJsonAsync<UserDto>(Ct))!;
        return (user.Id, role);
    }

    private Task<HttpResponseMessage> GrantAsync(Guid role, params string[] names) =>
        _host.Admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Role/{role}", new NameListRequest(names), Ct);
}
