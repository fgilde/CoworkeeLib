using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Coworkee.Application.Setup;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.DynamicEntities.Records;
using Coworkee.DynamicEntities.Schemas;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Identity.Setup;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Coworkee.DynamicEntities.Tests.RecordApi;
using static Coworkee.DynamicEntities.Tests.SchemaApi;
using static Coworkee.DynamicEntities.Tests.TestSchemas;
using static Coworkee.DynamicEntities.Tests.ValueListTests;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>What the review of formulas and value lists found: computed values keep the rules of their column and property, other records never block a save.</summary>
public sealed class FormulaReviewTests(DynamicApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private DynamicHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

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

    private async Task<DynamicRecordDto> GetAsync(string set, Guid id) => await OkAsync<DynamicRecordDto>(await _host.Admin.GetAsync($"{RecordsRoot}/{set}/{id}", Ct));

    private Task<HttpResponseMessage> ComputeAsync(HttpClient client, params (string Name, object? Value)[] values) =>
        client.PostAsJsonAsync($"{RecordsRoot}/Moves/compute", new DynamicComputeRequest(values.ToDictionary(v => v.Name, v => J(v.Value))), Json, Ct);

    [Fact]
    public async Task Compute_does_not_answer_a_computed_value_the_reader_may_not_read()
    {
        var manage = DynamicEntitiesPermissions.Schemas.Manage;
        await _host.PublishedAsync("Move", "Moves", Definition(P(1, "Cost") with { ReadPermission = manage }, P(2, "Margin", formula: "{Cost} * 1.4") with { ReadPermission = manage },
            P(3, "Double", formula: "2 * 2")));

        var creator = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.Create("Move")));
        var computed = await OkAsync<DynamicComputeDto>(await ComputeAsync(creator, ("Cost", 10m)));
        computed.Values.Keys.ShouldBe(["Double"]);
        (await OkAsync<DynamicComputeDto>(await ComputeAsync(_host.Admin, ("Cost", 10m)))).Values["Margin"].GetDecimal().ShouldBe(14m);
    }

    [Fact]
    public async Task A_computed_number_is_kept_as_the_column_keeps_it_and_keeps_the_rules_of_its_property()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(P(1, "Amount"), P(2, "Third", formula: "{Amount} / 3"), P(3, "Huge", formula: "{Amount} * 10000000000000000000"),
            P(4, "Capped", formula: "{Amount} * 2") with { Max = 10 }));
        var move = await _host.RecordAsync("Moves", ("Amount", 1m));
        Number(move, "Third").ShouldBe(0.33333333m);
        Number(move, "Huge").ShouldBe(10_000_000_000_000_000_000m);

        // computed again, nothing changed: no audit entry
        await OkAsync<Guid>(await _host.Admin.PostAsync($"{Root}/Move/recompute", null, Ct));
        await _host.RunJobsAsync();
        (await app.AuditAsync("Move")).Count(a => a.EntityId == move.Id.ToString() && a.Action == AuditAction.Updated).ShouldBe(0);

        // more than the column holds, or beyond the property's Max: an error at the property, no 500
        await RecordApi.RefusedAsync(await _host.PutRecordAsync("Moves", move.Id, Values(("Amount", 100m))), RecordValidation.FormulaError, "Huge");
        await RecordApi.RefusedAsync(await _host.PutRecordAsync("Moves", move.Id, Values(("Amount", 6m))), RecordValidation.Range, "Capped");
        await RecordApi.RefusedAsync(await _host.PostRecordAsync("Moves", Values(("Amount", 6m))), RecordValidation.Range, "Capped");
    }

    [Fact]
    public async Task A_series_too_large_is_an_error_at_its_property_and_the_recompute_job_goes_on_past_it()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(P(1, "Start", DynamicPropertyType.Date), P(2, "End", DynamicPropertyType.Date),
            Property(3, "Rent", DynamicPropertyType.TimeSeries) with { TimeSeries = new DynamicTimeSeries("Start", "End") }, P(4, "Note", DynamicPropertyType.Text)));
        const string huge = """{"2026-01": 70000000000000000000000000000, "2026-02": 70000000000000000000000000000}""";
        await RecordApi.RefusedAsync(await _host.PostRecordAsync("Moves", Values(("Start", "2026-01-01"), ("End", "2026-02-28"), ("Rent", huge))), RecordValidation.Range, "Rent");

        // stored past the rules, then a formula reads it: the save says so at the property, the job counts it and computes the others
        await _host.PublishedAsync("Move", "Moves", Definition(P(1, "Start", DynamicPropertyType.Date), P(2, "End", DynamicPropertyType.Date),
            Property(3, "Rent", DynamicPropertyType.TimeSeries) with { TimeSeries = new DynamicTimeSeries("Start", "End") }, P(4, "Note", DynamicPropertyType.Text),
            P(5, "Total", formula: "{Rent} * 2")));
        var broken = await _host.SaveAsync("Move", _setup.TenantId, ("Start", new DateOnly(2026, 1, 1)), ("End", new DateOnly(2026, 2, 28)), ("Rent", huge));
        var fine = await _host.SaveAsync("Move", _setup.TenantId, ("Start", new DateOnly(2026, 1, 1)), ("End", new DateOnly(2026, 1, 31)), ("Rent", """{"2026-01": 5}"""));
        await RecordApi.RefusedAsync(await _host.PutRecordAsync("Moves", broken, Values(("Note", "x"))), RecordValidation.FormulaError, "Total");

        var job = await OkAsync<Guid>(await _host.Admin.PostAsync($"{Root}/Move/recompute", null, Ct));
        await _host.RunJobsAsync();
        var done = await OkAsync<DynamicSchemaJobDto>(await _host.Admin.GetAsync($"{Root}/jobs/{job}", Ct));
        (done.Status, done.Processed, done.Failed).ShouldBe((DynamicSchemaJobStatus.Completed, 1, 1));
        (await _host.RowAsync("Move", fine))!.GetValue("Total").ShouldBe(10m);
    }

    [Fact]
    public async Task Another_records_formula_never_refuses_a_change_and_children_follow_only_what_they_read()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(P(1, "Base"), P(2, "Factor"), P(3, "Note", DynamicPropertyType.Text)));
        await _host.PublishedAsync("Position", "Positions", Definition(Reference(1, "Move", "Move", belongsTo: true), P(2, "Amount"),
            P(3, "Weighted", formula: "{Amount} * {owner.Factor}")));
        await _host.PublishedAsync("Move", "Moves", Definition(P(1, "Base"), P(2, "Factor"), P(3, "Note", DynamicPropertyType.Text),
            P(4, "PerPosition", formula: "{Base} / count(children('Positions'))")));
        var move = await _host.RecordAsync("Moves", ("Factor", 2m));
        var position = await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Positions", Values(("Amount", 10m)), ownerId: move.Id));
        await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync("Moves", move.Id, Values(("Base", 10m))));
        Number(await GetAsync("Moves", move.Id), "PerPosition").ShouldBe(10m);

        // a child stored with a value its formula would not give: a change of the owner the formula does not read leaves it, one it reads computes it
        var stale = await _host.SaveAsync("Position", _setup.TenantId, ("Move", move.Id), ("Amount", 1m), ("Weighted", 999m));
        await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync("Moves", move.Id, Values(("Note", "busy"))));
        (await _host.RowAsync("Position", stale))!.GetValue("Weighted").ShouldBe(999m);
        await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync("Moves", move.Id, Values(("Factor", 3m))));
        (await _host.RowAsync("Position", stale))!.GetValue("Weighted").ShouldBe(3m);
        Number(await GetAsync("Positions", position.Id), "Weighted").ShouldBe(30m);

        // the last positions go: the owner's formula divides by zero, the deletes are not refused and the owner's value is empty
        (await _host.Admin.DeleteAsync($"{RecordsRoot}/Positions/{stale}", Ct)).EnsureSuccessStatusCode();
        (await _host.Admin.DeleteAsync($"{RecordsRoot}/Positions/{position.Id}", Ct)).EnsureSuccessStatusCode();
        Number(await GetAsync("Moves", move.Id), "PerPosition").ShouldBeNull();
    }

    [Fact]
    public async Task A_display_shows_the_label_of_a_list_value_and_follows_its_rename()
    {
        await ListAsync(_host);
        var germany = await AddAsync(_host, Value("Germany", code: "DE"));
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsJsonAsync(Root, Request("Move", "Moves") with { DisplayTemplate = "{{Number}} - {{Country}}" }, Json, Ct));
        await _host.PublishedAsync("Move", "Moves", Definition(P(1, "Number", DynamicPropertyType.Text), Property(2, "Country", DynamicPropertyType.ValueList) with { ValueList = "Countries" },
            P(3, "CountryCode", DynamicPropertyType.Text)));
        var move = await _host.RecordAsync("Moves", ("Number", "M-1"), ("Country", germany.Id));
        move.Display.ShouldBe("M-1 - Germany");

        await OkAsync<DynamicListValueDto>(await _host.Admin.PutAsJsonAsync($"{Lists}/Countries/values/{germany.Id}", Value("Deutschland", code: "DE"), Json, Ct));
        await _host.RunJobsAsync();
        (await GetAsync("Moves", move.Id)).Display.ShouldBe("M-1 - Deutschland");
    }

    [Fact]
    public async Task A_display_follows_the_rename_of_a_list_value_also_on_a_record_whose_formula_fails()
    {
        await ListAsync(_host);
        var germany = await AddAsync(_host, Value("Germany", code: "DE"));
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsJsonAsync(Root, Request("Move", "Moves") with { DisplayTemplate = "{{Number}} - {{Country}}" }, Json, Ct));
        await _host.PublishedAsync("Move", "Moves", Definition(P(1, "Number", DynamicPropertyType.Text), Property(2, "Country", DynamicPropertyType.ValueList) with { ValueList = "Countries" },
            P(3, "Zero"), P(4, "Share", formula: "1 / {Zero}")));
        var move = await _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-1"), ("Country", germany.Id), ("Zero", 0m));

        await OkAsync<DynamicListValueDto>(await _host.Admin.PutAsJsonAsync($"{Lists}/Countries/values/{germany.Id}", Value("Deutschland", code: "DE"), Json, Ct));
        await _host.RunJobsAsync();
        (await GetAsync("Moves", move)).Display.ShouldBe("M-1 - Deutschland");
    }

    [Fact]
    public async Task Many_children_of_a_changed_owner_are_computed_by_a_job_for_that_owner_only()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(P(1, "Factor")));
        await _host.PublishedAsync("Position", "Positions", Definition(Reference(1, "Move", "Move", belongsTo: true), P(2, "Amount"),
            P(3, "Weighted", formula: "{Amount} * {owner.Factor}")));
        var other = Guid.NewGuid();
        var theirs = await _host.SaveAsync("Position", other, ("Move", await _host.SaveAsync("Move", other, ("Factor", 1m))), ("Amount", 1m), ("Weighted", 999m));
        var move = await _host.RecordAsync("Moves", ("Factor", 2m));
        var mine = await _host.SaveAsync("Position", _setup.TenantId, ("Move", move.Id), ("Amount", 1m), ("Weighted", 2m));
        await _host.SaveAsync("Position", _setup.TenantId, ("Move", move.Id), ("Amount", 2m), ("Weighted", 4m));

        var most = RecordFormulas.MostFollowed;
        RecordFormulas.MostFollowed = 1;
        try
        {
            await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync("Moves", move.Id, Values(("Factor", 3m))));
        }
        finally
        {
            RecordFormulas.MostFollowed = most;
        }

        (await _host.RowAsync("Position", mine))!.GetValue("Weighted").ShouldBe(2m);
        await _host.RunJobsAsync();
        (await _host.RowAsync("Position", mine))!.GetValue("Weighted").ShouldBe(3m);
        (await _host.RowAsync("Position", theirs, other))!.GetValue("Weighted").ShouldBe(999m);
    }

    [Fact]
    public async Task An_owner_job_queued_without_a_tenant_computes_the_children_in_the_tenant_of_the_owner()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(P(1, "Factor")));
        await _host.PublishedAsync("Position", "Positions", Definition(Reference(1, "Move", "Move", belongsTo: true), P(2, "Amount"),
            P(3, "Weighted", formula: "{Amount} * {owner.Factor}")));
        var move = await _host.RecordAsync("Moves", ("Factor", 2m));
        var mine = await _host.SaveAsync("Position", _setup.TenantId, ("Move", move.Id), ("Amount", 1m), ("Weighted", 2m));
        await _host.SaveAsync("Position", _setup.TenantId, ("Move", move.Id), ("Amount", 2m), ("Weighted", 4m));
        var most = RecordFormulas.MostFollowed;
        RecordFormulas.MostFollowed = 1;
        try
        {
            await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync("Moves", move.Id, Values(("Factor", 3m))));
        }
        finally
        {
            RecordFormulas.MostFollowed = most;
        }

        // as a save by a user without a tenant (a host user) queues it
        await _host.InScopeAsync(_host.TenantId, async services => await services.GetRequiredService<Coworkee.Infrastructure.Persistence.CoworkeeDbContext>()
            .Set<Domain.DynamicSchemaJob>().ExecuteUpdateAsync(s => s.SetProperty(j => j.TenantId, (Guid?)null), Ct));
        await _host.RunJobsAsync();

        (await _host.RowAsync("Position", mine))!.GetValue("Weighted").ShouldBe(3m);
    }

    [Fact]
    public async Task A_filled_attribute_keeps_the_rules_and_the_write_permission_of_its_target()
    {
        await OkAsync<DynamicValueListDto>(await _host.Admin.PostAsJsonAsync(Lists, new ValueListRequest("Kinds", new Dictionary<string, string> { ["en"] = "Kinds" },
            [new("Note", DynamicAttributeType.Text, TargetProperty: "Short"), new("Code", DynamicAttributeType.Text, TargetProperty: "Code")]), Json, Ct));
        ListValueRequest Kind(string label, string note) => new(label, Attributes: new Dictionary<string, JsonElement> { ["Note"] = J(note), ["Code"] = J(label.ToUpperInvariant()) });
        var tiny = await AddAsync(_host, Kind("Tiny", "ok"), "Kinds");
        var wordy = await AddAsync(_host, Kind("Wordy", "far too long for it"), "Kinds");
        await _host.PublishedAsync("Move", "Moves", Definition(Property(1, "Kind", DynamicPropertyType.ValueList) with { ValueList = "Kinds" },
            Property(2, "Short", DynamicPropertyType.Text) with { MaxLength = 5 }, Property(3, "Code", DynamicPropertyType.Text) with { WritePermission = DynamicEntitiesPermissions.Schemas.Manage }));

        await RecordApi.RefusedAsync(await _host.PostRecordAsync("Moves", Values(("Kind", wordy.Id))), RecordValidation.Length, "Short");
        var creator = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.Create("Move"), DynamicEntitiesPermissions.View("Move")));
        var created = await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Moves", Values(("Kind", tiny.Id)), creator));
        (created.Values["Short"].GetString(), created.Values.GetValueOrDefault("Code").ValueKind).ShouldBe(("ok", JsonValueKind.Null));
        (await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Moves", Values(("Kind", tiny.Id))))).Values["Code"].GetString().ShouldBe("TINY");
    }

    [Fact]
    public async Task A_constant_period_without_a_value_is_refused_as_a_bad_request()
    {
        var response = await _host.Admin.PostAsync(Constants, new StringContent("""{"name":"Vat","values":[{"from":null}]}""", Encoding.UTF8, "application/json"), Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_value_added_in_the_ui_before_code_declares_it_is_adopted_and_declared_values_cannot_be_deleted()
    {
        Task SeedAsync(DynamicHost host) => host.Services.RunSeedContributorAsync<CodeSchemaSync>(new SeedContext(null, false, false), Ct);
        await using (var first = await DynamicHost.StartAsync(app, _setup, configure: builder => builder.Services.AddDynamicEntities(o => o.ValueList("MoveTypes", l => l.Value("Private")))))
        {
            await SeedAsync(first);
        }

        var office = await AddAsync(_host, new ListValueRequest("Office"), "MoveTypes");
        await using var second = await DynamicHost.StartAsync(app, _setup, configure: builder => builder.Services.AddDynamicEntities(o => o.ValueList("MoveTypes", l => l.Value("Private").Value("Office"))));
        await SeedAsync(second);
        var values = await OkAsync<List<DynamicListValueDto>>(await second.Admin.GetAsync($"{Lists}/MoveTypes/values", Ct));
        values.Select(v => v.Label).Order().ShouldBe(["Office", "Private"]);
        values.Single(v => v.Label == "Office").Id.ShouldBe(office.Id);

        await SchemaApi.RefusedAsync(await second.Admin.DeleteAsync($"{Lists}/MoveTypes/values/{office.Id}", Ct), HttpStatusCode.Conflict, CodeSchemaSync.DeclaredInCode);
        await SchemaApi.RefusedAsync(await second.Admin.DeleteAsync($"{Lists}/MoveTypes", Ct), HttpStatusCode.Conflict, CodeSchemaSync.DeclaredInCode);
    }
}
