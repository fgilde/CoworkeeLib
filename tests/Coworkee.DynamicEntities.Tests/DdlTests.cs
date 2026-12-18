using Coworkee.Application;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Persistence;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>The tables of the records follow the schemas: what a publish adds, what it never does, what happens when it fails, and the values of a column moved to the next.</summary>
public sealed class DdlTests(DynamicApp app)
{
    private static readonly Guid Acme = Guid.NewGuid();

    private static readonly Guid Other = Guid.NewGuid();

    private static readonly DynamicModelSnapshot Nothing = DynamicModelSnapshot.Empty;

    private static DynamicPropertyDefinition Number => Property(1, "Number", DynamicPropertyType.Text);

    private static DynamicPropertyDefinition Volume => Property(2, "Volume", DynamicPropertyType.Number);

    private static DynamicPropertyDefinition Note => Property(3, "Note", DynamicPropertyType.Text);

    private static DynamicPropertyDefinition Price => Property(4, "Price", DynamicPropertyType.Money);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private bool Sqlite => app.Provider == DatabaseProviders.Sqlite;

    /// <summary>The columns every table of records has; on PostgreSQL the concurrency token is the system's xmin.</summary>
    private string[] Base =>
    [
        "Id", "TenantId", "CreatedAt", "CreatedBy", "ModifiedAt", "ModifiedBy", "IsDeleted", "DeletedAt", "DeletedBy", "SchemaVersion", "OwnerId", "Display", "ChildVersions",
        .. app.Provider == DatabaseProviders.Postgres ? Array.Empty<string>() : ["Version"],
    ];

    /// <summary>A candidate of the first publish: built from a read at generation 0, which is what is stored after the setup.</summary>
    private static DynamicModelSnapshot Build(params (DynamicSchema Schema, IReadOnlyList<DynamicSchemaVersion> Versions)[] published) =>
        DynamicTypeBuilder.Build(published, Nothing, 0);

    /// <summary>A candidate as a publish builds it: from what the host has, at the generation that is stored now.</summary>
    private async Task<DynamicModelSnapshot> NextAsync(DynamicModelSnapshot previous, params (DynamicSchema Schema, IReadOnlyList<DynamicSchemaVersion> Versions)[] published) =>
        DynamicTypeBuilder.Build(published, previous, (await StoredAsync("")).Generation);

