using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using Coworkee.Application;
using Coworkee.Application.Authorization;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.Core;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Persistence;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.DynamicEntities.Schemas;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Coworkee.DynamicEntities.Tests.ActivationTests;
using static Coworkee.DynamicEntities.Tests.SchemaApi;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>Publishing a draft, the cosmetic path beside it, the conversion job after it, and the removal of columns no version uses.</summary>
public sealed class PublishTests(DynamicApp app) : IAsyncLifetime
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
    public async Task Publish_makes_version_1_the_set_and_the_permissions()
    {
        await OkAsync<DynamicSchemaDto>(await _host.CreateAsync("Move", "Moves"));
        await OkAsync<DynamicSchemaDto>(await _host.DraftAsync("Move", Definition(Number, Volume)));
        _host.Services.GetRequiredService<IPermissionDefinitionManager>().Exists(DynamicEntitiesPermissions.View("Move")).ShouldBeFalse();
        var generation = await _host.GenerationAsync();

        var version = await OkAsync<DynamicSchemaVersionDto>(await _host.PublishDraftAsync("Move"));

        (version.Number, version.PublishedBy, version.Note).ShouldBe((1, _setup.AdminUserId, "a note"));
        version.Definition.Properties.ShouldAllBe(p => p.ColumnId != null);
        (await _host.Admin.GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        _host.Services.GetRequiredService<IPermissionDefinitionManager>().Exists(DynamicEntitiesPermissions.View("Move")).ShouldBeTrue();
        var stored = await _host.SchemaAsync("Move");
        stored.Schema.Draft.ShouldBeNull();
        stored.Schema.CurrentVersion.ShouldBe(1);
        stored.Versions.Select(v => v.Number).ShouldBe([1]);
        stored.Columns.Select(c => c.Name).ShouldBe(["Number", "Volume"]);
        (await _host.GenerationAsync()).ShouldBe(generation + 1);

        // nothing is left to publish
        await RefusedAsync(await _host.PublishDraftAsync("Move"), HttpStatusCode.Conflict, SchemaStore.NoDraftCode);
        await RefusedAsync(await _host.PublishDraftAsync("Nothing"), HttpStatusCode.NotFound, DynamicDdl.SchemaNotFound);
        // a draft the rules refuse is not published either, whatever way it got there
        await app.ForceAsync("Move", draft: DynamicDefinitionJson.Serialize(Definition(Number, Property(9, "Number", DynamicPropertyType.Integer))));
        await RefusedAsync(await _host.PublishDraftAsync("Move"), HttpStatusCode.BadRequest, DynamicDefinitionRules.NameTaken);
        (await _host.SchemaAsync("Move")).Versions.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_cosmetic_draft_changes_the_current_version_without_a_new_one()
    {
        var first = await _host.PublishedAsync("Move", "Moves", Definition(Number, Volume));
        await using var other = await StartAsync(app, _setup);
        await other.Runtime.EnsureCurrentAsync(Ct);
        var type = _host.Runtime.Current.Find("Move")!.ClrType;
        var generation = await _host.GenerationAsync();
        _host.Realtime.Published.Clear();

        // only the title of Volume, and a column id a client made up
        var titled = Volume with { Titles = new Dictionary<string, string> { ["en"] = "Vol." }, ColumnId = Guid.NewGuid() };
        var saved = await OkAsync<DynamicSchemaDto>(await _host.DraftAsync("Move", Definition(Number, titled)));

        saved.Draft.ShouldBeNull();
        var stored = await _host.SchemaAsync("Move");
        var version = stored.Versions.ShouldHaveSingleItem();
        version.Definition.Properties[1].Titles["en"].ShouldBe("Vol.");
        version.Definition.Properties[1].ColumnId.ShouldBe(first.Definition.Properties[1].ColumnId);
        stored.Schema.ConcurrencyToken.ShouldBe(saved.ConcurrencyToken);
        _host.Runtime.Current.Find("Move")!.ClrType.ShouldBeSameAs(type);

        // only the row of the version changed, and it reaches everyone: the clients on their topics, the other hosts through the generation
        _host.Realtime.Published.ShouldContain(m => m.Topic == DynamicEntitiesTopics.Schemas && m.Type == RealtimeEventTypes.Signal);
        _host.Realtime.Published.ShouldContain(m => m.Topic == "type:DynamicSchemaVersion");
        (await _host.GenerationAsync()).ShouldBe(generation + 1);
        _host.Runtime.Current.Find("Move")!.Definition(1).Properties[1].Titles["en"].ShouldBe("Vol.");
        await other.Runtime.EnsureCurrentAsync(Ct);
        other.Runtime.Current.Find("Move")!.Definition(1).Properties[1].Titles["en"].ShouldBe("Vol.");
    }

    [Fact]
    public async Task A_change_of_meaning_needs_a_publish_and_published_versions_do_not_change()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Volume));
        var before = await app.StoredAsync("Move", (_, versions) => versions.Single().Definition);
        var generation = await _host.GenerationAsync();

        var saved = await OkAsync<DynamicSchemaDto>(await _host.DraftAsync("Move", Definition(Number, Volume with { Required = RequiredMode.Block })));

        saved.Draft.ShouldNotBeNull().Properties[1].Required.ShouldBe(RequiredMode.Block);
        (await app.StoredAsync("Move", (_, versions) => versions.Single().Definition)).ShouldBe(before);
        (await _host.GenerationAsync()).ShouldBe(generation);

        // discarded, the draft is gone and the version is as it was; saved again and published it is version 2
        (await OkAsync<DynamicSchemaDto>(await _host.Admin.DeleteAsync($"{Root}/Move/draft", Ct))).Draft.ShouldBeNull();
        (await app.StoredAsync("Move", (schema, versions) => (schema.Draft, versions.Single().Definition))).ShouldBe((null, before));
        await OkAsync<DynamicSchemaDto>(await _host.DraftAsync("Move", Definition(Number, Volume with { Required = RequiredMode.Block })));
        (await OkAsync<DynamicSchemaVersionDto>(await _host.PublishDraftAsync("Move"))).Number.ShouldBe(2);
        var versions = await app.StoredAsync("Move", (_, versions) => versions.Select(v => (v.Number, v.Definition)).ToList());
        versions.Select(v => v.Number).ShouldBe([1, 2]);
        versions[0].Definition.ShouldBe(before);
        DynamicDefinitionJson.Parse(versions[1].Definition).Properties[1].Required.ShouldBe(RequiredMode.Block);
    }

    [Fact]
    public async Task The_preview_lists_new_columns_conversions_and_the_record_count()
    {
        await OkAsync<DynamicSchemaDto>(await _host.CreateAsync("Move", "Moves"));
        await RefusedAsync(await _host.Admin.GetAsync($"{Root}/Nothing/publish-preview", Ct), HttpStatusCode.NotFound, DynamicDdl.SchemaNotFound);
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Volume));
        await RefusedAsync(await _host.Admin.GetAsync($"{Root}/Move/publish-preview", Ct), HttpStatusCode.Conflict, SchemaStore.NoDraftCode);
        foreach (var (number, volume) in new[] { ("M-1", 2m), ("M-2", 7m), ("M-3", 9.5m) })
        {
            await _host.SaveAsync("Move", _setup.TenantId, ("Number", number), ("Volume", volume));
        }

        await OkAsync<DynamicSchemaDto>(await _host.DraftAsync("Move", Definition(Number, Property(2, "Volume", DynamicPropertyType.Integer), ActivationTests.Reference)));
        var preview = await OkAsync<PublishPreviewDto>(await _host.Admin.GetAsync($"{Root}/Move/publish-preview", Ct));

        preview.Problems.ShouldBeEmpty();
        preview.Records.ShouldBe(3);
        preview.NewColumns.ShouldBe(["Volume_2", "Reference"]);
        preview.Diff.Changes.Select(c => (c.Kind, c.Name)).ShouldBe([(DynamicChangeKind.Retyped, "Volume"), (DynamicChangeKind.Added, "Reference")], ignoreOrder: true);
        preview.Diff.Cosmetic.ShouldBeFalse();
        var conversion = preview.Conversions.ShouldHaveSingleItem();
        (conversion.PropertyId, conversion.Name, conversion.From, conversion.To, conversion.Total, conversion.Convertible)
            .ShouldBe((Volume.Id, "Volume", DynamicPropertyType.Number, DynamicPropertyType.Integer, 3, 2));
        conversion.Samples.ShouldHaveSingleItem().Value.ShouldBe("9.5");
        // a preview publishes nothing
        (await _host.SchemaAsync("Move")).Versions.Count.ShouldBe(1);

        // a draft the rules refuse says why, and nothing else
        await app.ForceAsync("Move", draft: DynamicDefinitionJson.Serialize(Definition(Number, Property(9, "Number", DynamicPropertyType.Integer))));
        var refused = await OkAsync<PublishPreviewDto>(await _host.Admin.GetAsync($"{Root}/Move/publish-preview", Ct));
        refused.Problems.ShouldContain(p => p.Code == DynamicDefinitionRules.NameTaken && p.Name == "Number");
        (refused.NewColumns.Count, refused.Conversions.Count, refused.Records).ShouldBe((0, 0, 3));
    }

    [Fact]
    public async Task Publishing_a_type_change_with_convert_runs_a_tracked_job()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Volume));
        var ids = new List<Guid>();
        foreach (var (number, volume) in new[] { ("M-1", 2m), ("M-2", 7m), ("M-3", 9.5m) })
        {
            ids.Add(await _host.SaveAsync("Move", _setup.TenantId, ("Number", number), ("Volume", volume)));
        }

        await OkAsync<DynamicSchemaDto>(await _host.DraftAsync("Move", Definition(Number, VolumeAsText)));
        // only a property that gets a new column can be converted
        (await _host.PublishDraftAsync("Move", null, Number.Id)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await _host.SchemaAsync("Move")).Versions.Count.ShouldBe(1);

        (await OkAsync<DynamicSchemaVersionDto>(await _host.PublishDraftAsync("Move", null, Volume.Id))).Number.ShouldBe(2);

        var queued = (await OkAsync<List<DynamicSchemaJobDto>>(await _host.Admin.GetAsync($"{Root}/jobs?key=Move", Ct))).ShouldHaveSingleItem();
        (queued.Kind, queued.Status, queued.Processed).ShouldBe((DynamicSchemaJobKind.Convert, DynamicSchemaJobStatus.Queued, 0));
        _host.Services.GetRequiredService<TestJobs>().Queued.ShouldBe([queued.Id]);
        var recordAudits = await RecordAuditsAsync();
        _host.Realtime.Published.Clear();

        // someone has a record open while the job runs
        var set = _host.Runtime.Current.Find("Move")!;
        await _host.InScopeAsync(_setup.TenantId, async services =>
        {
            var context = services.DbContextFor(set.ClrType)!;
            var open = (DynamicRecord)(await context.FindAsync(set.ClrType, [ids[0]], Ct))!;
            await _host.RunJobsAsync();
            open.SetValue("Number", "M-1 changed");
            await Should.ThrowAsync<ConcurrencyConflictException>(() => services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(Ct));
            return 0;
        });

        var job = await OkAsync<DynamicSchemaJobDto>(await _host.Admin.GetAsync($"{Root}/jobs/{queued.Id}", Ct));
        (job.Status, job.Processed, job.Failed, job.Total).ShouldBe((DynamicSchemaJobStatus.Completed, 3, 0, 3));
        job.FinishedAt.ShouldNotBeNull();
        (await _host.JsonAsync("/odata/Moves?$orderby=Number")).GetProperty("value").EnumerateArray().Select(r => r.GetProperty("Volume").GetString()).ShouldBe(["2", "7", "9.5"]);

        // recorded once for the job, not per record
        (await RecordAuditsAsync()).ShouldBe(recordAudits);
        var entry = (await app.WithDbAsync(db => db.Set<AuditEntry>().AsNoTracking().Include(e => e.Changes).Where(e => e.Reason != null && e.EntityType == nameof(DynamicSchema)).ToListAsync(Ct)))
            .ShouldHaveSingleItem();
        (entry.ActorId, entry.Changes.Single(c => c.Property == "ConvertedRecords").NewValue).ShouldBe((_setup.AdminUserId, "3"));
        // and the clients load the records again on one message for the set
        _host.Realtime.Published.Where(m => m.Topic.Contains("Move", StringComparison.Ordinal)).Select(m => (m.Topic, m.Type, m.TenantId))
            .ShouldBe([("type:Move", RealtimeEventTypes.EntityChanged, (Guid?)_setup.TenantId)]);
        _host.Realtime.Published.ShouldContain(m => m.Topic == DynamicEntitiesTopics.Schemas);

        // a job runs once
        _host.Services.GetRequiredService<TestJobs>().Queued.Enqueue(queued.Id);
        await _host.RunJobsAsync();
        (await RecordAuditsAsync()).ShouldBe(recordAudits);

        Task<int> RecordAuditsAsync() => app.WithDbAsync(db => db.Set<AuditEntry>().CountAsync(e => e.EntityType == "Move", Ct));
    }

    [Fact]
    public async Task A_job_whose_row_was_erased_stops_without_a_trace()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Volume));
        foreach (var volume in new[] { 1m, 2m, 3m })
        {
            await _host.SaveAsync("Move", _setup.TenantId, ("Number", $"M-{volume}"), ("Volume", volume));
        }

        await _host.PublishedAsync("Move", "Moves", Definition(Number, VolumeAsText), Volume.Id);
        var id = _host.Services.GetRequiredService<TestJobs>().Queued.ShouldHaveSingleItem();
        _host.Realtime.Published.Clear();

        await _host.InScopeAsync(_setup.TenantId, async services =>
        {
            // erased (with the data of who started it) while the conversion is under way
            var ddl = services.GetRequiredService<DynamicDdl>();
            ddl.BatchSize = 1;
            ddl.AfterBatch = () => app.WithDbAsync(db => db.Set<DynamicSchemaJob>().Where(j => j.Id == id).ExecuteDeleteAsync(Ct));
            await ActivatorUtilities.CreateInstance<DynamicSchemaJobRunner>(services).ExecuteAsync(id, Ct);
            return 0;
        });

        (await app.WithDbAsync(db => db.Set<DynamicSchemaJob>().CountAsync(Ct))).ShouldBe(0);
        (await app.WithDbAsync(db => db.Set<AuditEntry>().CountAsync(e => e.Reason != null && e.EntityType == nameof(DynamicSchema), Ct))).ShouldBe(0);
        _host.Realtime.Published.ShouldNotContain(m => m.Topic == "type:Move");
        // and one that is gone before it starts
        await _host.RunJobsAsync();
    }

    [Fact]
    public async Task A_second_session_sees_the_publish_live()
    {
        var plain = (await (await _host.Admin.PostAsJsonAsync("/api/v1/identity/users",
            new CreateUserRequest($"plain-{Guid.NewGuid():N}@acme.test", "Passw0rd!x", null, null), Ct)).Content.ReadFromJsonAsync<UserDto>(Ct))!;
        await OkAsync<DynamicSchemaDto>(await _host.CreateAsync("Move", "Moves"));
        await OkAsync<DynamicSchemaDto>(await _host.DraftAsync("Move", Definition(Number)));
        _host.Realtime.Published.Clear();

        await OkAsync<DynamicSchemaVersionDto>(await _host.PublishDraftAsync("Move"));

        // an administrator's open pages on the schema's own topic, everybody (the navigation, the client's schemas) on the signal
        _host.Realtime.Published.ShouldContain(m => m.Topic == "type:DynamicSchema" && m.Type == RealtimeEventTypes.EntityChanged && m.TenantId == _setup.TenantId);
        _host.Realtime.Published.ShouldContain(m => m.Topic == "type:DynamicSchemaVersion");
        _host.Realtime.Published.ShouldContain(m => m.Topic == DynamicEntitiesTopics.Schemas && m.Type == RealtimeEventTypes.Signal);
        (await AllowedAsync(_host, _setup.AdminUserId, "type:DynamicSchema")).ShouldBeTrue();
        (await AllowedAsync(_host, plain.Id, "type:DynamicSchema")).ShouldBeFalse();
        (await AllowedAsync(_host, plain.Id, DynamicEntitiesTopics.Schemas)).ShouldBeTrue();
    }

    [Fact]
    public async Task Remove_unused_columns_lists_what_is_lost_and_drops_only_those()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Volume));
        await _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-1"), ("Volume", 2m));
        await _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-2"), ("Volume", 7m));
        await _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-3"));
        await _host.PublishedAsync("Move", "Moves", Definition(Number));
        await using var other = await StartAsync(app, _setup);
        (await other.Admin.GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // as long as version 1 is there, its column is in use
        (await OkAsync<List<UnusedColumnDto>>(await _host.Admin.GetAsync($"{Root}/Move/unused-columns", Ct))).ShouldBeEmpty();
        var columns = (await _host.SchemaAsync("Move")).Columns.ToDictionary(c => c.Name, c => c.Id);
        await RefusedAsync(await RemoveAsync(columns["Volume"]), HttpStatusCode.Conflict, DynamicDdl.ColumnInUse);

        // version 1 is gone (every record was raised to version 2: a later task)
        await app.WithDbAsync(async db =>
        {
            await db.Set<DynamicSchemaVersion>().Where(v => v.Number == 1).ExecuteDeleteAsync(Ct);
            return await _host.Runtime.BumpAsync(db, Ct);
        });
        var unused = (await OkAsync<List<UnusedColumnDto>>(await _host.Admin.GetAsync($"{Root}/Move/unused-columns", Ct))).ShouldHaveSingleItem();
        (unused.Id, unused.Name, unused.Type, unused.Records).ShouldBe((columns["Volume"], "Volume", DynamicPropertyType.Number, 2));

        // one that is in use among them: none goes
        await RefusedAsync(await RemoveAsync(columns["Volume"], columns["Number"]), HttpStatusCode.Conflict, DynamicDdl.ColumnInUse);
        await RefusedAsync(await RemoveAsync(Guid.NewGuid()), HttpStatusCode.Conflict, DynamicDdl.ColumnInUse);
        (await HasColumnAsync("Volume")).ShouldBeTrue();
        var generation = await _host.GenerationAsync();

        (await RemoveAsync(columns["Volume"])).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await HasColumnAsync("Volume")).ShouldBeFalse();
        (await HasColumnAsync("Number")).ShouldBeTrue();
        (await _host.SchemaAsync("Move")).Columns.Select(c => c.Name).ShouldBe(["Number"]);
        (await OkAsync<List<UnusedColumnDto>>(await _host.Admin.GetAsync($"{Root}/Move/unused-columns", Ct))).ShouldBeEmpty();
        (await _host.GenerationAsync()).ShouldBe(generation + 1);
        // both hosts go on: this one followed before it answered, the other with its next request
        (await _host.JsonAsync("/odata/Moves")).GetProperty("value").GetArrayLength().ShouldBe(3);
        (await other.JsonAsync("/odata/Moves")).GetProperty("value").GetArrayLength().ShouldBe(3);

        Task<HttpResponseMessage> RemoveAsync(params Guid[] ids) => _host.Admin.PostAsJsonAsync($"{Root}/Move/unused-columns", new RemoveColumnsRequest(ids), Json, Ct);
    }

    [Fact]
    public async Task Columns_leave_the_list_and_the_hosts_before_they_leave_the_table_and_come_back_when_the_drop_fails()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Volume));
        var id = await _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-1"), ("Volume", 2m));
        await _host.PublishedAsync("Move", "Moves", Definition(Number));
        await app.WithDbAsync(async db =>
        {
            await db.Set<DynamicSchemaVersion>().Where(v => v.Number == 1).ExecuteDeleteAsync(Ct);
            return await _host.Runtime.BumpAsync(db, Ct);
        });
        await _host.Runtime.EnsureCurrentAsync(Ct);
        var volume = (await _host.SchemaAsync("Move")).Columns.Single(c => c.Name == "Volume").Id;
        var generation = await _host.GenerationAsync();

        if (app.Provider != DatabaseProviders.Sqlite)
        {
            // the drop cannot get the table: someone holds a row of it in a transaction
            var failed = await _host.InScopeAsync(_setup.TenantId, async services =>
            {
                var ddl = services.GetRequiredService<DynamicDdl>();
                ddl.StatementLockTimeout = TimeSpan.FromMilliseconds(300);
                await using var blocker = _host.Services.CreateAsyncScope();
                var holding = blocker.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
                return await ddl.RemoveColumnsInStepsAsync("Move", [volume], (context, token) => _host.Runtime.BumpAsync(context, token), async () =>
                {
                    await holding.Database.BeginTransactionAsync(Ct);
                    await holding.Database.ExecuteSqlRawAsync($"UPDATE {app.RecordTable("Moves")} SET \"Number\" = 'held' WHERE \"Id\" = {{0}}", [id], Ct);
                }, Ct);
            });

            failed.Error!.Code.ShouldBe(DynamicDdl.Failed);
            (await HasColumnAsync("Volume")).ShouldBeTrue();
            // back in the list, and the hosts are told again: no later property is given the column that is still there
            (await _host.SchemaAsync("Move")).Columns.Select(c => c.Name).ShouldBe(["Number", "Volume"], ignoreOrder: true);
            (await _host.GenerationAsync()).ShouldBe(generation + 2);
            generation += 2;
        }

        (bool Listed, bool InTable, long Generation, bool Mapped) between = default;
        var removed = await _host.InScopeAsync(_setup.TenantId, services => services.GetRequiredService<DynamicDdl>().RemoveColumnsInStepsAsync(
            "Move", [volume], (context, token) => _host.Runtime.BumpAsync(context, token), async () =>
            {
                await _host.Runtime.EnsureCurrentAsync(Ct);
                between = (
                    (await app.StoredAsync("Move", (schema, _) => schema.Columns)).Contains("Volume", StringComparison.Ordinal),
                    await HasColumnAsync("Volume"), await _host.GenerationAsync(),
                    _host.Runtime.Current.Find("Move")!.Columns.Any(c => c.Id == volume));
            }, Ct));

        removed.Error.ShouldBeNull();
        between.ShouldBe((false, true, generation + 1, false));
        (await HasColumnAsync("Volume")).ShouldBeFalse();
        (await _host.GenerationAsync()).ShouldBe(generation + 1);
    }

    [Fact]
    public async Task A_publish_follows_what_another_host_published_meanwhile_and_gives_up_after_a_few_tries()
    {
        await OkAsync<DynamicSchemaDto>(await _host.CreateAsync("Move", "Moves"));
        await OkAsync<DynamicSchemaDto>(await _host.DraftAsync("Move", Definition(Number)));
        var names = _host.Services.GetRequiredService<Names>();
        var (asked, once) = (0, 0);
        // another host publishes while this one prepares: between its look at the generation and its plan
        void Bump() => Task.Run(() => app.WithDbAsync(db => _host.Runtime.BumpAsync(db, Ct))).GetAwaiter().GetResult();
        names.Asked = () =>
        {
            asked++;
            if (Interlocked.Exchange(ref once, 1) == 0)
            {
                Bump();
            }
        };

        (await OkAsync<DynamicSchemaVersionDto>(await _host.PublishDraftAsync("Move"))).Number.ShouldBe(1);

        asked.ShouldBeGreaterThan(2);
        (await _host.SchemaAsync("Move")).Versions.Count.ShouldBe(1);
        (await _host.Admin.GetAsync("/odata/Moves", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // someone publishes every time: the publish does not go round for ever, and nothing of it is stored
        await OkAsync<DynamicSchemaDto>(await _host.DraftAsync("Move", Definition(Number, Volume)));
        names.Asked = Bump;
        await RefusedAsync(await _host.PublishDraftAsync("Move"), HttpStatusCode.Conflict, DynamicDdl.Stale);
        names.Asked = null;
        var stored = await _host.SchemaAsync("Move");
        (stored.Versions.Count, stored.Schema.CurrentVersion, stored.Columns.Count).ShouldBe((1, 1, 1));
        stored.Schema.Draft.ShouldNotBeNull();
        (await OkAsync<DynamicSchemaVersionDto>(await _host.PublishDraftAsync("Move"))).Number.ShouldBe(2);
    }

    [Fact]
    public async Task A_schema_that_cannot_be_built_as_it_would_be_stored_is_not_published()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number));
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Volume));
        // an older version nobody can read: the model of the schema cannot be built with a third version on top
        await app.ForceAsync("Move", version: (1, "nonsense"));
        await OkAsync<DynamicSchemaDto>(await _host.DraftAsync("Move", Definition(Number, Volume, ActivationTests.Reference)));
        var generation = await _host.GenerationAsync();

        var response = await _host.PublishDraftAsync("Move");

        ((int)response.StatusCode).ShouldBeInRange(400, 409, await response.Content.ReadAsStringAsync(Ct));
        var stored = await app.StoredAsync("Move", (schema, versions) => (schema.CurrentVersion, versions.Count, DynamicDefinitionJson.ParseColumns(schema.Columns).Count, schema.Draft));
        (stored.CurrentVersion, stored.Item2, stored.Item3).ShouldBe((2, 2, 2));
        stored.Draft.ShouldNotBeNull();
        (await _host.GenerationAsync()).ShouldBe(generation);
        (await HasColumnAsync("Reference")).ShouldBeFalse();
    }

    private async Task<bool> HasColumnAsync(string column)
    {
        try
        {
            await app.WithDbAsync(db => db.Database.ExecuteSqlRawAsync($"SELECT COUNT(\"{column}\") FROM {app.RecordTable("Moves")}", Ct));
            return true;
        }
        catch (DbException)
        {
            return false;
        }
    }


    [Fact]
    public async Task Columns_come_back_into_the_list_whatever_stops_their_removal()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Volume));
        await _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-1"), ("Volume", 2m));
        await _host.PublishedAsync("Move", "Moves", Definition(Number));
        await app.WithDbAsync(async db =>
        {
            await db.Set<DynamicSchemaVersion>().Where(v => v.Number == 1).ExecuteDeleteAsync(Ct);
            return await _host.Runtime.BumpAsync(db, Ct);
        });
        await _host.Runtime.EnsureCurrentAsync(Ct);
        var volume = (await _host.SchemaAsync("Move")).Columns.Single(c => c.Name == "Volume").Id;
        var generation = await _host.GenerationAsync();

        // the host cannot follow after the columns left the list
        await Should.ThrowAsync<TimeoutException>(() => _host.InScopeAsync(_setup.TenantId, services => services.GetRequiredService<DynamicDdl>().RemoveColumnsInStepsAsync(
            "Move", [volume], (context, token) => _host.Runtime.BumpAsync(context, token), () => throw new TimeoutException("the host cannot follow"), Ct)));
        await BackAsync();

        // the request is cancelled there (its client left): the undo is not cancelled with it
        using var request = new CancellationTokenSource();
        await Should.ThrowAsync<OperationCanceledException>(() => _host.InScopeAsync(_setup.TenantId, services => services.GetRequiredService<DynamicDdl>().RemoveColumnsInStepsAsync(
            "Move", [volume], (context, token) => _host.Runtime.BumpAsync(context, token), request.CancelAsync, request.Token)));
        await BackAsync();

        // a later property of the name gets a column of its own, never the one with the old values
        await _host.Runtime.EnsureCurrentAsync(Ct);
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Property(9, "Volume", DynamicPropertyType.Number)));
        (await _host.JsonAsync("/odata/Moves")).GetProperty("value")[0].GetProperty("Volume").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);

        async Task BackAsync()
        {
            (await HasColumnAsync("Volume")).ShouldBeTrue();
            (await _host.SchemaAsync("Move")).Columns.Select(c => c.Name).ShouldBe(["Number", "Volume"], ignoreOrder: true);
            // told twice: without the columns, and with them again
            (await _host.GenerationAsync()).ShouldBe(generation += 2);
        }
    }

    [Fact]
    public async Task A_publish_whose_job_cannot_be_queued_is_published_and_the_job_is_queued_later()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Volume));
        await _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-1"), ("Volume", 2m));
        await OkAsync<DynamicSchemaDto>(await _host.DraftAsync("Move", Definition(Number, VolumeAsText)));
        var jobs = _host.Services.GetRequiredService<TestJobs>();
        jobs.Down = new InvalidOperationException("the queue is down");

        // the version is live: the answer says so, whatever became of the job
        (await OkAsync<DynamicSchemaVersionDto>(await _host.PublishDraftAsync("Move", null, Volume.Id))).Number.ShouldBe(2);

        jobs.Down = null;
        var job = (await OkAsync<List<DynamicSchemaJobDto>>(await _host.Admin.GetAsync($"{Root}/jobs?key=Move", Ct))).ShouldHaveSingleItem();
        job.Status.ShouldBe(DynamicSchemaJobStatus.Queued);
        // a job that was queued a moment ago is someone's who is about to run it
        (await _host.SweepJobsAsync()).ShouldBe(0);
        jobs.Queued.ShouldBeEmpty();

        await AgeAsync(job.Id, started: false);
        (await _host.SweepJobsAsync()).ShouldBe(1);
        jobs.Queued.ShouldBe([job.Id]);
        await _host.RunJobsAsync();
        (await OkAsync<DynamicSchemaJobDto>(await _host.Admin.GetAsync($"{Root}/jobs/{job.Id}", Ct))).Status.ShouldBe(DynamicSchemaJobStatus.Completed);
        (await _host.JsonAsync("/odata/Moves")).GetProperty("value")[0].GetProperty("Volume").GetString().ShouldBe("2");
        (await _host.SweepJobsAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task A_job_its_host_left_behind_is_run_again()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number, Volume));
        foreach (var volume in new[] { 1m, 2m, 3m })
        {
            await _host.SaveAsync("Move", _setup.TenantId, ("Number", $"M-{volume}"), ("Volume", volume));
        }

        await _host.PublishedAsync("Move", "Moves", Definition(Number, VolumeAsText), Volume.Id);
        var jobs = _host.Services.GetRequiredService<TestJobs>();
        jobs.Queued.TryDequeue(out var id).ShouldBeTrue();

        // the host stops while the job runs: the job gives way, and its row waits again
        using var stopping = new CancellationTokenSource();
        await Should.ThrowAsync<OperationCanceledException>(() => _host.InScopeAsync(_setup.TenantId, async services =>
        {
            var ddl = services.GetRequiredService<DynamicDdl>();
            ddl.BatchSize = 1;
            ddl.AfterBatch = stopping.CancelAsync;
            await ActivatorUtilities.CreateInstance<DynamicSchemaJobRunner>(services).ExecuteAsync(id, stopping.Token);
            return 0;
        }));
        (await StatusAsync()).ShouldBe((DynamicSchemaJobStatus.Queued, null));

        // a host that died left it running: nobody takes it from a host that may still be at it
        DateTimeOffset? started = DateTimeOffset.UtcNow;
        await app.WithDbAsync(db => db.Set<DynamicSchemaJob>().Where(j => j.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.Status, DynamicSchemaJobStatus.Running).SetProperty(j => j.StartedAt, started), Ct));
        (await _host.SweepJobsAsync()).ShouldBe(0);
        jobs.Queued.Enqueue(id);
        await _host.RunJobsAsync();
        (await StatusAsync()).Status.ShouldBe(DynamicSchemaJobStatus.Running);

        // until it says so for too long
        await AgeAsync(id, started: true);
        (await _host.SweepJobsAsync()).ShouldBe(1);
        jobs.Queued.ShouldBe([id]);
        await _host.RunJobsAsync();
        (await StatusAsync()).Status.ShouldBe(DynamicSchemaJobStatus.Completed);
        (await _host.JsonAsync("/odata/Moves?$orderby=Number")).GetProperty("value").EnumerateArray().Select(r => r.GetProperty("Volume").GetString()).ShouldBe(["1", "2", "3"]);

        async Task<(DynamicSchemaJobStatus Status, DateTimeOffset? StartedAt)> StatusAsync()
        {
            var job = await app.WithDbAsync(db => db.Set<DynamicSchemaJob>().AsNoTracking().SingleAsync(j => j.Id == id, Ct));
            return (job.Status, job.StartedAt);
        }
    }

    // a job as it is an hour later
    private Task<int> AgeAsync(Guid id, bool started)
    {
        var then = DateTimeOffset.UtcNow.AddHours(-1);
        return app.WithDbAsync(db => started
            ? db.Set<DynamicSchemaJob>().Where(j => j.Id == id).ExecuteUpdateAsync(s => s.SetProperty(j => j.StartedAt, (DateTimeOffset?)then), Ct)
            : db.Set<DynamicSchemaJob>().Where(j => j.Id == id).ExecuteUpdateAsync(s => s.SetProperty(j => j.CreatedAt, then), Ct));
    }
}
