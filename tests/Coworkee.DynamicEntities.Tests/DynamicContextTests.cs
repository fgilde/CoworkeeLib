using Coworkee.Application;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Persistence;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>The context of the records on a real database: its model per snapshot, the tables, and which context a scope gets.</summary>
public sealed class DynamicContextTests(DynamicApp app)
{
    private static readonly Guid Acme = Guid.NewGuid();

    private static readonly Guid Other = Guid.NewGuid();

    private static DynamicPropertyDefinition Number => Property(1, "Number", DynamicPropertyType.Text);

    private static DynamicPropertyDefinition Volume => Property(2, "Volume", DynamicPropertyType.Number);

    private static DynamicPropertyDefinition Price => Property(3, "Price", DynamicPropertyType.Money);

    private DynamicContexts Contexts => app.App.Services.GetRequiredService<DynamicContexts>();

    private static DynamicRecord Move(DynamicSetModel set, string? number, decimal? volume = null)
    {
        var record = set.New();
        record.SetValue("Number", number);
        record.SetValue(set.Definition(set.Schema.CurrentVersion).Properties[1].Name, volume);
        return record;
    }

    /// <summary>Work with a context of <paramref name="snapshot"/> as the system in <paramref name="tenant"/>.</summary>
    private async Task<T> WithAsync<T>(DynamicModelSnapshot snapshot, Guid tenant, Func<DynamicEntitiesDbContext, Task<T>> action)
    {
        using var actor = CurrentUserScope.Begin(new ImpersonatedUser(null, tenant));
        await using var scope = app.App.Services.CreateAsyncScope();
        await using var context = Contexts.Create(scope.ServiceProvider, snapshot);
        return await action(context);
    }

    private Task CreateTablesAsync(DynamicModelSnapshot snapshot) => WithAsync(snapshot, Acme, context =>
    {
        context.GetService<IRelationalDatabaseCreator>().CreateTables();
        return Task.FromResult(0);
    });

    private Task<int> SaveAsync(DynamicModelSnapshot snapshot, Guid tenant, params object[] records) => WithAsync(snapshot, tenant, context =>
    {
        context.AddRange(records);
        return context.SaveChangesAsync();
    });

    private static Task<List<DynamicRecord>> RowsAsync(DynamicEntitiesDbContext context, DynamicSetModel set) =>
        ((IQueryable<DynamicRecord>)typeof(DbContext).GetMethod(nameof(DbContext.Set), Type.EmptyTypes)!.MakeGenericMethod(set.ClrType).Invoke(context, null)!).ToListAsync();

    private Task<int> CountAsync(string sql) => app.WithDbAsync(db => db.Database.SqlQueryRaw<int>($"SELECT COUNT(*) AS \"Value\" FROM {sql}").SingleAsync());

    [Fact]
    public async Task The_model_is_shared_per_generation()
    {
        await app.SetupAsync();
        var published = Publish("Move", "Moves", Definition(Number, Volume));
        var first = Build(published);
        var second = DynamicTypeBuilder.Build([published], first, 2);
        second.Find("Move")!.ClrType.ShouldBeSameAs(first.Find("Move")!.ClrType);

        // the host's schema follower empties the cache when it takes a snapshot (DynamicContexts.Use) and may do so between two reads: a pair
        // read without that in between shares its model
        var models = new List<IModel>();
        for (var attempt = 0; attempt < 5 && (models.Count == 0 || !ReferenceEquals(models[0], models[1])); attempt++)
        {
            models.Clear();
            foreach (var snapshot in new[] { first, first, second })
            {
                models.Add(await WithAsync(snapshot, Acme, context => Task.FromResult(context.Model)));
            }
        }

        models[1].ShouldBeSameAs(models[0]);
        models[2].ShouldNotBeSameAs(models[0]);
        models[0].FindEntityType(first.Find("Move")!.ClrType).ShouldNotBeNull();
        // the tables the save pipeline writes belong to the app's context: mapped, never part of this context's DDL
        var design = await WithAsync(first, Acme, context => Task.FromResult(context.GetService<IDesignTimeModel>().Model));
        design.FindEntityType(typeof(AuditEntry))!.IsTableExcludedFromMigrations().ShouldBeTrue();
        design.FindEntityType(first.Find("Move")!.ClrType)!.IsTableExcludedFromMigrations().ShouldBeFalse();
    }

