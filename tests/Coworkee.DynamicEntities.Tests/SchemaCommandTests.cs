using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Persistence;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.DynamicEntities.Schemas;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Coworkee.DynamicEntities.Tests.ActivationTests;
using static Coworkee.DynamicEntities.Tests.SchemaApi;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>The schema administration through its routes: who may, what is refused, and what an older library never writes over.</summary>
public sealed class SchemaCommandTests(DynamicApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private DynamicHost _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _host = await StartAsync(app, _setup);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    // a reference picture is sent as a form file
    private const string File = "<file>";

    private static HttpContent? Content(string? body) => body switch
    {
        null => null,
        File => new MultipartFormDataContent { { new ByteArrayContent([0x89, 0x50, 0x4E, 0x47]) { Headers = { ContentType = new("image/png") } }, "file", "example.png" } },
        _ => Body(body),
    };

    [Fact]
    public async Task Without_manage_every_schema_request_is_forbidden()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number));
        var user = (await (await _host.Admin.PostAsJsonAsync("/api/v1/identity/users",
            new CreateUserRequest($"plain-{Guid.NewGuid():N}@acme.test", "Passw0rd!x", null, null), Ct)).Content.ReadFromJsonAsync<UserDto>(Ct))!;
        var plain = _host.As(user.Id);
        var draft = DynamicDefinitionJson.Serialize(Definition(Number, Volume));
        (HttpMethod Method, string Url, string? Body)[] routes =
        [
            (HttpMethod.Get, Root, null),
            (HttpMethod.Post, Root, JsonSerializer.Serialize(Request("Trip", "Trips"), Json)),
            (HttpMethod.Get, $"{Root}/export", null),
            (HttpMethod.Post, $"{Root}/import", """{"format":1,"schemas":[]}"""),
            (HttpMethod.Get, $"{Root}/jobs", null),
            (HttpMethod.Get, $"{Root}/jobs/{Guid.NewGuid()}", null),
            (HttpMethod.Get, $"{Root}/Move", null),
            (HttpMethod.Put, $"{Root}/Move", JsonSerializer.Serialize(Request("Move", "Moves"), Json)),
            (HttpMethod.Put, $"{Root}/Move/draft", draft),
            (HttpMethod.Delete, $"{Root}/Move/draft", null),
            (HttpMethod.Get, $"{Root}/Move/publish-preview", null),
            (HttpMethod.Post, $"{Root}/Move/publish", "{}"),
            (HttpMethod.Post, $"{Root}/Move/archive", null),
            (HttpMethod.Post, $"{Root}/Move/restore", null),
            (HttpMethod.Get, $"{Root}/Move/unused-columns", null),
            (HttpMethod.Post, $"{Root}/Move/unused-columns", $$"""{"columnIds":["{{Guid.NewGuid()}}"]}"""),
            (HttpMethod.Post, $"{Root}/Move/recompute", null),
            (HttpMethod.Get, $"{Root}/Move/deletion", null),
            (HttpMethod.Delete, $"{Root}/Move?confirm=Move", null),
            (HttpMethod.Get, $"{Root}/Move/reference-images", null),
            (HttpMethod.Post, $"{Root}/Move/reference-images?propertyId={Number.Id}", File),
            (HttpMethod.Put, $"{Root}/reference-images/{Guid.NewGuid()}", """{"hint":"top right"}"""),
            (HttpMethod.Delete, $"{Root}/reference-images/{Guid.NewGuid()}", null),
            (HttpMethod.Get, $"{Root}/reference-images/{Guid.NewGuid()}/content", null),
        ];

        // every route of the area is in the list
        _host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Count(e => e.RoutePattern.RawText!.StartsWith(Root, StringComparison.Ordinal)).ShouldBe(routes.Length);
        foreach (var (method, url, body) in routes)
        {
            using var request = new HttpRequestMessage(method, url) { Content = Content(body) };
            // a job is read by who started it (a raise of a record): for anyone else without the permission there is none
            (await plain.SendAsync(request, Ct)).StatusCode.ShouldBe(url.Contains("/jobs/", StringComparison.Ordinal) ? HttpStatusCode.NotFound : HttpStatusCode.Forbidden, $"{method} {url}");
            // and the administrator is not: the request itself is one the route takes
            using var again = new HttpRequestMessage(method, url) { Content = Content(body) };
            (await _host.Admin.SendAsync(again, Ct)).StatusCode.ShouldNotBeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized, HttpStatusCode.MethodNotAllowed, HttpStatusCode.InternalServerError);
        }
    }

    [Fact]
    public async Task A_schema_is_created_with_a_draft_and_no_set()
    {
        var created = await OkAsync<DynamicSchemaDto>(await _host.CreateAsync("Move", "Moves"));

        created.CurrentVersion.ShouldBe(0);
        created.Draft.ShouldNotBeNull().Properties.ShouldBeEmpty();
        created.Titles["en"].ShouldBe("Move");
        (await _host.Admin.GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var listed = (await OkAsync<List<DynamicSchemaDto>>(await _host.Admin.GetAsync(Root, Ct))).ShouldHaveSingleItem();
        (listed.Key, listed.EntitySet, listed.ArchivedAt, listed.Records).ShouldBe(("Move", "Moves", null, 0));
        // the token of the answer is the stored one: the next change with it is no conflict
        (await _host.DraftAsync("Move", Definition(Number), created.ConcurrencyToken)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await _host.Admin.GetAsync($"{Root}/Nothing", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_colliding_key_set_or_property_is_refused_with_its_code()
    {
        await OkAsync<DynamicSchemaDto>(await _host.CreateAsync("Move", "Moves"));
        _host.Services.GetRequiredService<Names>().Taken.Add("Ledger");

        // the key of another schema, its entity set, an entity of the app's code, and a name another feature reads as its own
        await RefusedAsync(await _host.CreateAsync("Move", "Others"), HttpStatusCode.BadRequest, DynamicDefinitionRules.NameTaken);
        await RefusedAsync(await _host.CreateAsync("Other", "Moves"), HttpStatusCode.BadRequest, DynamicDefinitionRules.NameTaken);
        await RefusedAsync(await _host.CreateAsync(nameof(DynamicSchema), "Others"), HttpStatusCode.BadRequest, DynamicDefinitionRules.NameTaken);
        await RefusedAsync(await _host.CreateAsync("Other", "Ledger"), HttpStatusCode.BadRequest, DynamicDefinitionRules.NameTaken);
        await RefusedAsync(await _host.CreateAsync("other", "Others"), HttpStatusCode.BadRequest, DynamicNames.Invalid);
        (await _host.CreateAsync("Export", "Exports")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // two properties of one name
        await RefusedAsync(await _host.DraftAsync("Move", Definition(Number, Property(9, "Number", DynamicPropertyType.Integer))), HttpStatusCode.BadRequest, DynamicDefinitionRules.NameTaken);

        (await app.WithDbAsync(db => db.Set<DynamicSchema>().CountAsync(Ct))).ShouldBe(1);
        (await _host.SchemaAsync("Move")).Schema.Draft!.Properties.ShouldBeEmpty();

        // two requests take a key at once: both pass the rules, and the second one is told the same as if it had come later
        var names = _host.Services.GetRequiredService<Names>();
        names.Asked = () =>
        {
            names.Asked = null;
            Task.Run(async () => await OkAsync<DynamicSchemaDto>(await _host.CreateAsync("Trip", "Journeys"))).GetAwaiter().GetResult();
        };
        await RefusedAsync(await _host.CreateAsync("Trip", "Trips"), HttpStatusCode.BadRequest, DynamicDefinitionRules.NameTaken);
        (await _host.SchemaAsync("Trip")).Schema.EntitySet.ShouldBe("Journeys");
    }

    [Fact]
    public async Task A_definition_from_a_request_is_normalised_and_checked_against_what_exists()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number));
        await OkAsync<DynamicSchemaDto>(await _host.CreateAsync("Trip", "Trips"));

        // what the binding of the request lets through: no id, a null element, a format of a newer library
        await RefusedAsync(await _host.Admin.PutAsync($"{Root}/Trip/draft", Body("""{"properties":[{"name":"Number","type":"Text"}]}"""), Ct),
            HttpStatusCode.BadRequest, DynamicDefinitionRules.IdInvalid);
        await RefusedAsync(await _host.Admin.PutAsync($"{Root}/Trip/draft", Body("""{"properties":[null]}"""), Ct), HttpStatusCode.BadRequest, DynamicDefinitionRules.DefinitionInvalid);
        await RefusedAsync(await _host.Admin.PutAsync($"{Root}/Trip/draft", Body(Newer(Definition(Number))), Ct), HttpStatusCode.Conflict, DynamicDefinitionJson.NewerCode);

        // a default that is no value of its type
        await RefusedAsync(await _host.DraftAsync("Trip", Definition(Number, Property(4, "Day", DynamicPropertyType.Date) with { Default = JsonSerializer.SerializeToElement("soon") })),
            HttpStatusCode.BadRequest, DynamicDefinitionRules.DefaultInvalid);

        // a permission nobody defined, a target that is no table, a published schema as target is one
        await RefusedAsync(await _host.DraftAsync("Trip", Definition(Number with { ReadPermission = "Nobody.Has.This" })), HttpStatusCode.BadRequest, DynamicDefinitionRules.PermissionUnknown);
        await RefusedAsync(await _host.DraftAsync("Trip", Definition(Reference(5, "Stop", "Stop"))), HttpStatusCode.BadRequest, DynamicDefinitionRules.ReferenceTarget);
        await OkAsync<DynamicSchemaDto>(await _host.DraftAsync("Trip", Definition(Number, Reference(5, "Move", "Move", belongsTo: true))));
        await OkAsync<DynamicSchemaVersionDto>(await _host.PublishDraftAsync("Trip"));

        // the owner of another schema is known: Move cannot belong to what belongs to it
        await RefusedAsync(await _host.DraftAsync("Move", Definition(Number, Reference(6, "Trip", "Trip", belongsTo: true))), HttpStatusCode.BadRequest, DynamicDefinitionRules.BelongsTo);

        // what a record belongs to is fixed by the current version
        await RefusedAsync(await _host.DraftAsync("Trip", Definition(Number, Reference(5, "Move", "Move"), Reference(7, "Other", "Move", belongsTo: true))),
            HttpStatusCode.BadRequest, DynamicDefinitionRules.BelongsTo);

        // a schema with a record, also a deleted one, does not begin to belong to another
        await OkAsync<DynamicSchemaDto>(await _host.CreateAsync("Stop", "Stops"));
        await _host.PublishedAsync("Stop", "Stops", Definition(Number));
        var belongs = Definition(Number, Reference(8, "Move", "Move", belongsTo: true));
        (await _host.DraftAsync("Stop", belongs)).StatusCode.ShouldBe(HttpStatusCode.OK);
        await _host.SaveAsync("Stop", _setup.TenantId, ("Number", "S-1"));
        await app.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(
            $"UPDATE {app.RecordTable("Stops")} SET \"IsDeleted\" = {(app.Provider == Coworkee.Contracts.Configuration.DatabaseProviders.Postgres ? "true" : "1")}", Ct));
        await RefusedAsync(await _host.DraftAsync("Stop", belongs), HttpStatusCode.BadRequest, DynamicDefinitionRules.BelongsTo);
        await RefusedAsync(await _host.PublishDraftAsync("Stop"), HttpStatusCode.BadRequest, DynamicDefinitionRules.BelongsTo);
    }

    [Fact]
    public async Task An_older_library_never_writes_over_a_newer_definition()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number));
        var newer = Newer(Definition(Number, Volume));
        var request = Request("Move", "Moves") with { Titles = new Dictionary<string, string> { ["en"] = "Changed" } };

        // a draft of a newer library: not saved over, not discarded, not published, and nothing else of the schema is written either
        await app.ForceAsync("Move", draft: newer);
        var before = await app.StoredAsync("Move", (schema, versions) => (schema.Draft, schema.Titles, schema.ArchivedAt, schema.CurrentVersion, versions.Count));
        var generation = await _host.GenerationAsync();
        foreach (var response in new[]
                 {
                     await _host.DraftAsync("Move", Definition(Number)),
                     await _host.Admin.DeleteAsync($"{Root}/Move/draft", Ct),
                     await _host.PublishDraftAsync("Move"),
                     await _host.Admin.PutAsJsonAsync($"{Root}/Move", request, Json, Ct),
                     await _host.Admin.PostAsync($"{Root}/Move/archive", null, Ct),
                     await _host.Admin.PostAsync($"{Root}/Move/restore", null, Ct),
                     await _host.Admin.GetAsync($"{Root}/Move/publish-preview", Ct),
                 })
        {
            await RefusedAsync(response, HttpStatusCode.Conflict, DynamicDefinitionJson.NewerCode);
        }

        (await app.StoredAsync("Move", (schema, versions) => (schema.Draft, schema.Titles, schema.ArchivedAt, schema.CurrentVersion, versions.Count))).ShouldBe(before);

        // a current version of a newer library: no version 2 over it, no cosmetic change of it, no column of it removed
        await app.ForceAsync("Move", draft: DynamicDefinitionJson.Serialize(Definition(Number, Volume)));
        await app.ForceAsync("Move", version: (1, Newer(Definition(Number))));
        var version = await app.StoredAsync("Move", (_, versions) => versions.Single().Definition);
        await RefusedAsync(await _host.PublishDraftAsync("Move"), HttpStatusCode.Conflict, DynamicDefinitionJson.NewerCode);
        await RefusedAsync(await _host.DraftAsync("Move", Definition(Number with { Titles = new Dictionary<string, string> { ["en"] = "No." } })), HttpStatusCode.Conflict, DynamicDefinitionJson.NewerCode);
        await RefusedAsync(await _host.Admin.GetAsync($"{Root}/Move/unused-columns", Ct), HttpStatusCode.Conflict, DynamicDefinitionJson.NewerCode);
        (await app.StoredAsync("Move", (schema, versions) => (schema.CurrentVersion, versions.Single().Definition))).ShouldBe((1, version));
        (await _host.GenerationAsync()).ShouldBe(generation);

        // it still shows, saying what it is
        (await _host.SchemaAsync("Move")).Versions.Single().Definition.Format.ShouldBe(2);
    }

    [Fact]
    public async Task A_change_from_a_state_someone_else_changed_is_a_conflict()
    {
        var seen = (await OkAsync<DynamicSchemaDto>(await _host.CreateAsync("Move", "Moves"))).ConcurrencyToken;
        var saved = await OkAsync<DynamicSchemaDto>(await _host.DraftAsync("Move", Definition(Number), seen));
        saved.ConcurrencyToken.ShouldNotBe(seen);

        // everything that writes the schema, from the state before that save
        var request = Request("Move", "Moves");
        foreach (var response in new[]
                 {
                     await _host.DraftAsync("Move", Definition(Number, Volume), seen),
                     await _host.Admin.DeleteAsync($"{Root}/Move/draft?concurrencyToken={seen}", Ct),
                     await _host.PublishDraftAsync("Move", seen),
                     await _host.Admin.PutAsJsonAsync($"{Root}/Move?concurrencyToken={seen}", request, Json, Ct),
                     await _host.Admin.PostAsync($"{Root}/Move/archive?concurrencyToken={seen}", null, Ct),
                     await _host.Admin.PostAsync($"{Root}/Move/restore?concurrencyToken={seen}", null, Ct),
                 })
        {
            await RefusedAsync(response, HttpStatusCode.Conflict, SchemaStore.ConflictCode);
        }

        var stored = await _host.SchemaAsync("Move");
        (stored.Schema.ConcurrencyToken, stored.Schema.CurrentVersion, stored.Schema.ArchivedAt).ShouldBe((saved.ConcurrencyToken, 0, null));
        stored.Schema.Draft!.Properties.Select(p => p.Name).ShouldBe(["Number"]);

        // and from the state it has: the token of each answer is the stored one
        var published = await OkAsync<DynamicSchemaVersionDto>(await _host.PublishDraftAsync("Move", saved.ConcurrencyToken));
        published.Number.ShouldBe(1);
        var token = (await _host.SchemaAsync("Move")).Schema.ConcurrencyToken;
        var archived = await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsync($"{Root}/Move/archive?concurrencyToken={token}", null, Ct));
        (await _host.Admin.PostAsync($"{Root}/Move/restore?concurrencyToken={archived.ConcurrencyToken}", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task What_is_said_about_a_schema_applies_at_once_and_its_names_are_fixed_once_published()
    {
        await OkAsync<DynamicSchemaDto>(await _host.CreateAsync("Mov", "Movs"));
        // before the first publish a schema may still be named
        var renamed = await OkAsync<DynamicSchemaDto>(await _host.Admin.PutAsJsonAsync($"{Root}/Mov", Request("Move", "Moves"), Json, Ct));
        (renamed.Key, renamed.EntitySet).ShouldBe(("Move", "Moves"));
        // and may take the permissions of an owner it gets later; publishing asks for the owner
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PutAsJsonAsync($"{Root}/Move", Request("Move", "Moves") with { PermissionMode = DynamicPermissionMode.Owner }, Json, Ct));
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PutAsJsonAsync($"{Root}/Move", Request("Move", "Moves"), Json, Ct));
        await _host.PublishedAsync("Move", "Moves", Definition(Number));

        await using var other = await StartAsync(app, _setup);
        await other.Runtime.EnsureCurrentAsync(Ct);
        var generation = await _host.GenerationAsync();
        var tenant = Guid.NewGuid();
        var changed = Request("Move", "Moves") with
        {
            Titles = new Dictionary<string, string> { ["en"] = "Moves of goods", ["de"] = "Warenbewegungen" }, Icon = "truck", DisplayTemplate = "{{Number}}",
            GroupingStyle = DynamicGroupingStyle.Tabs, Search = false, TenantIds = [tenant, _setup.TenantId], Feature = null,
            ListDefaults = JsonDocument.Parse("""{"columns":["Number"]}""").RootElement,
        };
        var dto = await OkAsync<DynamicSchemaDto>(await _host.Admin.PutAsJsonAsync($"{Root}/Move", changed, Json, Ct));

        (dto.Titles["de"], dto.Icon, dto.DisplayTemplate, dto.GroupingStyle, dto.Search).ShouldBe(("Warenbewegungen", "truck", "{{Number}}", DynamicGroupingStyle.Tabs, false));
        dto.TenantIds.ShouldBe([tenant, _setup.TenantId]);
        dto.ListDefaults!.Value.GetProperty("columns")[0].GetString().ShouldBe("Number");
        // the hosts build the set again: this one before it answered, the other with its next look
        (await _host.GenerationAsync()).ShouldBe(generation + 1);
        _host.Runtime.Current.Find("Move")!.Schema.Titles.ShouldContain("Warenbewegungen");
        await other.Runtime.EnsureCurrentAsync(Ct);
        other.Runtime.Current.Find("Move")!.Schema.Titles.ShouldContain("Warenbewegungen");

        await RefusedAsync(await _host.Admin.PutAsJsonAsync($"{Root}/Move", changed with { Key = "Moved" }, Json, Ct), HttpStatusCode.Conflict, SchemaStore.NameFixedCode);
        await RefusedAsync(await _host.Admin.PutAsJsonAsync($"{Root}/Move", changed with { EntitySet = "Moved" }, Json, Ct), HttpStatusCode.Conflict, SchemaStore.NameFixedCode);
        await RefusedAsync(await _host.Admin.PutAsJsonAsync($"{Root}/Move", changed with { PermissionMode = DynamicPermissionMode.Owner }, Json, Ct),
            HttpStatusCode.BadRequest, DynamicDefinitionRules.OwnerMissing);
        (await _host.SchemaAsync("Move")).Schema.Key.ShouldBe("Move");
    }

    [Fact]
    public async Task A_schema_others_belong_to_is_not_archived_while_they_have_records_and_an_archived_one_keeps_its_rows()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number));
        await _host.PublishedAsync("Trip", "Trips", Definition(Number, Reference(5, "Move", "Move", belongsTo: true)));
        // an owner without children's records can go and come back
        (await _host.Admin.PostAsync($"{Root}/Move/archive", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await _host.Admin.PostAsync($"{Root}/Move/restore", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var move = await _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-1"));
        await _host.SaveAsync("Trip", _setup.TenantId, ("Number", "T-1"), ("Move", move));

        await RefusedAsync(await _host.Admin.PostAsync($"{Root}/Move/archive", null, Ct), HttpStatusCode.Conflict, SchemaStore.OwnerInUseCode);
        (await _host.SchemaAsync("Move")).Schema.ArchivedAt.ShouldBeNull();
        (await _host.Admin.GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var archived = await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsync($"{Root}/Trip/archive", null, Ct));
        archived.ArchivedAt.ShouldNotBeNull();
        (await _host.Admin.GetAsync("/odata/Trips", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await OkAsync<List<DynamicSchemaDto>>(await _host.Admin.GetAsync(Root, Ct))).Single(s => s.Key == "Trip").ShouldSatisfyAllConditions(
            s => s.ArchivedAt.ShouldNotBeNull(), s => s.Records.ShouldBe(1), s => s.CurrentVersion.ShouldBe(1));
        // nothing of an archived schema is edited
        await RefusedAsync(await _host.DraftAsync("Trip", Definition(Number)), HttpStatusCode.Conflict, SchemaStore.ArchivedCode);
        await RefusedAsync(await _host.PublishDraftAsync("Trip"), HttpStatusCode.Conflict, SchemaStore.ArchivedCode);

        (await _host.Admin.PostAsync($"{Root}/Trip/restore", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await _host.JsonAsync("/odata/Trips")).GetProperty("value").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Jobs_are_listed_and_read_only_in_the_tenant_that_started_them()
    {
        var other = Guid.NewGuid();
        var (mine, theirs, hosts) = (Job(_setup.TenantId), Job(other), Job(null));
        await app.WithDbAsync(async db =>
        {
            db.AddRange(mine, theirs, hosts);
            return await db.SaveChangesAsync(Ct);
        });

        (await OkAsync<List<DynamicSchemaJobDto>>(await _host.Admin.GetAsync($"{Root}/jobs", Ct))).Select(j => j.Id).ShouldBe([mine.Id]);
        (await OkAsync<List<DynamicSchemaJobDto>>(await _host.Admin.GetAsync($"{Root}/jobs?key=Trip", Ct))).ShouldBeEmpty();
        (await OkAsync<DynamicSchemaJobDto>(await _host.Admin.GetAsync($"{Root}/jobs/{mine.Id}", Ct))).SchemaKey.ShouldBe("Move");
        await RefusedAsync(await _host.Admin.GetAsync($"{Root}/jobs/{theirs.Id}", Ct), HttpStatusCode.NotFound, SchemaStore.JobNotFoundCode);
        await RefusedAsync(await _host.Admin.GetAsync($"{Root}/jobs/{hosts.Id}", Ct), HttpStatusCode.NotFound, SchemaStore.JobNotFoundCode);

        DynamicSchemaJob Job(Guid? tenant) => new() { Kind = DynamicSchemaJobKind.Convert, SchemaKey = "Move", UserId = _setup.AdminUserId, TenantId = tenant, CreatedAt = DateTimeOffset.UtcNow };
    }

    [Fact]
    public async Task The_audit_trail_of_a_draft_says_that_it_changed_and_not_the_whole_text()
    {
        await OkAsync<DynamicSchemaDto>(await _host.CreateAsync("Move", "Moves"));
        var large = Definition([.. Enumerable.Range(1, 200).Select(i => Property(i, $"Property{i}", DynamicPropertyType.Text) with
        {
            Titles = new Dictionary<string, string> { ["en"] = $"The property number {i}", ["de"] = $"Die Eigenschaft Nummer {i}" },
        })]);
        await OkAsync<DynamicSchemaDto>(await _host.DraftAsync("Move", large));
        await OkAsync<DynamicSchemaVersionDto>(await _host.PublishDraftAsync("Move"));

        var changes = (await app.WithDbAsync(db => db.Set<AuditEntry>().AsNoTracking()
            .Include(e => e.Changes).Where(e => e.EntityType == nameof(DynamicSchema) || e.EntityType == nameof(DynamicSchemaVersion)).ToListAsync(Ct)))
            .SelectMany(e => e.Changes.Select(c => new { e.EntityType, c.Property, c.OldValue, c.NewValue })).ToList();
        (await app.StoredAsync("Move", (_, versions) => versions.Single().Definition.Length)).ShouldBeGreaterThan(20_000);
        var drafts = changes.Where(c => c.Property == nameof(DynamicSchema.Draft)).ToList();
        drafts.Count.ShouldBeGreaterThanOrEqualTo(2);
        drafts.ShouldAllBe(c => string.IsNullOrEmpty(c.OldValue) || c.OldValue.Trim((char)34) == "***");
        drafts.ShouldAllBe(c => string.IsNullOrEmpty(c.NewValue) || c.NewValue.Trim((char)34) == "***");
        // what was published is in the trail in full, once
        changes.Count(c => c.EntityType == nameof(DynamicSchemaVersion) && c.Property == nameof(DynamicSchemaVersion.Definition) && c.NewValue!.Length > 20_000).ShouldBe(1);
    }

    [Fact]
    public async Task An_administrator_of_another_tenant_works_with_the_same_schemas()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number));
        // what creating a tenant with its administrator does (the tenants feature is no part of this app)
        var tenant = await app.WithDbAsync(async db =>
        {
            var added = db.Add(new Coworkee.Identity.Domain.Tenant { Name = "Beta", Identifier = "beta" }).Entity;
            await db.SaveChangesAsync(Ct);
            return added.Id;
        });
        var admin = await _host.InScopeAsync(tenant, async services =>
        {
            var user = new Coworkee.Identity.Domain.User { TenantId = tenant, UserName = "admin@beta.test", Email = "admin@beta.test", EmailConfirmed = true };
            (await services.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<Coworkee.Identity.Domain.User>>().CreateAsync(user, "Admin#12345")).Succeeded.ShouldBeTrue();
            var db = services.GetRequiredService<Coworkee.Infrastructure.Persistence.CoworkeeDbContext>();
            var role = await db.Set<Coworkee.Identity.Domain.Role>().Where(r => r.IsSystem && r.Name == Coworkee.Identity.Domain.SystemRoles.Admin).Select(r => r.Id).SingleAsync(Ct);
            db.Add(new Microsoft.AspNetCore.Identity.IdentityUserRole<Guid> { UserId = user.Id, RoleId = role });
            await db.SaveChangesAsync(Ct);
            return user.Id;
        });
        var beta = _host.As(admin, tenant);

        // schemas belong to the installation: the other tenant's administrator sees the schema and the change of it, and changes it too
        (await _host.SchemaAsync("Move", beta)).Schema.CurrentVersion.ShouldBe(1);
        await OkAsync<DynamicSchemaDto>(await _host.DraftAsync("Move", Definition(Number, Volume)));
        var seen = await _host.SchemaAsync("Move", beta);
        seen.Schema.Draft!.Properties.Select(p => p.Name).ShouldBe(["Number", "Volume"]);
        _host.Realtime.Published.Clear();
        (await beta.PostAsJsonAsync($"{Root}/Move/publish?concurrencyToken={seen.Schema.ConcurrencyToken}", new PublishSchemaRequest(), Json, Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await _host.SchemaAsync("Move")).Versions.Select(v => (v.Number, v.PublishedBy)).ShouldBe([(1, _setup.AdminUserId), (2, admin)]);
        // told on the topic every signed-in user of every tenant follows; "type:DynamicSchema" alone reaches only the tenant of who published
        _host.Realtime.Published.ShouldContain(m => m.Topic == DynamicEntitiesTopics.Schemas);
        _host.Realtime.Published.Where(m => m.Topic == "type:DynamicSchema").ShouldAllBe(m => m.TenantId == tenant);
        (await AllowedAsync(_host, _setup.AdminUserId, DynamicEntitiesTopics.Schemas)).ShouldBeTrue();
        (await beta.GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
