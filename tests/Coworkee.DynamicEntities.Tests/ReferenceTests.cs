using System.Net;
using System.Net.Http.Json;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.DynamicEntities.Records;
using static Coworkee.DynamicEntities.Tests.RecordApi;
using static Coworkee.DynamicEntities.Tests.SchemaApi;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>References: to a schema a navigation of the set, to a set of the app's code a key with a title lookup.</summary>
public sealed class ReferenceTests(DynamicApp app) : IAsyncLifetime
{
    private const string Lookup = $"{RecordsRoot}/lookup";

    private SetupResultDto _setup = null!;
    private DynamicHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _host = await StartAsync(app, _setup);
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsJsonAsync(Root, Request("Customer", "Customers") with { DisplayTemplate = "{{Name}}" }, Json, Ct));
        await _host.PublishedAsync("Customer", "Customers", Definition(Property(1, "Name", DynamicPropertyType.Text)));
        await _host.PublishedAsync("Trip", "Trips", Definition(
            Property(1, "Number", DynamicPropertyType.Text), Reference(2, "Customer", "Customer"), Reference(3, "Responsible", "Users")));
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    private async Task<List<ReferenceTitleDto>> TitlesAsync(string query, HttpClient? client = null) =>
        await OkAsync<List<ReferenceTitleDto>>(await (client ?? _host.Admin).GetAsync($"{Lookup}/{query}", Ct));

    [Fact]
    public async Task A_reference_to_a_dynamic_schema_expands()
    {
        var acme = await _host.RecordAsync("Customers", ("Name", "Acme"));
        var other = await _host.RecordAsync("Customers", ("Name", "Other"));
        await _host.RecordAsync("Trips", ("Number", "T-1"), ("Customer", acme.Id));
        await _host.RecordAsync("Trips", ("Number", "T-2"), ("Customer", other.Id));

        var expanded = (await _host.JsonAsync("/odata/Trips?$orderby=Number&$expand=Customer($select=Display)")).GetProperty("value");
        expanded.EnumerateArray().Select(t => t.GetProperty("Customer").GetProperty("Display").GetString()).ShouldBe(["Acme", "Other"]);
        (await _host.JsonAsync("/odata/Trips?$filter=Customer/Name eq 'Acme'")).GetProperty("value").EnumerateArray()
            .Select(t => t.GetProperty("Number").GetString()).ShouldBe(["T-1"]);
    }

    [Fact]
    public async Task A_reference_to_a_compiled_set_is_a_key_with_a_title_lookup()
    {
        var trip = await _host.RecordAsync("Trips", ("Number", "T-1"), ("Responsible", _setup.AdminUserId));

        // a key and no navigation: the users live in another database context
        (await _host.JsonAsync("/odata/Trips")).GetProperty("value")[0].GetProperty("ResponsibleId").GetGuid().ShouldBe(_setup.AdminUserId);
        var metadata = await _host.Admin.GetStringAsync("/odata/$metadata", Ct);
        metadata.ShouldContain("Name=\"ResponsibleId\"");
        metadata.ShouldNotContain("NavigationProperty Name=\"Responsible\"");
        metadata.ShouldContain("NavigationProperty Name=\"Customer\"");

        // the title of the key, and what can be chosen
        (await TitlesAsync($"Users?ids={_setup.AdminUserId}")).ShouldBe([new(_setup.AdminUserId, "admin@acme.test")]);
        (await TitlesAsync("Users?search=admin@acme")).ShouldBe([new(_setup.AdminUserId, "admin@acme.test")]);
        (await TitlesAsync("Users?search=nobody-of-that-name")).ShouldBeEmpty();
        (await TitlesAsync($"Users?ids={Guid.NewGuid()}")).ShouldBeEmpty();

        // a set the user may not read tells nothing, neither does a signed-out caller; what is no set is none
        var viewer = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Trip")));
        (await TitlesAsync($"Users?ids={_setup.AdminUserId}", viewer)).ShouldBeEmpty();
        (await TitlesAsync("Users", viewer)).ShouldBeEmpty();
        (await Microsoft.AspNetCore.TestHost.HostBuilderTestServerExtensions.GetTestClient(_host.App).GetAsync($"{Lookup}/Users", Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await SchemaApi.RefusedAsync(await _host.Admin.GetAsync($"{Lookup}/Nothing", Ct), HttpStatusCode.NotFound, RecordHandlers.SetNotFoundCode);
        (await _host.Admin.GetAsync($"{Lookup}/Users?top=0", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // a user that does not exist is no value of the reference
        await RecordApi.RefusedAsync(await _host.PutRecordAsync("Trips", trip.Id, Values(("Responsible", Guid.NewGuid()))), RecordValidation.ReferenceNotFound, "Responsible");
    }

    [Fact]
    public async Task The_lookup_of_a_schema_gives_the_display_of_the_records_the_user_sees()
    {
        var acme = await _host.RecordAsync("Customers", ("Name", "Acme"));
        var zeta = await _host.RecordAsync("Customers", ("Name", "Zeta"));
        var beta = await _host.OtherTenantAsync(app);
        var theirs = await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Customers", Values(("Name", "Acme of Beta")), beta));

        // by the key of the schema or by its set, in the order of the display
        (await TitlesAsync("Customer")).ShouldBe([new(acme.Id, "Acme"), new(zeta.Id, "Zeta")]);
        (await TitlesAsync("Customers?search=zet")).ShouldBe([new(zeta.Id, "Zeta")]);
        (await TitlesAsync("Customers?top=1")).ShouldBe([new(acme.Id, "Acme")]);
        (await TitlesAsync($"Customers?ids={zeta.Id}&ids={acme.Id}&ids={theirs.Id}")).ShouldBe([new(acme.Id, "Acme"), new(zeta.Id, "Zeta")]);

        // each tenant its own
        (await TitlesAsync("Customers", beta)).ShouldBe([new(theirs.Id, "Acme of Beta")]);
        (await TitlesAsync($"Customers?ids={acme.Id}", beta)).ShouldBeEmpty();

        // without the view permission of the target nothing, also for a key that is known
        var viewer = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Trip")));
        (await TitlesAsync($"Customers?ids={acme.Id}", viewer)).ShouldBeEmpty();

        // an archived schema is no set: its records are named by nobody new
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsync($"{Root}/Customer/archive", null, Ct));
        (await TitlesAsync("Customer")).ShouldBeEmpty();
    }
}
