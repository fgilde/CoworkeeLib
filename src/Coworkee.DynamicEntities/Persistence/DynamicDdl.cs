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
using Microsoft.Extensions.Logging;

namespace Coworkee.DynamicEntities.Persistence;

/// <summary>What brings the tables of the records to a snapshot: the operations in the order they run, and their statements.</summary>
internal sealed record DynamicDdlPlan(IReadOnlyList<MigrationOperation> Operations, IReadOnlyList<string> Sql)
{
    internal DynamicModelSnapshot? Applied { get; init; }

    internal DynamicModelSnapshot? Next { get; init; }

    internal IReadOnlyList<(MigrationOperation Operation, IReadOnlyList<string> Sql)> Steps { get; init; } = [];

    /// <summary>The schemas changed since <see cref="Next"/> was built: nothing was planned, and nothing of it is applied.</summary>
    internal bool Stale { get; init; }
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
internal sealed partial class DynamicDdl(IServiceProvider services, CoworkeeDbContext db, DynamicContexts contexts, IDistributedLock locks, ILogger<DynamicDdl> logger)
{
    public const string LockName = "dynamic-entities:ddl";

    /// <summary>Another change of the tables held the lock too long.</summary>
    public const string Busy = "dynamic.busy";

    /// <summary>
    /// The schemas changed since the candidate was built (another host published): nothing was changed. The caller follows the schemas
    /// (<c>DynamicRuntime.EnsureCurrentAsync</c>), builds its candidate again and tries again.
    /// </summary>
    public const string Stale = "dynamic.stale";

    /// <summary>A statement failed; nothing was changed. What the database said is in the log under the reference of the message.</summary>
    public const string Failed = "dynamic.ddl_failed";

    /// <summary>A property cannot be unique: its values repeat.</summary>
    public const string Duplicates = "dynamic.duplicate_values";

    /// <summary>A column to remove is used by a version, or is none of the schema.</summary>
    public const string ColumnInUse = "dynamic.column_in_use";

    public const string SchemaNotFound = "dynamic.schema_not_found";

    private static readonly Error Behind = Error.Conflict(Stale, "The schemas were changed by someone else meanwhile. Try again.");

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

    /// <summary>Called after every batch of a conversion or its preview; only a test sets it, to change rows while the read goes on.</summary>
    internal Func<Task>? AfterBatch { get; set; }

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
    /// <remarks>
    /// <paramref name="next"/> carries the generation of the read it was built from (<see cref="DynamicModelSnapshot.Generation"/>). When the
    /// stored generation is another one, a host published since: the plan is empty and <see cref="DynamicDdlPlan.Stale"/>, because a candidate
    /// that is behind knows neither the columns nor the indexes the other host gave the tables.
    /// </remarks>
    /// <exception cref="DynamicNotAdditiveException"><paramref name="next"/> takes something away from <paramref name="applied"/>.</exception>
    public async Task<DynamicDdlPlan> PlanAsync(DynamicModelSnapshot applied, DynamicModelSnapshot next, CancellationToken cancellationToken)
    {
        if (await GenerationAsync(cancellationToken) != next.Generation)
        {
            return new([], []) { Applied = applied, Next = next, Stale = true };
        }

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

        if (plan.Stale)
        {
            return Behind;
        }

        return await ChangeAsync(
            async () => await PlanAsync(plan.Applied ?? DynamicModelSnapshot.Empty, next, cancellationToken) is { Stale: false } now ? await RunAsync(now, cancellationToken) : Behind,
            alongside, cancellationToken);
    }

    /// <summary>
    /// Drops columns no version of the schema uses, with their keys and indexes, and takes them out of the schema's column list: the only way a
    /// column ever goes. Whether they are unused is asked of the stored schema inside the lock. <paramref name="alongside"/> as in <see cref="ApplyAsync"/>.
    /// </summary>
    /// <returns><see cref="ColumnInUse"/> when one of <paramref name="columnIds"/> is used by a version or is no column of the schema: none is removed then.</returns>
    public Task<Result> RemoveColumnsAsync(string schemaKey, IReadOnlyList<Guid> columnIds, Func<CoworkeeDbContext, Task> alongside, CancellationToken cancellationToken) =>
        ChangeAsync(() => RemoveAsync(schemaKey, columnIds, [], RemoveStep.All, cancellationToken), alongside, cancellationToken);

