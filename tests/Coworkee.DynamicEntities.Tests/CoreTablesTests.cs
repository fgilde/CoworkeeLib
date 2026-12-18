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
    public async Task Erasing_a_user_keeps_the_versions_he_published_and_deletes_his_jobs()
    {
        await app.SetupAsync();
        var (user, other) = (Guid.NewGuid(), Guid.NewGuid());
        var schema = Schema("Move", "Moves");
        await AddAsync(schema);
        await AddAsync(new DynamicSchemaVersion { SchemaId = schema.Id, Number = 1, Definition = "{}", PublishedBy = user, PublishedAt = DateTimeOffset.UtcNow });
        await AddAsync(new DynamicSchemaVersion { SchemaId = schema.Id, Number = 2, Definition = "{}", PublishedBy = other, PublishedAt = DateTimeOffset.UtcNow });
        await AddAsync(new DynamicSchemaJob { Kind = DynamicSchemaJobKind.Convert, SchemaKey = "Move", UserId = user });
        await AddAsync(new DynamicSchemaJob { Kind = DynamicSchemaJobKind.Convert, SchemaKey = "Move", UserId = other });
        var subject = new PersonalDataSubject(user, Guid.NewGuid(), "ada@acme.test");

        using (CurrentUserScope.Begin(new ImpersonatedUser(null, null)))
        {
            await using var scope = app.App.Services.CreateAsyncScope();
            var contributor = scope.ServiceProvider.GetServices<IPersonalDataContributor>().Single(c => c.Section == "dynamicEntities");
            var export = System.Text.Json.JsonSerializer.Serialize(await contributor.ExportAsync(subject, TestContext.Current.CancellationToken));
            export.ShouldContain("\"Key\":\"Move\"");
            export.ShouldContain("\"Number\":1");
            export.ShouldNotContain("\"Number\":2");
            await contributor.EraseAsync(subject, TestContext.Current.CancellationToken);
        }

        var publishers = await app.WithDbAsync(db => db.Set<DynamicSchemaVersion>().AsNoTracking().OrderBy(v => v.Number).Select(v => v.PublishedBy).ToListAsync());
        publishers.ShouldBe([PersonalDataSubject.ErasedUserId, other]);
        (await app.WithDbAsync(db => db.Set<DynamicSchemaJob>().AsNoTracking().Select(j => j.UserId).ToListAsync())).ShouldBe([other]);
    }
}
