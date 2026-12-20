using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Application.Setup;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.DynamicEntities.Schemas;
using Coworkee.Identity.Setup;
using Microsoft.AspNetCore.Builder;
using static Coworkee.DynamicEntities.Tests.RecordApi;
using static Coworkee.DynamicEntities.Tests.SchemaApi;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>Value lists, their values and the constants: managed with the schemas' permission, for the whole installation, named by schemas.</summary>
public sealed class ValueListTests(DynamicApp app) : IAsyncLifetime
{
    internal const string Lists = "/api/v1/dynamic-value-lists";

    internal const string Constants = "/api/v1/dynamic-constants";

    private SetupResultDto _setup = null!;
    private DynamicHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _host = await SchemaApi.StartAsync(app, _setup);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    internal static JsonElement J(object? value) => JsonSerializer.SerializeToElement(value);

    internal static ValueListRequest Countries => new("Countries", new Dictionary<string, string> { ["en"] = "Countries", ["de"] = "Länder" },
        [new("VatRate", DynamicAttributeType.Number, PerPeriod: true), new("Code", DynamicAttributeType.Text, TargetProperty: "CountryCode")]);

    internal static ListValueRequest Value(string label, decimal? rate = null, string? code = null, DateOnly? validFrom = null, DateOnly? validTo = null) =>
        new(label, null, ["DE-" + label], validFrom, validTo, 0, new Dictionary<string, JsonElement>
        {
            ["VatRate"] = J(new[] { new DynamicPeriodValue(null, new DateOnly(2026, 12, 31), J(rate ?? 0.19m)), new DynamicPeriodValue(new DateOnly(2027, 1, 1), null, J((rate ?? 0.19m) - 0.03m)) }
                .Select(p => JsonSerializer.SerializeToElement(p, DynamicDefinitionJson.Options))),
            ["Code"] = J(code ?? label.ToUpperInvariant()),
        });

    internal static async Task<DynamicValueListDto> ListAsync(DynamicHost host) => await OkAsync<DynamicValueListDto>(await host.Admin.PostAsJsonAsync(Lists, Countries, Json, Ct));

    internal static async Task<DynamicListValueDto> AddAsync(DynamicHost host, ListValueRequest value, string list = "Countries") =>
        await OkAsync<DynamicListValueDto>(await host.Admin.PostAsJsonAsync($"{Lists}/{list}/values", value, Json, Ct));