    /// <summary>
    /// <see cref="RemoveColumnsAsync"/> in two transactions under the one lock, for hosts that serve requests meanwhile: first the columns leave
    /// the schema's list, together with <paramref name="alongside"/> (the generation); then <paramref name="told"/> runs (the caller's host follows,
    /// the others do with their next request to a set); only then the columns are dropped. A host that has not followed by then answers a
    /// query that names a dropped column with a conflict (<c>dynamic.schema_changed</c>), never with wrong values. No publish of any host
    /// comes in between: it needs the same lock.
    /// </summary>
    /// <param name="alongside">With the token of the step it runs in: the undo is not cancelled with the request.</param>
    /// <returns>
    /// As <see cref="RemoveColumnsAsync"/>. When the columns are not dropped, whatever stopped it (<paramref name="told"/> threw, the request was
    /// cancelled, the drop failed), they are back in the list (with <paramref name="alongside"/> once more) and what stopped it is thrown on:
    /// a column that is in the table and not in the list would be given to a later property of its name, with the values it has.
    /// </returns>
    public async Task<Result> RemoveColumnsInStepsAsync(
        string schemaKey, IReadOnlyList<Guid> columnIds, Func<CoworkeeDbContext, CancellationToken, Task> alongside, Func<Task> told, CancellationToken cancellationToken)
    {
        await using var held = await HoldAsync(cancellationToken);
        if (held is null)
        {
            return Locked;
        }

        var left = new List<DynamicColumn>();
        var listed = await TransactAsync(() => RemoveAsync(schemaKey, columnIds, left, RemoveStep.FromList, cancellationToken), context => alongside(context, cancellationToken), cancellationToken);
        if (!listed.IsSuccess)
        {
            return listed;
        }

        // ponytail: a host that dies between the two steps has no one to undo them: the column stays in the table and out of the list. A plan
        // that refuses a new column the table already has, when that is seen
        Task<Result> UndoAsync() =>
            TransactAsync(() => RemoveAsync(schemaKey, columnIds, left, RemoveStep.Undo, CancellationToken.None), context => alongside(context, CancellationToken.None), CancellationToken.None);

        Result dropped;
        try
        {
            await told();
            dropped = await TransactAsync(() => RemoveAsync(schemaKey, columnIds, left, RemoveStep.FromTable, cancellationToken), _ => Task.CompletedTask, cancellationToken);
        }
        catch
        {
            try
            {
                await UndoAsync();
            }
            catch (Exception undo)
            {
                // the database is gone too: what stopped the removal is the failure to report
                LogNotUndone(undo, schemaKey);
            }

            throw;
        }

        if (!dropped.IsSuccess)
        {
            await UndoAsync();
        }

        return dropped;
    }

    /// <summary>
    /// Drops the table of a schema's records (of every tenant) with <paramref name="alongside"/> (the rows of the schema going), under the lock and
    /// in one transaction: a schema deleted for good. A table that is not there is fine; nothing else is dropped.
    /// </summary>
    public Task<Result> DropTableAsync(string entitySet, Func<CoworkeeDbContext, Task> alongside, CancellationToken cancellationToken) => ChangeAsync(
        async () =>
        {
            var (table, tableSchema) = DynamicEntitiesDbContext.Table(entitySet, Sqlite);
            return (await ExistingAsync(cancellationToken)).Contains(DynamicDdlOperations.Key(DynamicDdlOperations.Table, table, table))
                ? await RunAsync(Plan([new DropTableOperation { Name = table, Schema = tableSchema }], null), cancellationToken)
                : null;
        },
        alongside, cancellationToken);

    private enum RemoveStep
    {
        All,
        FromList,
        FromTable,
        Undo,
    }

    /// <param name="left">The columns <see cref="RemoveStep.FromList"/> took out of the list: what the later steps are about.</param>
    private async Task<Error?> RemoveAsync(string schemaKey, IReadOnlyList<Guid> columnIds, List<DynamicColumn> left, RemoveStep step, CancellationToken cancellationToken)
    {
        var schema = await db.Set<DynamicSchema>().SingleOrDefaultAsync(s => s.Key == schemaKey, cancellationToken);
        if (schema is null)
        {
            return Error.NotFound(SchemaNotFound, $"There is no schema '{schemaKey}'.");
        }

        // as it is stored now, inside the lock: the scope may have read it before another host published
        await db.Entry(schema).ReloadAsync(cancellationToken);

        var definitions = (await db.Set<DynamicSchemaVersion>().Where(v => v.SchemaId == schema.Id).Select(v => v.Definition).ToListAsync(cancellationToken))
            .Select(DynamicDefinitionJson.Parse).ToList();
        if (definitions.Any(d => d.IsNewer))
        {
            // which columns a version of a newer library uses is not known here
            return DynamicDefinitionRules.Newer;
        }

        IReadOnlyList<DynamicColumn> columns;
        try
        {
            columns = DynamicDefinitionJson.ParseColumns(schema.Columns);
        }
        catch (System.Text.Json.JsonException)
        {
            return new Error(DynamicDefinitionRules.DefinitionInvalid, $"The columns of the schema '{schemaKey}' cannot be read.", ErrorKind.Validation);
        }

        if (step == RemoveStep.Undo)
        {
            schema.Columns = DynamicDefinitionJson.SerializeColumns([.. columns, .. left.Where(l => columns.All(c => c.Id != l.Id))]);
            return null;
        }

        // after the first step the list no longer has them: they are unused when no version names them
        var remove = DynamicColumnPlan.Unused(step == RemoveStep.FromTable ? left : columns, definitions).Where(c => columnIds.Contains(c.Id)).ToList();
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

        var failed = step == RemoveStep.FromList ? null : await RunAsync(Plan(operations, null), cancellationToken);
        if (failed is null && step != RemoveStep.FromTable)
        {
            // the others as they are: what a newer library wrote into a column record stays
            schema.Columns = DynamicDefinitionJson.SerializeColumns([.. columns.Except(remove)]);
            left.AddRange(remove);
        }

        return failed;
    }

