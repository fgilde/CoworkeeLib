using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Coworkee.Application.Ai;
using Coworkee.Application.Setup;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Extraction;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Documents;
using Coworkee.Files.Attachments;
using Coworkee.Infrastructure.Outbox;
using Coworkee.Identity.Setup;
using Microsoft.Extensions.DependencyInjection;
using static Coworkee.DynamicEntities.Tests.RecordApi;
using static Coworkee.DynamicEntities.Tests.SchemaApi;
using static Coworkee.DynamicEntities.Tests.TestSchemas;
using static Coworkee.DynamicEntities.Tests.ValueListTests;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>The import from documents with a fake AI: upload, extraction, matching, existing records, the duplicate strategies, permissions and tenants.</summary>
public sealed class DocumentImportTests(DynamicApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private DynamicHost _host = null!;
    private readonly FakeAi _ai = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Imports(string set = "Moves") => $"{RecordsRoot}/{set}/imports";

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _host = await DynamicHost.StartAsync(app, _setup, configure: builder =>
        {
            builder.Services.AddSingleton<IAiStructuredGenerator>(_ai);
            builder.Services.AddSingleton<UserJobs>();
            builder.Services.AddScoped<IBackgroundJobs, UserJobsClient>();
            builder.Services.AddSingleton<OutboxProcessor<DynamicTestDbContext>>();
        });
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    private static ListValueRequest Country(string label, string code, params string[] aliases) =>
        new(label, null, aliases, null, null, 0, new Dictionary<string, JsonElement> { ["Code"] = J(code) });

    private async Task<(DynamicListValueDto Germany, DynamicListValueDto France)> SchemaAsync()
    {
        await OkAsync<DynamicValueListDto>(await _host.Admin.PostAsJsonAsync(Lists,
            new ValueListRequest("Countries", new Dictionary<string, string> { ["en"] = "Countries" }, [new("Code", DynamicAttributeType.Text, MatchKey: true)]), Json, Ct));
        var germany = await AddAsync(_host, Country("Germany", "DE", "Deutschland"));
        var france = await AddAsync(_host, Country("France", "FR"));
        var ai = new DynamicPropertyAi { FromDocuments = true };
        await _host.PublishedAsync("Move", "Moves", Definition(
            Property(1, "Number", DynamicPropertyType.Text) with { Ai = ai with { Aliases = ["Move no."] }, Unique = true },
            Property(2, "Volume", DynamicPropertyType.Number) with { Ai = ai with { Description = "in cubic metres", FormatHint = "12.5" } },
            Property(3, "Country", DynamicPropertyType.ValueList) with { ValueList = "Countries", Ai = ai },
            Property(4, "Note", DynamicPropertyType.Text),
            Property(5, "Papers", DynamicPropertyType.Files)));
        return (germany, france);
    }

    private static object Answer(params object[] records) => new { values = new { records }, evidence = Array.Empty<object>(), continuesPrevious = false };

    private static object Row(string number, decimal? volume, string? country) => new { Number = number, Volume = volume, Country = country };

    private Task<HttpResponseMessage> UploadAsync(HttpClient client, string name = "move.pdf", Guid? ownerId = null)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.ASCII.GetBytes("%PDF-1.4 a move"));
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", name);
        return client.PostAsync(Imports() + (ownerId is { } owner ? $"?ownerId={owner}" : string.Empty), form, Ct);
    }

    /// <summary>Uploads a document the AI answers with <paramref name="answer"/> and runs its extraction.</summary>
    private async Task<DynamicImportDocumentDto> ExtractedAsync(object answer, HttpClient? client = null)
    {
        _ai.Answer(answer);
        var document = await OkAsync<DynamicImportDocumentDto>(await UploadAsync(client ?? _host.Admin));
        // the queued extraction is a domain event in the outbox; its job runs as the uploader
        while (await _host.Services.GetRequiredService<OutboxProcessor<DynamicTestDbContext>>().ProcessBatchAsync(50, CancellationToken.None) > 0)
        {
        }

        await _host.Services.GetRequiredService<UserJobs>().RunAsync(_host.Services);
        return document;
    }

    private async Task<DynamicImportResultDto> SaveAsync(DynamicImportSaveRequest request, HttpClient? client = null) =>
        await OkAsync<DynamicImportResultDto>(await (client ?? _host.Admin).PostAsJsonAsync($"{Imports()}/save", request, Json, Ct));

    [Fact]
    public async Task Records_of_a_document_are_extracted_matched_checked_and_saved_with_the_document_as_their_file()
    {
        var (germany, france) = await SchemaAsync();
        var document = await ExtractedAsync(Answer(Row("M-1", 12.5m, "Deutschland"), Row("M-2", 3, "FR"), Row("M-3", 1, "Narnia")));

        // what the AI got: one list of records, the hints, the list's labels as known values
        var request = _ai.Requests.ShouldHaveSingleItem();
        request.Instructions.ShouldContain("Also called: Move no.");
        request.Instructions.ShouldContain("in cubic metres");
        request.Instructions.ShouldContain("Known values: France, Germany");
        request.Instructions.ShouldNotContain("Note (");
        document.SchemaKey.ShouldBe("dynamic-Move-1");

        var check = await OkAsync<DynamicImportCheckDto>(await _host.Admin.PostAsJsonAsync($"{Imports()}/check", new DynamicImportCheckRequest([document.Id], ["Number"]), Json, Ct));
        check.Documents.ShouldHaveSingleItem().Status.ShouldBe(ExtractionStatus.Done);
        check.Rows.Select(r => r.Values.GetValueOrDefault("Country").ToString()).ShouldBe([germany.Id.ToString(), france.Id.ToString(), string.Empty]); // alias, match key, none
        check.Rows.ShouldAllBe(r => r.ExistingId == null);
        check.Unmatched.ShouldHaveSingleItem().ShouldBe(new DynamicUnmatchedValueDto("Country", "Countries", "Narnia", 1));

        // Narnia is Germany for this import; every record gets the document
        var result = await SaveAsync(new DynamicImportSaveRequest([document.Id], Choices: [new("Country", "narnia", germany.Id)], FilesProperty: "Papers"));
        (result.Created, result.Updated, result.Skipped, result.Failed.Count).ShouldBe((3, 0, 0, 0));
        foreach (var id in result.Records)
        {
            var record = await OkAsync<DynamicRecordDto>(await _host.Admin.GetAsync($"{RecordsRoot}/Moves/{id}", Ct));
            record.Values["Country"].GetGuid().ShouldNotBe(Guid.Empty);
            var files = await _host.InScopeAsync(_host.TenantId, services => services.GetRequiredService<IRecordAttachments>().ListAsync("Moves", id, "Papers", Ct));
            files.ShouldHaveSingleItem().FileName.ShouldBe("move.pdf");
        }

        (await app.AuditAsync("Move")).Where(e => e.Action == Infrastructure.Auditing.AuditAction.Created).ShouldAllBe(e => e.Reason == "Document import: move.pdf");
        (await OkAsync<List<DynamicImportDocumentDto>>(await _host.Admin.GetAsync(Imports(), Ct))).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_existing_record_is_skipped_filled_kept_where_a_person_changed_it_or_overwritten()
    {
        var (germany, _) = await SchemaAsync();
        var typed = await _host.RecordAsync("Moves", ("Number", "M-1"), ("Volume", 1m));
        await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync("Moves", typed.Id, Values(("Volume", 2m)))); // changed by hand
        var imported = (await SaveAsync(new DynamicImportSaveRequest([(await ExtractedAsync(Answer(Row("M-2", 5, null)))).Id]))).Records.Single();
        await SaveAsync(new DynamicImportSaveRequest([(await ExtractedAsync(Answer(Row("M-2", 6, null)))).Id], DynamicDuplicateStrategy.Overwrite, ["Number"]));

        async Task<DynamicImportResultDto> AgainAsync(DynamicDuplicateStrategy strategy) =>
            await SaveAsync(new DynamicImportSaveRequest([(await ExtractedAsync(Answer(Row("M-1", 12.5m, "Germany"), Row("M-2", 7, "Germany")))).Id], strategy, ["Number"]));
        async Task<(decimal? Volume, JsonElement Country)> ValuesAsync(Guid id)
        {
            var record = await OkAsync<DynamicRecordDto>(await _host.Admin.GetAsync($"{RecordsRoot}/Moves/{id}", Ct));
            return (record.Values["Volume"].ValueKind == JsonValueKind.Number ? record.Values["Volume"].GetDecimal() : null, record.Values["Country"]);
        }

        (await AgainAsync(DynamicDuplicateStrategy.Skip)).ShouldSatisfyAllConditions(r => r.Skipped.ShouldBe(2), r => r.Created.ShouldBe(0));
        (await ValuesAsync(typed.Id)).Volume.ShouldBe(2m);

        (await AgainAsync(DynamicDuplicateStrategy.FillEmpty)).Updated.ShouldBe(2);
        (await ValuesAsync(typed.Id)).ShouldSatisfyAllConditions(v => v.Volume.ShouldBe(2m), v => v.Country.GetGuid().ShouldBe(germany.Id));

        // the hand-made change stays; what only imports wrote is replaced
        (await AgainAsync(DynamicDuplicateStrategy.KeepManual)).Updated.ShouldBe(2);
        (await ValuesAsync(typed.Id)).Volume.ShouldBe(2m);
        (await ValuesAsync(imported)).Volume.ShouldBe(7m);

        (await AgainAsync(DynamicDuplicateStrategy.Overwrite)).Updated.ShouldBe(2);
        (await ValuesAsync(typed.Id)).Volume.ShouldBe(12.5m);
    }

    [Fact]
    public async Task Importing_needs_create_and_import_and_the_extraction_and_stays_in_the_tenant_and_with_its_uploader()
    {
        await SchemaAsync();
        var noImport = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.Create("Move"), DynamicEntitiesPermissions.View("Move"), ExtractionPermissions.Run, ExtractionPermissions.View));
        (await UploadAsync(noImport)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var noExtraction = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.Create("Move"), DynamicEntitiesPermissions.Import("Move"), DynamicEntitiesPermissions.View("Move")));
        (await UploadAsync(noExtraction)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await OkAsync<List<DynamicImportDocumentDto>>(await noExtraction.GetAsync(Imports(), Ct))).ShouldBeEmpty();

        // another tenant has M-1; an importer of this tenant neither sees its document nor finds its record
        var beta = await _host.OtherTenantAsync(app);
        var theirs = await OkAsync<DynamicRecordDto>(await _host.PostRecordAsync("Moves", Values(("Number", "M-1")), beta));
        var betaDocument = await ExtractedAsync(Answer(Row("M-9", 1, null)), beta);
        var importer = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.Create("Move"), DynamicEntitiesPermissions.Import("Move"), DynamicEntitiesPermissions.View("Move"),
            DynamicEntitiesPermissions.Edit("Move"), ExtractionPermissions.Run, ExtractionPermissions.View));
        (await importer.PostAsJsonAsync($"{Imports()}/check", new DynamicImportCheckRequest([betaDocument.Id]), Json, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await _host.Admin.PostAsJsonAsync($"{Imports()}/check", new DynamicImportCheckRequest([betaDocument.Id]), Json, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var mine = await ExtractedAsync(Answer(Row("M-1", 4, null)), importer);
        var check = await OkAsync<DynamicImportCheckDto>(await importer.PostAsJsonAsync($"{Imports()}/check", new DynamicImportCheckRequest([mine.Id], ["Number"]), Json, Ct));
        check.Rows.ShouldHaveSingleItem().ExistingId.ShouldBeNull();
        // the extraction of a document only its uploader opens
        (await _host.Admin.GetAsync($"/api/v1/extractions/{mine.SourceKind}/{mine.SourceId}?schema={mine.SchemaKey}", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await SaveAsync(new DynamicImportSaveRequest([mine.Id], KeyProperties: ["Number"]), importer)).Created.ShouldBe(1);
        (await OkAsync<DynamicRecordDto>(await beta.GetAsync($"{RecordsRoot}/Moves/{theirs.Id}", Ct))).Values["Volume"].ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Reference_pictures_are_managed_per_property_and_go_to_the_ai_with_the_import()
    {
        await SchemaAsync();
        var form = new MultipartFormDataContent();
        var png = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        png.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(png, "file", "old.png");
        var numberId = Property(1, "Number", DynamicPropertyType.Text).Id;
        var url = $"{Root}/Move/reference-images?propertyId={numberId}&x=0.1&y=0.2&width=0.3&height=0.1&hint=top%20right";
        var creator = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.Create("Move"), DynamicEntitiesPermissions.Import("Move")));
        (await creator.PostAsync(url, form, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var image = await OkAsync<DynamicReferenceImageDto>(await _host.Admin.PostAsync(url, form, Ct));
        (image.Region, image.Hint).ShouldBe((new ExtractionRegion(0.1, 0.2, 0.3, 0.1), "top right"));
        (await _host.Admin.PutAsJsonAsync($"{Root}/reference-images/{image.Id}", new DynamicReferenceImageRequest(new ExtractionRegion(0.9, 0, 0.5, 0.1), null), Json, Ct))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        await ExtractedAsync(Answer(Row("M-1", 1, null)));
        var sent = _ai.Requests.ShouldHaveSingleItem().Files!;
        sent.Select(f => f.Name).ShouldBe(["old.png", "move.pdf"]);
        sent[0].Label!.ShouldContain("Example for the field \"Number\" (Number). Hint: top right.");

        (await _host.Admin.DeleteAsync($"{Root}/reference-images/{image.Id}", Ct)).EnsureSuccessStatusCode();
        (await OkAsync<List<DynamicReferenceImageDto>>(await _host.Admin.GetAsync($"{Root}/Move/reference-images", Ct))).ShouldBeEmpty();
    }

    private async Task<DynamicRecordDto> RecordOfAsync(Guid id) => await OkAsync<DynamicRecordDto>(await _host.Admin.GetAsync($"{RecordsRoot}/Moves/{id}", Ct));

    private Task<IReadOnlyList<Contracts.Attachments.RecordAttachmentDto>> PapersAsync(Guid id) =>
        _host.InScopeAsync(_host.TenantId, services => services.GetRequiredService<IRecordAttachments>().ListAsync("Moves", id, "Papers", Ct));

    [Fact]
    public async Task Keep_manual_keeps_what_a_person_typed_when_creating_the_record()
    {
        await SchemaAsync();
        var typed = await _host.RecordAsync("Moves", ("Number", "M-1"), ("Volume", 1m));
        await SaveAsync(new DynamicImportSaveRequest([(await ExtractedAsync(Answer(Row("M-1", 5, null)))).Id], DynamicDuplicateStrategy.KeepManual, ["Number"]));
        (await RecordOfAsync(typed.Id)).Values["Volume"].GetDecimal().ShouldBe(1m);
    }

    [Fact]
    public async Task The_document_is_attached_once_and_only_where_the_strategy_writes()
    {
        await SchemaAsync();
        var typed = await _host.RecordAsync("Moves", ("Number", "M-1"));
        var paper = new ByteArrayContent("%PDF signed"u8.ToArray());
        paper.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        (await _host.Admin.PostAsync($"/{Contracts.Attachments.AttachmentUrls.Root}/Moves/{typed.Id}/Papers?name=signed.pdf", paper, Ct)).EnsureSuccessStatusCode();

        // fill empty values of a record that has a paper: the document is not added to it
        await SaveAsync(new DynamicImportSaveRequest([(await ExtractedAsync(Answer(Row("M-1", 5, null)))).Id], DynamicDuplicateStrategy.FillEmpty, ["Number"], FilesProperty: "Papers"));
        (await PapersAsync(typed.Id)).Select(p => p.FileName).ShouldBe(["signed.pdf"]);

        // overwrite twice with the same document: it is there once
        await SaveAsync(new DynamicImportSaveRequest([(await ExtractedAsync(Answer(Row("M-1", 6, null)))).Id], DynamicDuplicateStrategy.Overwrite, ["Number"], FilesProperty: "Papers"));
        await SaveAsync(new DynamicImportSaveRequest([(await ExtractedAsync(Answer(Row("M-1", 7, null)))).Id], DynamicDuplicateStrategy.Overwrite, ["Number"], FilesProperty: "Papers"));
        (await PapersAsync(typed.Id)).Select(p => p.FileName).Order().ShouldBe(["move.pdf", "signed.pdf"]);
    }

    [Fact]
    public async Task A_files_property_with_a_write_permission_takes_documents_only_from_who_holds_it()
    {
        await SchemaAsync();
        var ai = new DynamicPropertyAi { FromDocuments = true };
        await _host.PublishedAsync("Move", "Moves", Definition(
            Property(1, "Number", DynamicPropertyType.Text) with { Ai = ai, Unique = true },
            Property(2, "Volume", DynamicPropertyType.Number) with { Ai = ai },
            Property(3, "Country", DynamicPropertyType.ValueList) with { ValueList = "Countries", Ai = ai },
            Property(4, "Note", DynamicPropertyType.Text),
            Property(5, "Papers", DynamicPropertyType.Files) with { WritePermission = DynamicEntitiesPermissions.Schemas.Manage }));
        var importer = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.Create("Move"), DynamicEntitiesPermissions.Import("Move"), DynamicEntitiesPermissions.View("Move"),
            DynamicEntitiesPermissions.Edit("Move"), ExtractionPermissions.Run, ExtractionPermissions.View));
        var document = await ExtractedAsync(Answer(Row("M-1", 4, null)), importer);
        (await importer.PostAsJsonAsync($"{Imports()}/save", new DynamicImportSaveRequest([document.Id], FilesProperty: "Papers"), Json, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // the files endpoint refuses him the slot as well
        var saved = (await SaveAsync(new DynamicImportSaveRequest([document.Id]), importer)).Records.Single();
        var paper = new ByteArrayContent("%PDF"u8.ToArray());
        paper.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        (await importer.PostAsync($"/{Contracts.Attachments.AttachmentUrls.Root}/Moves/{saved}/Papers?name=a.pdf", paper, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_save_sent_twice_at_once_saves_the_records_once_and_rows_with_the_same_key_are_one_record()
    {
        await SchemaAsync();
        var document = await ExtractedAsync(Answer(Row("M-1", 1, null), Row("M-1", 2, null), Row("M-2", 3, null)));
        var request = new DynamicImportSaveRequest([document.Id], DynamicDuplicateStrategy.Overwrite, ["Number"]);
        var answers = await Task.WhenAll(
            _host.Admin.PostAsJsonAsync($"{Imports()}/save", request, Json, Ct), _host.Admin.PostAsJsonAsync($"{Imports()}/save", request, Json, Ct));
        answers.Count(a => a.IsSuccessStatusCode).ShouldBe(1);
        answers.Single(a => !a.IsSuccessStatusCode).StatusCode.ShouldBeOneOf(HttpStatusCode.Conflict, HttpStatusCode.NotFound);

        var result = await OkAsync<DynamicImportResultDto>(answers.Single(a => a.IsSuccessStatusCode));
        (result.Created, result.Updated).ShouldBe((2, 1));
        (await _host.CountAsync("Moves")).ShouldBe(2);
        (await RecordOfAsync(result.Records[0])).Values["Volume"].GetDecimal().ShouldBe(2m);
    }

    [Fact]
    public void Matching_takes_the_label_an_alias_a_match_key_then_the_one_similar_text()
    {
        var (germany, france, austria) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        MatchCandidate[] values =
        [
            new(germany, "Germany", ["Deutschland"], ["DE"]),
            new(france, "France", [], ["FR"]),
            new(austria, "Österreich", [], ["AT"]),
        ];
        ValueMatcher.Match("  GERMANY ", values).ShouldBe(germany);
        ValueMatcher.Match("deutschland", values).ShouldBe(germany);
        ValueMatcher.Match("fr", values).ShouldBe(france);
        ValueMatcher.Match("oesterreich", values).ShouldBe(austria);
        ValueMatcher.Match("Germny", values).ShouldBe(germany); // one letter off
        ValueMatcher.Match("Federal Republic of Germany", values).ShouldBe(germany); // contains the label
        ValueMatcher.Match("D", values).ShouldBeNull(); // a match key is never similar, only equal
        ValueMatcher.Match("Spain", values).ShouldBeNull();
        ValueMatcher.Match(null, values).ShouldBeNull();
        ValueMatcher.Normalize("Straße – Nr.").ShouldBe("strasse nr");
    }
}

/// <summary>Answers structured requests with the queued answers; reads PDFs and pictures.</summary>
internal sealed class FakeAi : IAiStructuredGenerator
{
    private readonly ConcurrentQueue<object> _answers = new();

    public ConcurrentQueue<AiStructuredRequest> Requests { get; } = new();

    public void Answer(object value) => _answers.Enqueue(value);

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Task.FromResult(true);

    public Task<bool> ReadsAsync(string contentType, CancellationToken cancellationToken) =>
        Task.FromResult(contentType.StartsWith("image/", StringComparison.Ordinal) || contentType == "application/pdf");

    public Task<Result<AiStructuredAnswer>> GenerateAsync(AiStructuredRequest request, CancellationToken cancellationToken)
    {
        Requests.Enqueue(request);
        return Task.FromResult<Result<AiStructuredAnswer>>(_answers.TryDequeue(out var answer)
            ? new AiStructuredAnswer(JsonSerializer.SerializeToElement(answer), "fake")
            : Error.Unexpected("ai.provider", "No answer queued."));
    }
}

/// <summary>Background jobs that wait until a test runs them, each as the user who queued it.</summary>
internal sealed class UserJobs
{
    private readonly ConcurrentQueue<(Guid? User, Guid? Tenant, Func<IServiceProvider, Task> Run)> _queued = new();

    public void Add(Guid? user, Guid? tenant, Func<IServiceProvider, Task> run) => _queued.Enqueue((user, tenant, run));

    public async Task RunAsync(IServiceProvider services)
    {
        while (_queued.TryDequeue(out var job))
        {
            using var actor = CurrentUserScope.Begin(new ImpersonatedUser(job.User, job.Tenant));
            await using var scope = services.CreateAsyncScope();
            await job.Run(scope.ServiceProvider);
        }
    }
}

internal sealed class UserJobsClient(UserJobs jobs, ICurrentUser user) : IBackgroundJobs
{
    public string Enqueue<TJob, TArgs>(TArgs args, string queue = "default")
        where TJob : IBackgroundJob<TArgs>
    {
        jobs.Add(user.UserId, user.TenantId, services => ActivatorUtilities.GetServiceOrCreateInstance<TJob>(services).ExecuteAsync(args, CancellationToken.None));
        return Guid.NewGuid().ToString();
    }

    public string Schedule<TJob, TArgs>(TArgs args, TimeSpan delay, string queue = "default")
        where TJob : IBackgroundJob<TArgs> => Enqueue<TJob, TArgs>(args, queue);
}
