using System.Data.Common;
using System.Globalization;
using System.Reflection;
using Coworkee.Application;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.DynamicEntities.Persistence;

/// <summary>What brings the tables of the records to a snapshot: the operations in the order they run, and their statements.</summary>
internal sealed record DynamicDdlPlan(IReadOnlyList<MigrationOperation> Operations, IReadOnlyList<string> Sql)
{
    internal DynamicModelSnapshot? Applied { get; init; }

    internal DynamicModelSnapshot? Next { get; init; }

    internal IReadOnlyList<(MigrationOperation Operation, IReadOnlyList<string> Sql)> Steps { get; init; } = [];
}

/// <summary>A value that does not become a value of the new type.</summary>
internal sealed record DynamicUnconvertible(Guid RecordId, string Value);

/// <param name="Total">The records that have a value.</param>
/// <param name="Convertible">How many of them become a value of the new type.</param>
/// <param name="Samples">The first values that do not.</param>
internal sealed record DynamicConversionPreview(int Total, int Convertible, IReadOnlyList<DynamicUnconvertible> Samples);

/// <param name="Converted">The records whose new column was filled.</param>
/// <param name="Unconvertible">The records whose value does not become one of the new type: their new column stays empty.</param>
internal sealed record DynamicConversionResult(int Converted, int Unconvertible);

/// <summary>A row of what the database has (<see cref="DynamicDdlOperations.Key"/>).</summary>
internal sealed class DynamicDdlName
{
    public string Table { get; set; } = "";

    public string Kind { get; set; } = "";

    public string Name { get; set; } = "";
}

/// <summary>
/// Changes the tables of the records (schema <c>dyn</c>) at runtime, with the statements of EF's own migration SQL generator. One change at a time
/// for all hosts (lock <see cref="LockName"/>), in one transaction of the app's context together with what the caller writes: all of it or nothing.
/// What is run is what the database lacks, asked inside the lock, so a publish can always simply be run again.
/// </summary>
internal sealed class DynamicDdl(IServiceProvider services, CoworkeeDbContext db, DynamicContexts contexts, IDistributedLock locks)
{
    public const string LockName = "dynamic-entities:ddl";

    /// <summary>Another change of the tables held the lock too long.</summary>
    public const string Busy = "dynamic.busy";

    /// <summary>A statement failed; nothing was changed.</summary>
    public const string Failed = "dynamic.ddl_failed";

    /// <summary>A property cannot be unique: its values repeat.</summary>
    public const string Duplicates = "dynamic.duplicate_values";

    /// <summary>A column to remove is used by a version, or is none of the schema.</summary>
    public const string ColumnInUse = "dynamic.column_in_use";

    public const string SchemaNotFound = "dynamic.schema_not_found";

    private const int SampleCount = 20;

    private const int SampleLength = 200;

    private static readonly MethodInfo Scan = typeof(DynamicDdl).GetMethod(nameof(ScanAsync), BindingFlags.Instance | BindingFlags.NonPublic)!;

    private static readonly MethodInfo Write = typeof(DynamicDdl).GetMethod(nameof(WriteAsync), BindingFlags.Static | BindingFlags.NonPublic)!;