    /// <summary>
    /// How many values of a column would become values of another type, before anything is published: the column of the new type need not exist.
    /// Every record of the table is counted, of every tenant and also the deleted ones; the samples (values and record ids) are only those of
    /// the caller's tenant.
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
    /// Bulk work: the values are written without the change tracker, so no audit entry and no realtime message per record and <c>ModifiedAt</c>
    /// stays; whoever runs it records the job once and tells the clients to reload. The concurrency token of a converted record is raised, so
    /// someone who loaded it before does not save over it. A value the table refuses (it is not unique, it refers to a record that is gone)
    /// counts as one that does not convert, and the rest goes on.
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

    // ponytail: one statement per record, each committed on its own; a statement per batch (or a CAST per provider that refuses exactly what
    // TryConvert refuses) when a table of millions has to be converted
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
        var tenant = services.GetRequiredService<Coworkee.Core.Security.ICurrentUser>().TenantId;
        var (total, convertible, written) = (0, 0, 0);
        var samples = new List<DynamicUnconvertible>();
        Guid? last = null;
        while (true)
        {
            // by the key, in the order of the database: whatever changes meanwhile, every row is passed once and the read always ends
            var after = last;
            var page = after is null ? rows : rows.Where(r => r.Id.CompareTo(after.Value) > 0);
            var batch = await page.OrderBy(r => r.Id).Take(BatchSize).Select(r => new { r.Id, r.TenantId, Value = EF.Property<object?>(r, from) }).ToListAsync(cancellationToken);
            foreach (var row in batch)
            {
                last = row.Id;
                total++;
                var converts = TryConvert(row.Value!, type, length, out var value);
                if (converts && write is not null)
                {
                    try
                    {
                        // the condition again in the statement: a value written since the read stays
                        written += await (Task<int>)write.Invoke(null, [rows, row.Id, to, value, !db.Database.IsNpgsql(), cancellationToken])!;
                    }
                    catch (DbException)
                    {
                        // the table refuses the value (two values become one in a unique column, a key to a record that is gone): this record
                        // keeps its old value only, the others go on
                        converts = false;
                    }
                }

                if (converts)
                {
                    convertible++;
                }
                else if (samples.Count < SampleCount && row.TenantId == tenant)
                {
                    // only of the caller's tenant: the counts are of the table, a value is someone's data
                    var text = Text(row.Value!);
                    samples.Add(new(row.Id, text.Length > SampleLength ? text[..SampleLength] : text));
                }
            }

            if (batch.Count < BatchSize)
            {
                return (total, convertible, written, samples);
            }

            if (AfterBatch is not null)
            {
                await AfterBatch();
            }
        }
    }

