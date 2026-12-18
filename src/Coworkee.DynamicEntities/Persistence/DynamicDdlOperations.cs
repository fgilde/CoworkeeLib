using Coworkee.Contracts.DynamicEntities;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Coworkee.DynamicEntities.Persistence;

/// <summary>A change would take something away from the table of a schema: it is never run.</summary>
internal sealed class DynamicNotAdditiveException(string message) : InvalidOperationException(message);

/// <summary>
/// Which of the operations EF's differ gives are run on the tables of the records. A table only grows: it gets tables, columns, keys and indexes.
/// The one thing taken away is an index that was there because a property was unique or indexed and no longer is: nothing is lost with it, and a
/// unique index left behind would refuse records that are valid. Everything else is refused before anything ran.
/// </summary>
internal static class DynamicDdlOperations
{
    public const char Table = 'T';

    public const char Column = 'C';

    public const char Index = 'I';

    public const char ForeignKey = 'F';

    /// <summary>How <see cref="DynamicDdl"/> lists what the database has: a table (named twice), a column, an index or a foreign key of a table.</summary>
    public static string Key(char kind, string table, string name) => $"{kind}|{table}|{name}";

    /// <summary>The operation in words, for a message: <c>AddColumn Moves.Note</c>.</summary>
    public static string Describe(MigrationOperation operation)
    {
        var kind = operation.GetType().Name;
        kind = kind.EndsWith("Operation", StringComparison.Ordinal) ? kind[..^"Operation".Length] : kind;
        var (table, name) = (TableOf(operation), operation.GetType().GetProperty("Name")?.GetValue(operation) as string);
        return operation switch
        {
            CreateIndexOperation index => $"{kind} {name} ({index.Table}: {string.Join(", ", index.Columns)})",
            _ when table is null || table == name => $"{kind} {name}",
            _ => $"{kind} {table}.{name}",
        };
    }

    /// <summary>
    /// Asks what the differ finds between the model that was applied and the next one, and runs none of it: it only says whether the next model
    /// takes something away. A schema that left the snapshot (archived, or not readable on this host) keeps its table, and a key to it stays as it
    /// is in the table of the schema that refers to it.
    /// </summary>
    /// <exception cref="DynamicNotAdditiveException">An operation is not additive.</exception>
    public static void Refuse(IReadOnlyList<MigrationOperation> difference, DynamicModelSnapshot next, bool sqlite)
    {
        var sets = Sets(next, sqlite);
        foreach (var operation in difference)
        {
            Inside(operation, sqlite);
            DynamicSetModel? set = null;
            if (operation is EnsureSchemaOperation || TableOf(operation) is { } table && !sets.TryGetValue(table, out set))
            {
                continue;
            }

            var additive = set is not null && operation switch
            {
                CreateTableOperation or AddColumnOperation or CreateIndexOperation or AddForeignKeyOperation => true,
                DropIndexOperation index => Optional(set).Concat(Kept(set, next)).Contains(index.Name),
                DropForeignKeyOperation key => Kept(set, next).Contains(key.Name),
                _ => false,
            };
            if (!additive)
            {
                throw new DynamicNotAdditiveException(
                    $"{Describe(operation)} is not an additive change: the table of a schema only gets columns, keys and indexes, and loses a column only when unused columns are removed.");
            }
        }
    }