    /// <summary>How long a change waits for another one of any host.</summary>
    internal TimeSpan LockTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long a statement waits for a table someone works with. Without it a statement would wait as long as a query runs, and on PostgreSQL
    /// every request to the table would queue behind it.
    /// </summary>
    internal TimeSpan StatementLockTimeout { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>How many records a conversion reads at a time.</summary>
    internal int BatchSize { get; set; } = 500;

    private bool Sqlite => db.Database.IsSqlite();

    /// <summary>
    /// What a publish that names <paramref name="key"/> must not go on with: the candidate could not be built with the schema as it is stored (it
    /// has the schema as it was, or not at all), so the version row and the generation would say more than the model.
    /// </summary>
    public static Error? Refused(DynamicModelSnapshot next, string key) =>
        next.Failures.FirstOrDefault(f => f.Key == key)?.Error
        ?? (next.ByKey(key) is null ? new Error(DynamicDefinitionRules.DefinitionInvalid, $"The schema '{key}' is not among the published ones.", ErrorKind.Validation) : null);

    /// <summary>
    /// What the database lacks to hold the records of <paramref name="next"/>; nothing runs. <paramref name="applied"/> (what the caller believes
    /// the tables are) only decides what is refused: the tables themselves are asked for what is there.
    /// </summary>
    /// <exception cref="InvalidOperationException"><paramref name="next"/> takes something away from <paramref name="applied"/>: "... is not an additive change".</exception>
    public async Task<DynamicDdlPlan> PlanAsync(DynamicModelSnapshot applied, DynamicModelSnapshot next, CancellationToken cancellationToken)
    {
        await using var from = contexts.Create(services, applied);
        await using var to = contexts.Create(services, next);
        var differ = to.GetService<IMigrationsModelDiffer>();
        // the design-time model: the runtime model has no annotations of migrations
        var model = to.GetService<IDesignTimeModel>().Model;
        DynamicDdlOperations.Refuse(differ.GetDifferences(from.GetService<IDesignTimeModel>().Model.GetRelationalModel(), model.GetRelationalModel()), next, Sqlite);
        var operations = DynamicDdlOperations.Missing(differ.GetDifferences(null, model.GetRelationalModel()), next, await ExistingAsync(cancellationToken), Sqlite);
        return Plan(operations, model) with { Applied = applied, Next = next };
    }

    /// <summary>
    /// Runs the plan and then <paramref name="alongside"/> (the caller's rows: the schema with its columns, the version, the generation; they are
    /// saved here), under the lock and in one transaction. The plan is made again inside the lock: what another host applied meanwhile, or what a
    /// publish that stopped left behind, is found there and not run twice.
    /// </summary>
    /// <param name="publishing">The key of the schema a publish is about (<see cref="Refused"/>); null when no schema in particular is.</param>
    /// <returns>
    /// <see cref="Busy"/>, <see cref="Duplicates"/>, <see cref="Failed"/> or the failure of the schema being published: nothing was changed and
    /// <paramref name="alongside"/> was not called. What <paramref name="alongside"/> or the save throws is thrown on, after everything was undone.
    /// </returns>
    public async Task<Result> ApplyAsync(DynamicDdlPlan plan, string? publishing, Func<CoworkeeDbContext, Task> alongside, CancellationToken cancellationToken)
    {
        var next = plan.Next ?? throw new ArgumentException($"Only a plan of {nameof(PlanAsync)} is applied.", nameof(plan));
        if (publishing is not null && Refused(next, publishing) is { } refused)
        {
            return refused;
        }

        return await ChangeAsync(async () => await RunAsync(await PlanAsync(plan.Applied ?? DynamicModelSnapshot.Empty, next, cancellationToken), cancellationToken), alongside, cancellationToken);
    }

    /// <summary>
    /// Drops columns no version of the schema uses, with their keys and indexes, and takes them out of the schema's column list: the only way a
    /// column ever goes. Whether they are unused is asked of the stored schema inside the lock. <paramref name="alongside"/> as in <see cref="ApplyAsync"/>.
    /// </summary>
    /// <returns><see cref="ColumnInUse"/> when one of <paramref name="columnIds"/> is used by a version or is no column of the schema: none is removed then.</returns>
    public Task<Result> RemoveColumnsAsync(string schemaKey, IReadOnlyList<Guid> columnIds, Func<CoworkeeDbContext, Task> alongside, CancellationToken cancellationToken) => ChangeAsync(async () =>
    {
        var schema = await db.Set<DynamicSchema>().SingleOrDefaultAsync(s => s.Key == schemaKey, cancellationToken);
        if (schema is null)
        {
            return Error.NotFound(SchemaNotFound, $"There is no schema '{schemaKey}'.");
        }

        var definitions = (await db.Set<DynamicSchemaVersion>().Where(v => v.SchemaId == schema.Id).Select(v => v.Definition).ToListAsync(cancellationToken))
            .Select(DynamicDefinitionJson.Parse).ToList();
        if (definitions.Any(d => d.IsNewer))
        {
            // which columns a version of a newer library uses is not known here
            return DynamicDefinitionRules.Newer;
        }

        var columns = DynamicDefinitionJson.ParseColumns(schema.Columns);
        var remove = DynamicColumnPlan.Unused(columns, definitions).Where(c => columnIds.Contains(c.Id)).ToList();
        if (remove.Count != columnIds.Distinct().Count())
        {
            return Error.Conflict(ColumnInUse, "Only columns no version of the schema uses can be removed.");
        }

        var has = await ExistingAsync(cancellationToken);
        var (table, tableSchema) = DynamicEntitiesDbContext.Table(schema.EntitySet, Sqlite);
        var operations = new List<MigrationOperation>();
        foreach (var names in remove.Select(DynamicNames.Columns))
        {
            // by the names the model gives them: the unique index, the index, and the key of a reference
            operations.AddRange(new[] { "UX", "IX" }.Select(prefix => DynamicEntitiesDbContext.Name(prefix, schema.EntitySet, [.. names]))
                .Where(name => has.Contains(DynamicDdlOperations.Key(DynamicDdlOperations.Index, table, name)))
                .Select(name => new DropIndexOperation { Schema = tableSchema, Table = table, Name = name }));
            var key = DynamicEntitiesDbContext.Name("FK", schema.EntitySet, names[0]);
            if (has.Contains(DynamicDdlOperations.Key(DynamicDdlOperations.ForeignKey, table, key)))
            {
                operations.Add(new DropForeignKeyOperation { Schema = tableSchema, Table = table, Name = key });
            }

            operations.AddRange(names.Where(name => has.Contains(DynamicDdlOperations.Key(DynamicDdlOperations.Column, table, name)))
                .Select(name => new DropColumnOperation { Schema = tableSchema, Table = table, Name = name }));
        }

        var failed = await RunAsync(Plan(operations, null), cancellationToken);
        if (failed is null)
        {
            // the others as they are: what a newer library wrote into a column record stays
            schema.Columns = DynamicDefinitionJson.SerializeColumns([.. columns.Except(remove)]);
        }

        return failed;
    }, alongside, cancellationToken);

    /// <summary>
    /// How many values of a column would become values of another type, before anything is published: the column of the new type need not exist.
    /// Every record of the table is asked, of every tenant and also the deleted ones.
    /// </summary>
    public async Task<DynamicConversionPreview> PreviewConversionAsync(DynamicModelSnapshot snapshot, string schemaKey, Guid fromColumn, DynamicPropertyType to, CancellationToken cancellationToken)
    {
        var set = Set(snapshot, schemaKey);
        var type = DynamicClrTypes.Of(to);
        var (total, convertible, _, samples) = await (Task<(int, int, int, List<DynamicUnconvertible>)>)Scan.MakeGenericMethod(set.ClrType).Invoke(
            this, [snapshot, Member(set, fromColumn), null, Nullable.GetUnderlyingType(type) ?? type, DynamicClrTypes.Length(to), cancellationToken])!;
        return new(total, convertible, samples);
    }

    /// <summary>
    /// Fills the new column of a property from the one it had, record by record in batches of <see cref="BatchSize"/>. A value becomes what a record
    /// would take for it (<see cref="TryConvert"/>); a value that is in the new column already is never overwritten, the old column is never
    /// changed. It can be run again: it goes on where values are missing. The side of "belongs to" is the record's <c>OwnerId</c>.
    /// </summary>
    /// <remarks>
    /// The values are written without the change tracker: no audit entry, no realtime message, <c>ModifiedAt</c> stays. Whoever runs it tells the
    /// clients when it is done.
    /// </remarks>
    public async Task<DynamicConversionResult> ConvertAsync(DynamicModelSnapshot snapshot, string schemaKey, DynamicConversion conversion, CancellationToken cancellationToken)
    {
        var set = Set(snapshot, schemaKey);
        var to = Member(set, conversion.ToColumn);
        var type = set.ClrType.GetProperty(to)!.PropertyType;
        var (total, convertible, written, _) = await (Task<(int, int, int, List<DynamicUnconvertible>)>)Scan.MakeGenericMethod(set.ClrType).Invoke(
            this, [snapshot, Member(set, conversion.FromColumn), to, Nullable.GetUnderlyingType(type) ?? type, set.Columns.Single(c => c.Id == conversion.ToColumn).MaxLength, cancellationToken])!;
        return new(written, total - convertible);
    }

    /// <summary>
    /// A value of one column as a value of another type, or not at all: as <see cref="DynamicRecord.SetValue"/> takes a value (nothing is guessed
    /// and nothing rounded), anything as a text when it fits into <paramref name="length"/>, a date as the start of its day in UTC and a time as its day in UTC.
    /// </summary>
    internal static bool TryConvert(object value, Type type, int? length, out object? converted)
    {
        try
        {
            converted = value switch
            {
                _ when type == typeof(string) => Text(value),
                DateTimeOffset time when type == typeof(DateOnly) => DateOnly.FromDateTime(time.UtcDateTime),
                DateOnly date when type == typeof(DateTimeOffset) => new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero),
                _ => DynamicRecord.Convert(value, type),
            };
            return converted is not string text || length is null || text.Length <= length;
        }
        catch (Exception e) when (e is FormatException or InvalidCastException or OverflowException)
        {
            converted = null;
            return false;
        }
    }