    // off PostgreSQL (xmin does it there) the token is raised by hand: the statement goes past the change tracker
    private static Task<int> WriteAsync<T, TValue>(IQueryable<T> rows, Guid id, string to, TValue value, bool raise, CancellationToken cancellationToken)
        where T : DynamicRecord =>
        rows.Where(r => r.Id == id).ExecuteUpdateAsync(
            s =>
            {
                s.SetProperty(r => EF.Property<TValue>(r, to), value);
                if (raise)
                {
                    s.SetProperty(r => r.Version, r => r.Version + 1);
                }
            },
            cancellationToken);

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
            // the concurrency token of a record is the system's xmin there: a column of the model that every table has, and no other column of
            // the system counts (a property may be called Ctid)
            _ => """
                SELECT table_name::text AS "Table", 'T'::text AS "Kind", table_name::text AS "Name" FROM information_schema.tables WHERE table_schema = 'dyn'
                UNION ALL SELECT table_name::text, 'C', 'xmin' FROM information_schema.tables WHERE table_schema = 'dyn'
                UNION ALL SELECT c.relname::text, 'C', a.attname::text FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid JOIN pg_namespace n ON n.oid = c.relnamespace
                    WHERE n.nspname = 'dyn' AND c.relkind = 'r' AND a.attnum > 0 AND NOT a.attisdropped
                UNION ALL SELECT tablename::text, 'I', indexname::text FROM pg_indexes WHERE schemaname = 'dyn'
                UNION ALL SELECT table_name::text, 'F', constraint_name::text FROM information_schema.table_constraints WHERE table_schema = 'dyn' AND constraint_type = 'FOREIGN KEY'
                """,
        };
        var names = await db.Database.SqlQueryRaw<DynamicDdlName>(sql).ToListAsync(cancellationToken);
        // names as the database tells them apart: PostgreSQL by case ("Xmin" is not xmin), the others not
        return names.Select(n => DynamicDdlOperations.Key(n.Kind[0], n.Table, n.Name)).ToHashSet(db.Database.IsNpgsql() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
    }

    private async Task<long> GenerationAsync(CancellationToken cancellationToken) =>
        await db.Set<DynamicEntityState>().AsNoTracking().Where(s => s.Id == DynamicEntityState.SingleId).Select(s => (long?)s.Generation).FirstOrDefaultAsync(cancellationToken) ?? 0;

    private static readonly Error Locked = Error.Conflict(Busy, "The schemas are being changed by someone else right now. Try again in a moment.");

    // the lock, the transaction, the statements, the caller's rows, the commit; whatever fails, nothing of it stays
    private async Task<Result> ChangeAsync(Func<Task<Error?>> statements, Func<CoworkeeDbContext, Task> alongside, CancellationToken cancellationToken)
    {
        // held until the transaction is over: declared first, released last
        await using var held = await HoldAsync(cancellationToken);
        return held is null ? Locked : await TransactAsync(statements, alongside, cancellationToken);
    }

    private async Task<IAsyncDisposable?> HoldAsync(CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException("The tables of the records change in a transaction of their own: none may be open on the context.");
        }

        return await locks.AcquireAsync(LockName, LockTimeout, cancellationToken);
    }

    private async Task<Result> TransactAsync(Func<Task<Error?>> statements, Func<CoworkeeDbContext, Task> alongside, CancellationToken cancellationToken)
    {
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
                        : Unexpected(operation, e);
                }
            }
        }

        return null;
    }

    // what the database says can name values of any tenant's records: into the log, and to the caller only where to find it
    private Error Unexpected(MigrationOperation operation, DbException exception)
    {
        var (what, reference) = (DynamicDdlOperations.Describe(operation), Guid.NewGuid().ToString("N")[..8]);
        LogFailed(exception, what, reference);
        return Error.Conflict(Failed, "{0} failed and nothing was changed (reference {1}).", what, reference);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "{Operation} on the tables of the dynamic entities failed and was rolled back (reference {Reference}).")]
    private partial void LogFailed(Exception exception, string operation, string reference);

    [LoggerMessage(Level = LogLevel.Error, Message = "Columns of the schema {Schema} left its column list and were neither dropped nor put back: put them back by hand before a property takes their names.")]
    private partial void LogNotUndone(Exception exception, string schema);

    // PostgreSQL unique_violation, SQL Server 1505 "duplicate key was found", SQLite SQLITE_CONSTRAINT
    private static bool Repeats(DbException e) =>
        e.SqlState == "23505" || e is Microsoft.Data.SqlClient.SqlException { Number: 1505 } || e is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 19 };

    /// <summary>
    /// The unique index of a table refused a row a save wrote: PostgreSQL unique_violation, SQL Server 2601 (unique index) and 2627 (unique
    /// constraint), SQLite SQLITE_CONSTRAINT_UNIQUE. Null: the save failed for another reason.
    /// </summary>
    internal static DbException? Duplicate(Exception? exception)
    {
        for (; exception is not null; exception = exception.InnerException)
        {
            if (exception is DbException e
                && (e.SqlState == "23505" || e is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 } || e is Microsoft.Data.Sqlite.SqliteException { SqliteExtendedErrorCode: 2067 }))
            {
                return e;
            }
        }

        return null;
    }

    // a plain command, not ExecuteSqlRaw: that one reads braces in a statement as placeholders
    private async Task ExecuteAsync(string sql, CancellationToken cancellationToken)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = sql;
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        // an index over a large table takes its time; waiting for a lock is what StatementLockTimeout limits.
        // ponytail: the index or foreign key is built inside the transaction and holds its lock on the table that long (writes wait, up to this
        // timeout); built outside it (CREATE INDEX CONCURRENTLY, ONLINE = ON, a key NOT VALID and validated after) when a table is that large
        command.CommandTimeout = 600;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