    [Fact]
    public async Task The_table_is_in_dyn_and_filters_tenant_and_deleted_rows()
    {
        await app.SetupAsync();
        var snapshot = Build(Publish("Move", "Moves", Definition(Number, Volume, Price), Definition(Number, Volume with { Name = "Capacity" }, Price)));
        var set = snapshot.Find("Move")!;
        await CreateTablesAsync(snapshot);

        var gone = Move(set, "M-2", 7);
        var priced = Move(set, "M-1", 5);
        priced.SetValue("Price", 12.5m);
        priced.SetValue("PriceCurrency", "EUR");
        await SaveAsync(snapshot, Acme, priced, gone);
        await SaveAsync(snapshot, Other, Move(set, "M-3", 9));
        await WithAsync(snapshot, Acme, context =>
        {
            context.Remove(context.Find(set.ClrType, gone.Id)!);
            return context.SaveChangesAsync();
        });

        var rows = await WithAsync(snapshot, Acme, context => RowsAsync(context, set));
        rows.Select(r => (r.GetValue("Number"), r.GetValue("Capacity"), r.GetValue("Price"), r.GetValue("PriceCurrency"), r.TenantId))
            .ShouldBe([("M-1", 5m, 12.5m, "EUR", Acme)]);
        (await WithAsync(snapshot, Other, context => RowsAsync(context, set))).Select(r => r.GetValue("Number")).ShouldBe(["M-3"]);

        // all three are in the table; a column keeps the name it got, whatever the property is called now
        var table = app.RecordTable("Moves");
        (await CountAsync(table)).ShouldBe(3);
        (await CountAsync($"{table} WHERE \"IsDeleted\" = {(app.Provider == DatabaseProviders.Postgres ? "TRUE" : "1")}")).ShouldBe(1);
        (await CountAsync($"{table} WHERE \"Volume\" = 5 AND \"PriceCurrency\" = 'EUR' AND \"Number\" = 'M-1'")).ShouldBe(1);
        var entity = await WithAsync(snapshot, Acme, context => Task.FromResult(context.Model.FindEntityType(set.ClrType)!));
        (entity.GetSchema(), entity.GetTableName()).ShouldBe(app.Provider == DatabaseProviders.Sqlite ? (null, "dyn_Moves") : ("dyn", "Moves"));
    }

