using System.Net;
using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.DynamicEntities.Schemas;
using static Coworkee.DynamicEntities.Tests.ActivationTests;
using static Coworkee.DynamicEntities.Tests.SchemaApi;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>Schemas as a file, into another installation and over one that has them (R17).</summary>
public sealed class SchemaTransferTests(DynamicApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private DynamicHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DynamicPropertyDefinition VolumeAsText => Property(2, "Volume", DynamicPropertyType.Text);

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _host = await StartAsync(app, _setup);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task An_export_imports_into_an_empty_installation_with_all_versions()
    {
        // Trip before Move in the file, and it belongs to Move
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Volume));
        await _host.PublishedAsync("Move", "Moves", Definition(Number, VolumeAsText));
        await _host.PublishedAsync("Atrip", "Atrips", Definition(Number, Reference(5, "Move", "Move", belongsTo: true)));
        await OkAsync<DynamicSchemaDto>(await _host.DraftAsync("Atrip", Definition(Number, Reference(5, "Move", "Move", belongsTo: true), Volume)));
        await OkAsync<DynamicSchemaDto>(await _host.CreateAsync("Plan", "Plans"));
        var file = await ExportAsync();
        var export = JsonSerializer.Deserialize<DynamicSchemaExport>(file, Json)!;

        export.Format.ShouldBe(1);
        export.Skipped.ShouldBeEmpty();
        export.Schemas.Select(s => (s.Schema.Key, s.Versions.Count, s.Draft is not null)).ShouldBe([("Atrip", 1, true), ("Move", 2, false), ("Plan", 0, true)]);
        // the text of a definition is the stored one, in the one form every reader knows
        var texts = await app.StoredAsync("Move", (_, versions) => versions.Select(v => v.Definition).ToList());
        export.Schemas[1].Versions.Select(v => v.Definition.GetRawText()).ShouldBe(texts);
        (await ExportAsync("?keys=Move&keys=Nothing")).ShouldSatisfyAllConditions(
            only => JsonSerializer.Deserialize<DynamicSchemaExport>(only, Json)!.Schemas.Select(s => s.Schema.Key).ShouldBe(["Move"]),
            only => JsonSerializer.Deserialize<DynamicSchemaExport>(only, Json)!.Skipped!.Single().Name.ShouldBe("Nothing"));
        var columns = (await _host.SchemaAsync("Move")).Columns.Select(c => c.Id).ToList();

        // another installation
        await _host.DisposeAsync();
        _setup = await app.SetupAsync();
        _host = await StartAsync(app, _setup);
        var results = await OkAsync<List<DynamicSchemaImportResult>>(await ImportAsync(file));

        results.Select(r => (r.Key, r.Outcome, r.Versions)).ShouldBe(
            [("Move", DynamicSchemaImportOutcome.Created, 2), ("Atrip", DynamicSchemaImportOutcome.Created, 1), ("Plan", DynamicSchemaImportOutcome.Created, 0)], ignoreOrder: true);
        var move = await _host.SchemaAsync("Move");
        move.Versions.Select(v => (v.Number, v.PublishedBy, v.Note)).ShouldBe([(1, _setup.AdminUserId, "a note"), (2, _setup.AdminUserId, "a note")]);
        move.Schema.Titles["en"].ShouldBe("Move");
        var imported = await app.StoredAsync("Move", (_, versions) => versions.Select(v => v.Definition).ToList());
        for (var i = 0; i < texts.Count; i++)
        {
            DynamicVersionDiff.Same(texts[i], imported[i]).Value.ShouldBeTrue();
        }

        // the columns are this installation's: three of them (Volume twice), none with an id of the file
        move.Columns.Select(c => c.Name).ShouldBe(["Number", "Volume", "Volume_2"]);
        move.Columns.Select(c => c.Id).Intersect(columns).ShouldBeEmpty();
        move.Versions.SelectMany(v => v.Definition.Properties).ShouldAllBe(p => move.Columns.Any(c => c.Id == p.ColumnId && c.PropertyId == p.Id));
        var trip = await _host.SchemaAsync("Atrip");
        (trip.Schema.CurrentVersion, trip.Schema.Draft!.Properties.Count).ShouldBe((1, 3));
        trip.Schema.Draft.Properties.ShouldAllBe(p => p.ColumnId == null);
        (await _host.SchemaAsync("Plan")).Schema.CurrentVersion.ShouldBe(0);

        // the sets answer and take records
        var owner = await _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-1"), ("Volume", "two"));
        await _host.SaveAsync("Atrip", _setup.TenantId, ("Number", "T-1"), ("Move", owner));
        (await _host.JsonAsync("/odata/Moves")).GetProperty("value")[0].GetProperty("Volume").GetString().ShouldBe("two");
        (await _host.JsonAsync("/odata/Atrips")).GetProperty("value").GetArrayLength().ShouldBe(1);
        (await _host.Admin.GetAsync("/odata/Plans", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // the same file again changes nothing
        (await OkAsync<List<DynamicSchemaImportResult>>(await ImportAsync(file))).Where(r => r.Key != "Plan").ShouldAllBe(r => r.Outcome == DynamicSchemaImportOutcome.Unchanged);
        (await _host.SchemaAsync("Move")).Versions.Count.ShouldBe(2);
    }

    [Fact]
    public async Task An_import_appends_the_versions_the_installation_lacks()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Volume));
        var first = await ExportAsync();
        await _host.PublishedAsync("Move", "Moves", Definition(Number, VolumeAsText));
        await _host.PublishedAsync("Move", "Moves", Definition(Number, VolumeAsText, ActivationTests.Reference));
        var third = await ExportAsync();

        await _host.DisposeAsync();
        _setup = await app.SetupAsync();
        _host = await StartAsync(app, _setup);
        (await OkAsync<List<DynamicSchemaImportResult>>(await ImportAsync(first))).Single().Outcome.ShouldBe(DynamicSchemaImportOutcome.Created);
        await _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-1"), ("Volume", 2m));
        var generation = await _host.GenerationAsync();

        var result = (await OkAsync<List<DynamicSchemaImportResult>>(await ImportAsync(third))).Single();

        (result.Outcome, result.Versions).ShouldBe((DynamicSchemaImportOutcome.Appended, 2));
        var move = await _host.SchemaAsync("Move");
        (move.Schema.CurrentVersion, move.Versions.Count).ShouldBe((3, 3));
        move.Columns.Select(c => (c.Name, c.SinceVersion)).ShouldBe([("Number", 1), ("Volume", 1), ("Volume_2", 2), ("Reference", 3)]);
        // the property keeps the column it has here, whatever the file says
        move.Versions[2].Definition.Properties[0].ColumnId.ShouldBe(move.Versions[0].Definition.Properties[0].ColumnId);
        (await _host.GenerationAsync()).ShouldBe(generation + 1);
        var row = (await _host.JsonAsync("/odata/Moves")).GetProperty("value")[0];
        row.TryGetProperty("Reference", out _).ShouldBeTrue();
        row.GetProperty("Volume_Old").GetDecimal().ShouldBe(2m);
    }

    [Fact]
    public async Task An_import_over_a_diverged_schema_becomes_a_draft_and_publishes_nothing()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Volume));
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Volume, ActivationTests.Reference));
        var file = await ExportAsync();

        // here the schema went another way after version 1, and one of the same key was never published
        await _host.DisposeAsync();
        _setup = await app.SetupAsync();
        _host = await StartAsync(app, _setup);
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Volume));
        await _host.PublishedAsync("Move", "Moves", Definition(Number, VolumeAsText));
        var before = await app.StoredAsync("Move", (schema, versions) => (schema.Columns, schema.CurrentVersion, string.Join('|', versions.Select(v => v.Definition))));
        var generation = await _host.GenerationAsync();

        var result = (await OkAsync<List<DynamicSchemaImportResult>>(await ImportAsync(file))).Single();

        (result.Outcome, result.Versions).ShouldBe((DynamicSchemaImportOutcome.Draft, 0));
        (await app.StoredAsync("Move", (schema, versions) => (schema.Columns, schema.CurrentVersion, string.Join('|', versions.Select(v => v.Definition))))).ShouldBe(before);
        (await _host.GenerationAsync()).ShouldBe(generation);
        var draft = (await _host.SchemaAsync("Move")).Schema.Draft.ShouldNotBeNull();
        draft.Properties.Select(p => (p.Name, p.Type, p.ColumnId)).ShouldBe(
            [("Number", DynamicPropertyType.Text, null), ("Volume", DynamicPropertyType.Number, null), ("Reference", DynamicPropertyType.Text, null)]);
    }

    [Fact]
    public async Task An_import_over_a_schema_that_was_never_published_here_publishes_nothing()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Volume));
        var file = await ExportAsync();
        await _host.DisposeAsync();
        _setup = await app.SetupAsync();
        _host = await StartAsync(app, _setup);
        await OkAsync<DynamicSchemaDto>(await _host.CreateAsync("Move", "Moves"));

        (await OkAsync<List<DynamicSchemaImportResult>>(await ImportAsync(file))).Single().Outcome.ShouldBe(DynamicSchemaImportOutcome.Draft);

        var move = await _host.SchemaAsync("Move");
        (move.Schema.CurrentVersion, move.Versions.Count, move.Schema.Draft!.Properties.Count).ShouldBe((0, 0, 2));
        (await _host.Admin.GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task An_import_with_an_unknown_format_is_refused()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number));
        var file = await ExportAsync();

        foreach (var text in new[] { file.Replace("\"format\":1,\"schemas\"", "\"format\":2,\"schemas\"", StringComparison.Ordinal), """{"schemas":[]}""", "[]", "nonsense", """{"format":1,"schemas":[null]}""" })
        {
            await RefusedAsync(await ImportAsync(text), HttpStatusCode.BadRequest, SchemaStore.ExportFormatCode);
        }

        file.ShouldContain("\"format\":1,\"schemas\"");
        // one schema of the file that cannot be read fails by itself
        var broken = file.Replace("\"properties\":[", "\"properties\":[null,", StringComparison.Ordinal).Replace("\"key\":\"Move\"", "\"key\":\"Other\"", StringComparison.Ordinal)
            .Replace("\"entitySet\":\"Moves\"", "\"entitySet\":\"Others\"", StringComparison.Ordinal);
        var result = (await OkAsync<List<DynamicSchemaImportResult>>(await ImportAsync(broken))).Single();
        (result.Outcome, result.Problem!.Code).ShouldBe((DynamicSchemaImportOutcome.Failed, DynamicDefinitionRules.DefinitionInvalid));
        (await _host.Admin.GetAsync($"{Root}/Other", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_schema_of_a_newer_library_is_neither_exported_nor_written_over_by_an_import()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number));
        await _host.PublishedAsync("Trip", "Trips", Definition(Number));
        var file = await ExportAsync();
        await app.ForceAsync("Move", version: (1, Newer(Definition(Number))));
        await app.ForceAsync("Trip", draft: Newer(Definition(Number, Volume)));
        await _host.PublishedAsync("Stop", "Stops", Definition(Number));
        var before = await app.StoredAsync("Move", (schema, versions) => (schema.Draft, versions.Single().Definition));
        var trip = await app.StoredAsync("Trip", (schema, versions) => (schema.Draft, versions.Single().Definition));

        var export = JsonSerializer.Deserialize<DynamicSchemaExport>(await ExportAsync(), Json)!;

        export.Schemas.Select(s => s.Schema.Key).ShouldBe(["Stop"]);
        export.Skipped!.Select(p => (p.Name, p.Code)).ShouldBe([("Move", DynamicDefinitionJson.NewerCode), ("Trip", DynamicDefinitionJson.NewerCode)]);

        // the file of before, over what a newer library wrote since: each schema fails by itself, nothing of them is written
        var results = await OkAsync<List<DynamicSchemaImportResult>>(await ImportAsync(file));
        results.Select(r => (r.Key, r.Outcome, r.Problem?.Code)).ShouldBe(
            [("Move", DynamicSchemaImportOutcome.Failed, DynamicDefinitionJson.NewerCode), ("Trip", DynamicSchemaImportOutcome.Failed, DynamicDefinitionJson.NewerCode)], ignoreOrder: true);
        (await app.StoredAsync("Move", (schema, versions) => (schema.Draft, versions.Single().Definition))).ShouldBe(before);
        (await app.StoredAsync("Trip", (schema, versions) => (schema.Draft, versions.Single().Definition))).ShouldBe(trip);

        // and a file a newer library wrote a definition into
        var newer = file.Replace("\"definition\":{\"format\":1", "\"definition\":{\"format\":2", StringComparison.Ordinal)
            .Replace("\"key\":\"Move\"", "\"key\":\"Other\"", StringComparison.Ordinal).Replace("\"entitySet\":\"Moves\"", "\"entitySet\":\"Others\"", StringComparison.Ordinal);
        (await OkAsync<List<DynamicSchemaImportResult>>(await ImportAsync(newer))).ShouldContain(r => r.Key == "Other" && r.Problem!.Code == DynamicDefinitionJson.NewerCode);
        (await _host.Admin.GetAsync($"{Root}/Other", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task An_import_changes_no_archived_schema_and_takes_no_definition_larger_than_a_draft_may_be()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Volume));
        var first = await ExportAsync();
        await _host.PublishedAsync("Move", "Moves", Definition(Number, VolumeAsText));
        var second = await ExportAsync();
        await _host.DisposeAsync();
        _setup = await app.SetupAsync();
        _host = await StartAsync(app, _setup);
        (await OkAsync<List<DynamicSchemaImportResult>>(await ImportAsync(first))).Single().Outcome.ShouldBe(DynamicSchemaImportOutcome.Created);

        // archived, it is neither published nor given a draft, as by hand; a file that says what it has changes nothing anyway
        await _host.ChangeAsync("Move", schema => schema.ArchivedAt = DateTimeOffset.UtcNow);
        (await OkAsync<List<DynamicSchemaImportResult>>(await ImportAsync(first))).Single().Outcome.ShouldBe(DynamicSchemaImportOutcome.Unchanged);
        var result = (await OkAsync<List<DynamicSchemaImportResult>>(await ImportAsync(second))).Single();
        (result.Outcome, result.Problem!.Code).ShouldBe((DynamicSchemaImportOutcome.Failed, SchemaStore.ArchivedCode));
        var diverged = second.Replace("\"name\":\"Number\"", "\"name\":\"Numbered\"", StringComparison.Ordinal);
        (await OkAsync<List<DynamicSchemaImportResult>>(await ImportAsync(diverged))).Single().Problem!.Code.ShouldBe(SchemaStore.ArchivedCode);
        (await app.StoredAsync("Move", (schema, versions) => (schema.CurrentVersion, versions.Count, schema.Draft))).ShouldBe((1, 1, null));
        await _host.ChangeAsync("Move", schema => schema.ArchivedAt = null);
        (await OkAsync<List<DynamicSchemaImportResult>>(await ImportAsync(second))).Single().Outcome.ShouldBe(DynamicSchemaImportOutcome.Appended);

        // a file is held to the size a draft is
        var many = string.Concat(Enumerable.Range(1, SaveDraftValidator.Properties).Select(i => $"{{\"id\":\"{new Guid(1000 + i, 0, 0, [0, 0, 0, 0, 0, 0, 0, 1])}\",\"name\":\"P{i}\",\"type\":\"Text\"}},"));
        var large = first.Replace("\"properties\":[", "\"properties\":[" + many, StringComparison.Ordinal).Replace("\"key\":\"Move\"", "\"key\":\"Other\"", StringComparison.Ordinal)
            .Replace("\"entitySet\":\"Moves\"", "\"entitySet\":\"Others\"", StringComparison.Ordinal);
        var refused = (await OkAsync<List<DynamicSchemaImportResult>>(await ImportAsync(large))).Single();
        (refused.Outcome, refused.Problem!.Code).ShouldBe((DynamicSchemaImportOutcome.Failed, DynamicDefinitionRules.DefinitionInvalid));
        (await _host.Admin.GetAsync($"{Root}/Other", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private async Task<string> ExportAsync(string query = "")
    {
        var response = await _host.Admin.GetAsync($"{Root}/export{query}", Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        response.IsSuccessStatusCode.ShouldBeTrue(body);
        return body;
    }

    private Task<HttpResponseMessage> ImportAsync(string file) => _host.Admin.PostAsync($"{Root}/import", Body(file), Ct);
}