    [Fact]
    public async Task An_administrator_manages_lists_values_and_constants_and_every_change_is_signalled()
    {
        var list = await ListAsync(_host);
        (list.Key, list.Source, list.ValueCount, list.Titles["de"]).ShouldBe(("Countries", DynamicSchemaSource.Ui, 0, "Länder"));
        _host.Realtime.Published.ShouldContain(m => m.Topic == DynamicEntitiesTopics.Schemas && m.Type == RealtimeEventTypes.Signal);

        var germany = await AddAsync(_host, Value("Germany"));
        await AddAsync(_host, Value("Austria", 0.20m, "AT"));
        (await RefusedValueAsync(Value("germany"))).ShouldBe(DynamicDefinitionRules.NameTaken);
        germany.Aliases.ShouldBe(["DE-Germany"]);
        germany.Attributes["Code"].GetString().ShouldBe("GERMANY");

        // changed with the token as read; a second change with the old token is a conflict
        var renamed = await OkAsync<DynamicListValueDto>(await _host.Admin.PutAsJsonAsync($"{Lists}/Countries/values/{germany.Id}?concurrencyToken={germany.ConcurrencyToken}",
            Value("Deutschland", code: "DE"), Json, Ct));
        renamed.Label.ShouldBe("Deutschland");
        (await _host.Admin.PutAsJsonAsync($"{Lists}/Countries/values/{germany.Id}?concurrencyToken={germany.ConcurrencyToken}", Value("Germany"), Json, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var values = await OkAsync<List<DynamicListValueDto>>(await _host.Admin.GetAsync($"{Lists}/Countries/values", Ct));
        values.Select(v => v.Label).ShouldBe(["Austria", "Deutschland"]);
        (await OkAsync<List<DynamicValueListDto>>(await _host.Admin.GetAsync(Lists, Ct))).Single().ValueCount.ShouldBe(2);

        var vat = await OkAsync<DynamicConstantDto>(await _host.Admin.PostAsJsonAsync(Constants,
            new ConstantRequest("Vat", "The rate", [new(new DateOnly(2027, 1, 1), null, J(0.16m)), new(null, new DateOnly(2026, 12, 31), J(0.19m))]), Json, Ct));
        vat.Values.Select(v => v.From).ShouldBe([null, new DateOnly(2027, 1, 1)]);
        (await _host.Admin.DeleteAsync($"{Constants}/{vat.Id}", Ct)).EnsureSuccessStatusCode();
        (await _host.Admin.DeleteAsync($"{Lists}/Countries/values/{germany.Id}", Ct)).EnsureSuccessStatusCode();
        (await _host.Admin.DeleteAsync($"{Lists}/Countries", Ct)).EnsureSuccessStatusCode();
        (await OkAsync<List<DynamicValueListDto>>(await _host.Admin.GetAsync(Lists, Ct))).ShouldBeEmpty();
    }

    [Fact]
    public async Task What_does_not_fit_is_refused_with_its_reason()
    {
        await ListAsync(_host);
        (await _host.Admin.PostAsJsonAsync(Lists, Countries, Json, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await RefusedListAsync(Countries with { Key = "countries" })).ShouldBe(DynamicNames.Invalid);
        (await RefusedListAsync(Countries with { Key = "Other", Attributes = [new("Label", DynamicAttributeType.Text)] })).ShouldBe(ValueLists.ValueListHandlers.InvalidCode);
        (await RefusedListAsync(Countries with { Key = "Other", Attributes = [new("A", DynamicAttributeType.Text), new("a", DynamicAttributeType.Number)] }))
            .ShouldBe(ValueLists.ValueListHandlers.InvalidCode);

        // a value of another type, periods that overlap, an attribute the list does not have, a validity that ends before it starts
        (await RefusedValueAsync(Value("X") with { Attributes = new Dictionary<string, JsonElement> { ["Code"] = J(5) } })).ShouldBe(ValueLists.ValueListHandlers.InvalidCode);
        (await RefusedValueAsync(Value("X") with { Attributes = new Dictionary<string, JsonElement> { ["VatRate"] = J(0.19m) } })).ShouldBe(ValueLists.ValueListHandlers.InvalidCode);
        var overlapping = J(new[] { new DynamicPeriodValue(null, new DateOnly(2027, 1, 1), J(1)), new DynamicPeriodValue(new DateOnly(2027, 1, 1), null, J(2)) }
            .Select(p => JsonSerializer.SerializeToElement(p, DynamicDefinitionJson.Options)));
        (await RefusedValueAsync(Value("X") with { Attributes = new Dictionary<string, JsonElement> { ["VatRate"] = overlapping } })).ShouldBe(ValueLists.ValueListHandlers.InvalidCode);
        (await RefusedValueAsync(Value("X") with { Attributes = new Dictionary<string, JsonElement> { ["Nope"] = J("a") } })).ShouldBe(ValueLists.ValueListHandlers.InvalidCode);
        (await RefusedValueAsync(Value("X", validFrom: new DateOnly(2027, 1, 1), validTo: new DateOnly(2026, 1, 1)))).ShouldBe(ValueLists.ValueListHandlers.InvalidCode);
        (await _host.Admin.PostAsJsonAsync($"{Lists}/Nope/values", Value("X"), Json, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var constant = await _host.Admin.PostAsJsonAsync(Constants, new ConstantRequest("Vat", null, [new(null, new DateOnly(2027, 1, 1), J(1)), new(new DateOnly(2027, 1, 1), null, J(2))]), Json, Ct);
        await SchemaApi.RefusedAsync(constant, HttpStatusCode.BadRequest, ValueLists.ValueListHandlers.InvalidCode);
        await SchemaApi.RefusedAsync(await _host.Admin.PostAsJsonAsync(Constants, new ConstantRequest("vat", null, []), Json, Ct), HttpStatusCode.BadRequest, DynamicNames.Invalid);
    }

    [Fact]
    public async Task Without_the_permission_to_manage_schemas_nothing_is_read_or_changed()
    {
        await ListAsync(_host);
        var user = _host.As(await _host.UserAsync());
        foreach (var response in new[]
                 {
                     await user.GetAsync(Lists, Ct),
                     await user.PostAsJsonAsync(Lists, Countries with { Key = "Other" }, Json, Ct),
                     await user.GetAsync($"{Lists}/Countries/values", Ct),
                     await user.PostAsJsonAsync($"{Lists}/Countries/values", Value("Germany"), Json, Ct),
                     await user.DeleteAsync($"{Lists}/Countries", Ct),
                     await user.GetAsync(Constants, Ct),
                     await user.PostAsJsonAsync(Constants, new ConstantRequest("Vat", null, []), Json, Ct),
                 })
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, response.RequestMessage!.RequestUri!.ToString());
        }

        (await OkAsync<List<DynamicValueListDto>>(await _host.Admin.GetAsync(Lists, Ct))).Single().ValueCount.ShouldBe(0);
    }

    [Fact]
    public async Task A_schema_names_a_list_its_readers_get_the_values_and_what_is_in_use_stays()
    {
        await ListAsync(_host);
        var germany = await AddAsync(_host, Value("Germany"));
        var country = Property(1, "Country", DynamicPropertyType.ValueList);
        // a list that does not exist is refused when the draft is saved
        await OkAsync<DynamicSchemaDto>(await _host.CreateAsync("Move", "Moves"));
        await SchemaApi.RefusedAsync(await _host.DraftAsync("Move", Definition(country with { ValueList = "Nope" })), HttpStatusCode.BadRequest, "dynamic.value_list_unknown");

        await _host.PublishedAsync("Move", "Moves", Definition(Property(2, "Number", DynamicPropertyType.Text), country with { ValueList = "Countries", Facet = FacetMode.Values }));
        var record = await _host.RecordAsync("Moves", ("Number", "M-1"), ("Country", germany.Id));
        record.Values["Country"].GetGuid().ShouldBe(germany.Id);

        // a reader of the records gets the values of the list, not its attributes
        var viewer = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Move")));
        var described = (await _host.JsonAsync("/api/v1/dynamic/schemas", viewer)).EnumerateArray().Single();
        var lists = described.GetProperty("valueLists");
        lists.GetArrayLength().ShouldBe(1);
        lists[0].GetProperty("key").GetString().ShouldBe("Countries");
        lists[0].GetProperty("values")[0].GetProperty("label").GetString().ShouldBe("Germany");
        lists[0].GetProperty("values")[0].TryGetProperty("attributes", out _).ShouldBeFalse();
        // and the reader may not manage them
        (await viewer.GetAsync(Lists, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // in use: the list by the schema, the value by the record
        await SchemaApi.RefusedAsync(await _host.Admin.DeleteAsync($"{Lists}/Countries", Ct), HttpStatusCode.Conflict, ValueLists.ValueListHandlers.InUseCode);
        await SchemaApi.RefusedAsync(await _host.Admin.DeleteAsync($"{Lists}/Countries/values/{germany.Id}", Ct), HttpStatusCode.Conflict, ValueLists.ValueListHandlers.InUseCode);
        (await OkAsync<List<DynamicValueListDto>>(await _host.Admin.GetAsync(Lists, Ct))).Single().UsedBy.ShouldBe(["Move"]);
    }

    [Fact]
    public async Task What_a_formula_reads_cannot_be_removed()
    {
        await ListAsync(_host);
        await OkAsync<DynamicConstantDto>(await _host.Admin.PostAsJsonAsync(Constants, new ConstantRequest("Vat", null, [new(null, null, J(0.19m))]), Json, Ct));
        var country = Property(1, "Country", DynamicPropertyType.ValueList) with { ValueList = "Countries" };
        var rate = Property(2, "Rate", DynamicPropertyType.Number) with { Formula = "{Country.VatRate} + const(\"Vat\")" };
        await _host.PublishedAsync("Move", "Moves", Definition(country, rate));
        // the formula names a constant that does not exist
        await SchemaApi.RefusedAsync(await _host.DraftAsync("Move", Definition(country, rate with { Formula = "const(\"Nope\")" })), HttpStatusCode.BadRequest, "dynamic.formula_invalid");

        var constants = await OkAsync<List<DynamicConstantDto>>(await _host.Admin.GetAsync(Constants, Ct));
        await SchemaApi.RefusedAsync(await _host.Admin.DeleteAsync($"{Constants}/{constants[0].Id}", Ct), HttpStatusCode.Conflict, ValueLists.ValueListHandlers.InUseCode);
        await SchemaApi.RefusedAsync(await _host.Admin.PutAsJsonAsync($"{Constants}/{constants[0].Id}", new ConstantRequest("Rate", null, []), Json, Ct),
            HttpStatusCode.BadRequest, ValueLists.ValueListHandlers.InUseCode);
        await SchemaApi.RefusedAsync(await _host.Admin.PutAsJsonAsync($"{Lists}/Countries", Countries with { Attributes = [Countries.Attributes[1]] }, Json, Ct),
            HttpStatusCode.BadRequest, ValueLists.ValueListHandlers.InUseCode);
        // what no formula reads goes, but not while a value has data for it (rates per period are history): cleared first, then removed
        var germany = await AddAsync(_host, Value("Germany"));
        await SchemaApi.RefusedAsync(await _host.Admin.PutAsJsonAsync($"{Lists}/Countries", Countries with { Attributes = [Countries.Attributes[0]] }, Json, Ct),
            HttpStatusCode.BadRequest, ValueLists.ValueListHandlers.InUseCode);
        var cleared = Value("Germany");
        await OkAsync<DynamicListValueDto>(await _host.Admin.PutAsJsonAsync($"{Lists}/Countries/values/{germany.Id}",
            cleared with { Attributes = cleared.Attributes!.Where(a => a.Key != "Code").ToDictionary() }, Json, Ct));
        await OkAsync<DynamicValueListDto>(await _host.Admin.PutAsJsonAsync($"{Lists}/Countries", Countries with { Attributes = [Countries.Attributes[0]] }, Json, Ct));
        (await OkAsync<List<DynamicListValueDto>>(await _host.Admin.GetAsync($"{Lists}/Countries/values", Ct))).Single().Attributes.Keys.ShouldBe(["VatRate"]);
    }

    [Fact]
    public async Task A_list_declared_in_code_is_synced_before_the_schemas_and_keeps_what_the_ui_added()
    {
        await using var host = await DynamicHost.StartAsync(app, _setup, configure: builder => builder.Services.AddDynamicEntities(o => o
            .ValueList("MoveTypes", l => l.Title("de", "Umzugsarten").Attribute("Factor", DynamicAttributeType.Number)
                .Value("Private", v => v.Title("de", "Privat").Attribute("Factor", 1m))
                .Value("Office", v => v.Attribute("Factor", 1.5m).Alias("Business")))
            .Schema("Move", s =>
            {
                s.Text("Number");
                s.ValueList("Type", "MoveTypes");
                s.Number("Factor").Formula("{Type.Factor}");
            })));
        var seed = () => host.Services.RunSeedContributorAsync<CodeSchemaSync>(new SeedContext(null, false, false), Ct);
        await seed();

        var list = (await OkAsync<List<DynamicValueListDto>>(await host.Admin.GetAsync(Lists, Ct))).Single();
        (list.Key, list.Source, list.ValueCount, list.Titles["de"]).ShouldBe(("MoveTypes", DynamicSchemaSource.Code, 2, "Umzugsarten"));
        var values = await OkAsync<List<DynamicListValueDto>>(await host.Admin.GetAsync($"{Lists}/MoveTypes/values", Ct));
        values.Select(v => v.Id).ShouldBe([DynamicValueListBuilder.ValueId("MoveTypes", "Private"), DynamicValueListBuilder.ValueId("MoveTypes", "Office")]);
        values[1].Aliases.ShouldBe(["Business"]);
        (await host.SchemaAsync("Move")).Versions.Single().Definition.Properties.Single(p => p.Name == "Type").ValueList.ShouldBe("MoveTypes");
        // a record names a value by the id the code gives it, and the formula reads its attribute
        var move = await host.RecordAsync("Moves", ("Number", "M-1"), ("Type", DynamicValueListBuilder.ValueId("MoveTypes", "Office")));
        move.Values["Factor"].GetDecimal().ShouldBe(1.5m);

        // the UI adds a value; the next seed keeps it and changes nothing else
        await AddAsync(host, new ListValueRequest("Student", null, null, null, null, 5, new Dictionary<string, JsonElement> { ["Factor"] = J(0.5m) }), "MoveTypes");
        await seed();
        (await OkAsync<List<DynamicListValueDto>>(await host.Admin.GetAsync($"{Lists}/MoveTypes/values", Ct))).Count.ShouldBe(3);
        (await host.SchemaAsync("Move")).Schema.CurrentVersion.ShouldBe(1);
    }

    private async Task<string?> RefusedValueAsync(ListValueRequest value) => await CodeOfAsync(await _host.Admin.PostAsJsonAsync($"{Lists}/Countries/values", value, Json, Ct));

    private async Task<string?> RefusedListAsync(ValueListRequest list) => await CodeOfAsync(await _host.Admin.PostAsJsonAsync(Lists, list, Json, Ct));

    private static async Task<string?> CodeOfAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, body);
        return JsonDocument.Parse(body).RootElement.GetProperty("code").GetString();
    }
}