    [Fact]
    public async Task Every_column_has_one_shape_and_every_name_of_the_table_is_short_and_stays()
    {
        await app.SetupAsync();
        var every = Enum.GetValues<DynamicPropertyType>().Where(t => t is not (DynamicPropertyType.Files or DynamicPropertyType.Reference))
            .Select((type, index) => Property(index + 1, "P" + type, type)).ToArray();
        var longSet = new string('S', 60);
        var longName = new string('N', 60);
        var first = Build(
            Publish("Every", "Everything", Definition(every)),
            Publish("Long", longSet, Definition(
                Property(40, longName, DynamicPropertyType.Text) with { Unique = true }, Reference(41, "R" + longName[1..], "Every"), Reference(42, "Head", "Every", belongsTo: true),
                Property(43, "Indexed", DynamicPropertyType.Text) with { Indexed = true, MaxLength = 30 })));
        // the next version renames everything and asks for another length: no column, key or index changes
        var second = Build(
            Publish("Every", "Everything", Definition(every)),
            Publish("Long", longSet,
                Definition(
                    Property(40, longName, DynamicPropertyType.Text) with { Unique = true }, Reference(41, "R" + longName[1..], "Every"), Reference(42, "Head", "Every", belongsTo: true),
                    Property(43, "Indexed", DynamicPropertyType.Text) with { Indexed = true, MaxLength = 30 }),
                Definition(
                    Property(40, "Amount", DynamicPropertyType.Text) with { Unique = true }, Reference(41, "Other", "Every"), Reference(42, "Parent", "Every", belongsTo: true),
                    Property(43, "Renamed", DynamicPropertyType.Text) with { Indexed = true, MaxLength = 10 })));

        var (before, after) = (await DescribeAsync(first, "Long"), await DescribeAsync(second, "Long"));
        after.ShouldBe(before);
        before.Where(line => line.StartsWith("name ", StringComparison.Ordinal)).ShouldAllBe(line => line.Length <= "name ".Length + 63);
        before.Count(line => line.StartsWith("name ", StringComparison.Ordinal)).ShouldBe(7); // the key, 2 foreign keys, 4 indexes (owner, reference, unique, indexed)

        var types = (await DescribeAsync(first, "Every")).Where(line => line.StartsWith("column P", StringComparison.Ordinal)).ToList();
        // the lengths are those of the rules, whatever they are
        var (text, choice, email, url, phone) = (Length(DynamicPropertyType.Text), Length(DynamicPropertyType.Choice), Length(DynamicPropertyType.Email), Length(DynamicPropertyType.Url), Length(DynamicPropertyType.Phone));
        var currency = DynamicClrTypes.CurrencyLength;
        var number = $"({DynamicClrTypes.Precision},{DynamicClrTypes.Scale})";
        types.ShouldBe(app.Provider switch
        {
            DatabaseProviders.SqlServer =>
            [
                $"column PText nvarchar({text})", "column PLongText nvarchar(max)", $"column PNumber decimal{number}", "column PInteger bigint", $"column PMoney decimal{number}",
                $"column PMoneyCurrency nvarchar({currency})", "column PDate date", "column PDateTime datetimeoffset", "column PBoolean bit", $"column PChoice nvarchar({choice})",
                "column PValueList uniqueidentifier", $"column PEmail nvarchar({email})", $"column PUrl nvarchar({url})", $"column PPhone nvarchar({phone})", "column PTimeSeries nvarchar(max)",
            ],
            DatabaseProviders.Sqlite =>
            [
                "column PText TEXT", "column PLongText TEXT", "column PNumber REAL", "column PInteger INTEGER", "column PMoney REAL", "column PMoneyCurrency TEXT", "column PDate TEXT",
                "column PDateTime INTEGER", "column PBoolean INTEGER", "column PChoice TEXT", "column PValueList TEXT", "column PEmail TEXT", "column PUrl TEXT", "column PPhone TEXT", "column PTimeSeries TEXT",
            ],
            _ =>
            [
                $"column PText character varying({text})", "column PLongText text", $"column PNumber numeric{number}", "column PInteger bigint", $"column PMoney numeric{number}",
                $"column PMoneyCurrency character varying({currency})", "column PDate date", "column PDateTime timestamp with time zone", "column PBoolean boolean",
                $"column PChoice character varying({choice})", "column PValueList uuid", $"column PEmail character varying({email})", $"column PUrl character varying({url})",
                $"column PPhone character varying({phone})", "column PTimeSeries text",
            ],
        }, ignoreOrder: true);

        static int? Length(DynamicPropertyType type) => DynamicClrTypes.Length(type);
    }

    /// <summary>Every column, key and index of a table of the records, as the relational model has it; all columns of the properties are nullable.</summary>
    private Task<List<string>> DescribeAsync(DynamicModelSnapshot snapshot, string key) => WithAsync(snapshot, Acme, context =>
    {
        var entity = context.GetService<IDesignTimeModel>().Model.FindEntityType(snapshot.Find(key)!.ClrType)!;
        entity.GetProperties().Where(p => p.PropertyInfo?.DeclaringType == entity.ClrType).ShouldAllBe(p => p.IsNullable);
        List<string> lines =
        [
            .. entity.GetProperties().Select(p => $"column {p.GetColumnName()} {p.GetColumnType()}"),
            $"name {entity.FindPrimaryKey()!.GetName()}",
            .. entity.GetForeignKeys().Select(k => $"name {k.GetConstraintName()}"),
            .. entity.GetForeignKeys().Select(k => $"key {string.Join(',', k.Properties.Select(p => p.GetColumnName()))} > {k.PrincipalEntityType.GetTableName()} {k.DeleteBehavior}"),
            .. entity.GetIndexes().Select(i => $"name {i.GetDatabaseName()}"),
            .. entity.GetIndexes().Select(i => $"index {string.Join(',', i.Properties.Select(p => p.GetColumnName()))} {i.IsUnique} {i.GetFilter()}"),
        ];
        lines.Sort(StringComparer.Ordinal);
        return Task.FromResult(lines);
    });

