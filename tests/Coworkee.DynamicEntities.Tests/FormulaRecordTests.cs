using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.DynamicEntities.Records;
using Microsoft.Extensions.DependencyInjection;
using static Coworkee.DynamicEntities.Tests.RecordApi;
using static Coworkee.DynamicEntities.Tests.SchemaApi;
using static Coworkee.DynamicEntities.Tests.TestSchemas;
using static Coworkee.DynamicEntities.Tests.ValueListTests;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>Formulas, value lists and time series of records: computed on the server before every save, live through compute, again by a job.</summary>
public sealed class FormulaRecordTests(DynamicApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private DynamicHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestJobs Jobs => _host.Services.GetRequiredService<TestJobs>();

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _host = await SchemaApi.StartAsync(app, _setup);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    private static DynamicPropertyDefinition P(int id, string name, DynamicPropertyType type = DynamicPropertyType.Number, string? formula = null) =>
        Property(id, name, type) with { Formula = formula };

    private static decimal? Number(DynamicRecordDto record, string name) =>
        record.Values.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDecimal() : null;

    private async Task<DynamicRecordDto> PutAsync(string set, Guid id, params (string Name, object? Value)[] values) =>
        await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync(set, id, Values(values)));

    private async Task<DynamicRecordDto> GetAsync(string set, Guid id, HttpClient? client = null) =>
        await OkAsync<DynamicRecordDto>(await (client ?? _host.Admin).GetAsync($"{RecordsRoot}/{set}/{id}", Ct));

    private async Task ConstantAsync(string name, params DynamicPeriodValue[] values) =>
        await OkAsync<DynamicConstantDto>(await _host.Admin.PostAsJsonAsync(Constants, new ConstantRequest(name, null, values), Json, Ct));

    [Fact]
    public async Task A_formula_is_computed_on_every_save_and_nobody_writes_it()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(
            P(1, "Number", DynamicPropertyType.Text), P(2, "Amount"), P(3, "Quantity", DynamicPropertyType.Integer),
            P(4, "Total", formula: "{Amount} * {Quantity}"), P(5, "Label", DynamicPropertyType.Text, "upper({Number}) & ': ' & text({Total})"),
            P(6, "Big", DynamicPropertyType.Boolean, "{Total} > 100"), P(7, "Due", DynamicPropertyType.Date, "addDays(date(2026, 1, 31), {Quantity})"),
            P(8, "Rounded", DynamicPropertyType.Integer, "{Amount} / 3")));

        var move = await _host.RecordAsync("Moves", ("Number", "m-1"), ("Amount", 12.5m), ("Quantity", 4));
        Number(move, "Total").ShouldBe(50m);
        move.Values["Label"].GetString().ShouldBe("M-1: 50");
        move.Values["Big"].GetBoolean().ShouldBeFalse();
        move.Values["Due"].GetString().ShouldBe("2026-02-04");
        Number(move, "Rounded").ShouldBe(4m);

        var changed = await PutAsync("Moves", move.Id, ("Quantity", 10));
        (Number(changed, "Total"), changed.Values["Big"].GetBoolean()).ShouldBe((125m, true));

        // what a form sends back as it showed it passes; another value is refused
        await PutAsync("Moves", move.Id, ("Total", 125m), ("Amount", 1m));
        Number(await GetAsync("Moves", move.Id), "Total").ShouldBe(10m);
        await RefusedAsync(await _host.PutRecordAsync("Moves", move.Id, Values(("Total", 3m))), RecordValidation.ReadOnly, "Total");
        // a missing input gives no value
        Number(await PutAsync("Moves", move.Id, ("Amount", null)), "Total").ShouldBeNull();
    }

    [Fact]
    public async Task A_formula_that_cannot_be_computed_refuses_the_save_at_its_property()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(P(1, "Amount"), P(2, "Quantity"), P(3, "Price", formula: "{Amount} / {Quantity}")));
        var move = await _host.RecordAsync("Moves", ("Amount", 10m), ("Quantity", 4m));
        Number(move, "Price").ShouldBe(2.5m);

        var refused = await _host.PutRecordAsync("Moves", move.Id, Values(("Quantity", 0m)));
        await RefusedAsync(refused, RecordValidation.FormulaError, "Price");
        (await refused.Content.ReadAsStringAsync(Ct)).ShouldContain("divides by zero");
        // nothing of the change is stored
        Number(await GetAsync("Moves", move.Id), "Quantity").ShouldBe(4m);
        await RefusedAsync(await _host.PostRecordAsync("Moves", Values(("Amount", 1m), ("Quantity", 0m))), RecordValidation.FormulaError, "Price");
        (await _host.CountAsync("Moves")).ShouldBe(1);
    }

    [Fact]
    public async Task Formulas_read_references_value_lists_constants_and_the_value_of_the_day()
    {
        await ListAsync(_host);
        var germany = await AddAsync(_host, Value("Germany", 0.19m, "DE"));
        var gone = await AddAsync(_host, Value("Prussia", 0.1m, "PR", validTo: new DateOnly(1947, 2, 25)));
        var later = await AddAsync(_host, Value("Mars", 0m, "MA", validFrom: new DateOnly(2999, 1, 1)));
        await ConstantAsync("Fee", new DynamicPeriodValue(null, new DateOnly(2000, 12, 31), J(1m)), new DynamicPeriodValue(new DateOnly(2001, 1, 1), null, J(5m)));
        await _host.PublishedAsync("Customer", "Customers", Definition(P(1, "Name", DynamicPropertyType.Text), P(2, "Discount")));
        await _host.PublishedAsync("Move", "Moves", Definition(
            Reference(1, "Customer", "Customer"), P(2, "Net"), Property(3, "Country", DynamicPropertyType.ValueList) with { ValueList = "Countries" },
            P(4, "CountryCode", DynamicPropertyType.Text), P(5, "Gross", formula: "round({Net} * (1 + {Country.VatRate}) + const('Fee') - coalesce({Customer.Discount}, 0), 2)"),
            P(6, "Who", DynamicPropertyType.Text, "{Customer.Name} & ' in ' & {Country}"), P(7, "Old", formula: "on(date(2000, 6, 1), const('Fee') + {Country.VatRate})")));
        var acme = await _host.RecordAsync("Customers", ("Name", "Acme"), ("Discount", 2m));

        var move = await _host.RecordAsync("Moves", ("Customer", acme.Id), ("Net", 100m), ("Country", germany.Id));
        // the rate per period, today; the target property filled from the attribute
        var rate = DateOnly.FromDateTime(DateTime.UtcNow) <= new DateOnly(2026, 12, 31) ? 0.19m : 0.16m;
        Number(move, "Gross").ShouldBe((100m * (1 + rate)) + 5m - 2m);
        move.Values["Who"].GetString().ShouldBe("Acme in Germany");
        move.Values["CountryCode"].GetString().ShouldBe("DE");
        Number(move, "Old").ShouldBe(1.19m);
        // a target the request names keeps its value
        (await PutAsync("Moves", move.Id, ("Country", germany.Id), ("CountryCode", "XX"))).Values["CountryCode"].GetString().ShouldBe("XX");

        // a value chosen anew is valid today; one the record has stays
        await RefusedAsync(await _host.PutRecordAsync("Moves", move.Id, Values(("Country", gone.Id))), RecordValidation.Choice, "Country");
        await RefusedAsync(await _host.PutRecordAsync("Moves", move.Id, Values(("Country", later.Id))), RecordValidation.Choice, "Country");
        await RefusedAsync(await _host.PutRecordAsync("Moves", move.Id, Values(("Country", Guid.NewGuid()))), RecordValidation.Choice, "Country");
        await PutAsync("Moves", move.Id, ("Net", 10m));
    }

    [Fact]
    public async Task Owners_follow_their_children_and_children_follow_their_owner()
    {
        // the children's schema needs its owner, the owner's formulas the children's schema
        await _host.PublishedAsync("Move", "Moves", Definition(P(1, "Factor")));
        await _host.PublishedAsync("Position", "Positions", Definition(Reference(1, "Move", "Move", belongsTo: true), P(2, "Amount"),
            P(3, "Weighted", formula: "{Amount} * {owner.Factor}")));
        await _host.PublishedAsync("Move", "Moves", Definition(P(1, "Factor"), P(2, "Sum", formula: "sum(children('Positions').Amount)"),
            P(3, "Count", DynamicPropertyType.Integer, "count(children('Position'))")));
        var move = await _host.RecordAsync("Moves", ("Factor", 2m));

        var first = await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Positions", Values(("Amount", 10m)), ownerId: move.Id));
        Number(first, "Weighted").ShouldBe(20m);
        await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Positions", Values(("Amount", 5m)), ownerId: move.Id));
        var owner = await GetAsync("Moves", move.Id);
        (Number(owner, "Sum"), Number(owner, "Count")).ShouldBe((15m, 2m));

        await PutAsync("Positions", first.Id, ("Amount", 1m));
        Number(await GetAsync("Moves", move.Id), "Sum").ShouldBe(6m);

        // the owner changes: what belongs to it and reads it is computed again
        await PutAsync("Moves", move.Id, ("Factor", 3m));
        Number(await GetAsync("Positions", first.Id), "Weighted").ShouldBe(3m);

        (await _host.Admin.DeleteAsync($"{RecordsRoot}/Positions/{first.Id}", Ct)).EnsureSuccessStatusCode();
        (Number(await GetAsync("Moves", move.Id), "Sum"), Number(await GetAsync("Moves", move.Id), "Count")).ShouldBe((5m, 1m));
    }

    [Fact]
    public async Task A_time_series_has_a_value_per_month_of_its_period()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(
            P(1, "Start", DynamicPropertyType.Date), P(2, "End", DynamicPropertyType.Date),
            Property(3, "Rent", DynamicPropertyType.TimeSeries) with { TimeSeries = new DynamicTimeSeries("Start", "End") },
            Property(4, "Cost", DynamicPropertyType.TimeSeries) with { TimeSeries = new DynamicTimeSeries("Start", "End", DynamicSeriesAggregate.Last), Formula = "coalesce({Rent}, 0) * 2 + month(today()) * 0" },
            P(5, "TotalRent", formula: "{Rent}"), P(6, "LastCost", formula: "{Cost}")));

        var move = await _host.RecordAsync("Moves", ("Start", "2026-01-15"), ("End", "2026-03-31"), ("Rent", """{"2026-01": 100, "2026-02": 120}"""));
        Number(move, "TotalRent").ShouldBe(220m);
        JsonDocument.Parse(move.Values["Cost"].GetString()!).RootElement.EnumerateObject().Select(m => (m.Name, m.Value.GetDecimal()))
            .ShouldBe([("2026-01", 200m), ("2026-02", 240m), ("2026-03", 0m)]);
        Number(move, "LastCost").ShouldBe(0m);

        // months outside the period, and a period that leaves stored months outside, are refused
        await RefusedAsync(await _host.PutRecordAsync("Moves", move.Id, Values(("Rent", """{"2026-05": 1}"""))), RecordValidation.Range, "Rent");
        await RefusedAsync(await _host.PutRecordAsync("Moves", move.Id, Values(("End", "2026-01-31"))), RecordValidation.Range, "Rent");
        await RefusedAsync(await _host.PutRecordAsync("Moves", move.Id, Values(("Rent", """{"2026-02": "a lot"}"""))), RecordValidation.InvalidValue, "Rent");
        await RefusedAsync(await _host.PutRecordAsync("Moves", move.Id, Values(("End", "2099-01-01"))), RecordValidation.FormulaError, "Cost");
    }

    [Fact]
    public async Task Compute_answers_what_the_formulas_give_without_saving_with_the_permission_of_the_save()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(P(1, "Amount"), P(2, "Double", formula: "{Amount} * 2"), P(3, "Start", DynamicPropertyType.Date),
            Property(4, "Rent", DynamicPropertyType.TimeSeries) with { TimeSeries = new DynamicTimeSeries("Start", "Start") }, P(5, "Ratio", formula: "1 / {Amount}")));
        var move = await _host.RecordAsync("Moves", ("Amount", 1m));
        var url = $"{RecordsRoot}/Moves/compute";

        var created = await OkAsync<DynamicComputeDto>(await _host.Admin.PostAsJsonAsync(url, new DynamicComputeRequest(new Dictionary<string, JsonElement> { ["Amount"] = J(21m), ["Start"] = J("2026-05-02") }), Json, Ct));
        created.Values["Double"].GetDecimal().ShouldBe(42m);
        created.Months["Rent"].ShouldBe(["2026-05"]);
        created.Problems.ShouldBeEmpty();
        var failing = await OkAsync<DynamicComputeDto>(await _host.Admin.PostAsJsonAsync(url, new DynamicComputeRequest(new Dictionary<string, JsonElement> { ["Amount"] = J(0m) }, move.Id), Json, Ct));
        failing.Problems.ShouldContain(p => p.Code == RecordValidation.FormulaError && p.Name == "Ratio");
        Number(await GetAsync("Moves", move.Id), "Amount").ShouldBe(1m);

        // Create for a new record, Edit for a stored one; a record of another tenant is none
        var viewer = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Move")));
        (await viewer.PostAsJsonAsync(url, new DynamicComputeRequest(new Dictionary<string, JsonElement>()), Json, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var creator = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.Create("Move")));
        (await creator.PostAsJsonAsync(url, new DynamicComputeRequest(new Dictionary<string, JsonElement>()), Json, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await creator.PostAsJsonAsync(url, new DynamicComputeRequest(new Dictionary<string, JsonElement>(), move.Id), Json, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var other = await _host.OtherTenantAsync(app);
        (await other.PostAsJsonAsync(url, new DynamicComputeRequest(new Dictionary<string, JsonElement>(), move.Id), Json, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_raise_computes_the_formulas_of_the_new_version()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(P(1, "Amount"), P(2, "Total")));
        var move = await _host.RecordAsync("Moves", ("Amount", 4m), ("Total", 99m));
        await _host.PublishedAsync("Move", "Moves", Definition(P(1, "Amount"), P(2, "Total", formula: "{Amount} * 3")));
        Number(await GetAsync("Moves", move.Id), "Total").ShouldBe(99m);

        var job = await OkAsync<Guid>(await _host.Admin.PostAsync($"{RecordsRoot}/Moves/{move.Id}/raise", null, Ct));
        await _host.RunJobsAsync();
        (await OkAsync<DynamicSchemaJobDto>(await _host.Admin.GetAsync($"{Root}/jobs/{job}", Ct))).Processed.ShouldBe(1);
        var raised = await GetAsync("Moves", move.Id);
        (raised.SchemaVersion, Number(raised, "Total")).ShouldBe((2, 12m));
    }

    [Fact]
    public async Task A_changed_constant_or_list_computes_every_record_of_every_tenant_again()
    {
        await ListAsync(_host);
        var germany = await AddAsync(_host, Value("Germany", 0.19m, "DE"));
        await ConstantAsync("Fee", new DynamicPeriodValue(null, null, J(1m)));
        await _host.PublishedAsync("Move", "Moves", Definition(P(1, "Net"), Property(2, "Country", DynamicPropertyType.ValueList) with { ValueList = "Countries" },
            P(3, "Gross", formula: "{Net} + const('Fee')"), P(4, "Code", DynamicPropertyType.Text, "{Country.Code}"), P(5, "Ratio", formula: "1 / ({Net} - 10)")));
        var mine = await _host.RecordAsync("Moves", ("Net", 100m), ("Country", germany.Id));
        var other = await _host.OtherTenantAsync(app);
        var theirs = await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Moves", Values(("Net", 50m)), other));
        // stored past the formulas: the job counts it as failed and leaves it
        var broken = await _host.SaveAsync("Move", _setup.TenantId, ("Net", 10m));

        var constants = await OkAsync<List<DynamicConstantDto>>(await _host.Admin.GetAsync(Constants, Ct));
        await OkAsync<DynamicConstantDto>(await _host.Admin.PutAsJsonAsync($"{Constants}/{constants[0].Id}", new ConstantRequest("Fee", null, [new(null, null, J(7m))]), Json, Ct));
        Jobs.Queued.Count.ShouldBe(1);
        // one job per schema while it waits
        await OkAsync<DynamicConstantDto>(await _host.Admin.PutAsJsonAsync($"{Constants}/{constants[0].Id}", new ConstantRequest("Fee", null, [new(null, null, J(9m))]), Json, Ct));
        Jobs.Queued.Count.ShouldBe(1);
        var queued = Jobs.Queued.Single();
        await _host.RunJobsAsync();

        var job = await OkAsync<DynamicSchemaJobDto>(await _host.Admin.GetAsync($"{Root}/jobs/{queued}", Ct));
        (job.Kind, job.Status, job.Processed, job.Failed).ShouldBe((DynamicSchemaJobKind.Recompute, DynamicSchemaJobStatus.Completed, 2, 1));
        Number(await GetAsync("Moves", mine.Id), "Gross").ShouldBe(109m);
        Number(await GetAsync("Moves", theirs.Id, other), "Gross").ShouldBe(59m);
        (await _host.RowAsync("Move", broken))!.GetValue("Gross").ShouldBeNull();

        // a value of the list changes: the schema that names it is computed again
        await OkAsync<DynamicListValueDto>(await _host.Admin.PutAsJsonAsync($"{Lists}/Countries/values/{germany.Id}", Value("Germany", code: "GER"), Json, Ct));
        await _host.RunJobsAsync();
        (await GetAsync("Moves", mine.Id)).Values["Code"].GetString().ShouldBe("GER");

        // by hand, with the permission to manage schemas
        var manual = await OkAsync<Guid>(await _host.Admin.PostAsync($"{Root}/Move/recompute", null, Ct));
        Jobs.Queued.ShouldBe([manual]);
        await _host.RunJobsAsync();
        var user = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.Edit("Move")));
        (await user.PostAsync($"{Root}/Move/recompute", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await _host.Admin.PostAsync($"{Root}/Nope/recompute", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