    private async Task<T> DdlAsync<T>(Func<DynamicDdl, Task<T>> action, Guid? tenant = null)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, tenant));
        await using var scope = app.App.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<DynamicDdl>());
    }

    private async Task<DynamicDdlPlan> PlanAsync(DynamicModelSnapshot applied, DynamicModelSnapshot next, bool stale = false)
    {
        var plan = await DdlAsync(ddl => ddl.PlanAsync(applied, next, Ct));
        // an empty plan must be one of a candidate that is up to date
        plan.Stale.ShouldBe(stale);
        return plan;
    }

    /// <summary>Plans and applies in one scope, as a publish does.</summary>
    private Task<Result> ApplyAsync(DynamicModelSnapshot applied, DynamicModelSnapshot next, string? publishing = null, Func<CoworkeeDbContext, Task>? alongside = null, Action<DynamicDdl>? setup = null) =>
        DdlAsync(async ddl =>
        {
            setup?.Invoke(ddl);
            return await ddl.ApplyAsync(await ddl.PlanAsync(applied, next, Ct), publishing, alongside ?? (_ => Task.CompletedTask), Ct);
        });

    private async Task CreateAsync(DynamicModelSnapshot applied, DynamicModelSnapshot next, Func<CoworkeeDbContext, Task>? alongside = null) =>
        (await ApplyAsync(applied, next, null, alongside)).Error.ShouldBeNull();

    /// <summary>What a publish writes next to the DDL: the schema with its columns, the versions it lacks, the generation.</summary>
    private static Func<CoworkeeDbContext, Task> Store((DynamicSchema Schema, IReadOnlyList<DynamicSchemaVersion> Versions) published, Func<DynamicSchemaVersion, bool>? versions = null) => async db =>
    {
        var stored = await db.Set<DynamicSchema>().SingleOrDefaultAsync(s => s.Key == published.Schema.Key);
        if (stored is null)
        {
            stored = db.Add(new DynamicSchema { Key = published.Schema.Key, EntitySet = published.Schema.EntitySet }).Entity;
        }

        stored.Columns = published.Schema.Columns;
        stored.CurrentVersion = published.Schema.CurrentVersion;
        var have = await db.Set<DynamicSchemaVersion>().Where(v => v.SchemaId == stored.Id).Select(v => v.Number).ToListAsync();
        db.AddRange(published.Versions.Where(v => !have.Contains(v.Number) && (versions?.Invoke(v) ?? true))
            .Select(v => new DynamicSchemaVersion { SchemaId = stored.Id, Number = v.Number, Definition = v.Definition }));
        var state = db.Set<DynamicEntityState>().Local.SingleOrDefault() ?? await db.Set<DynamicEntityState>().SingleOrDefaultAsync() ?? db.Add(new DynamicEntityState()).Entity;
        state.Generation++;
    };

    private Task<(string? Columns, long Generation)> StoredAsync(string key) => app.WithDbAsync(async db =>
        ((await db.Set<DynamicSchema>().AsNoTracking().SingleOrDefaultAsync(s => s.Key == key))?.Columns,
            (await db.Set<DynamicEntityState>().AsNoTracking().SingleOrDefaultAsync())?.Generation ?? 0));

    private async Task<T> WithAsync<T>(DynamicModelSnapshot snapshot, Guid tenant, Func<DynamicEntitiesDbContext, Task<T>> action)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, tenant));
        await using var scope = app.App.Services.CreateAsyncScope();
        await using var context = scope.ServiceProvider.GetRequiredService<DynamicContexts>().Create(scope.ServiceProvider, snapshot);
        return await action(context);
    }

    private Task<int> SaveAsync(DynamicModelSnapshot snapshot, Guid tenant, params object[] records) => WithAsync(snapshot, tenant, context =>
    {
        context.AddRange(records);
        return context.SaveChangesAsync();
    });

    /// <summary>Every row of the table, whatever its tenant.</summary>
    private Task<List<DynamicRecord>> RowsAsync(DynamicModelSnapshot snapshot, string key) => WithAsync(snapshot, Acme, context =>
        ((IQueryable<DynamicRecord>)typeof(DbContext).GetMethod(nameof(DbContext.Set), Type.EmptyTypes)!.MakeGenericMethod(snapshot.Find(key)!.ClrType).Invoke(context, null)!)
            .IgnoreQueryFilters().ToListAsync());

    private static DynamicRecord Row(DynamicSetModel set, params (string Name, object? Value)[] values)
    {
        var record = set.New();
        foreach (var (name, value) in values)
        {
            record.SetValue(name, value);
        }

        return record;
    }

    /// <summary>The value of a column of the table, also of one the current version no longer uses.</summary>
    private static object? Column(DynamicSetModel set, DynamicRecord record, DynamicColumn column) =>
        set.ClrType.GetProperty(column.Type == DynamicPropertyType.Reference ? set.Members[column.Id] + DynamicNames.KeySuffix : set.Members[column.Id])!.GetValue(record);

    private Task<List<string>> NamesAsync(string sql) => app.WithDbAsync(db => db.Database.SqlQueryRaw<string>(sql).ToListAsync());

    private Task<List<string>> ColumnsAsync(string set) => NamesAsync(Sqlite
        ? $"SELECT name AS \"Value\" FROM pragma_table_info('dyn_{set}')"
        : $"SELECT column_name AS \"Value\" FROM information_schema.columns WHERE table_schema = 'dyn' AND table_name = '{set}'");

    private Task<List<string>> IndexesAsync(string set) => NamesAsync(app.Provider switch
    {
        DatabaseProviders.SqlServer => $"SELECT i.name AS Value FROM sys.indexes i WHERE i.object_id = OBJECT_ID('dyn.{set}') AND i.name IS NOT NULL",
        DatabaseProviders.Sqlite => $"SELECT name AS \"Value\" FROM sqlite_master WHERE type = 'index' AND tbl_name = 'dyn_{set}'",
        _ => $"SELECT indexname::text AS \"Value\" FROM pg_indexes WHERE schemaname = 'dyn' AND tablename = '{set}'",
    });

    /// <summary>The foreign keys of the table: their names, on SQLite (it has none) their columns.</summary>
    private Task<List<string>> ForeignKeysAsync(string set) => NamesAsync(Sqlite
        ? $"SELECT \"from\" AS \"Value\" FROM pragma_foreign_key_list('dyn_{set}')"
        : $"SELECT constraint_name AS \"Value\" FROM information_schema.table_constraints WHERE table_schema = 'dyn' AND table_name = '{set}' AND constraint_type = 'FOREIGN KEY'");

    private static string Kind(MigrationOperation operation) => operation switch
    {
        EnsureSchemaOperation schema => $"schema {schema.Name}",
        CreateTableOperation table => $"table {table.Name}",
        AddColumnOperation column => $"column {column.Name}",
        CreateIndexOperation index => $"index {string.Join(',', index.Columns)}{(index.IsUnique ? " unique" : "")}",
        DropIndexOperation => "drop index",
        AddForeignKeyOperation key => $"key {string.Join(',', key.Columns)}",
        _ => operation.GetType().Name,
    };

    [Fact]
    public async Task Publishing_the_first_version_creates_the_table()
    {
        await app.SetupAsync();
        var next = Build(Publish("Move", "Moves", Definition(Number, Volume)));

        var plan = await PlanAsync(Nothing, next);

        plan.Operations.Select(Kind).ShouldBe(Sqlite ? ["table dyn_Moves", "index OwnerId"] : ["schema dyn", "table Moves", "index OwnerId"]);
        plan.Sql.ShouldNotBeEmpty();
        // a plan runs nothing
        (await ColumnsAsync("Moves")).ShouldBeEmpty();

        (await ApplyAsync(Nothing, next)).Error.ShouldBeNull();

        var columns = await ColumnsAsync("Moves");
        columns.ShouldBe([.. Base, "Number", "Volume"], ignoreOrder: true);
        // nothing is left to do, whatever the caller believes was applied
        (await PlanAsync(next, next)).Operations.ShouldBeEmpty();
        (await PlanAsync(Nothing, next)).Operations.ShouldBeEmpty();
        (await ApplyAsync(Nothing, next)).Error.ShouldBeNull();
    }

    [Fact]
    public async Task A_new_property_adds_one_nullable_column_and_keeps_the_rows()
    {
        await app.SetupAsync();
        var first = Build(Publish("Move", "Moves", Definition(Number, Volume)));
        await CreateAsync(Nothing, first);
        var set = first.Find("Move")!;
        await SaveAsync(first, Acme, Row(set, ("Number", "M-1"), ("Volume", 5m)), Row(set, ("Number", "M-2")), Row(set, ("Number", "M-3")));
        var second = await NextAsync(first, Publish("Move", "Moves", Definition(Number, Volume), Definition(Number, Volume, Note)));

        var plan = await PlanAsync(first, second);

        var added = plan.Operations.ShouldHaveSingleItem().ShouldBeOfType<AddColumnOperation>();
        (added.Name, added.IsNullable).ShouldBe(("Note", true));
        (await ApplyAsync(first, second)).Error.ShouldBeNull();

        var rows = await RowsAsync(second, "Move");
        rows.Select(r => r.GetValue("Number")).Order().ShouldBe(["M-1", "M-2", "M-3"]);
        rows.ShouldAllBe(r => r.GetValue("Note") == null);
        // work that began on the model before goes on: the column is nullable and not in its statements
        await SaveAsync(first, Acme, Row(set, ("Number", "M-4")));
        await SaveAsync(second, Acme, Row(second.Find("Move")!, ("Number", "M-5"), ("Note", "new")));
        (await RowsAsync(second, "Move")).Count.ShouldBe(5);
    }

    [Fact]
    public async Task A_removed_property_plans_nothing()
    {
        await app.SetupAsync();
        var first = Build(Publish("Move", "Moves", Definition(Number, Volume, Note with { Indexed = true })));
        await CreateAsync(Nothing, first);
        var second = await NextAsync(first, Publish("Move", "Moves", Definition(Number, Volume, Note with { Indexed = true }), Definition(Number, Note with { Indexed = true })));

        (await PlanAsync(first, second)).Operations.Count.ShouldBe(0);
        (await ColumnsAsync("Moves")).ShouldContain("Volume");
    }

    [Fact]
    public async Task A_unique_property_gets_a_filtered_unique_index_per_tenant()
    {
        await app.SetupAsync();
        var snapshot = Build(Publish("Move", "Moves", Definition(Number with { Unique = true }, Volume)));
        (await PlanAsync(Nothing, snapshot)).Operations.Select(Kind).ShouldContain("index TenantId,Number unique");
        await CreateAsync(Nothing, snapshot);
        var set = snapshot.Find("Move")!;
        var first = Row(set, ("Number", "M-1"));
        await SaveAsync(snapshot, Acme, first, Row(set), Row(set));
        await SaveAsync(snapshot, Other, Row(set, ("Number", "M-1")));

        await Should.ThrowAsync<DbUpdateException>(() => SaveAsync(snapshot, Acme, Row(set, ("Number", "M-1"))));

        await WithAsync(snapshot, Acme, context =>
        {
            context.Remove(context.Find(set.ClrType, first.Id)!);
            return context.SaveChangesAsync();
        });
        await SaveAsync(snapshot, Acme, Row(set, ("Number", "M-1")));
        (await RowsAsync(snapshot, "Move")).Count.ShouldBe(5);
    }

    [Fact]
    public async Task Switching_unique_or_indexed_off_drops_that_index_and_nothing_else()
    {
        await app.SetupAsync();
        var one = Definition(Number with { Unique = true }, Note with { Indexed = true });
        var first = Build(Publish("Move", "Moves", one));
        await CreateAsync(Nothing, first);
        var before = await IndexesAsync("Moves");
        before.Count(n => n.StartsWith("UX_", StringComparison.Ordinal)).ShouldBe(1);
        before.Count(n => n.StartsWith("IX_", StringComparison.Ordinal)).ShouldBe(2);
        // unique becomes indexed, indexed becomes nothing
        var second = await NextAsync(first, Publish("Move", "Moves", one, Definition(Number with { Indexed = true }, Note)));

        var plan = await PlanAsync(first, second);

        plan.Operations.Select(Kind).Order().ShouldBe(["drop index", "drop index", "index Number"]);
        // the same for a host that does not know what was applied: the table is asked
        (await PlanAsync(Nothing, second)).Operations.Select(Kind).Order().ShouldBe(["drop index", "drop index", "index Number"]);
        (await ApplyAsync(first, second)).Error.ShouldBeNull();

        var after = await IndexesAsync("Moves");
        after.ShouldNotContain(n => n.StartsWith("UX_", StringComparison.Ordinal));
        after.Count(n => n.StartsWith("IX_", StringComparison.Ordinal)).ShouldBe(2);
        after.Count.ShouldBe(before.Count - 1);
        var set = second.Find("Move")!;
        await SaveAsync(second, Acme, Row(set, ("Number", "M-1")), Row(set, ("Number", "M-1")));
        (await PlanAsync(second, second)).Operations.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_target_that_left_the_snapshot_plans_nothing_and_keeps_its_keys()
    {
        await app.SetupAsync();
        var customer = Publish("Customer", "Customers", Definition(Number));
        var move = Publish("Move", "Moves", Definition(Number, Reference(10, "Customer", "Customer"), Reference(11, "Parent", "Customer", belongsTo: true)));
        var both = Build(customer, move);
        await CreateAsync(Nothing, both);
        var (keys, indexes) = (await ForeignKeysAsync("Moves"), await IndexesAsync("Moves"));
        keys.Count.ShouldBe(2);

        // the target is archived, or cannot be read on this host
        var alone = await NextAsync(both, move);
        alone.Find("Customer").ShouldBeNull();
        (await PlanAsync(both, alone)).Operations.ShouldBeEmpty();
        (await PlanAsync(Nothing, alone)).Operations.ShouldBeEmpty();
        (await ApplyAsync(both, alone)).Error.ShouldBeNull();

        (await ForeignKeysAsync("Moves")).ShouldBe(keys, ignoreOrder: true);
        (await IndexesAsync("Moves")).ShouldBe(indexes, ignoreOrder: true);
        (await ColumnsAsync("Customers")).ShouldContain("Number");
        // the table still refuses a key to nothing
        var stray = Row(alone.Find("Move")!, ("Number", "M-1"), ("Customer", Guid.NewGuid()));
        await Should.ThrowAsync<DbUpdateException>(() => SaveAsync(alone, Acme, stray));

        // and it comes back
        var back = await NextAsync(alone, customer, move);
        (await PlanAsync(alone, back)).Operations.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_drop_is_refused_outside_the_removal_action()
    {
        await app.SetupAsync();
        var first = Build(Publish("Move", "Moves", Definition(Number, Volume)));
        await CreateAsync(Nothing, first);
        // not the next version of the schema (that keeps every column) but a table without the column
        var without = await NextAsync(first, Publish("Move", "Moves", Definition(Number)));

        var refused = await Should.ThrowAsync<InvalidOperationException>(() => PlanAsync(first, without));

        refused.Message.ShouldContain("not an additive change");
        refused.Message.ShouldContain("DropColumn");
        refused.Message.ShouldContain("Volume");
        await Should.ThrowAsync<InvalidOperationException>(() => ApplyAsync(first, without));
        (await ColumnsAsync("Moves")).ShouldContain("Volume");
    }

    [Fact]
    public async Task Remove_columns_drops_exactly_the_named_columns()
    {
        await app.SetupAsync();
        var customer = Publish("Customer", "Customers", Definition(Number));
        var published = Publish("Move", "Moves",
            Definition(Number, Volume with { Indexed = true }, Price, Note, Reference(10, "Customer", "Customer")),
            Definition(Number));
        var snapshot = Build(customer, published);
        // version 1 is gone (every record was raised): nothing but the table knows its columns any more
        await CreateAsync(Nothing, snapshot, async db =>
        {
            await Store(customer)(db);
            await Store(published, v => v.Number == 2)(db);
        });
        var set = snapshot.Find("Move")!;
        await SaveAsync(snapshot, Acme, Row(set, ("Number", "M-1")));
        Guid Id(string name) => set.Columns.Single(c => c.Name == name).Id;
        var generation = (await StoredAsync("Move")).Generation;

        // a column a version uses is never removed, and then none of the call is
        var inUse = await DdlAsync(ddl => ddl.RemoveColumnsAsync("Move", [Id("Volume"), Id("Number")], _ => Task.CompletedTask, Ct));
        inUse.Error!.Code.ShouldBe(DynamicDdl.ColumnInUse);
        (await DdlAsync(ddl => ddl.RemoveColumnsAsync("Move", [Guid.NewGuid()], _ => Task.CompletedTask, Ct))).Error!.Code.ShouldBe(DynamicDdl.ColumnInUse);
        (await ColumnsAsync("Moves")).ShouldContain("Volume");

        var removed = await DdlAsync(ddl => ddl.RemoveColumnsAsync("Move", [Id("Volume"), Id("Price")], async db => (await db.Set<DynamicEntityState>().SingleAsync()).Generation++, Ct));

        removed.Error.ShouldBeNull();
        var columns = await ColumnsAsync("Moves");
        columns.ShouldNotContain("Volume");
        columns.ShouldNotContain("Price");
        columns.ShouldNotContain("PriceCurrency");
        columns.ShouldContain("Note");
        columns.ShouldContain("CustomerId");
        columns.ShouldContain("Number");
        var stored = await StoredAsync("Move");
        DynamicDefinitionJson.ParseColumns(stored.Columns!).Select(c => c.Name).ShouldBe(["Number", "Note", "Customer"]);
        stored.Generation.ShouldBe(generation + 1);

        // a column with a key to another schema: the key and its index go with it (SQLite cannot, and says so)
        var reference = await DdlAsync(ddl => ddl.RemoveColumnsAsync("Move", [Id("Customer")], _ => Task.CompletedTask, Ct));
        if (Sqlite)
        {
            reference.Error!.Code.ShouldBe(DynamicDdl.Failed);
            reference.Error.Message.ShouldMatch(@"^DropColumn dyn_Moves\.CustomerId failed and nothing was changed \(reference [0-9a-f]{8}\)\.$");
            (await ColumnsAsync("Moves")).ShouldContain("CustomerId");
            DynamicDefinitionJson.ParseColumns((await StoredAsync("Move")).Columns!).Select(c => c.Name).ShouldBe(["Number", "Note", "Customer"]);
        }
        else
        {
            reference.Error.ShouldBeNull();
            (await ColumnsAsync("Moves")).ShouldNotContain("CustomerId");
            (await ForeignKeysAsync("Moves")).ShouldBeEmpty();
        }

        // the table of the model without them is the table there is
        var rest = await app.WithDbAsync(async db => (await db.Set<DynamicSchema>().AsNoTracking().SingleAsync(s => s.Key == "Move"), await db.Set<DynamicSchemaVersion>().AsNoTracking().ToListAsync()));
        var after = await NextAsync(snapshot, customer, (rest.Item1, [.. rest.Item2.Where(v => v.SchemaId == rest.Item1.Id)]));
        (await PlanAsync(Nothing, after)).Operations.ShouldBeEmpty();
        (await RowsAsync(after, "Move")).ShouldHaveSingleItem().GetValue("Number").ShouldBe("M-1");
    }

    [Fact]
    public async Task A_failed_ddl_step_leaves_columns_generation_and_table_unchanged()
    {
        await app.SetupAsync();
        var one = Publish("Move", "Moves", Definition(Number, Volume));
        var first = Build(one);
        await CreateAsync(Nothing, first, Store(one));
        var before = await StoredAsync("Move");
        before.Generation.ShouldBe(1);
        var two = Publish("Move", "Moves", Definition(Number, Volume), Definition(Number, Volume, Note));
        var second = await NextAsync(first, two);

        // the statements ran, the rows of the publish are written, then it fails
        await Should.ThrowAsync<TimeoutException>(() => ApplyAsync(first, second, "Move", async db =>
        {
            await Store(two)(db);
            throw new TimeoutException("the publish stops here");
        }));

        (await ColumnsAsync("Moves")).ShouldNotContain("Note");
        (await StoredAsync("Move")).ShouldBe(before);
        (await app.WithDbAsync(db => db.Set<DynamicSchemaVersion>().CountAsync())).ShouldBe(1);

        // the same when the rows cannot be saved
        await Should.ThrowAsync<Exception>(() => ApplyAsync(first, second, "Move", db =>
        {
            db.Add(new DynamicSchema { Key = "Move", EntitySet = "Others" });
            return Task.CompletedTask;
        }));
        (await ColumnsAsync("Moves")).ShouldNotContain("Note");
        (await StoredAsync("Move")).ShouldBe(before);

        // a publish right after succeeds
        (await ApplyAsync(first, second, "Move", Store(two))).Error.ShouldBeNull();
        (await ColumnsAsync("Moves")).ShouldContain("Note");
        var after = await StoredAsync("Move");
        after.Generation.ShouldBe(2);
        after.Columns.ShouldBe(two.Schema.Columns);
    }

    [Fact]
    public async Task A_unique_index_over_values_that_repeat_fails_clearly_and_works_once_they_differ()
    {
        await app.SetupAsync();
        var one = Publish("Move", "Moves", Definition(Number, Volume));
        var first = Build(one);
        await CreateAsync(Nothing, first, Store(one));
        var set = first.Find("Move")!;
        var twice = Row(set, ("Number", "M-1"));
        await SaveAsync(first, Acme, Row(set, ("Number", "M-1")), twice);
        var two = Publish("Move", "Moves", Definition(Number, Volume), Definition(Number with { Unique = true }, Volume, Note));
        var second = await NextAsync(first, two);
        var before = await StoredAsync("Move");

        var failed = await ApplyAsync(first, second, "Move", Store(two));

        failed.Error!.Code.ShouldBe(DynamicDdl.Duplicates);
        failed.Error.Message.ShouldContain("Number");
        failed.Error.Message.ShouldContain("Moves");
        // nothing of the publish is there, not even the column that was added before the index failed
        (await ColumnsAsync("Moves")).ShouldNotContain("Note");
        (await IndexesAsync("Moves")).ShouldNotContain(n => n.StartsWith("UX_", StringComparison.Ordinal));
        (await StoredAsync("Move")).ShouldBe(before);

        await WithAsync(first, Acme, async context =>
        {
            ((DynamicRecord)(await context.FindAsync(set.ClrType, twice.Id))!).SetValue("Number", "M-2");
            return await context.SaveChangesAsync();
        });

        (await ApplyAsync(first, second, "Move", Store(two))).Error.ShouldBeNull();
        (await ColumnsAsync("Moves")).ShouldContain("Note");
        (await IndexesAsync("Moves")).ShouldContain(n => n.StartsWith("UX_", StringComparison.Ordinal));
        (await StoredAsync("Move")).Generation.ShouldBe(before.Generation + 1);
    }

    [Fact]
    public async Task A_publish_that_stopped_between_the_statements_and_its_rows_is_healed_by_the_next()
    {
        await app.SetupAsync();
        var one = Publish("Move", "Moves", Definition(Number, Volume));
        var first = Build(one);
        await CreateAsync(Nothing, first, Store(one));
        var two = Publish("Move", "Moves", Definition(Number, Volume), Definition(Number with { Unique = true }, Volume, Note, Price));
        var second = await NextAsync(first, two);

        // the statements are in the database, the rows of the publish are not
        var plan = await PlanAsync(first, second);
        plan.Operations.Count.ShouldBe(4);
        await app.WithDbAsync(async db =>
        {
            foreach (var sql in plan.Sql)
            {
                await db.Database.ExecuteSqlRawAsync(sql.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal));
            }

            return 0;
        });
        (await ColumnsAsync("Moves")).ShouldContain("Note");
        (await StoredAsync("Move")).Columns.ShouldBe(one.Schema.Columns);

        // the same publish again: other ids, the same names
        var again = Publish("Move", "Moves", Definition(Number, Volume), Definition(Number with { Unique = true }, Volume, Note, Price));
        var healed = await NextAsync(first, again);
        (await PlanAsync(first, healed)).Operations.ShouldBeEmpty();
        (await ApplyAsync(first, healed, "Move", Store(again))).Error.ShouldBeNull();

        (await StoredAsync("Move")).ShouldBe((again.Schema.Columns, 2L));
        var set = healed.Find("Move")!;
        await SaveAsync(healed, Acme, Row(set, ("Number", "M-1"), ("Note", "n"), ("Price", 2.5m), ("PriceCurrency", "EUR")));
        (await RowsAsync(healed, "Move")).ShouldHaveSingleItem().GetValue("Price").ShouldBe(2.5m);
    }

    [Fact]
    public async Task A_schema_the_candidate_could_not_be_built_with_is_not_published()
    {
        await app.SetupAsync();
        var broken = Publish("Move", "Moves", Definition(Number, Volume));
        broken.Schema.Columns = "null";
        var other = Publish("Customer", "Customers", Definition(Number));
        var candidate = Build(broken, other);
        candidate.Failures.ShouldHaveSingleItem().Key.ShouldBe("Move");
        var wrote = false;
        Task Write(CoworkeeDbContext db)
        {
            wrote = true;
            return Task.CompletedTask;
        }

        var refused = await ApplyAsync(Nothing, candidate, "Move", Write);

        refused.Error!.Code.ShouldBe(DynamicDefinitionRules.DefinitionInvalid);
        wrote.ShouldBeFalse();
        (await ColumnsAsync("Customers")).ShouldBeEmpty();
        // a schema the candidate does not have at all
        (await ApplyAsync(Nothing, candidate, "Nothing", Write)).Error!.Code.ShouldBe(DynamicDefinitionRules.DefinitionInvalid);
        wrote.ShouldBeFalse();

        // the others are published as ever
        (await ApplyAsync(Nothing, candidate, "Customer", Write)).Error.ShouldBeNull();
        wrote.ShouldBeTrue();
        (await ColumnsAsync("Customers")).ShouldContain("Number");
    }

    [Fact]
    public async Task Two_publishes_at_once_both_end_well_and_the_second_finds_nothing_left()
    {
        await app.SetupAsync();
        var one = Publish("Move", "Moves", Definition(Number with { Unique = true }, Volume));
        var next = Build(one);
        // both planned before either ran, as two hosts would
        DynamicDdlPlan[] plans = [await PlanAsync(Nothing, next), await PlanAsync(Nothing, next)];
        plans.ShouldAllBe(p => p.Operations.Count > 0);

        var results = await Task.WhenAll(plans.Select(plan => Task.Run(() => DdlAsync(ddl => ddl.ApplyAsync(plan, "Move", _ => Task.CompletedTask, Ct)))));

        // neither raised the generation: the second found the table and had nothing left to run
        results.ShouldAllBe(r => r.IsSuccess);
        (await ColumnsAsync("Moves")).ShouldContain("Number");
        (await PlanAsync(Nothing, next)).Operations.ShouldBeEmpty();

        // as a publish does it, with its rows: the one that comes second is behind and is told so
        var two = Publish("Move", "Moves", Definition(Number with { Unique = true }, Volume), Definition(Number with { Unique = true }, Volume, Note));
        var second = await NextAsync(next, two);
        plans = [await PlanAsync(next, second), await PlanAsync(next, second)];
        results = await Task.WhenAll(plans.Select(plan => Task.Run(() => DdlAsync(ddl => ddl.ApplyAsync(plan, "Move", Store(two), Ct)))));
        results.Count(r => r.IsSuccess).ShouldBe(1);
        results.Single(r => !r.IsSuccess).Error!.Code.ShouldBe(DynamicDdl.Stale);
        (await StoredAsync("Move")).Generation.ShouldBe(1);
    }

    [Fact]
    public async Task A_publish_gives_up_when_another_holds_the_lock()
    {
        await app.SetupAsync();
        var next = Build(Publish("Move", "Moves", Definition(Number, Volume)));
        var wrote = false;
        await using (await app.App.Services.GetRequiredService<IDistributedLock>().AcquireAsync(DynamicDdl.LockName, TimeSpan.FromSeconds(5), Ct))
        {
            var busy = await ApplyAsync(Nothing, next, "Move", _ => Task.FromResult(wrote = true), ddl => ddl.LockTimeout = TimeSpan.FromMilliseconds(300));

            busy.Error!.Code.ShouldBe(DynamicDdl.Busy);
        }

        wrote.ShouldBeFalse();
        (await ColumnsAsync("Moves")).ShouldBeEmpty();
        (await ApplyAsync(Nothing, next, "Move")).Error.ShouldBeNull();
    }

    [Fact]
    public async Task A_statement_that_waits_for_a_table_in_use_gives_up_and_the_publish_runs_again()
    {
        Assert.SkipWhen(Sqlite, "SQLite has one writer and no table locks to wait for.");
        await app.SetupAsync();
        var first = Build(Publish("Move", "Moves", Definition(Number, Volume)));
        await CreateAsync(Nothing, first);
        var second = await NextAsync(first, Publish("Move", "Moves", Definition(Number, Volume), Definition(Number, Volume, Note)));

        Result failed;
        using (CurrentUserScope.Begin(new ImpersonatedUser(null, null)))
        {
            await using var scope = app.App.Services.CreateAsyncScope();
            var holder = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
            await using var transaction = await holder.Database.BeginTransactionAsync(Ct);
            await holder.Database.ExecuteSqlRawAsync(
                app.Provider == DatabaseProviders.SqlServer ? "SELECT TOP 1 1 FROM dyn.Moves WITH (TABLOCKX, HOLDLOCK)" : "LOCK TABLE dyn.\"Moves\" IN ACCESS EXCLUSIVE MODE", Ct);

            failed = await ApplyAsync(first, second, "Move", setup: ddl => ddl.StatementLockTimeout = TimeSpan.FromSeconds(1));

            await transaction.RollbackAsync(Ct);
        }

        failed.Error!.Code.ShouldBe(DynamicDdl.Failed);
        // the operation and where the log has the rest: what the database said may name values of anyone's records
        failed.Error.Message.ShouldMatch(@"^AddColumn Moves\.Note failed and nothing was changed \(reference [0-9a-f]{8}\)\.$");
        (await ColumnsAsync("Moves")).ShouldNotContain("Note");
        (await ApplyAsync(first, second, "Move")).Error.ShouldBeNull();
        (await ColumnsAsync("Moves")).ShouldContain("Note");
    }

    [Fact]
    public async Task Names_of_the_greatest_length_are_tables_columns_keys_and_indexes()
    {
        await app.SetupAsync();
        var (longSet, longName) = (new string('S', 60), new string('N', 60));
        var customer = Publish("Customer", "C" + longSet[1..], Definition(Number));
        var text = Property(40, longName, DynamicPropertyType.Text) with { Unique = true };
        var one = Definition(
            text, Property(41, "M" + longName[1..], DynamicPropertyType.Money), Reference(42, "R" + longName[1..], "Customer") with { Indexed = true },
            Reference(43, "B" + longName[1..], "Customer", belongsTo: true), Reference(44, "Self" + longName[4..], "Long"));
        var first = Build(customer, Publish("Long", longSet, one));

        (await ApplyAsync(Nothing, first)).Error.ShouldBeNull();

        // the next version gives every property another type: columns of the longest names there are (name, _2, Currency or Id)
        var two = Definition(
            text with { Type = DynamicPropertyType.Money, Unique = false }, Property(41, "M" + longName[1..], DynamicPropertyType.Text) with { Unique = true },
            Property(42, "R" + longName[1..], DynamicPropertyType.Integer) with { Indexed = true }, Reference(43, "B" + longName[1..], "Customer", belongsTo: true),
            Reference(44, "Self" + longName[4..], "Customer"));
        var second = await NextAsync(first, customer, Publish("Long", longSet, one, two));
        second.Failures.ShouldBeEmpty();
        (await ApplyAsync(first, second)).Error.ShouldBeNull();

        var columns = await ColumnsAsync(longSet);
        columns.Max(c => c.Length).ShouldBeGreaterThanOrEqualTo(60);
        columns.Count.ShouldBe(Base.Length + 5 + 5);
        (await ForeignKeysAsync(longSet)).Count.ShouldBe(Sqlite ? 3 : 4);
        var owner = Row(second.Find("Customer")!, ("Number", "C-1"));
        var record = Row(second.Find("Long")!, (longName, 1.5m), (longName + "Currency", "EUR"), ("M" + longName[1..], "text"), ("R" + longName[1..], 7L), ("B" + longName[1..], owner.Id), ("Self" + longName[4..], owner.Id));
        await SaveAsync(second, Acme, owner, record);
        (await RowsAsync(second, "Long")).ShouldHaveSingleItem().GetValue(longName).ShouldBe(1.5m);
        (await PlanAsync(Nothing, second)).Operations.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_conversion_preview_counts_values_that_do_not_convert()
    {
        await app.SetupAsync();
        var text = Property(2, "Volume", DynamicPropertyType.Text);
        var first = Build(Publish("Move", "Moves", Definition(Number, text)));
        await CreateAsync(Nothing, first);
        var old = first.Find("Move")!;
        var (five, wrong, empty) = (Row(old, ("Volume", "5")), Row(old, ("Volume", "abc")), Row(old, ("Number", "M-4")));
        var deleted = Row(old, ("Volume", "7.5"));
        await SaveAsync(first, Acme, five, wrong, empty);
        // every row of the table: another tenant's, and one that was deleted
        await WithAsync(first, Other, async context =>
        {
            context.Add(deleted);
            await context.SaveChangesAsync();
            context.Remove(deleted);
            return await context.SaveChangesAsync();
        });

        // before the publish: the new column is not there yet
        var preview = await DdlAsync(ddl => ddl.PreviewConversionAsync(first, "Move", old.Columns.Single(c => c.Name == "Volume").Id, DynamicPropertyType.Number, Ct), Acme);

        (preview.Total, preview.Convertible).ShouldBe((3, 2));
        preview.Samples.ShouldBe([new DynamicUnconvertible(wrong.Id, "abc")]);

        var second = await NextAsync(first, Publish("Move", "Moves", Definition(Number, text), Definition(Number, Volume)));
        await CreateAsync(first, second);
        var set = second.Find("Move")!;
        var (from, to) = (set.Columns.Single(c => c.Name == "Volume"), set.Columns.Single(c => c.Name == "Volume_2"));
        // someone was faster: a value that is in the new column already stays
        var taken = Row(set, ("Volume", 99m));
        set.ClrType.GetProperty(set.Members[from.Id])!.SetValue(taken, "8");
        await SaveAsync(second, Acme, taken);

        var converted = await DdlAsync(ddl =>
        {
            ddl.BatchSize = 2;
            return ddl.ConvertAsync(second, "Move", new DynamicConversion(Volume.Id, from.Id, to.Id), Ct);
        });

        converted.ShouldBe(new DynamicConversionResult(2, 1));
        var rows = (await RowsAsync(second, "Move")).ToDictionary(r => r.Id);
        rows.Count.ShouldBe(5);
        new[] { five, deleted, wrong, empty, taken }.Select(r => rows[r.Id].GetValue("Volume")).ShouldBe([5m, 7.5m, null, null, 99m]);
        new[] { five, deleted, wrong, empty, taken }.Select(r => Column(set, rows[r.Id], from)).ShouldBe(["5", "7.5", "abc", null, "8"]);

        // again: nothing is left that converts
        (await DdlAsync(ddl => ddl.ConvertAsync(second, "Move", new DynamicConversion(Volume.Id, from.Id, to.Id), Ct))).ShouldBe(new DynamicConversionResult(0, 1));
    }

    [Fact]
    public async Task Values_convert_as_a_record_takes_them_and_a_text_only_when_it_fits()
    {
        await app.SetupAsync();
        var first = Build(Publish("Move", "Moves", Definition(
            Number, Volume, Property(5, "Long", DynamicPropertyType.LongText), Property(6, "Day", DynamicPropertyType.Date), Property(7, "Count", DynamicPropertyType.Integer))));
        await CreateAsync(Nothing, first);
        var set = first.Find("Move")!;
        var date = new DateOnly(2026, 12, 18);
        await SaveAsync(first, Acme,
            Row(set, ("Volume", 2.5m), ("Long", new string('x', DynamicClrTypes.ChoiceLength + 1)), ("Day", date), ("Count", 3L)),
            Row(set, ("Volume", 4m), ("Long", "short"), ("Count", 5L)));
        Guid Id(string name) => set.Columns.Single(c => c.Name == name).Id;
        Task<DynamicConversionPreview> Preview(string name, DynamicPropertyType to) => DdlAsync(ddl => ddl.PreviewConversionAsync(first, "Move", Id(name), to, Ct), Acme);

        // a number with decimals is no whole number; as a text it is written without the zeros of the column
        var whole = await Preview("Volume", DynamicPropertyType.Integer);
        (whole.Total, whole.Convertible, whole.Samples.Single().Value).ShouldBe((2, 1, "2.5"));
        (await Preview("Volume", DynamicPropertyType.Text)).Convertible.ShouldBe(2);
        // a text longer than the column of the type
        (await Preview("Long", DynamicPropertyType.Choice)).Convertible.ShouldBe(1);
        (await Preview("Long", DynamicPropertyType.LongText)).Convertible.ShouldBe(2);
        var days = await Preview("Day", DynamicPropertyType.DateTime);
        (days.Total, days.Convertible).ShouldBe((1, 1));
        (await Preview("Day", DynamicPropertyType.Text)).Convertible.ShouldBe(1);
        (await Preview("Day", DynamicPropertyType.Number)).Convertible.ShouldBe(0);
        (await Preview("Count", DynamicPropertyType.Number)).Convertible.ShouldBe(2);
        DynamicDdl.TryConvert(date, typeof(string), null, out var written).ShouldBeTrue();
        written.ShouldBe("2026-12-18");
        DynamicDdl.TryConvert(2.50000000m, typeof(string), null, out written).ShouldBeTrue();
        written.ShouldBe("2.5");
    }

    [Fact]
    public async Task A_reference_that_becomes_what_the_record_belongs_to_is_converted_into_the_owner()
    {
        await app.SetupAsync();
        var customer = Publish("Customer", "Customers", Definition(Number));
        var plain = Reference(10, "Parent", "Customer");
        var first = Build(customer, Publish("Move", "Moves", Definition(Number, plain)));
        await CreateAsync(Nothing, first);
        var (c1, c2) = (Row(first.Find("Customer")!, ("Number", "C-1")), Row(first.Find("Customer")!, ("Number", "C-2")));
        var old = first.Find("Move")!;
        var (m1, m2, m3) = (Row(old, ("Parent", c1.Id)), Row(old, ("Parent", c2.Id)), Row(old, ("Number", "M-3")));
        await SaveAsync(first, Acme, c1, c2, m1, m2, m3);

        var second = await NextAsync(first, customer, Publish("Move", "Moves", Definition(Number, plain), Definition(Number, Reference(10, "Parent", "Customer", belongsTo: true))));
        await CreateAsync(first, second);
        var set = second.Find("Move")!;
        var (from, to) = (set.Columns.Single(c => !c.BelongsTo && c.PropertyId == plain.Id), set.Columns.Single(c => c.BelongsTo));
        // one record got its owner meanwhile
        await WithAsync(second, Acme, async context =>
        {
            ((DynamicRecord)(await context.FindAsync(set.ClrType, m2.Id))!).OwnerId = c1.Id;
            return await context.SaveChangesAsync();
        });

        var converted = await DdlAsync(ddl => ddl.ConvertAsync(second, "Move", new DynamicConversion(plain.Id, from.Id, to.Id), Ct));

        converted.ShouldBe(new DynamicConversionResult(1, 0));
        var rows = (await RowsAsync(second, "Move")).ToDictionary(r => r.Id);
        new[] { m1, m2, m3 }.Select(r => rows[r.Id].OwnerId).ShouldBe([c1.Id, c1.Id, null]);
        new[] { m1, m2, m3 }.Select(r => Column(set, rows[r.Id], from)).ShouldBe([c1.Id, c2.Id, null]);

        // and back: the owner is read from OwnerId
        var back = await DdlAsync(ddl => ddl.PreviewConversionAsync(second, "Move", to.Id, DynamicPropertyType.Reference, Ct));
        (back.Total, back.Convertible).ShouldBe((2, 2));
    }

    [Fact]
    public async Task A_property_named_like_a_column_of_the_system_gets_its_column()
    {
        await app.SetupAsync();
        // PostgreSQL has these on every table, in lower case; a property of the name is another column
        string[] names = ["Xmin", "Xmax", "Cmin", "Cmax", "Ctid", "Tableoid"];
        var one = Definition(Number);
        var first = Build(Publish("Move", "Moves", one));
        await CreateAsync(Nothing, first);
        // added to a table that is there: each is looked up among the columns the table has
        var second = await NextAsync(first, Publish("Move", "Moves", one, Definition([Number, .. names.Select((name, index) => Property(20 + index, name, DynamicPropertyType.Text))])));

        (await PlanAsync(first, second)).Operations.Select(Kind).ShouldBe(names.Select(name => "column " + name), ignoreOrder: true);
        await CreateAsync(first, second);

        (await ColumnsAsync("Moves")).ShouldBe([.. Base, "Number", .. names], ignoreOrder: true);
        var set = second.Find("Move")!;
        await SaveAsync(second, Acme, Row(set, [("Number", "M-1"), .. names.Select(name => (name, (object?)name.ToUpperInvariant()))]));
        var read = (await RowsAsync(second, "Move")).ShouldHaveSingleItem();
        names.Select(read.GetValue).ShouldBe(names.Select(name => name.ToUpperInvariant()));
        (await PlanAsync(Nothing, second)).Operations.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_candidate_built_before_another_publish_changes_nothing_and_is_told_to_try_again()
    {
        await app.SetupAsync();
        var unique = Publish("Move", "Moves", Definition(Number with { Unique = true }, Volume));
        var first = Build(unique);
        await CreateAsync(Nothing, first, Store(unique));
        // this host builds its candidate for another schema ...
        var customer = Publish("Customer", "Customers", Definition(Number));
        var behind = await NextAsync(first, unique, customer);
        var planned = await PlanAsync(first, behind);
        planned.Operations.ShouldNotBeEmpty();

        // ... and another host publishes meanwhile: unique is off, the index is gone
        var plain = Publish("Move", "Moves", Definition(Number with { Unique = true }, Volume), Definition(Number, Volume));
        await CreateAsync(first, await NextAsync(first, plain), Store(plain));
        (await IndexesAsync("Moves")).ShouldNotContain(n => n.StartsWith("UX_", StringComparison.Ordinal));
        var wrote = false;

        var stale = await DdlAsync(ddl => ddl.ApplyAsync(planned, "Customer", _ => Task.FromResult(wrote = true), Ct));

        stale.Error!.Code.ShouldBe(DynamicDdl.Stale);
        stale.Error.Kind.ShouldBe(ErrorKind.Conflict);
        wrote.ShouldBeFalse();
        // neither its own table nor the index the other host dropped
        (await ColumnsAsync("Customers")).ShouldBeEmpty();
        (await IndexesAsync("Moves")).ShouldNotContain(n => n.StartsWith("UX_", StringComparison.Ordinal));
        // a plan made now says so itself, and what would take a column away on a host that is behind is no exception
        (await PlanAsync(first, behind, stale: true)).Operations.ShouldBeEmpty();
        (await PlanAsync(await NextAsync(first, plain), DynamicTypeBuilder.Build([Publish("Move", "Moves", Definition(Number))], first, 1), stale: true)).Operations.ShouldBeEmpty();

        // built again from what is stored, it goes through
        var again = await NextAsync(first, plain, customer);
        (await ApplyAsync(first, again, "Customer", Store(customer))).Error.ShouldBeNull();
        (await ColumnsAsync("Customers")).ShouldContain("Number");
        (await IndexesAsync("Moves")).ShouldNotContain(n => n.StartsWith("UX_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_schema_this_host_cannot_read_keeps_its_indexes_as_they_are()
    {
        await app.SetupAsync();
        var unique = Publish("Move", "Moves", Definition(Number with { Unique = true }, Note));
        var first = Build(unique);
        await CreateAsync(Nothing, first);
        // a newer host made the number plain and the note indexed
        var changed = Publish("Move", "Moves", Definition(Number with { Unique = true }, Note), Definition(Number, Note with { Indexed = true }));
        await CreateAsync(first, await NextAsync(first, changed));
        var indexes = await IndexesAsync("Moves");
        indexes.ShouldNotContain(n => n.StartsWith("UX_", StringComparison.Ordinal));

        // this host cannot read that version: it has the schema as it was, with the unique number and no index on the note
        changed.Schema.Columns = "null";
        var customer = Publish("Customer", "Customers", Definition(Number));
        var candidate = await NextAsync(first, changed, customer);
        candidate.Failures.ShouldHaveSingleItem().Key.ShouldBe("Move");
        candidate.Find("Move").ShouldBeSameAs(first.Find("Move"));

        var plan = await PlanAsync(first, candidate);

        plan.Operations.Select(Kind).ShouldBe(Sqlite ? ["table dyn_Customers", "index OwnerId"] : ["schema dyn", "table Customers", "index OwnerId"]);
        (await ApplyAsync(first, candidate, "Customer")).Error.ShouldBeNull();
        (await IndexesAsync("Moves")).ShouldBe(indexes, ignoreOrder: true);
    }

    [Fact]
    public async Task A_removed_unique_property_drops_only_its_index()
    {
        await app.SetupAsync();
        var one = Definition(Number with { Unique = true }, Note with { Indexed = true }, Volume);
        var first = Build(Publish("Move", "Moves", one));
        await CreateAsync(Nothing, first);
        var before = await IndexesAsync("Moves");
        // an index follows the current version: the property is gone, its column and its values stay
        var second = await NextAsync(first, Publish("Move", "Moves", one, Definition(Note with { Indexed = true }, Volume)));

        (await PlanAsync(first, second)).Operations.Select(Kind).ShouldBe(["drop index"]);
        await CreateAsync(first, second);

        var after = await IndexesAsync("Moves");
        after.ShouldBe(before.Where(n => !n.StartsWith("UX_", StringComparison.Ordinal)), ignoreOrder: true);
        after.Count.ShouldBe(before.Count - 1);
        (await ColumnsAsync("Moves")).ShouldContain("Number");
    }

    [Fact]
    public void An_operation_outside_the_tables_of_the_records_is_never_run()
    {
        var (schema, table) = Sqlite ? (null, "Users") : ("cw", "Users");
        var has = new HashSet<string>();

        Should.Throw<InvalidOperationException>(() => DynamicDdlOperations.Missing([new AddColumnOperation { Schema = schema, Table = table, Name = "Extra", ClrType = typeof(string) }], Nothing, has, Sqlite))
            .Message.ShouldContain("not on a table of the records");
        Should.Throw<InvalidOperationException>(() => DynamicDdlOperations.Missing([new CreateIndexOperation { Schema = schema, Table = table, Name = "IX_Extra", Columns = ["Email"] }], Nothing, has, Sqlite));
        Should.Throw<InvalidOperationException>(() => DynamicDdlOperations.Refuse([new DropTableOperation { Schema = schema, Name = table }], Nothing, Sqlite))
            .Message.ShouldContain("not on a table of the records");
        Should.Throw<InvalidOperationException>(() => DynamicDdlOperations.Missing([new EnsureSchemaOperation { Name = "cw" }], Nothing, has, Sqlite));
    }

    [Fact]
    public async Task Remove_columns_asks_the_stored_schema_and_says_when_its_columns_cannot_be_read()
    {
        await app.SetupAsync();
        var published = Publish("Move", "Moves", Definition(Number, Volume), Definition(Number));
        var snapshot = Build(published);
        var volume = snapshot.Find("Move")!.Columns.Single(c => c.Name == "Volume").Id;
        // stored first with the number only: what a scope read before another host published the rest
        var early = Publish("Move", "Moves", Definition(Number));
        await CreateAsync(Nothing, snapshot, Store(early));

        Result removed;
        using (CurrentUserScope.Begin(new ImpersonatedUser(null, null)))
        {
            await using var scope = app.App.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
            var read = await db.Set<DynamicSchema>().SingleAsync(s => s.Key == "Move", Ct);
            await app.WithDbAsync(async other =>
            {
                var stored = await other.Set<DynamicSchema>().SingleAsync(s => s.Key == "Move");
                stored.Columns = published.Schema.Columns;
                return await other.SaveChangesAsync();
            });
            read.Columns.ShouldNotBe(published.Schema.Columns);

            removed = await scope.ServiceProvider.GetRequiredService<DynamicDdl>().RemoveColumnsAsync("Move", [volume], _ => Task.CompletedTask, Ct);
        }

        removed.Error.ShouldBeNull();
        (await ColumnsAsync("Moves")).ShouldNotContain("Volume");
        DynamicDefinitionJson.ParseColumns((await StoredAsync("Move")).Columns!).Select(c => c.Name).ShouldBe(["Number"]);

        await app.WithDbAsync(async db =>
        {
            (await db.Set<DynamicSchema>().SingleAsync(s => s.Key == "Move")).Columns = "null";
            return await db.SaveChangesAsync();
        });
        (await DdlAsync(ddl => ddl.RemoveColumnsAsync("Move", [volume], _ => Task.CompletedTask, Ct))).Error!.Code.ShouldBe(DynamicDefinitionRules.DefinitionInvalid);
    }

    [Fact]
    public async Task The_wait_for_a_table_is_over_with_the_publish_on_a_connection_that_stays_open()
    {
        Assert.SkipWhen(Sqlite, "SQLite has no such setting.");
        await app.SetupAsync();
        var next = Build(Publish("Move", "Moves", Definition(Number, Volume)));
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, null));
        await using var scope = app.App.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
        // the caller holds the connection: no pool resets the session between the publish and the next statement
        await db.Database.OpenConnectionAsync(Ct);
        var ddl = scope.ServiceProvider.GetRequiredService<DynamicDdl>();

        (await ddl.ApplyAsync(await ddl.PlanAsync(Nothing, next, Ct), "Move", _ => Task.CompletedTask, Ct)).Error.ShouldBeNull();

        (await db.Database.SqlQueryRaw<string>(app.Provider == DatabaseProviders.SqlServer
            ? "SELECT CAST(@@LOCK_TIMEOUT AS nvarchar(20)) AS Value"
            : "SELECT current_setting('lock_timeout') AS \"Value\"").ToListAsync(Ct)).ShouldBe([app.Provider == DatabaseProviders.SqlServer ? "-1" : "0"]);
    }

    [Fact]
    public async Task A_value_the_table_refuses_counts_as_not_converted_and_the_others_go_on()
    {
        await app.SetupAsync();
        var text = Property(2, "Volume", DynamicPropertyType.Text);
        var first = Build(Publish("Move", "Moves", Definition(Number, text)));
        await CreateAsync(Nothing, first);
        var old = first.Find("Move")!;
        // "5" and "5.0" are one number; the new property is unique
        await SaveAsync(first, Acme, [.. new[] { "5", "5.0", "6", "7", "8", "abc" }.Select(value => Row(old, ("Volume", value)))]);
        var second = await NextAsync(first, Publish("Move", "Moves", Definition(Number, text), Definition(Number, Volume with { Unique = true })));
        await CreateAsync(first, second);
        var set = second.Find("Move")!;
        var conversion = new DynamicConversion(Volume.Id, set.Columns.Single(c => c.Name == "Volume").Id, set.Columns.Single(c => c.Name == "Volume_2").Id);
        Task<DynamicConversionResult> ConvertAsync() => DdlAsync(ddl =>
        {
            ddl.BatchSize = 2;
            return ddl.ConvertAsync(second, "Move", conversion, Ct);
        });

        (await ConvertAsync()).ShouldBe(new DynamicConversionResult(4, 2));

        (await RowsAsync(second, "Move")).Select(r => r.GetValue("Volume")).OrderBy(v => v).ShouldBe([null, null, 5m, 6m, 7m, 8m]);
        // again: the two are passed once more and nothing else is asked for
        (await ConvertAsync()).ShouldBe(new DynamicConversionResult(0, 2));
    }

    [Fact]
    public async Task Records_added_while_the_values_are_read_are_neither_counted_twice_nor_hide_others()
    {
        await app.SetupAsync();
        var first = Build(Publish("Move", "Moves", Definition(Number, Property(2, "Volume", DynamicPropertyType.Text))));
        await CreateAsync(Nothing, first);
        var set = first.Find("Move")!;
        var rows = Enumerable.Range(0, 4).Select(index => Row(set, ("Volume", "x" + index))).ToArray();
        await SaveAsync(first, Acme, rows);
        // before every record in the order of every database, and behind every one
        var (front, back) = (Row(set, ("Volume", "front")), Row(set, ("Volume", "back")));
        var id = typeof(DynamicRecord).GetProperty(nameof(DynamicRecord.Id))!;
        id.SetValue(front, new Guid("00000000-0000-0000-0000-000000000001"));
        id.SetValue(back, new Guid("ffffffff-ffff-ffff-ffff-ffffffffffff"));
        var batches = 0;

        var preview = await DdlAsync(ddl =>
        {
            ddl.BatchSize = 2;
            // after the first two were read: one comes in front of them and moves every position, one comes at the end
            ddl.AfterBatch = async () =>
            {
                if (batches++ == 0)
                {
                    await SaveAsync(first, Acme, front, back);
                }
            };
            return ddl.PreviewConversionAsync(first, "Move", set.Columns.Single(c => c.Name == "Volume").Id, DynamicPropertyType.Number, Ct);
        }, Acme);

        // the four that were there once each, and the one that came behind them
        preview.Samples.Select(s => s.RecordId).ShouldBe([.. rows.Select(r => r.Id), back.Id], ignoreOrder: true);
        (preview.Total, preview.Convertible).ShouldBe((5, 0));
    }

    [Fact]
    public async Task A_record_loaded_before_its_conversion_is_not_saved_over_it()
    {
        await app.SetupAsync();
        var text = Property(2, "Volume", DynamicPropertyType.Text);
        var first = Build(Publish("Move", "Moves", Definition(Number, text)));
        await CreateAsync(Nothing, first);
        var record = Row(first.Find("Move")!, ("Number", "M-1"), ("Volume", "5"));
        await SaveAsync(first, Acme, record);
        var second = await NextAsync(first, Publish("Move", "Moves", Definition(Number, text), Definition(Number, Volume)));
        await CreateAsync(first, second);
        var set = second.Find("Move")!;
        var conversion = new DynamicConversion(Volume.Id, set.Columns.Single(c => c.Name == "Volume").Id, set.Columns.Single(c => c.Name == "Volume_2").Id);

        await WithAsync(second, Acme, async context =>
        {
            var loaded = (DynamicRecord)(await context.FindAsync(set.ClrType, record.Id))!;
            (await DdlAsync(ddl => ddl.ConvertAsync(second, "Move", conversion, Ct))).ShouldBe(new DynamicConversionResult(1, 0));

            loaded.SetValue("Number", "M-2");
            await Should.ThrowAsync<DbUpdateConcurrencyException>(() => context.SaveChangesAsync());
            return 0;
        });

        var stored = (await RowsAsync(second, "Move")).ShouldHaveSingleItem();
        (stored.GetValue("Number"), stored.GetValue("Volume")).ShouldBe(("M-1", 5m));
    }

    [Fact]
    public async Task A_preview_counts_every_record_and_shows_only_values_of_the_callers_tenant()
    {
        await app.SetupAsync();
        var first = Build(Publish("Move", "Moves", Definition(Number, Property(2, "Volume", DynamicPropertyType.Text))));
        await CreateAsync(Nothing, first);
        var set = first.Find("Move")!;
        var (mine, theirs) = (Row(set, ("Volume", "abc")), Row(set, ("Volume", "secret")));
        await SaveAsync(first, Acme, mine, Row(set, ("Volume", "1")));
        await SaveAsync(first, Other, theirs, Row(set, ("Volume", "2")));
        Task<DynamicConversionPreview> Preview(Guid? tenant) => DdlAsync(ddl =>
        {
            ddl.BatchSize = 3;
            return ddl.PreviewConversionAsync(first, "Move", set.Columns.Single(c => c.Name == "Volume").Id, DynamicPropertyType.Number, Ct);
        }, tenant);

        var preview = await Preview(Acme);

        (preview.Total, preview.Convertible).ShouldBe((4, 2));
        preview.Samples.ShouldBe([new DynamicUnconvertible(mine.Id, "abc")]);
        (await Preview(Other)).Samples.ShouldBe([new DynamicUnconvertible(theirs.Id, "secret")]);
        // someone without a tenant gets the numbers
        var host = await Preview(null);
        (host.Total, host.Convertible, host.Samples.Count).ShouldBe((4, 2, 0));
    }

    [Fact]
    public async Task The_apps_migrations_do_not_see_dyn_tables()
    {
        await app.SetupAsync();
        await CreateAsync(Nothing, Build(Publish("Move", "Moves", Definition(Number, Volume))));

        var operations = await app.WithDbAsync(db => Task.FromResult(
            db.GetService<IMigrationsModelDiffer>().GetDifferences(null, db.GetService<IDesignTimeModel>().Model.GetRelationalModel())));

        operations.OfType<CreateTableOperation>().ShouldContain(t => t.Name == "DynamicSchemas");
        operations.ShouldNotContain(o => o is EnsureSchemaOperation && ((EnsureSchemaOperation)o).Name == DynamicEntitiesDbContext.Schema);
        operations.OfType<CreateTableOperation>().ShouldNotContain(t => t.Schema == DynamicEntitiesDbContext.Schema || t.Name.StartsWith("dyn_", StringComparison.Ordinal));
        (await app.WithDbAsync(db => Task.FromResult(db.Model.GetEntityTypes().Count(t => typeof(DynamicRecord).IsAssignableFrom(t.ClrType))))).ShouldBe(0);
    }
}