    [Fact]
    public async Task A_reference_that_is_removed_keeps_its_key_and_index_in_the_table()
    {
        await app.SetupAsync();
        var customer = Publish("Customer", "Customers", Definition(Number));
        var with = Definition(Number, Reference(10, "Customer", "Customer"), Reference(11, "Payer", "Customer"), Reference(12, "Parent", "Customer", belongsTo: true));
        var first = Build(customer, Publish("Move", "Moves", with));
        var second = Build(customer, Publish("Move", "Moves", with, Definition(Number)));

        var before = await DescribeAsync(first, "Move");
        (await DescribeAsync(second, "Move")).ShouldBe(before);
        before.Where(line => line.StartsWith("key ", StringComparison.Ordinal)).ShouldBe(
            [$"key CustomerId > {Table("Customers")} Restrict", $"key OwnerId > {Table("Customers")} Restrict", $"key PayerId > {Table("Customers")} Restrict"]);
        // only the navigations of the type follow the version
        first.Find("Move")!.ClrType.GetProperty("Customer").ShouldNotBeNull();
        second.Find("Move")!.ClrType.GetProperty("Customer").ShouldBeNull();
        second.Find("Move")!.ClrType.GetProperty("Parent").ShouldBeNull();

        string Table(string set) => app.Provider == DatabaseProviders.Sqlite ? "dyn_" + set : set;
    }

    [Fact]
    public async Task What_a_record_belongs_to_is_the_key_of_the_column_in_use()
    {
        await app.SetupAsync();
        // two "belongs to" columns cannot be published any more; a table from before may have them
        var snapshot = Build(
            Publish("Customer", "Customers", Definition(Number)), Publish("Supplier", "Suppliers", Definition(Number)),
            Publish("Move", "Moves", Definition(Number, Reference(10, "Head", "Customer", belongsTo: true)), Definition(Number, Reference(10, "Head", "Supplier", belongsTo: true))));

        var entity = await WithAsync(snapshot, Acme, context => Task.FromResult(context.GetService<IDesignTimeModel>().Model.FindEntityType(snapshot.Find("Move")!.ClrType)!));

        var key = entity.GetForeignKeys().ShouldHaveSingleItem();
        key.Properties.Select(p => p.Name).ShouldBe([nameof(DynamicRecord.OwnerId)]);
        key.PrincipalEntityType.ClrType.ShouldBe(snapshot.Find("Supplier")!.ClrType);
        key.DependentToPrincipal?.Name.ShouldBe("Head");
    }

    [Fact]
    public async Task A_unique_property_is_unique_per_tenant_among_the_rows_not_deleted()
    {
        await app.SetupAsync();
        var snapshot = Build(Publish("Move", "Moves", Definition(Number with { Unique = true }, Volume)));
        var set = snapshot.Find("Move")!;
        await CreateTablesAsync(snapshot);
        var first = Move(set, "M-1");
        await SaveAsync(snapshot, Acme, first, Move(set, null), Move(set, null));
        await SaveAsync(snapshot, Other, Move(set, "M-1"));

        await Should.ThrowAsync<DbUpdateException>(() => SaveAsync(snapshot, Acme, Move(set, "M-1")));

        await WithAsync(snapshot, Acme, context =>
        {
            context.Remove(context.Find(set.ClrType, first.Id)!);
            return context.SaveChangesAsync();
        });
        await SaveAsync(snapshot, Acme, Move(set, "M-1"));
        (await CountAsync(app.RecordTable("Moves"))).ShouldBe(5);
    }

