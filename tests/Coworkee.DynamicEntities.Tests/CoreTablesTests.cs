using Coworkee.Application.Authorization;
using Coworkee.Application.Privacy;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Domain;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.DynamicEntities.Tests;

public sealed class CoreTablesTests(DynamicApp app)
{
    private static DynamicSchema Schema(string key, string set) => new() { Key = key, EntitySet = set };

    private Task<int> AddAsync(object row) => app.WithDbAsync(db =>
    {
        db.Add(row);
        return db.SaveChangesAsync();
    });

    [Fact]
    public async Task The_core_tables_exist_in_cw_and_keys_are_unique()
    {
        await app.SetupAsync();
        await AddAsync(Schema("Move", "Moves"));

        await Should.ThrowAsync<DbUpdateException>(() => AddAsync(Schema("Move", "Relocations")));
        await Should.ThrowAsync<DbUpdateException>(() => AddAsync(Schema("Relocation", "Moves")));
        await AddAsync(Schema("Customer", "Customers"));

        var tables = await app.WithDbAsync(db => Task.FromResult(new[] { typeof(DynamicSchema), typeof(DynamicSchemaVersion), typeof(DynamicEntityState), typeof(DynamicSchemaJob) }
            .Select(t => db.Model.FindEntityType(t)!).Select(t => $"{t.GetSchema()}.{t.GetTableName()}").ToList()));
        tables.ShouldBe(["cw.DynamicSchemas", "cw.DynamicSchemaVersions", "cw.DynamicEntityStates", "cw.DynamicSchemaJobs"]);
    }

    [Fact]
    public async Task A_schema_keeps_its_defaults_and_its_versions_are_unique_by_number()
    {
        await app.SetupAsync();
        var schema = Schema("Move", "Moves");
        await AddAsync(schema);
        await AddAsync(new DynamicSchemaVersion { SchemaId = schema.Id, Number = 1, Definition = DynamicDefinitionJson.Serialize(DynamicSchemaDefinition.Empty) });

        await Should.ThrowAsync<DbUpdateException>(() =>
            AddAsync(new DynamicSchemaVersion { SchemaId = schema.Id, Number = 1, Definition = "{}" }));

        var read = await app.WithDbAsync(db => db.Set<DynamicSchema>().AsNoTracking().SingleAsync());
        read.ShouldSatisfyAllConditions(
            s => s.Webhooks.ShouldBeTrue(),
            s => s.Documents.ShouldBeTrue(),
            s => s.Search.ShouldBeTrue(),
            s => s.History.ShouldBeTrue(),
            s => s.LocalCopies.ShouldBeFalse(),
            s => s.CurrentVersion.ShouldBe(0),
            s => s.Titles.ShouldBe("{}"),
            s => s.Columns.ShouldBe("[]"),
            s => s.Draft.ShouldBeNull(),
            s => s.TenantIds.ShouldBeNull(),
            s => s.GroupingStyle.ShouldBe(DynamicGroupingStyle.Line),
            s => s.PermissionMode.ShouldBe(DynamicPermissionMode.Own),
            s => s.CreatedAt.ShouldNotBe(default));
    }

