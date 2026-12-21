using System.Net;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Schemas;
using Coworkee.Files.Attachments;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Coworkee.DynamicEntities.Tests.ActivationTests;
using static Coworkee.DynamicEntities.Tests.SchemaApi;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>An archived schema deleted for good: what it takes along, of every tenant, what keeps it, and what stays (the audit trail).</summary>
public sealed class SchemaDeletionTests(DynamicApp app) : IAsyncLifetime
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

    [Fact]
    public async Task An_archived_schema_goes_for_good_with_the_records_files_and_grants_of_every_tenant_and_its_audit_trail_stays()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number));
        var other = Guid.NewGuid();
        var mine = await _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-1"));
        var theirs = await _host.SaveAsync("Move", other, ("Number", "M-2"));
        var schemaId = await app.StoredAsync("Move", (schema, _) => schema.Id);
        await app.WithDbAsync(db =>
        {
            db.AddRange(File(_setup.TenantId, mine), File(other, theirs));
            db.Add(new PermissionGrant { TenantId = other, Name = DynamicEntitiesPermissions.View("Move"), ProviderType = PermissionProviderType.Role, ProviderKey = Guid.NewGuid() });
            db.Add(new PermissionGrant { TenantId = other, Name = DynamicEntitiesPermissions.View("Mover"), ProviderType = PermissionProviderType.Role, ProviderKey = Guid.NewGuid() });
            db.Add(new Coworkee.OData.Transfer.ExportSchedule { TenantId = other, UserId = Guid.NewGuid(), EntitySet = "Moves", Name = "Weekly moves", TimeZone = "UTC" });
            return db.SaveChangesAsync(Ct);
        });

        await RefusedAsync(await _host.Admin.DeleteAsync($"{Root}/Move?confirm=Move", Ct), HttpStatusCode.Conflict, SchemaDeletion.NotArchivedCode);
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsync($"{Root}/Move/archive", null, Ct));
        var preview = await OkAsync<DynamicSchemaDeletionDto>(await _host.Admin.GetAsync($"{Root}/Move/deletion", Ct));
        (preview.Records, preview.Files, preview.ChildRecords, preview.Blockers.Count).ShouldBe((2L, 2L, 0L, 0));
        // the key typed again, exactly
        (await _host.Admin.DeleteAsync($"{Root}/Move?confirm=move", Ct)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await _host.SchemaAsync("Move")).Schema.ArchivedAt.ShouldNotBeNull();

        var job = await OkAsync<Guid>(await _host.Admin.DeleteAsync($"{Root}/Move?confirm=Move", Ct));
        _host.Realtime.Published.Clear();
        await _host.RunJobsAsync();

        (await OkAsync<DynamicSchemaJobDto>(await _host.Admin.GetAsync($"{Root}/jobs/{job}", Ct))).ShouldSatisfyAllConditions(
            j => j.Kind.ShouldBe(DynamicSchemaJobKind.Delete), j => j.Status.ShouldBe(DynamicSchemaJobStatus.Completed), j => j.Processed.ShouldBe(2));
        (await _host.Admin.GetAsync($"{Root}/Move", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        _host.Realtime.Published.ShouldContain(m => m.Topic == DynamicEntitiesTopics.Schemas && m.Type == RealtimeEventTypes.Signal);
        var left = await app.WithDbAsync(async db => (
            Files: await db.Set<RecordAttachment>().IgnoreQueryFilters().CountAsync(a => a.EntityType == "Moves", Ct),
            Grants: await db.Set<PermissionGrant>().IgnoreQueryFilters().Where(g => g.Name.StartsWith("Dynamic.Move")).Select(g => g.Name).ToListAsync(Ct),
            Versions: await db.Set<DynamicSchemaVersion>().CountAsync(v => v.SchemaId == schemaId, Ct),
            Schedules: await db.Set<Coworkee.OData.Transfer.ExportSchedule>().IgnoreQueryFilters().CountAsync(e => e.EntitySet == "Moves", Ct)));
        // the grant of another schema whose key starts the same stays; a scheduled export of the list would fail at every run
        (left.Files, left.Versions, left.Schedules).ShouldBe((0, 0, 0));
        left.Grants.ShouldBe([DynamicEntitiesPermissions.View("Mover")]);

        var trail = await app.AuditAsync(nameof(DynamicSchema));
        trail.ShouldContain(e => e.Action == AuditAction.Created && e.EntityId == schemaId.ToString());
        // each tenant reads in its own trail what it lost
        var deleted = await app.WithDbAsync(db => db.Set<AuditEntry>().IgnoreQueryFilters().AsNoTracking().Include(e => e.Changes)
            .Where(e => e.EntityType == nameof(DynamicSchema) && e.Action == AuditAction.Deleted && e.EntityId == schemaId.ToString()).ToListAsync(Ct));
        // the change tracker writes its own entry of the schema row besides; the ones with the counts are the deletion's
        deleted.Where(e => e.Changes.Any(c => c.Property == "Records")).Select(e => (e.TenantId, e.ActorId, Records: e.Changes.Single(c => c.Property == "Records").OldValue, Files: e.Changes.Single(c => c.Property == "Files").OldValue))
            .OrderBy(e => e.TenantId == _setup.TenantId).ShouldBe([(other, _setup.AdminUserId, "1", "1"), (_setup.TenantId, _setup.AdminUserId, "1", "1")]);

        // the table went with the records of both tenants: a schema made again under the names starts empty
        await _host.PublishedAsync("Move", "Moves", Definition(Number));
        (await _host.CountAsync("Moves")).ShouldBe(0);
        (await _host.RowAsync("Move", theirs, other)).ShouldBeNull();
    }

    [Fact]
    public async Task A_schema_stays_while_another_refers_to_it_a_mapping_uses_it_a_job_waits_or_the_code_declares_it()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number));
        await _host.PublishedAsync("Trip", "Trips", Definition(Number, Reference(5, "Move", "Move")));
        await app.WithDbAsync(db =>
        {
            db.Add(new DynamicMapping { Title = "Moves to trips", SourceSet = "Moves", TargetSet = "Trips" });
            return db.SaveChangesAsync(Ct);
        });
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsync($"{Root}/Move/archive", null, Ct));

        var preview = await OkAsync<DynamicSchemaDeletionDto>(await _host.Admin.GetAsync($"{Root}/Move/deletion", Ct));
        preview.Blockers.Select(b => (b.Code, b.Name)).ShouldBe([(SchemaDeletion.ReferencedCode, "Trip"), ($"{SchemaDeletion.UsedCode}.mapping", "Moves to trips")]);
        await RefusedAsync(await _host.Admin.DeleteAsync($"{Root}/Move?confirm=Move", Ct), HttpStatusCode.Conflict, SchemaDeletion.ReferencedCode);
        _host.Services.GetRequiredService<TestJobs>().Queued.ShouldBeEmpty();

        // the referring schema itself: archived, but declared in code and with a job that waits
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsync($"{Root}/Trip/archive", null, Ct));
        await app.WithDbAsync(async db =>
        {
            db.Add(new DynamicSchemaJob { Kind = DynamicSchemaJobKind.Recompute, SchemaKey = "Trip", UserId = _setup.AdminUserId, TenantId = _setup.TenantId, CreatedAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync(Ct);
            return await db.Set<DynamicSchema>().Where(s => s.Key == "Trip").ExecuteUpdateAsync(s => s.SetProperty(x => x.Source, DynamicSchemaSource.Code), Ct);
        });
        (await OkAsync<DynamicSchemaDeletionDto>(await _host.Admin.GetAsync($"{Root}/Trip/deletion", Ct))).Blockers.Select(b => b.Code)
            .ShouldBe([SchemaDeletion.DeclaredInCodeCode, $"{SchemaDeletion.UsedCode}.mapping", SchemaDeletion.JobRunningCode]);
        await RefusedAsync(await _host.Admin.DeleteAsync($"{Root}/Trip?confirm=Trip", Ct), HttpStatusCode.Conflict, SchemaDeletion.DeclaredInCodeCode);

        (await _host.SchemaAsync("Move")).Schema.CurrentVersion.ShouldBe(1);
        (await _host.SchemaAsync("Trip")).Schema.CurrentVersion.ShouldBe(1);
    }

    [Fact]
    public async Task A_job_that_finds_the_schema_used_meanwhile_fails_and_deletes_nothing()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number));
        await _host.SaveAsync("Move", _setup.TenantId, ("Number", "M-1"));
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsync($"{Root}/Move/archive", null, Ct));
        var job = await OkAsync<Guid>(await _host.Admin.DeleteAsync($"{Root}/Move?confirm=Move", Ct));
        await app.WithDbAsync(db =>
        {
            db.Add(new DynamicMapping { Title = "Moves out", SourceSet = "Moves", TargetSet = "Trips" });
            return db.SaveChangesAsync(Ct);
        });

        await _host.RunJobsAsync();

        (await OkAsync<DynamicSchemaJobDto>(await _host.Admin.GetAsync($"{Root}/jobs/{job}", Ct))).ShouldSatisfyAllConditions(
            j => j.Status.ShouldBe(DynamicSchemaJobStatus.Failed), j => j.Message.ShouldBe("Moves out uses its records."));
        (await _host.SchemaAsync("Move")).Schema.Records.ShouldBe(1);
    }

    [Fact]
    public async Task Only_who_manages_the_schemas_in_the_system_tenant_previews_or_deletes_a_schema_of_every_tenant()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number));
        // granted while the schema is active: an archived one defines no permissions
        var plain = _host.As(await _host.UserAsync(DynamicEntitiesPermissions.View("Move")));
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsync($"{Root}/Move/archive", null, Ct));

        // without the permission
        (await plain.GetAsync($"{Root}/Move/deletion", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await plain.DeleteAsync($"{Root}/Move?confirm=Move", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // the administrator of another tenant holds the permission, but the schemas are the installation's: neither delete nor anything else of theirs
        var beta = await _host.OtherTenantAsync(app);
        (await beta.GetAsync($"{Root}/Move/deletion", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await beta.DeleteAsync($"{Root}/Move?confirm=Move", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await beta.GetAsync(Root, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await beta.PostAsync($"{Root}/Move/restore", null, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await beta.GetAsync("/api/v1/dynamic-value-lists", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await beta.GetAsync("/api/v1/dynamic-constants", Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        _host.Services.GetRequiredService<TestJobs>().Queued.ShouldBeEmpty();
        (await _host.SchemaAsync("Move")).Schema.ArchivedAt.ShouldNotBeNull();

        (await _host.Admin.GetAsync($"{Root}/Move/deletion", Ct)).StatusCode.ShouldBe(HttpStatusCode.OK);
        // the export the dialog offers before: an archived schema too
        var export = await OkAsync<DynamicSchemaExport>(await _host.Admin.GetAsync($"{Root}/export?keys=Move", Ct));
        export.Schemas.Select(s => s.Schema.Key).ShouldBe(["Move"]);
        (export.Skipped ?? []).ShouldBeEmpty();
    }

    [Fact]
    public async Task Two_deletions_of_one_schema_end_in_one_and_take_the_documents_and_what_was_read_from_them()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(Number));
        await OkAsync<DynamicSchemaDto>(await _host.Admin.PostAsync($"{Root}/Move/archive", null, Ct));
        var document = await app.WithDbAsync(async db =>
        {
            var added = db.Add(new DynamicImportDocument { TenantId = _setup.TenantId, UserId = _setup.AdminUserId, SchemaKey = "Move", SchemaVersion = 1, FileName = "m.pdf", ContentType = "application/pdf" }).Entity;
            await db.SaveChangesAsync(Ct);
            db.Add(new Coworkee.Extraction.StoredExtraction
            {
                TenantId = _setup.TenantId, SourceKind = Coworkee.DynamicEntities.Documents.DocumentImportSources.ImportKind, SourceId = added.Id.ToString(),
                SchemaKey = Coworkee.DynamicEntities.Documents.DocumentImportSchema.Key("Move", 1), Schema = "{}",
            });
            await db.SaveChangesAsync(Ct);
            return added.Id;
        });

        // both asked before either ran: the first takes the other along
        var first = await OkAsync<Guid>(await _host.Admin.DeleteAsync($"{Root}/Move?confirm=Move", Ct));
        var second = await app.WithDbAsync(async db =>
        {
            var job = db.Add(new DynamicSchemaJob { Kind = DynamicSchemaJobKind.Delete, SchemaKey = "Move", UserId = _setup.AdminUserId, TenantId = _setup.TenantId, CreatedAt = DateTimeOffset.UtcNow }).Entity;
            await db.SaveChangesAsync(Ct);
            return job.Id;
        });
        await _host.RunJobsAsync();

        (await OkAsync<DynamicSchemaJobDto>(await _host.Admin.GetAsync($"{Root}/jobs/{first}", Ct))).Status.ShouldBe(DynamicSchemaJobStatus.Completed);
        (await _host.Admin.GetAsync($"{Root}/Move", Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var left = await app.WithDbAsync(async db => (
            Jobs: await db.Set<DynamicSchemaJob>().CountAsync(j => j.Id == second, Ct),
            Documents: await db.Set<DynamicImportDocument>().IgnoreQueryFilters().CountAsync(d => d.Id == document, Ct),
            Read: await db.Set<Coworkee.Extraction.StoredExtraction>().IgnoreQueryFilters().CountAsync(e => e.SourceId == document.ToString(), Ct)));
        left.ShouldBe((0, 0, 0));
    }

    private static RecordAttachment File(Guid tenant, Guid record) => new()
    {
        TenantId = tenant, EntityType = "Moves", EntityId = record, Slot = "Papers", FileName = "move.pdf", ContentType = "application/pdf", Size = 3, BlobKey = $"tests/{Guid.NewGuid():N}",
    };
}