    [Fact]
    public async Task A_reference_between_schemas_is_a_foreign_key_that_restricts()
    {
        await app.SetupAsync();
        var snapshot = Build(
            Publish("Move", "Moves", Definition(Number, Volume)),
            Publish("Position", "Positions", Definition(Number, Volume, Reference(10, "Move", "Move", belongsTo: true), Reference(11, "Before", "Position"))));
        var (moves, positions) = (snapshot.Find("Move")!, snapshot.Find("Position")!);
        await CreateTablesAsync(snapshot);
        var move = Move(moves, "M-1");
        var position = Move(positions, "P-1");
        position.SetValue("Move", move.Id);
        var next = Move(positions, "P-2");
        next.SetValue("Move", move.Id);
        next.SetValue("Before", position.Id);
        await SaveAsync(snapshot, Acme, move, position, next);

        var stray = Move(positions, "P-3");
        stray.OwnerId = Guid.NewGuid();
        await Should.ThrowAsync<DbUpdateException>(() => SaveAsync(snapshot, Acme, stray));
        var lost = Move(positions, "P-4");
        lost.SetValue("Before", Guid.NewGuid());
        await Should.ThrowAsync<DbUpdateException>(() => SaveAsync(snapshot, Acme, lost));

        // the navigations are the records
        var read = await WithAsync(snapshot, Acme, async context =>
        {
            var row = (DynamicRecord)(await context.FindAsync(positions.ClrType, next.Id))!;
            await context.Entry(row).Reference("Move").LoadAsync();
            await context.Entry(row).Reference("Before").LoadAsync();
            return row;
        });
        ((DynamicRecord)positions.ClrType.GetProperty("Move")!.GetValue(read)!).GetValue("Number").ShouldBe("M-1");
        ((DynamicRecord)positions.ClrType.GetProperty("Before")!.GetValue(read)!).Id.ShouldBe(position.Id);
        (await CountAsync(app.RecordTable("Positions"))).ShouldBe(2);
    }

    [Fact]
    public async Task The_scope_gets_the_context_of_the_snapshot_that_owns_the_type()
    {
        var setup = await app.SetupAsync();
        var first = Build(Publish("Move", "Moves", Definition(Number, Volume)));
        await CreateTablesAsync(first);
        var set = first.Find("Move")!;
        var record = Move(set, "M-1", 5);
        try
        {
            Contexts.Use(first);
            using var actor = CurrentUserScope.Begin(new ImpersonatedUser(setup.AdminUserId, setup.TenantId));
            await using (var scope = app.App.Services.CreateAsyncScope())
            {
                var context = scope.ServiceProvider.DbContextFor(set.ClrType);
                context.ShouldBeOfType<DynamicEntitiesDbContext>().Snapshot.ShouldBeSameAs(first);
                scope.ServiceProvider.DbContextFor(set.ClrType).ShouldBeSameAs(context);
                scope.ServiceProvider.DbContextFor(typeof(DynamicSchema)).ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>());
                context.Database.GetDbConnection().ShouldBeSameAs(scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Database.GetDbConnection());

                // saved by the unit of work with the app's context, through its interceptors
                context.Add(record);
                await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            record.TenantId.ShouldBe(setup.TenantId);
            record.CreatedBy.ShouldBe(setup.AdminUserId);
            (await app.WithDbAsync(db => db.Set<AuditEntry>().IgnoreQueryFilters().CountAsync(a => a.EntityType == "Move" && a.EntityId == record.Id.ToString()))).ShouldBe(1);

            // work that began on a type keeps getting its snapshot after the next one came, new work gets the next
            var second = DynamicTypeBuilder.Build([Publish("Move", "Moves", Definition(Number, Volume), Definition(Number, Volume, Price))], first, 2);
            Contexts.Use(second);
            Contexts.Current.ShouldBeSameAs(second);
            await using (var scope = app.App.Services.CreateAsyncScope())
            {
                scope.ServiceProvider.DbContextFor(set.ClrType).ShouldBeOfType<DynamicEntitiesDbContext>().Snapshot.ShouldBeSameAs(first);
            }

            await using (var scope = app.App.Services.CreateAsyncScope())
            {
                scope.ServiceProvider.DbContextFor(second.Find("Move")!.ClrType).ShouldBeOfType<DynamicEntitiesDbContext>().Snapshot.ShouldBeSameAs(second);
            }
        }
        finally
        {
            Contexts.Use(DynamicModelSnapshot.Empty);
        }

    }