    /// <summary>
    /// What the database lacks of <paramref name="model"/> (everything the next model needs, as the differ lists it for an empty database), and the
    /// indexes it has that the model no longer wants. What the database has is the truth, not what a host believes was applied: another host may
    /// have applied more, and a publish may have stopped between its statements and its rows.
    /// </summary>
    /// <remarks>
    /// A schema this host cannot read (<see cref="DynamicModelSnapshot.Failures"/>) is in <paramref name="next"/> as it was read last: its
    /// indexes are those of a version that is not the current one any more, so none of them is created or dropped here.
    /// </remarks>
    public static List<MigrationOperation> Missing(IReadOnlyList<MigrationOperation> model, DynamicModelSnapshot next, HashSet<string> has, bool sqlite)
    {
        var result = new List<MigrationOperation>();
        var created = new Dictionary<string, CreateTableOperation>(StringComparer.OrdinalIgnoreCase);
        var wanted = new HashSet<string>(has.Comparer);
        var behind = next.Sets.Where(s => next.Failures.Any(f => f.Key == s.Schema.Key))
            .Select(s => DynamicEntitiesDbContext.Table(s.Schema.EntitySet, sqlite).Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var operation in model)
        {
            Inside(operation, sqlite);
            switch (operation)
            {
                case EnsureSchemaOperation:
                    break;
                case CreateTableOperation table when !has.Contains(Key(Table, table.Name, table.Name)):
                    created[table.Name] = table;
                    result.Add(table);
                    break;
                case CreateTableOperation table:
                    // ponytail: every column a table gets later is nullable (the properties are); a base column that is not would need a default here
                    result.AddRange(table.Columns.Where(c => !has.Contains(Key(Column, table.Name, c.Name))));
                    if (!sqlite)
                    {
                        // ponytail: SQLite adds no foreign key to a table that exists (EF would build the table again); only a new table gets its keys there
                        result.AddRange(table.ForeignKeys.Where(k => !has.Contains(Key(ForeignKey, table.Name, k.Name!))));
                    }

                    break;
                case CreateIndexOperation index:
                    wanted.Add(Key(Index, index.Table, index.Name));
                    if (!has.Contains(Key(Index, index.Table, index.Name)) && !behind.Contains(index.Table))
                    {
                        result.Add(index);
                    }

                    break;
                // schemas that refer to each other: the differ adds one of the keys after both tables
                case AddForeignKeyOperation key when sqlite:
                    if (created.TryGetValue(key.Table, out var into))
                    {
                        into.ForeignKeys.Add(key);
                    }

                    break;
                case AddForeignKeyOperation key:
                    if (!has.Contains(Key(ForeignKey, key.Table, key.Name!)))
                    {
                        result.Add(key);
                    }

                    break;
                default:
                    throw new DynamicNotAdditiveException($"{Describe(operation)} is not an additive change.");
            }
        }

        if (created.Count > 0)
        {
            result.InsertRange(0, model.OfType<EnsureSchemaOperation>());
        }

        var drops = new List<MigrationOperation>();
        foreach (var set in next.Sets)
        {
            var (table, schema) = DynamicEntitiesDbContext.Table(set.Schema.EntitySet, sqlite);
            if (behind.Contains(table))
            {
                continue;
            }

            var kept = Kept(set, next).ToHashSet(StringComparer.Ordinal);
            drops.AddRange(Optional(set).Distinct()
                .Where(name => !kept.Contains(name) && has.Contains(Key(Index, table, name)) && !wanted.Contains(Key(Index, table, name)))
                .Select(name => new DropIndexOperation { Schema = schema, Table = table, Name = name }));
        }

        result.InsertRange(0, drops);
        return result;
    }

    /// <summary>Only the tables of the records are ever changed here, whatever a model says is excluded from migrations.</summary>
    /// <exception cref="InvalidOperationException">The operation is on another schema (SQLite: on a table without the prefix).</exception>
    private static void Inside(MigrationOperation operation, bool sqlite)
    {
        var inside = operation is EnsureSchemaOperation ensure
            ? ensure.Name == DynamicEntitiesDbContext.Schema
            : sqlite
                ? TableOf(operation)?.StartsWith(DynamicEntitiesDbContext.Schema + "_", StringComparison.Ordinal) == true
                : operation.GetType().GetProperty("Schema")?.GetValue(operation) as string == DynamicEntitiesDbContext.Schema;
        if (!inside)
        {
            throw new InvalidOperationException($"{Describe(operation)} is not on a table of the records ({DynamicEntitiesDbContext.Schema}): it is not run.");
        }
    }

    // an index is dropped by its name; EF gives the table along, but not through the interface
    private static string? TableOf(MigrationOperation operation) => operation switch
    {
        ITableMigrationOperation of => of.Table,
        DropIndexOperation index => index.Table,
        _ => null,
    };

    private static Dictionary<string, DynamicSetModel> Sets(DynamicModelSnapshot next, bool sqlite) =>
        next.Sets.ToDictionary(s => DynamicEntitiesDbContext.Table(s.Schema.EntitySet, sqlite).Name, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The names of the indexes a property's column may have because the property is unique or indexed: the only ones ever dropped.
    /// The names are those <see cref="DynamicEntitiesDbContext"/> gives.
    /// </summary>
    private static IEnumerable<string> Optional(DynamicSetModel set) =>
        from column in set.Columns
        where !column.BelongsTo && DynamicClrTypes.CanIndex(column.Type)
        let columns = DynamicNames.Columns(column)
        from prefix in new[] { "UX", "IX" }
        select DynamicEntitiesDbContext.Name(prefix, set.Schema.EntitySet, [.. columns]);

    /// <summary>
    /// The foreign key and the index of every reference whose target the snapshot does not have: the model has neither (there is no type to refer
    /// to), the table keeps both. Whether the target is a schema that left or a compiled entity set cannot be told from the column, so the index
    /// of an "indexed" reference to a compiled set also stays when "indexed" is switched off; it does no harm.
    /// </summary>
    private static IEnumerable<string> Kept(DynamicSetModel set, DynamicModelSnapshot next) =>
        from column in set.Columns
        where column is { Type: DynamicPropertyType.Reference, Target: { } target } && next.ByKey(target) is null
        let name = column.BelongsTo ? nameof(DynamicRecord.OwnerId) : DynamicNames.Columns(column)[0]
        from prefix in new[] { "FK", "IX" }
        select DynamicEntitiesDbContext.Name(prefix, set.Schema.EntitySet, name);
}
