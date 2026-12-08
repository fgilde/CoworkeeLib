using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts;
using Coworkee.Contracts.Extraction;
using Coworkee.Contracts.Identity;
using Coworkee.Realtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Extraction.Tests;

/// <summary>The API end to end: queued, run by the job as the user, stored, read, corrected; permissions, access to the document, tenants and the realtime topic.</summary>
public sealed class HandlerTests(ExtractionApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    private static object Part(object values) => new { values, evidence = new[] { new { field = "number", confidence = 0.9, page = (int?)null, quote = "RE-42" } }, continuesPrevious = false };

    [Fact]
    public async Task An_extraction_is_queued_run_by_the_job_and_stored_next_to_the_document()
    {
        app.Memos.Add(_setup.TenantId, "m1", "Invoice RE-42, total 119.00");
        app.Ai.Answer(Part(new { number = "RE-42", total = 119.0 }));

        var queued = await ReadAsync<DocumentExtraction>(await Admin.PostAsync("/api/v1/extractions/memo/m1?schema=invoice", null, Ct));
        queued.Status.ShouldBe(ExtractionStatus.Queued);
        (await ReadAsync<DocumentExtraction>(await Admin.PostAsync("/api/v1/extractions/memo/m1?schema=invoice", null, Ct))).Id.ShouldBe(queued.Id); // asked twice: one extraction

        await app.SettleAsync();

        var done = await ReadAsync<DocumentExtraction>(await Admin.GetAsync("/api/v1/extractions/memo/m1?schema=invoice", Ct));
        (done.Status, done.Engine, done.Model, done.FileName).ShouldBe((ExtractionStatus.Done, "text", "fake-model", "m1.txt"));
        done.Values!.Value.GetProperty("number").GetString().ShouldBe("RE-42");
        done.EvidenceOf("number")!.Quote.ShouldBe("RE-42");
        done.Text.ShouldBeNull();
        (await ReadAsync<DocumentExtraction>(await Admin.GetAsync("/api/v1/extractions/memo/m1?schema=invoice&text=true", Ct))).Text.ShouldBe("Invoice RE-42, total 119.00");
        app.Ai.Requests.ShouldHaveSingleItem().Input.ShouldContain("Invoice RE-42");

        // corrections keep the extracted values; extracting again starts over
        var corrected = await ReadAsync<DocumentExtraction>(await Admin.PutAsJsonAsync("/api/v1/extractions/memo/m1/corrections?schema=invoice",
            new SaveExtractionCorrectionsRequest(JsonSerializer.SerializeToElement(new { number = "RE-43", total = 119.0 })), Ct));
        corrected.Current!.Value.GetProperty("number").GetString().ShouldBe("RE-43");
        corrected.Values!.Value.GetProperty("number").GetString().ShouldBe("RE-42");
        (corrected.ReviewedBy, corrected.ReviewedAt.HasValue).ShouldBe((_setup.AdminUserId, true));

        app.Ai.Answer(Part(new { number = "RE-44" }));
        (await ReadAsync<DocumentExtraction>(await Admin.PostAsync("/api/v1/extractions/memo/m1?schema=invoice&again=true", null, Ct))).Status.ShouldBe(ExtractionStatus.Queued);
        await app.SettleAsync();
        var again = await ReadAsync<DocumentExtraction>(await Admin.GetAsync("/api/v1/extractions/memo/m1?schema=invoice", Ct));
        (again.Values!.Value.GetProperty("number").GetString(), again.Corrected, again.ReviewedBy).ShouldBe(("RE-44", null, null));
    }

    [Fact]
    public async Task A_failed_extraction_keeps_its_reason_and_is_tried_again_on_the_next_start()
    {
        app.Memos.Add(_setup.TenantId, "m1", "text");
        app.Ai.Fail("quota exceeded");

        await Admin.PostAsync("/api/v1/extractions/memo/m1?schema=invoice", null, Ct);
        await app.SettleAsync();

        var failed = await ReadAsync<DocumentExtraction>(await Admin.GetAsync("/api/v1/extractions/memo/m1?schema=invoice", Ct));
        (failed.Status, failed.Error).ShouldBe((ExtractionStatus.Failed, "The document could not be extracted: quota exceeded"));
        (await ReadAsync<DocumentExtraction>(await Admin.PostAsync("/api/v1/extractions/memo/m1?schema=invoice", null, Ct))).Status.ShouldBe(ExtractionStatus.Queued);
        (await Admin.PutAsJsonAsync("/api/v1/extractions/memo/m1/corrections?schema=invoice", new SaveExtractionCorrectionsRequest(JsonSerializer.SerializeToElement(new { })), Ct))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Each_step_needs_its_permission()
    {
        app.Memos.Add(_setup.TenantId, "m1", "text");
        await StoreDoneAsync("m1");
        var reader = app.As(await CreateUserAsync("reader@acme.test", MemoPermissions.View), _setup.TenantId);
        var viewer = app.As(await CreateUserAsync("viewer@acme.test", MemoPermissions.View, ExtractionPermissions.View), _setup.TenantId);
        var corrections = new SaveExtractionCorrectionsRequest(JsonSerializer.SerializeToElement(new { number = "x" }));

        (await reader.GetAsync("/api/v1/extractions/memo/m1?schema=invoice", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await reader.GetAsync("/api/v1/extractions/memo/m1/text", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.GetAsync("/api/v1/extractions/memo/m1?schema=invoice", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await viewer.GetAsync("/api/v1/extractions/memo/m1/text", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await viewer.PostAsync("/api/v1/extractions/memo/m1?schema=invoice&again=true", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await viewer.PutAsJsonAsync("/api/v1/extractions/memo/m1/corrections?schema=invoice", corrections, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var status = await ReadAsync<ExtractionAvailabilityDto>(await viewer.GetAsync("/api/v1/extractions/status", Ct));
        status.ShouldBe(new ExtractionAvailabilityDto(Ai: true, TextReader: false, Ocr: false, CanView: true, CanRun: false, CanCorrect: false));
        app.Ai.Available = false;
        (await ReadAsync<ExtractionAvailabilityDto>(await Admin.GetAsync("/api/v1/extractions/status", Ct))).ShouldBe(new ExtractionAvailabilityDto(false, false, false, true, true, true));
        (await Admin.PostAsync("/api/v1/extractions/memo/m1?schema=invoice&again=true", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_document_the_user_may_not_read_has_no_extraction_for_him()
    {
        app.Memos.Add(_setup.TenantId, "secret", "text", secret: true);
        await StoreDoneAsync("secret");
        var viewer = app.As(await CreateUserAsync("viewer@acme.test", MemoPermissions.View, ExtractionPermissions.View, ExtractionPermissions.Run), _setup.TenantId);

        (await Admin.GetAsync("/api/v1/extractions/memo/secret?schema=invoice", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await viewer.GetAsync("/api/v1/extractions/memo/secret?schema=invoice", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await viewer.PostAsync("/api/v1/extractions/memo/secret?schema=invoice&again=true", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await viewer.GetAsync("/api/v1/extractions/memo/secret/text", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Admin.GetAsync("/api/v1/extractions/unknown/secret?schema=invoice", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Admin.PostAsync("/api/v1/extractions/memo/secret?schema=nope&again=true", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Extractions_of_another_tenant_stay_apart()
    {
        var other = Guid.CreateVersion7();
        app.Memos.Add(_setup.TenantId, "m1", "ours");
        app.Memos.Add(other, "m1", "theirs");
        await StoreDoneAsync("m1", tenantId: other);

        // the same document id in our tenant: nothing extracted here, their row is out of reach
        (await Admin.GetAsync("/api/v1/extractions/memo/m1?schema=invoice", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        app.Ai.Answer(Part(new { number = "OURS" }));
        await Admin.PostAsync("/api/v1/extractions/memo/m1?schema=invoice", null, Ct);
        await app.SettleAsync();
        (await ReadAsync<DocumentExtraction>(await Admin.GetAsync("/api/v1/extractions/memo/m1?schema=invoice", Ct))).Values!.Value.GetProperty("number").GetString().ShouldBe("OURS");
        var theirs = await app.WithServicesAsync(null, null, services =>
            services.GetRequiredService<ExtractionTestDbContext>().Set<StoredExtraction>().IgnoreQueryFilters().SingleAsync(e => e.TenantId == other, Ct));
        theirs.Values.ShouldBe("{\"number\":\"THEIRS\"}");
    }

    [Fact]
    public async Task The_realtime_topic_is_for_users_who_see_extractions_and_read_the_document()
    {
        app.Memos.Add(_setup.TenantId, "open", "text");
        app.Memos.Add(_setup.TenantId, "secret", "text", secret: true);
        var viewer = await CreateUserAsync("viewer@acme.test", MemoPermissions.View, ExtractionPermissions.View);
        var reader = await CreateUserAsync("reader@acme.test", MemoPermissions.View);

        Task<bool> AllowedAsync(Guid user, Guid tenant, string topic) => app.WithServicesAsync(user, tenant, services =>
            services.GetServices<IRealtimeTopicAuthorizer>().Single(a => a.Handles(topic)).AuthorizeAsync(topic, Ct));

        (await AllowedAsync(viewer, _setup.TenantId, ExtractionTopics.Source("memo", "open"))).ShouldBeTrue();
        (await AllowedAsync(viewer, _setup.TenantId, ExtractionTopics.Source("memo", "secret"))).ShouldBeFalse();
        (await AllowedAsync(reader, _setup.TenantId, ExtractionTopics.Source("memo", "open"))).ShouldBeFalse();
        (await AllowedAsync(_setup.AdminUserId, _setup.TenantId, ExtractionTopics.Source("memo", "secret"))).ShouldBeTrue();
        (await AllowedAsync(_setup.AdminUserId, Guid.CreateVersion7(), ExtractionTopics.Source("memo", "open"))).ShouldBeFalse();
        (await AllowedAsync(_setup.AdminUserId, _setup.TenantId, ExtractionTopics.Source("nope", "open"))).ShouldBeFalse();
        (await AllowedAsync(_setup.AdminUserId, _setup.TenantId, "extractions:memo")).ShouldBeFalse();
        new StoredExtraction { SourceKind = "memo", SourceId = "open", SchemaKey = "invoice", Schema = "{}" }.RealtimeTopics.ShouldBe(["extractions:memo:open"]);
    }

    [Fact]
    public async Task Code_extracts_directly_without_storing_and_starts_with_a_schema_of_its_own()
    {
        app.Memos.Add(_setup.TenantId, "m1", "Invoice RE-42");
        app.Ai.Answer(Part(new { number = "RE-42" })).Answer(Part(new { number = "RE-42" }));
        var schema = new ExtractionSchema { Fields = [new ExtractionField { Name = "number", Label = "Number" }] };

        var direct = await app.WithServicesAsync(_setup.AdminUserId, _setup.TenantId, services =>
            services.GetRequiredService<IDocumentExtractionService>().ExtractAsync(new DocumentSource("memo", "m1"), schema, cancellationToken: Ct));
        direct.Value.ShouldSatisfyAllConditions(d => d.Id.ShouldBeNull(), d => d.SourceKind.ShouldBe("memo"), d => d.Values!.Value.GetProperty("number").GetString().ShouldBe("RE-42"));

        var started = await app.WithServicesAsync(_setup.AdminUserId, _setup.TenantId, services =>
            services.GetRequiredService<IDocumentExtractionService>().StartAsync(new DocumentSource("memo", "m1"), schema, cancellationToken: Ct));
        started.Value.SchemaKey.ShouldBe(schema.EffectiveKey);
        await app.SettleAsync();
        var stored = await app.WithServicesAsync(_setup.AdminUserId, _setup.TenantId, services =>
            services.GetRequiredService<IDocumentExtractionService>().GetAsync(new DocumentSource("memo", "m1"), schema.EffectiveKey, cancellationToken: Ct));
        stored.Value.Status.ShouldBe(ExtractionStatus.Done);
        (await app.WithServicesAsync(null, null, services => services.GetRequiredService<ExtractionTestDbContext>().Set<StoredExtraction>().IgnoreQueryFilters().CountAsync(Ct))).ShouldBe(1);
    }

    private Task StoreDoneAsync(string memo, Guid? tenantId = null) => app.WithServicesAsync(null, tenantId ?? _setup.TenantId, async services =>
    {
        var db = services.GetRequiredService<ExtractionTestDbContext>();
        var stored = new StoredExtraction { SourceKind = "memo", SourceId = memo, SchemaKey = "invoice", Schema = JsonSerializer.Serialize(ExtractionSchema.For<Invoice>("invoice"), CoworkeeJson.Web) };
        stored.TenantId = tenantId ?? _setup.TenantId;
        stored.Status = ExtractionStatus.Done;
        stored.Values = tenantId is null ? "{\"number\":\"RE-42\"}" : "{\"number\":\"THEIRS\"}";
        db.Add(stored);
        await db.SaveChangesAsync(Ct);
        return 0;
    });

    private async Task<Guid> CreateUserAsync(string email, params string[] permissions)
    {
        var user = await ReadAsync<UserDto>(await Admin.PostAsJsonAsync("/api/v1/identity/users", new CreateUserRequest(email, "Passw0rd!x", null, null), Ct));
        if (permissions.Length > 0)
        {
            var role = await ReadAsync<Guid>(await Admin.PostAsJsonAsync("/api/v1/identity/roles", new RoleRequest($"Role {email}", null), Ct));
            (await Admin.PutAsJsonAsync($"/api/v1/identity/permissions/grants/Role/{role}", new NameListRequest(permissions), Ct)).EnsureSuccessStatusCode();
            (await Admin.PutAsJsonAsync($"/api/v1/identity/users/{user.Id}/roles", new IdListRequest([role]), Ct)).EnsureSuccessStatusCode();
        }

        return user.Id;
    }

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        }

        return (await response.Content.ReadFromJsonAsync<T>(CoworkeeJson.Web, Ct))!;
    }
}
