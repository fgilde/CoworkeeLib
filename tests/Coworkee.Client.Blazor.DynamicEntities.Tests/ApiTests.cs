using System.Net;
using System.Text;
using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Contracts;
using Coworkee.Contracts.DynamicEntities;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests;

public sealed class ApiTests
{
    private readonly List<(string Method, string Url, string? Body)> _requested = [];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private DynamicEntitiesApi Api(object answer, HttpStatusCode status = HttpStatusCode.OK) => new(new HttpClient(new Handler(async request =>
    {
        _requested.Add((request.Method.Method, request.RequestUri!.PathAndQuery, request.Content is null ? null : await request.Content.ReadAsStringAsync(Ct)));
        return new HttpResponseMessage(status) { Content = new StringContent(JsonSerializer.Serialize(answer, CoworkeeJson.Web), Encoding.UTF8, "application/json") };
    })) { BaseAddress = new Uri("https://app.test/") });

    [Fact]
    public async Task The_descriptions_come_back_as_the_server_wrote_them()
    {
        var read = await Api(new[] { Schemas.Move(DynamicGroupingStyle.Dock) }).GetDescriptionsAsync(Ct);

        _requested.ShouldBe([("GET", "/api/v1/dynamic/schemas", null)]);
        var move = read.ShouldHaveSingleItem();
        (move.Key, move.GroupingStyle, move.Versions[0].Members[Schemas.Volume.Id], move.Versions[1].Definition.Properties[1].Type).ShouldBe(("Move", DynamicGroupingStyle.Dock, "Volume_Old", DynamicPropertyType.Number));
    }

    [Fact]
    public async Task Records_are_read_and_written_under_their_set_with_the_concurrency_token_in_the_address()
    {
        var id = Guid.NewGuid();
        var record = new DynamicRecordDto(id, 2, 5, "M-1", null, new Dictionary<string, JsonElement>(), [new("dynamic.required", "A value is required.", "Volume")]);
        var api = Api(record);
        var request = new DynamicRecordRequest(new Dictionary<string, JsonElement> { ["Number"] = JsonSerializer.SerializeToElement("M-1") });

        (await api.CreateRecordAsync("Moves", request, Ct)).Warnings.ShouldHaveSingleItem().Name.ShouldBe("Volume");
        await api.UpdateRecordAsync("Moves", id, request, 5, Ct);
        await api.UpdateRecordAsync("Moves", id, request, cancellationToken: Ct);
        await api.GetRecordAsync("Moves", id, Ct);
        await api.DeleteRecordAsync("a/b", id, Ct);

        _requested.Select(r => (r.Method, r.Url)).ShouldBe(
        [
            ("POST", "/api/v1/dynamic/Moves"), ("PUT", $"/api/v1/dynamic/Moves/{id}?concurrencyToken=5"), ("PUT", $"/api/v1/dynamic/Moves/{id}"),
            ("GET", $"/api/v1/dynamic/Moves/{id}"), ("DELETE", $"/api/v1/dynamic/a%2Fb/{id}"),
        ]);
        _requested[0].Body.ShouldBe("""{"values":{"Number":"M-1"},"ownerId":null}""");
    }

    [Fact]
    public async Task The_title_lookup_and_the_related_records_have_their_routes()
    {
        var (id, other) = (Guid.NewGuid(), Guid.NewGuid());

        (await Api(new[] { new ReferenceTitleDto(id, "Ada") }).LookupAsync("Users", [id, other], cancellationToken: Ct)).ShouldBe([new(id, "Ada")]);
        await Api(Array.Empty<ReferenceTitleDto>()).LookupAsync("Users", null, "a b", 5, Ct);
        await Api(Array.Empty<ReferenceTitleDto>()).LookupAsync("a/b", cancellationToken: Ct);
        (await Api(new[] { new RelatedSetDto("Moves", "Customer", true, 2) }).GetRelatedAsync("Customers", id, Ct)).ShouldBe([new("Moves", "Customer", true, 2)]);

        _requested.ShouldBe(
        [
            ("GET", $"/api/v1/dynamic/lookup/Users?ids={id}&ids={other}", null), ("GET", "/api/v1/dynamic/lookup/Users?search=a%20b&top=5", null),
            ("GET", "/api/v1/dynamic/lookup/a%2Fb", null), ("GET", $"/api/v1/dynamic/Customers/{id}/related", null),
        ]);
    }

    [Fact]
    public async Task Raising_a_record_has_its_preview_and_answers_the_key_of_its_job()
    {
        var (id, job) = (Guid.NewGuid(), Guid.NewGuid());

        (await Api(new RaisePreviewDto(1, 2, ["Reference"], ["Note"], [], [], [])).PreviewRaiseAsync("Moves", id, cancellationToken: Ct)).Appear.ShouldBe(["Reference"]);
        (await Api(job).RaiseAsync("Moves", id, 2, Ct)).ShouldBe(job);

        _requested.ShouldBe([("GET", $"/api/v1/dynamic/Moves/{id}/raise-preview", null), ("POST", $"/api/v1/dynamic/Moves/{id}/raise?toVersion=2", null)]);
    }

    [Fact]
    public async Task A_refusal_names_its_code_and_the_message_per_property()
    {
        var refused = await Should.ThrowAsync<ApiException>(() => Api(
            new { code = "dynamic.range", title = "The value is out of range.", errors = new Dictionary<string, string[]> { ["Volume"] = ["The value is out of range."] } },
            HttpStatusCode.BadRequest).CreateRecordAsync("Moves", new(new Dictionary<string, JsonElement>()), Ct));

        (refused.Status, refused.Code, refused.Errors!["Volume"][0]).ShouldBe((400, "dynamic.range", "The value is out of range."));
    }

    [Fact]
    public async Task A_draft_is_sent_in_the_form_of_a_definition_and_the_schema_routes_carry_the_token()
    {
        var schema = new DynamicSchemaDto(Guid.NewGuid(), "Move", "Moves", new Dictionary<string, string>(), null, null, DynamicGroupingStyle.Line, DynamicPermissionMode.Own,
            DynamicSchemaSource.Ui, true, true, false, true, true, null, null, null, null, 1, null, DateTimeOffset.UnixEpoch, null, 3);
        var api = Api(schema);

        await api.SaveDraftAsync("Move", new DynamicSchemaDefinition(properties: [Schemas.Number]), 3, Ct);
        await api.DiscardDraftAsync("Move", 4, Ct);
        await api.ArchiveAsync("Move", cancellationToken: Ct);
        await api.RestoreAsync("Move", 5, Ct);
        await api.UpdateSchemaAsync("Move", new SchemaRequest("Move", "Moves", new Dictionary<string, string>()), 6, Ct);

        _requested.Select(r => (r.Method, r.Url)).ShouldBe(
        [
            ("PUT", "/api/v1/dynamic-schemas/Move/draft?concurrencyToken=3"), ("DELETE", "/api/v1/dynamic-schemas/Move/draft?concurrencyToken=4"),
            ("POST", "/api/v1/dynamic-schemas/Move/archive"), ("POST", "/api/v1/dynamic-schemas/Move/restore?concurrencyToken=5"),
            ("PUT", "/api/v1/dynamic-schemas/Move?concurrencyToken=6"),
        ]);
        DynamicDefinitionJson.Parse(_requested[0].Body!).Properties.ShouldHaveSingleItem().Name.ShouldBe("Number");
    }

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => answer(request);
    }
}