    [Fact]
    public async Task A_scope_works_with_the_types_of_two_snapshots_in_one_unit_of_work()
    {
        var setup = await app.SetupAsync();
        var customers = Publish("Customer", "Customers", Definition(Number));
        var first = Build(Publish("Move", "Moves", Definition(Number, Volume)), customers);
        var second = DynamicTypeBuilder.Build([Publish("Move", "Moves", Definition(Number, Volume), Definition(Number, Volume, Price)), customers], first, 2);
        var (old, now) = (first.Find("Move")!, second.Find("Move")!);
        await CreateTablesAsync(second);
        var (before, after, customer) = (Move(old, "M-1", 1), Move(now, "M-2", 2), second.Find("Customer")!.New());
        try
        {
            Contexts.Use(first);
            Contexts.Use(second);
            using var actor = CurrentUserScope.Begin(new ImpersonatedUser(setup.AdminUserId, setup.TenantId));
            await using (var scope = app.App.Services.CreateAsyncScope())
            {
                // began on the type of before, goes on with the type of now
                var earlier = scope.ServiceProvider.DbContextFor(old.ClrType).ShouldBeOfType<DynamicEntitiesDbContext>();
                var current = scope.ServiceProvider.DbContextFor(now.ClrType).ShouldBeOfType<DynamicEntitiesDbContext>();
                (earlier.Snapshot, current.Snapshot).ShouldBe((first, second));
                scope.ServiceProvider.DbContextFor(old.ClrType).ShouldBeSameAs(earlier);
                // a type both snapshots have stays with the context that was there first
                scope.ServiceProvider.DbContextFor(second.Find("Customer")!.ClrType).ShouldBeSameAs(earlier);
                current.Database.GetDbConnection().ShouldBeSameAs(earlier.Database.GetDbConnection());

                earlier.Add(before);
                current.Add(after);
                earlier.Add(customer);
                await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(TestContext.Current.CancellationToken);

                (await RowsAsync(earlier, old)).Select(r => r.GetValue("Number")).ShouldBe(["M-1", "M-2"], ignoreOrder: true);
                (await RowsAsync(current, now)).Select(r => r.GetValue("Number")).ShouldBe(["M-1", "M-2"], ignoreOrder: true);

                // one transaction for all of them: a failure of the last leaves nothing of the first
                earlier.Add(Move(old, "M-3"));
                current.Add(Move(now, "M-4"));
                current.Add(DuplicateOf(second.Find("Customer")!, customer));
                await Should.ThrowAsync<Exception>(() => scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(TestContext.Current.CancellationToken));
            }

            (await CountAsync(app.RecordTable("Moves"))).ShouldBe(2);
            (await CountAsync(app.RecordTable("Customers"))).ShouldBe(1);

            // a type no snapshot of this host has
            await using var other = app.App.Services.CreateAsyncScope();
            var unknown = Build(Publish("Move", "Moves", Definition(Number)));
            Should.Throw<DynamicSchemaChangedException>(() => other.ServiceProvider.DbContextFor(unknown.Find("Move")!.ClrType));
        }
        finally
        {
            Contexts.Use(DynamicModelSnapshot.Empty);
        }

        static DynamicRecord DuplicateOf(DynamicSetModel set, DynamicRecord record)
        {
            var copy = set.New();
            typeof(Coworkee.Domain.Entity).GetProperty("Id")!.SetValue(copy, record.Id);
            return copy;
        }
    }

