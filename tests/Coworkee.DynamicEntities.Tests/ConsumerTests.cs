using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Coworkee.Contracts.Alerts;
using Coworkee.Contracts.Attachments;
using Coworkee.Contracts.Auditing;
using Coworkee.Contracts.Data;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Query;
using Coworkee.Contracts.Reporting;
using Coworkee.Contracts.Search;
using Coworkee.Contracts.Webhooks;
using Coworkee.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using static Coworkee.DynamicEntities.Tests.RecordApi;
using static Coworkee.DynamicEntities.Tests.SchemaApi;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>
/// A published schema is a set of every consumer that lists sets by itself (webhooks, alerts, history, global search, attachments, reports,
/// facets) and leaves them when it is archived or the schema turns the consumer off.
/// </summary>
public sealed class ConsumerTests(DynamicApp app) : IAsyncLifetime
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private SetupResultDto _setup = null!;
    private DynamicHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DynamicPropertyDefinition Status => Property(3, "Status", DynamicPropertyType.Choice) with
    {
        Facet = FacetMode.Values,
        Choices = [new("Open", new Dictionary<string, string>()), new("Done", new Dictionary<string, string>())],
    };

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _host = await DynamicHost.StartAsync(app, _setup);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    private Task MovesAsync(params DynamicPropertyDefinition[] more) => _host.PublishedAsync("Move", "Moves", Definition(
        [Property(1, "Number", DynamicPropertyType.Text) with { Searchable = true }, Property(2, "Volume", DynamicPropertyType.Number) with { Facet = FacetMode.Range }, Status, .. more]));

    private Task<DynamicRecordDto> MoveAsync(string number, decimal volume, string status = "Open") =>
        _host.RecordAsync("Moves", ("Number", number), ("Volume", volume), ("Status", status));

    private async Task ArchiveAsync() => await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsync($"{Root}/Move/archive", null, Ct));

    [Fact]
    public async Task A_save_with_webhooks_and_alerts_is_an_event_and_a_rule_watches_the_set_until_it_is_archived()
    {
        (await EventTypesAsync()).ShouldNotContain("moves.created");
        await MovesAsync();
        (await EventTypesAsync()).ShouldBe(["moves.created", "moves.deleted", "moves.updated"], ignoreOrder: true);

        // the save passes the sinks of both modules: one webhook event with the record, no failure
        var created = await MoveAsync("M-7", 7);
        await MoveAsync("M-2", 2);
        var change = JsonSerializer.Deserialize<Webhooks.WebhookEntityChanged>((await OutboxAsync(created.Id)).ShouldHaveSingleItem(), Web)!;
        (change.EntityType, change.Action).ShouldBe(("Moves", "created"));

        var rule = new AlertRuleRequest("Big moves", "Moves", QueryJson.Serialize(new QueryGroup { Children = [new QueryRule { Field = "Volume", Operator = QueryOperator.GreaterThan, Value = "5" }] }));
        var preview = await OkAsync<AlertPreviewDto>(await _host.Admin.PostAsJsonAsync("/api/v1/alerts/preview", rule, Json, Ct));
        (preview.Problem, preview.Rows.ShouldHaveSingleItem().Id).ShouldBe((null, created.Id));

        // the schema turns webhooks off: no events of the set, the save still passes
        await _host.ChangeAsync("Move", s => s.Webhooks = false);
        (await EventTypesAsync()).ShouldNotContain("moves.created");
        (await OutboxAsync((await MoveAsync("M-9", 9)).Id)).ShouldBeEmpty();

        await ArchiveAsync();
        (await _host.Admin.PostAsJsonAsync("/api/v1/alerts/preview", rule, Json, Ct)).IsSuccessStatusCode.ShouldBeFalse();
    }

    [Fact]
    public async Task A_record_shows_its_history_and_restores_an_earlier_value()
    {
        await MovesAsync();
        var move = await MoveAsync("M-1", 2);
        (await _host.PutRecordAsync("Moves", move.Id, Values(("Volume", 3)))).EnsureSuccessStatusCode();
        (await HistorySetsAsync()).ShouldContain("Moves");

        var history = await OkAsync<EntityHistoryDto>(await _host.Admin.GetAsync($"/api/v1/history/Moves/{move.Id}", Ct));
        (history.CanRestore, history.Entries.Count).ShouldBe((true, 2));
        // a number read back from its column has the column's scale: shown without those zeros
        var volume = history.Entries[0].Changes.Single(c => c.Property == "Volume");
        (volume.OldText, volume.NewText).ShouldBe(("2", "3"));
        var restore = new EntityHistoryRestoreRequest(history.Entries[^1].Id);
        var preview = await OkAsync<EntityHistoryPreviewDto>(await _host.Admin.PostAsJsonAsync($"/api/v1/history/Moves/{move.Id}/preview", restore, Ct));
        var restored = await _host.Admin.PostAsJsonAsync($"/api/v1/history/Moves/{move.Id}/restore", restore with { Version = preview.Version }, Ct);
        restored.StatusCode.ShouldBe(HttpStatusCode.NoContent, await restored.Content.ReadAsStringAsync(Ct));

        // back through the update command: the value and a third audit entry
        (await _host.JsonAsync($"{RecordsRoot}/Moves/{move.Id}")).GetProperty("values").GetProperty("Volume").GetDecimal().ShouldBe(2);
        (await app.AuditAsync("Move")).Count(e => e.EntityId == move.Id.ToString()).ShouldBe(3);

        // the schema turns history off: the set is not offered
        await _host.ChangeAsync("Move", s => s.History = false);
        (await HistorySetsAsync()).ShouldNotContain("Moves");
        (await _host.Admin.GetAsync($"/api/v1/history/Moves/{move.Id}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        await _host.ChangeAsync("Move", s => s.History = true);
        (await HistorySetsAsync()).ShouldContain("Moves");
        await ArchiveAsync();
        (await HistorySetsAsync()).ShouldNotContain("Moves");
    }

    [Fact]
    public async Task A_searchable_schema_is_found_with_its_display_as_title()
    {
        await _host.PublishedAsync("Customer", "Customers", Definition(Property(1, "Name", DynamicPropertyType.Text)));
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsJsonAsync(Root, Request("Move", "Moves") with { DisplayTemplate = "Move {{Number}}" }, Json, Ct));
        await MovesAsync();
        await MoveAsync("M-17", 1);
        var reader = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Customer")));

        var hit = (await SearchAsync("M-17")).Hits.ShouldHaveSingleItem();
        (hit.Title, hit.Group).ShouldBe(("Move M-17", "Move"));
        hit.Url!.ShouldStartWith("/data/Moves?");
        (await SearchAsync("M-17", reader)).Hits.ShouldBeEmpty();

        await _host.ChangeAsync("Move", s => s.Search = false);
        (await SearchAsync("M-17")).Hits.ShouldBeEmpty();
        await _host.ChangeAsync("Move", s => s.Search = true);
        (await SearchAsync("M-17")).Hits.ShouldHaveSingleItem();
        await ArchiveAsync();
        (await SearchAsync("M-17")).Hits.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_files_property_is_a_slot_guarded_by_the_record()
    {
        await MovesAsync(Property(4, "Papers", DynamicPropertyType.Files));
        var move = await MoveAsync("M-1", 1);
        var slot = "/" + AttachmentUrls.Slot("Moves", move.Id, "Papers");

        (await UploadAsync(slot)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await _host.Admin.GetFromJsonAsync<List<AttachmentSlotDto>>($"/{AttachmentUrls.Root}/Moves/{move.Id}", Ct))!
            .Select(s => (s.Slot, s.Items.Count)).ShouldBe([("Papers", 1)]);
        // a record nobody has, and a user who may see the set but not change it
        (await UploadAsync("/" + AttachmentUrls.Slot("Moves", Guid.CreateVersion7(), "Papers"))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var reader = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Move")));
        (await UploadAsync(slot, reader)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        await ArchiveAsync();
        (await UploadAsync(slot)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_report_over_a_dynamic_set_groups_and_sums()
    {
        await MovesAsync();
        await MoveAsync("M-1", 2);
        await MoveAsync("M-2", 5, "Done");
        await MoveAsync("M-3", 4);

        (await SourceAsync()).ShouldNotBeNull().Fields.Select(f => f.Path).ShouldContain("Volume");
        var result = await OkAsync<ReportQueryResult>(await _host.Admin.PostAsJsonAsync("/api/v1/reports/query",
            new ReportQueryRequest("Moves", GroupBy: new ReportGroupBy("Status"), Aggregates: [new ReportAggregate(AggregateFunction.Sum, "Volume")]), Json, Ct));
        result.Rows.Select(r => (r.Key!.Value, r.Values[0])).OrderBy(r => r.Value).ShouldBe([("Done", 5d), ("Open", 6d)]);

        // a property published later is a field of the source
        await MovesAsync(Property(4, "Weight", DynamicPropertyType.Number));
        (await SourceAsync())!.Fields.Select(f => f.Path).ShouldContain("Weight");
        await ArchiveAsync();
        (await SourceAsync()).ShouldBeNull();
    }

    [Fact]
    public async Task Values_range_and_owner_facets_follow_the_schema()
    {
        // the owner facet shows the display of the owner
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsJsonAsync(Root, Request("Move", "Moves") with { DisplayTemplate = "{{Number}}" }, Json, Ct));
        await MovesAsync(Property(4, "Note", DynamicPropertyType.Text));
        var big = await MoveAsync("M-1", 9);
        await MoveAsync("M-2", 2, "Done");
        await MoveAsync("M-3", 4);
        await _host.PublishedAsync("Line", "Lines", Definition(Reference(1, "Move", "Move", belongsTo: true) with { Facet = FacetMode.Values }));
        (await _host.PostRecordAsync("Lines", [], ownerId: big.Id)).EnsureSuccessStatusCode();

        var facets = await FacetsAsync("Moves");
        facets.Single(f => f.Field == "Status").Options.Select(o => (o.Label, o.Count)).OrderBy(o => o.Label).ShouldBe([("Done", 1), ("Open", 2)]);
        var volume = facets.Single(f => f.Field == "Volume");
        volume.Type.ShouldBe(FacetKind.Range);
        JsonSerializer.Serialize(volume).ShouldContain("9");
        facets.ShouldNotContain(f => f.Field == "Note" || f.Field == "Number");
        (await FacetsAsync("Lines")).Single(f => f.Label == "Move").Options.Select(o => (o.Label, o.Count)).ShouldBe([("M-1", 1)]);
    }

    private async Task<string[]> EventTypesAsync() =>
        [.. (await _host.Admin.GetFromJsonAsync<WebhookEventTypeDto[]>("/api/v1/webhooks/event-types", Ct))!.Select(t => t.Name).Where(n => n.StartsWith("moves.", StringComparison.Ordinal))];

    private Task<List<string>> OutboxAsync(Guid id) => app.WithDbAsync(db =>
    {
        var key = id.ToString();
        return db.Set<OutboxMessage>().IgnoreQueryFilters().Where(m => m.Payload.Contains(key) && m.Type.Contains("WebhookEntityChanged")).Select(m => m.Payload).ToListAsync(Ct);
    });

    private async Task<string[]> HistorySetsAsync() =>
        [.. (await _host.Admin.GetFromJsonAsync<EntityHistorySetDto[]>("/api/v1/history", Ct))!.Select(s => s.EntitySet)];

    private async Task<GlobalSearchResult> SearchAsync(string q, HttpClient? client = null) =>
        (await (client ?? _host.Admin).GetFromJsonAsync<GlobalSearchResult>($"/api/v1/search?types=moves&q={q}", Ct))!;

    private Task<HttpResponseMessage> UploadAsync(string slot, HttpClient? client = null)
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes("a"));
        content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        return (client ?? _host.Admin).PostAsync($"{slot}?name=a.txt", content, Ct);
    }

    private async Task<ReportSourceDto?> SourceAsync() =>
        (await _host.Admin.GetFromJsonAsync<ReportSourceDto[]>("/api/v1/reports/sources", Json, Ct))!.SingleOrDefault(s => s.EntitySet == "Moves");

    private async Task<List<FacetGroupDto>> FacetsAsync(string set)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/odata/{set}");
        request.Headers.Add("Prefer", "odata.include-annotations=\"cn.facets\"");
        var response = await _host.Admin.SendAsync(request, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        response.IsSuccessStatusCode.ShouldBeTrue(body);
        return JsonDocument.Parse(body).RootElement.TryGetProperty("@cn.facets", out var facets) ? facets.Deserialize<List<FacetGroupDto>>(Json)! : [];
    }
}
