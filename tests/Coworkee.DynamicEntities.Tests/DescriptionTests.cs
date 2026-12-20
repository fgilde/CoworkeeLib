using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using static Coworkee.DynamicEntities.Tests.RecordApi;
using static Coworkee.DynamicEntities.Tests.SchemaApi;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary><c>GET /api/v1/dynamic/schemas</c>: what a client builds its row types, lists and dialogs from.</summary>
public sealed class DescriptionTests(DynamicApp app) : IAsyncLifetime
{
    private const string Route = "/api/v1/dynamic/schemas";

    private SetupResultDto _setup = null!;
    private DynamicHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _host = await StartAsync(app, _setup);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_user_gets_the_schemas_they_may_view_without_the_properties_they_may_not_read()
    {
        var number = Property(1, "Number", DynamicPropertyType.Text);
        var volume = Property(2, "Volume", DynamicPropertyType.Number);
        var cost = Property(7, "Cost", DynamicPropertyType.Money) with { ReadPermission = DynamicEntitiesPermissions.Schemas.Manage };
        await _host.PublishedAsync("Customer", "Customers", Definition(Property(3, "Name", DynamicPropertyType.Text)));
        // files are no member of the record type: only the permission says who may know of them
        var papers = Property(8, "Papers", DynamicPropertyType.Files) with { ReadPermission = DynamicEntitiesPermissions.Schemas.Manage };
        await _host.PublishedAsync("Move", "Moves", Definition(number, volume, cost, Reference(4, "Customer", "Customer"), papers));
        // version 2 retypes Volume: the records of version 1 keep their column under another member
        (await _host.DraftAsync("Move", Definition(number, volume with { Type = DynamicPropertyType.Text }, cost, Reference(4, "Customer", "Customer"), papers))).EnsureSuccessStatusCode();
        (await _host.PublishDraftAsync("Move")).EnsureSuccessStatusCode();

        var all = await OkAsync<DynamicSchemaDescriptionDto[]>(await _host.Admin.GetAsync(Route, Ct));
        all.Select(s => s.Key).ShouldBe(["Customer", "Move"], ignoreOrder: true);
        var move = all.Single(s => s.Key == "Move");
        (move.EntitySet, move.CurrentVersion, move.Titles["en"]).ShouldBe(("Moves", 2, "Move"));
        move.Permissions.ShouldBe(new DynamicSchemaPermissionsDto("Dynamic.Move.View", "Dynamic.Move.Create", "Dynamic.Move.Edit", "Dynamic.Move.Delete", "Dynamic.Move.Import", "Dynamic.Move.Export"));
        move.Versions.Select(v => v.Number).ShouldBe([1, 2]);
        var (first, second) = (move.Versions[0], move.Versions[1]);
        second.Definition.Properties.Select(p => p.Name).ShouldBe(["Number", "Volume", "Cost", "Customer", "Papers"]);
        (second.Members[number.Id], second.Members[volume.Id], second.Members[cost.Id], second.Members[new Guid(4, 0, 0, [0, 0, 0, 0, 0, 0, 0, 1])]).ShouldBe(("Number", "Volume", "Cost", "CustomerId"));
        // the member of the old column is the one the record type has for it
        var old = first.Members[volume.Id];
        old.ShouldNotBe("Volume");
        _host.Runtime.Current.Find("Move")!.ClrType.GetProperty(old)!.PropertyType.ShouldBe(typeof(decimal?));
        move.Columns.Count.ShouldBe(5);

        // with View alone: only that schema, and nothing of the property they may not read
        var viewer = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Move")));
        var theirs = (await OkAsync<DynamicSchemaDescriptionDto[]>(await viewer.GetAsync(Route, Ct))).ShouldHaveSingleItem();
        theirs.Key.ShouldBe("Move");
        theirs.Versions.ShouldAllBe(v => v.Definition.Properties.All(p => p.Name != "Cost" && p.Name != "Papers") && !v.Members.ContainsKey(cost.Id));
        theirs.Columns.ShouldAllBe(c => c.PropertyId != cost.Id);
        theirs.Columns.Count.ShouldBe(4);

        // without any: none; signed out: 401
        (await OkAsync<DynamicSchemaDescriptionDto[]>(await _host.As(await _host.UserAsync()).GetAsync(Route, Ct))).ShouldBeEmpty();
        (await Microsoft.AspNetCore.TestHost.HostBuilderTestServerExtensions.GetTestClient(_host.App).GetAsync(Route, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