    [Fact]
    public async Task An_earlier_snapshot_is_kept_for_three_publishes_and_let_go_after()
    {
        await app.SetupAsync();
        try
        {
            DynamicContexts.Kept.ShouldBe(3);
            var (type, snapshot, model) = await FirstAsync();
            for (var generation = 2; generation <= 1 + DynamicContexts.Kept; generation++)
            {
                Contexts.Use(Next(generation));
            }

            // nobody but the contexts holds it: work on its type still gets its model, whatever the collector does
            Collect();
            Alive(snapshot).ShouldBeTrue();
            (await GenerationOfAsync(type)).ShouldBe(1);

            // one publish more: it and its model go, and the type is answered with "changed"
            Contexts.Use(Next(2 + DynamicContexts.Kept));
            Collect();
            Alive(snapshot).ShouldBeFalse();
            Alive(model).ShouldBeFalse();
            await using var late = app.App.Services.CreateAsyncScope();
            Should.Throw<DynamicSchemaChangedException>(() => late.ServiceProvider.DbContextFor(type));
        }
        finally
        {
            Contexts.Use(DynamicModelSnapshot.Empty);
        }

        static DynamicModelSnapshot Next(int generation) =>
            DynamicTypeBuilder.Build([Publish("Move", "Moves", Definition(Number, Property(100 + generation, "P" + generation, DynamicPropertyType.Text)))], DynamicModelSnapshot.Empty, generation);

        // in a method of its own: the target it reads must not stay in a slot of the test
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static bool Alive<T>(WeakReference<T> reference)
            where T : class => reference.TryGetTarget(out _);

        static void Collect()
        {
            for (var i = 0; i < 3; i++)
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();
            }
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private async Task<long> GenerationOfAsync(Type type)
    {
        await using var scope = app.App.Services.CreateAsyncScope();
        return scope.ServiceProvider.DbContextFor(type).ShouldBeOfType<DynamicEntitiesDbContext>().Snapshot.Generation;
    }

    // in a method of its own: nothing of the first snapshot stays in the state of the test
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private async Task<(Type Type, WeakReference<DynamicModelSnapshot> Snapshot, WeakReference<IModel> Model)> FirstAsync()
    {
        var first = Build(Publish("Move", "Moves", Definition(Number, Volume)));
        Contexts.Use(first);
        var model = await WithAsync(first, Acme, context => Task.FromResult(context.Model));
        return (first.Find("Move")!.ClrType, new(first), new(model));
    }

    [Fact]
    public async Task All_contexts_of_a_host_share_one_service_provider_of_ef()
    {
        await app.SetupAsync();
        // a singleton of EF's internal provider stands for it
        var providers = new HashSet<object>(ReferenceEqualityComparer.Instance);
        for (var generation = 1; generation <= 25; generation++)
        {
            var snapshot = Build(Publish("Move", "Moves", Definition(Number, Property(100 + generation, "P" + generation, DynamicPropertyType.Text))));
            providers.Add(await WithAsync(snapshot, generation % 2 == 0 ? Acme : Other, context =>
            {
                _ = context.Model;
                return Task.FromResult<object>(context.GetService<IModelSource>());
            }));
        }

        // more than twenty would be EF's warning that something makes a provider per context
        providers.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_record_changed_by_someone_else_meanwhile_is_not_overwritten()
    {
        await app.SetupAsync();
        var snapshot = Build(Publish("Move", "Moves", Definition(Number, Volume)));
        var set = snapshot.Find("Move")!;
        await CreateTablesAsync(snapshot);
        var record = Move(set, "M-1", 1);
        await SaveAsync(snapshot, Acme, record);

        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => WithAsync(snapshot, Acme, async mine =>
        {
            var read = (DynamicRecord)(await mine.FindAsync(set.ClrType, record.Id))!;
            await WithAsync(snapshot, Acme, async theirs =>
            {
                ((DynamicRecord)(await theirs.FindAsync(set.ClrType, record.Id))!).SetValue("Volume", 2);
                return await theirs.SaveChangesAsync();
            });
            read.SetValue("Volume", 3);
            return await mine.SaveChangesAsync();
        }));

        (await WithAsync(snapshot, Acme, context => RowsAsync(context, set))).Single().GetValue("Volume").ShouldBe(2m);
    }

    [Fact]
    public async Task A_sensitive_property_is_masked_in_the_audit_trail_and_no_base_member_of_the_interface_is_mapped()
    {
        await app.SetupAsync();
        var snapshot = Build(Publish("Move", "Moves", Definition(Number, Volume, Property(9, "Secret", DynamicPropertyType.Text) with { Sensitive = true })));
        var set = snapshot.Find("Move")!;
        await CreateTablesAsync(snapshot);
        var record = Move(set, "M-1", 1);
        record.SetValue("Secret", "hunter2");
        await SaveAsync(snapshot, Acme, record);

        var changes = await app.WithDbAsync(async db => System.Text.Json.JsonSerializer.Serialize(
            (await db.Set<AuditEntry>().IgnoreQueryFilters().AsNoTracking().SingleAsync(a => a.EntityType == "Move" && a.EntityId == record.Id.ToString())).Changes));
        changes.ShouldContain("Secret");
        changes.ShouldContain("***");
        changes.ShouldContain("M-1");
        changes.ShouldNotContain("hunter2");

        var entity = await WithAsync(snapshot, Acme, context => Task.FromResult(context.Model.FindEntityType(set.ClrType)!));
        entity.FindProperty("Schema").ShouldBeNull();
        entity.FindProperty("Values").ShouldBeNull();
        // the app's own serializer (REST, realtime and webhook payloads) sees the members of the schema only
        var options = app.App.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions;
        using var json = System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(record, record.GetType(), options));
        json.RootElement.EnumerateObject().Select(p => p.Name.ToLowerInvariant()).ShouldNotContain(name => name == "schema" || name == "values");
    }
}