    [Fact]
    public async Task Two_changes_of_a_schema_from_the_same_state_conflict()
    {
        await app.SetupAsync();
        var schema = Schema("Move", "Moves");
        await AddAsync(schema);
        var seen = await app.WithDbAsync(db => db.Set<DynamicSchema>().AsNoTracking().Select(s => s.Version).SingleAsync());

        Task<int> ChangeAsync(string icon) => app.WithDbAsync(db =>
        {
            var stale = new DynamicSchema { Key = "Move", EntitySet = "Moves" };
            typeof(Coworkee.Domain.Entity).GetProperty(nameof(DynamicSchema.Id))!.SetValue(stale, schema.Id);
            db.Attach(stale);
            db.Entry(stale).Property(s => s.Version).OriginalValue = seen;
            stale.Icon = icon;
            return db.SaveChangesAsync();
        });

        (await ChangeAsync("first")).ShouldBeGreaterThan(0);
        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => ChangeAsync("second"));
        var read = await app.WithDbAsync(db => db.Set<DynamicSchema>().AsNoTracking().SingleAsync());
        read.Icon.ShouldBe("first");
        read.Version.ShouldNotBe(seen);
    }

    [Fact]
    public async Task Schemas_and_versions_are_live_for_their_administrators_and_a_schema_is_audited()
    {
        await app.SetupAsync();
        foreach (var type in new[] { typeof(DynamicSchema), typeof(DynamicSchemaVersion) })
        {
            ((Coworkee.Domain.RealtimeAttribute)Attribute.GetCustomAttribute(type, typeof(Coworkee.Domain.RealtimeAttribute))!).Permission.ShouldBe(DynamicEntitiesPermissions.Schemas.Manage);
            Attribute.IsDefined(type, typeof(Coworkee.Domain.NotAuditedAttribute)).ShouldBeFalse();
        }

        var schema = Schema("Move", "Moves");
        await AddAsync(schema);
        await AddAsync(new DynamicSchemaVersion { SchemaId = schema.Id, Number = 1, Definition = "{}" });

        var audited = await app.WithDbAsync(db => db.Set<Coworkee.Infrastructure.Auditing.AuditEntry>().AsNoTracking().Select(e => new { e.EntityType, e.EntityId }).ToListAsync());
        audited.ShouldContain(new { EntityType = nameof(DynamicSchema), EntityId = schema.Id.ToString() });
        audited.ShouldContain(e => e.EntityType == nameof(DynamicSchemaVersion));
        audited.ShouldNotContain(e => e.EntityType == nameof(DynamicEntityState) || e.EntityType == nameof(DynamicSchemaJob));
    }

    [Fact]
    public async Task Every_enum_column_holds_twenty_characters()
    {
        var lengths = await app.WithDbAsync(db => Task.FromResult(new[] { typeof(DynamicSchema), typeof(DynamicSchemaJob) }
            .SelectMany(t => db.Model.FindEntityType(t)!.GetProperties()).Where(p => p.ClrType.IsEnum).Select(p => (p.Name, p.GetMaxLength())).ToList()));

        lengths.Select(l => l.Name).ShouldBe(["GroupingStyle", "PermissionMode", "Source", "Kind", "Status"], ignoreOrder: true);
        lengths.ShouldAllBe(l => l.Item2 == 20);
    }

    [Fact]
    public async Task The_state_is_one_row_and_a_job_names_its_owners_topic()
    {
        await app.SetupAsync();
        await AddAsync(new DynamicEntityState { Generation = 3 });

        await Should.ThrowAsync<DbUpdateException>(() => AddAsync(new DynamicEntityState { Generation = 4 }));

        var user = Guid.NewGuid();
        var job = new DynamicSchemaJob { Kind = DynamicSchemaJobKind.Raise, SchemaKey = "Move", UserId = user, CreatedAt = DateTimeOffset.UtcNow };
        await AddAsync(job);
        job.RealtimeTopics.ShouldBe([Contracts.Realtime.RealtimeTopics.User(user)]);
        (await app.WithDbAsync(db => db.Set<DynamicSchemaJob>().AsNoTracking().SingleAsync())).Status.ShouldBe(DynamicSchemaJobStatus.Queued);
    }

    [Fact]
    public async Task Manage_is_a_defined_permission()
    {
        var definitions = app.App.Services.GetRequiredService<IPermissionDefinitionManager>();

        definitions.All.Single(p => p.Name == DynamicEntitiesPermissions.Schemas.Manage).ShouldSatisfyAllConditions(
            p => p.Group.ShouldBe(DynamicEntitiesPermissions.GroupName),
            p => p.DisplayName.ShouldBe("Manage schemas"));
        definitions.Groups.ShouldContain((DynamicEntitiesPermissions.GroupName, "Dynamic data"));

        await using var second = await app.StartAnotherAsync();
        second.Services.GetRequiredService<IPermissionDefinitionManager>().Exists(DynamicEntitiesPermissions.Schemas.Manage).ShouldBeTrue();
    }

    [Fact]
    public async Task The_setup_of_a_test_drops_the_record_tables_and_leaves_generation_zero()
    {
        await app.SetupAsync();
        await app.WithDbAsync(async db =>
        {
            if (!db.Database.IsSqlite() && !db.Database.IsNpgsql())
            {
                await db.Database.ExecuteSqlRawAsync("IF SCHEMA_ID('dyn') IS NULL EXEC('CREATE SCHEMA dyn')");
            }
            else if (db.Database.IsNpgsql())
            {
                await db.Database.ExecuteSqlRawAsync("CREATE SCHEMA IF NOT EXISTS dyn");
            }

            await db.Database.ExecuteSqlRawAsync($"CREATE TABLE {app.RecordTable("Owners")} (\"Id\" int NOT NULL PRIMARY KEY)");
            await db.Database.ExecuteSqlRawAsync(
                $"CREATE TABLE {app.RecordTable("Probes")} (\"Id\" int NOT NULL PRIMARY KEY, \"OwnerId\" int NULL REFERENCES {app.RecordTable("Owners")} (\"Id\"))");
            await db.Database.ExecuteSqlRawAsync($"INSERT INTO {app.RecordTable("Owners")} (\"Id\") VALUES (1)");
            await db.Database.ExecuteSqlRawAsync($"INSERT INTO {app.RecordTable("Probes")} (\"Id\", \"OwnerId\") VALUES (1, 1)");
            db.Add(new DynamicEntityState { Generation = 7 });
            return await db.SaveChangesAsync();
        });

        await app.SetupAsync();

        (await app.WithDbAsync(db => db.Set<DynamicEntityState>().CountAsync())).ShouldBe(0);
        await Should.ThrowAsync<Exception>(() => app.WithDbAsync(db => db.Database.ExecuteSqlRawAsync($"DELETE FROM {app.RecordTable("Owners")}")));
        // and a second round still resets: the reset did not remember the dropped tables
        await app.SetupAsync();
    }

    [Fact]
    public async Task Erasing_a_user_keeps_the_versions_he_published_and_deletes_his_jobs_and_import_documents()
    {
        await app.SetupAsync();
        var (user, other) = (Guid.NewGuid(), Guid.NewGuid());
        var schema = Schema("Move", "Moves");
        await AddAsync(schema);
        await AddAsync(new DynamicSchemaVersion { SchemaId = schema.Id, Number = 1, Definition = "{}", PublishedBy = user, PublishedAt = DateTimeOffset.UtcNow });
        await AddAsync(new DynamicSchemaVersion { SchemaId = schema.Id, Number = 2, Definition = "{}", PublishedBy = other, PublishedAt = DateTimeOffset.UtcNow });
        await AddAsync(new DynamicSchemaJob { Kind = DynamicSchemaJobKind.Convert, SchemaKey = "Move", UserId = user });
        await AddAsync(new DynamicSchemaJob { Kind = DynamicSchemaJobKind.Convert, SchemaKey = "Move", UserId = other });
        // documents waiting for an import, in any tenant
        await AddAsync(new DynamicImportDocument { TenantId = Guid.NewGuid(), UserId = user, SchemaKey = "Move", FileName = "ada-invoice.pdf", ContentType = "application/pdf", Content = [1] });
        await AddAsync(new DynamicImportDocument { TenantId = Guid.NewGuid(), UserId = other, SchemaKey = "Move", FileName = "other.pdf", ContentType = "application/pdf", Content = [1] });
        var subject = new PersonalDataSubject(user, Guid.NewGuid(), "ada@acme.test");

        using (CurrentUserScope.Begin(new ImpersonatedUser(null, null)))
        {
            await using var scope = app.App.Services.CreateAsyncScope();
            var contributor = scope.ServiceProvider.GetServices<IPersonalDataContributor>().Single(c => c.Section == "dynamicEntities");
            var export = System.Text.Json.JsonSerializer.Serialize(await contributor.ExportAsync(subject, TestContext.Current.CancellationToken));
            export.ShouldContain("\"Key\":\"Move\"");
            export.ShouldContain("\"Number\":1");
            export.ShouldNotContain("\"Number\":2");
            export.ShouldContain("ada-invoice.pdf");
            export.ShouldNotContain("other.pdf");
            await contributor.EraseAsync(subject, TestContext.Current.CancellationToken);
        }

        var publishers = await app.WithDbAsync(db => db.Set<DynamicSchemaVersion>().AsNoTracking().OrderBy(v => v.Number).Select(v => v.PublishedBy).ToListAsync());
        publishers.ShouldBe([PersonalDataSubject.ErasedUserId, other]);
        (await app.WithDbAsync(db => db.Set<DynamicSchemaJob>().AsNoTracking().Select(j => j.UserId).ToListAsync())).ShouldBe([other]);
        (await app.WithDbAsync(db => db.Set<DynamicImportDocument>().IgnoreQueryFilters().AsNoTracking().Select(d => d.UserId).ToListAsync())).ShouldBe([other]);
    }
}