    // as a record would read it back: a number without the zeros of its column, a day and a time in ISO form
    private static string Text(object value) => value switch
    {
        string text => text,
        decimal number => number.ToString("0.#############################", CultureInfo.InvariantCulture),
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTimeOffset time => time.ToString("O", CultureInfo.InvariantCulture),
        bool flag => flag ? "true" : "false",
        IFormattable other => other.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    private static DynamicSetModel Set(DynamicModelSnapshot snapshot, string schemaKey) =>
        snapshot.ByKey(schemaKey) ?? throw new ArgumentException($"The snapshot has no schema '{schemaKey}'.", nameof(schemaKey));

    // the member that holds the value of a column: the key of a reference, the amount of money, OwnerId for "belongs to"
    private static string Member(DynamicSetModel set, Guid columnId)
    {
        var column = set.Columns.FirstOrDefault(c => c.Id == columnId) ?? throw new ArgumentException($"The schema '{set.Schema.Key}' has no column {columnId}.", nameof(columnId));
        return column.BelongsTo ? nameof(DynamicRecord.OwnerId) : set.Members[columnId] + (column.Type == DynamicPropertyType.Reference ? DynamicNames.KeySuffix : "");
    }

    // ponytail: one statement per record, each committed on its own, and the rows that do not convert are skipped by offset; a statement per batch
    // (or a CAST per provider that refuses exactly what TryConvert refuses) when a table of millions has to be converted
    private async Task<(int Total, int Convertible, int Written, List<DynamicUnconvertible> Samples)> ScanAsync<T>(DynamicModelSnapshot snapshot, string from, string? to, Type type, int? length, CancellationToken cancellationToken)
        where T : DynamicRecord
    {
        await using var context = contexts.Create(services, snapshot);
        context.Database.UseTransaction(db.Database.CurrentTransaction?.GetDbTransaction());
        // every row of the table: the column is one for all tenants, and a deleted record may come back
        var rows = context.Set<T>().IgnoreQueryFilters().Where(r => EF.Property<object?>(r, from) != null);
        if (to is not null)
        {
            rows = rows.Where(r => EF.Property<object?>(r, to) == null);
        }

        // typed as the member: a value without the type of its column has no mapping
        var write = to is null ? null : Write.MakeGenericMethod(typeof(T), typeof(T).GetProperty(to)!.PropertyType);
        var (total, convertible, written) = (0, 0, 0);
        var samples = new List<DynamicUnconvertible>();
        while (true)
        {
            // a row that was converted has left the rows asked for; one that does not convert stays in front of the next ones
            var batch = await rows.OrderBy(r => r.Id).Skip(to is null ? total : total - convertible).Take(BatchSize)
                .Select(r => new { r.Id, Value = EF.Property<object?>(r, from) }).ToListAsync(cancellationToken);
            foreach (var row in batch)
            {
                total++;
                if (!TryConvert(row.Value!, type, length, out var value))
                {
                    if (samples.Count < SampleCount)
                    {
                        var text = Text(row.Value!);
                        samples.Add(new(row.Id, text.Length > SampleLength ? text[..SampleLength] : text));
                    }

                    continue;
                }

                convertible++;
                if (write is not null)
                {
                    // the condition again in the statement: a value written since the read stays
                    written += await (Task<int>)write.Invoke(null, [rows, row.Id, to, value, cancellationToken])!;
                }
            }

            if (batch.Count < BatchSize)
            {
                return (total, convertible, written, samples);
            }
        }
    }

    private static Task<int> WriteAsync<T, TValue>(IQueryable<T> rows, Guid id, string to, TValue value, CancellationToken cancellationToken)
        where T : DynamicRecord =>
        rows.Where(r => r.Id == id).ExecuteUpdateAsync(s => s.SetProperty(r => EF.Property<TValue>(r, to), value), cancellationToken);

    private DynamicDdlPlan Plan(IReadOnlyList<MigrationOperation> operations, IModel? model)
    {
        var generator = db.GetService<IMigrationsSqlGenerator>();
        var helper = db.GetService<ISqlGenerationHelper>();
        var steps = operations.Select(operation => (operation, (IReadOnlyList<string>)[.. Statements(operation)])).ToList();
        return new(operations, [.. steps.SelectMany(s => s.Item2)]) { Steps = steps };

        IEnumerable<string> Statements(MigrationOperation operation) => operation is DropColumnOperation drop && Sqlite
            // ponytail: EF builds the table again for this (outside a transaction); SQLite drops a column itself unless a key or an index names it,
            // and then says so. A rebuild when a reference column has to go on SQLite.
            ? [$"ALTER TABLE {helper.DelimitIdentifier(drop.Table)} DROP COLUMN {helper.DelimitIdentifier(drop.Name)}"]
            : generator.Generate([operation], model).Select(command => command.TransactionSuppressed
                ? throw new InvalidOperationException($"{DynamicDdlOperations.Describe(operation)} cannot run in a transaction on this database.")
                : command.CommandText);
    }

    // ponytail: a column that is there is taken as it is, its type is not compared: statements and column list commit together, so a column of a
    // name with another type needs a table changed by hand
    private async Task<HashSet<string>> ExistingAsync(CancellationToken cancellationToken)
    {
        var sql = db.Database.Provider() switch
        {
            DatabaseProviders.SqlServer => """
                SELECT t.name AS [Table], 'T' AS [Kind], t.name AS [Name] FROM sys.tables t WHERE t.schema_id = SCHEMA_ID('dyn')
                UNION ALL SELECT t.name, 'C', c.name FROM sys.columns c JOIN sys.tables t ON t.object_id = c.object_id WHERE t.schema_id = SCHEMA_ID('dyn')
                UNION ALL SELECT t.name, 'I', i.name FROM sys.indexes i JOIN sys.tables t ON t.object_id = i.object_id WHERE t.schema_id = SCHEMA_ID('dyn') AND i.name IS NOT NULL
                UNION ALL SELECT t.name, 'F', f.name FROM sys.foreign_keys f JOIN sys.tables t ON t.object_id = f.parent_object_id WHERE t.schema_id = SCHEMA_ID('dyn')
                """,
            // foreign keys have no names to ask for there, and none is added later
            DatabaseProviders.Sqlite => """
                SELECT m.name AS "Table", 'T' AS "Kind", m.name AS "Name" FROM sqlite_master m WHERE m.type = 'table' AND m.name LIKE 'dyn\_%' ESCAPE '\'
                UNION ALL SELECT m.name, 'C', p.name FROM sqlite_master m JOIN pragma_table_info(m.name) p WHERE m.type = 'table' AND m.name LIKE 'dyn\_%' ESCAPE '\'
                UNION ALL SELECT m.tbl_name, 'I', m.name FROM sqlite_master m WHERE m.type = 'index' AND m.tbl_name LIKE 'dyn\_%' ESCAPE '\'
                """,
            // with the columns of the system: the concurrency token of a record is xmin there, a column of the model that every table has
            _ => """
                SELECT table_name::text AS "Table", 'T'::text AS "Kind", table_name::text AS "Name" FROM information_schema.tables WHERE table_schema = 'dyn'
                UNION ALL SELECT c.relname::text, 'C', a.attname::text FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid JOIN pg_namespace n ON n.oid = c.relnamespace
                    WHERE n.nspname = 'dyn' AND c.relkind = 'r' AND NOT a.attisdropped
                UNION ALL SELECT tablename::text, 'I', indexname::text FROM pg_indexes WHERE schemaname = 'dyn'
                UNION ALL SELECT table_name::text, 'F', constraint_name::text FROM information_schema.table_constraints WHERE table_schema = 'dyn' AND constraint_type = 'FOREIGN KEY'
                """,
        };
        var names = await db.Database.SqlQueryRaw<DynamicDdlName>(sql).ToListAsync(cancellationToken);
        return names.Select(n => DynamicDdlOperations.Key(n.Kind[0], n.Table, n.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    // the lock, the transaction, the statements, the caller's rows, the commit; whatever fails, nothing of it stays
    private async Task<Result> ChangeAsync(Func<Task<Error?>> statements, Func<CoworkeeDbContext, Task> alongside, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException("The tables of the records change in a transaction of their own: none may be open on the context.");
        }

        // held until the transaction is over: declared first, released last
        await using var held = await locks.AcquireAsync(LockName, LockTimeout, cancellationToken);
        if (held is null)
        {
            return Error.Conflict(Busy, "The schemas are being changed by someone else right now. Try again in a moment.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var wait = ((long)StatementLockTimeout.TotalMilliseconds).ToString(CultureInfo.InvariantCulture);
            if (db.Database.IsNpgsql())
            {
                await ExecuteAsync($"SET LOCAL lock_timeout = {wait}", cancellationToken);
            }
            else if (db.Database.IsSqlServer())
            {
                await ExecuteAsync($"SET LOCK_TIMEOUT {wait}", cancellationToken);
            }

            if (await statements() is { } failed)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                db.ChangeTracker.Clear();
                return failed;
            }

            await alongside(db);
            await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        }
        catch
        {
            try
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            catch (Exception)
            {
                // over already, or the connection is gone: disposing ends it, and the failure before is the one to report
            }

            // what the caller changed for the publish is not saved by a later save of the scope
            db.ChangeTracker.Clear();
            throw;
        }
        finally
        {
            if (db.Database.IsSqlServer() && db.Database.GetDbConnection().State == System.Data.ConnectionState.Open)
            {
                try
                {
                    // of the session, not of the transaction: back to waiting as long as it takes
                    await ExecuteAsync("SET LOCK_TIMEOUT -1", CancellationToken.None);
                }
                catch (Exception e) when (e is DbException or InvalidOperationException)
                {
                    // the pool resets the session
                }
            }
        }
    }

    private async Task<Error?> RunAsync(DynamicDdlPlan plan, CancellationToken cancellationToken)
    {
        foreach (var (operation, statements) in plan.Steps)
        {
            foreach (var sql in statements)
            {
                try
                {
                    await ExecuteAsync(sql, cancellationToken);
                }
                catch (DbException e)
                {
                    return operation is CreateIndexOperation { IsUnique: true } index && Repeats(e)
                        ? Error.Conflict(
                            Duplicates, "The values of {0} in {1} are not unique: some records of a tenant have the same. Change them, then publish again.",
                            string.Join(", ", index.Columns.Where(c => c != nameof(DynamicRecord.TenantId))), index.Table)
                        : Error.Conflict(Failed, "{0} failed and nothing was changed: {1}", DynamicDdlOperations.Describe(operation), e.Message);
                }
            }
        }

        return null;
    }

    // PostgreSQL unique_violation, SQL Server 1505 "duplicate key was found", SQLite SQLITE_CONSTRAINT
    private static bool Repeats(DbException e) =>
        e.SqlState == "23505" || e is Microsoft.Data.SqlClient.SqlException { Number: 1505 } || e is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 19 };

    // a plain command, not ExecuteSqlRaw: that one reads braces in a statement as placeholders
    private async Task ExecuteAsync(string sql, CancellationToken cancellationToken)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        // an index over a large table takes its time; waiting for a lock is what StatementLockTimeout limits
        command.CommandTimeout = 600;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
