using System.Data;
using System.IO.Compression;
using Microsoft.Data.SqlClient;

namespace Coworkee.Backup;

/// <summary>
/// The tables of a SQL Server database (Azure SQL included) as rows in a compact binary format, one zip entry per table: read in one snapshot transaction
/// where the database allows snapshot isolation (Azure SQL does), written back with <see cref="SqlBulkCopy"/> after every row was deleted, the foreign keys
/// switched off meanwhile and checked again before the commit. Computed and rowversion columns are left out (the server makes them).
/// </summary>
internal static class SqlServerCopy
{
    private const int ChunkRows = 5000;

    private enum ColumnType : byte
    {
        String = 1, Guid, Boolean, Byte, Int16, Int32, Int64, Decimal, Double, Single, DateTime, DateTimeOffset, TimeSpan, Bytes,
    }

    private static readonly Dictionary<Type, ColumnType> Types = new()
    {
        [typeof(string)] = ColumnType.String, [typeof(Guid)] = ColumnType.Guid, [typeof(bool)] = ColumnType.Boolean, [typeof(byte)] = ColumnType.Byte,
        [typeof(short)] = ColumnType.Int16, [typeof(int)] = ColumnType.Int32, [typeof(long)] = ColumnType.Int64, [typeof(decimal)] = ColumnType.Decimal,
        [typeof(double)] = ColumnType.Double, [typeof(float)] = ColumnType.Single, [typeof(DateTime)] = ColumnType.DateTime,
        [typeof(DateTimeOffset)] = ColumnType.DateTimeOffset, [typeof(TimeSpan)] = ColumnType.TimeSpan, [typeof(byte[])] = ColumnType.Bytes,
    };

    /// <summary>A table's name as SQL Server quotes it.</summary>
    public static string Quote(string? schema, string table) => $"[{(schema ?? "dbo").Replace("]", "]]", StringComparison.Ordinal)}].[{table.Replace("]", "]]", StringComparison.Ordinal)}]";

    public static async Task WriteAsync(SqlConnection connection, ZipArchive archive, IReadOnlyList<string> tables, CancellationToken cancellationToken)
    {
        // one consistent picture of every table while the app goes on writing; without snapshot isolation each table as it is when it is read
        var snapshot = await ScalarAsync<byte>(connection, null, "SELECT snapshot_isolation_state FROM sys.databases WHERE database_id = DB_ID()", cancellationToken) == 1;
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(snapshot ? IsolationLevel.Snapshot : IsolationLevel.ReadCommitted, cancellationToken);
        foreach (var table in tables)
        {
            var columns = await ColumnsAsync(connection, transaction, table, cancellationToken);
            await using var entry = archive.CreateEntry(table, CompressionLevel.Fastest).Open();
            await using var writer = new BinaryWriter(entry);
            await using var command = new SqlCommand($"SELECT {string.Join(", ", columns.Select(c => $"[{c.Replace("]", "]]", StringComparison.Ordinal)}]"))} FROM {table}", connection, transaction)
            {
                CommandTimeout = 0,
            };
            await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken);
            var types = new ColumnType[columns.Count];
            writer.Write(columns.Count);
            for (var i = 0; i < columns.Count; i++)
            {
                types[i] = Types.TryGetValue(reader.GetFieldType(i), out var type)
                    ? type
                    : throw new NotSupportedException($"The column {table}.{columns[i]} has the type {reader.GetFieldType(i).Name}, which backups do not copy.");
                writer.Write(columns[i]);
                writer.Write((byte)types[i]);
            }

            while (await reader.ReadAsync(cancellationToken))
            {
                writer.Write(true);
                for (var i = 0; i < types.Length; i++)
                {
                    if (await reader.IsDBNullAsync(i, cancellationToken))
                    {
                        writer.Write(false);
                        continue;
                    }

                    writer.Write(true);
                    Write(writer, types[i], reader.GetValue(i));
                }
            }

            writer.Write(false);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Replaces every row of every table with the backup's, in one transaction.</summary>
    public static async Task RestoreAsync(SqlConnection connection, SqlTransaction transaction, ZipArchive archive, IReadOnlyList<string> tables, CancellationToken cancellationToken)
    {
        foreach (var table in tables)
        {
            await ExecuteAsync(connection, transaction, $"ALTER TABLE {table} NOCHECK CONSTRAINT ALL", cancellationToken);
        }

        foreach (var table in tables)
        {
            await ExecuteAsync(connection, transaction, $"DELETE FROM {table}", cancellationToken);
        }

        foreach (var table in tables)
        {
            await using var entry = archive.GetEntry(table)!.Open();
            using var reader = new BinaryReader(entry);
            var count = reader.ReadInt32();
            var columns = new (string Name, ColumnType Type)[count];
            for (var i = 0; i < count; i++)
            {
                columns[i] = (reader.ReadString(), (ColumnType)reader.ReadByte());
            }

            using var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.KeepIdentity | SqlBulkCopyOptions.KeepNulls, transaction)
            {
                DestinationTableName = table, BulkCopyTimeout = 0,
            };
            foreach (var (name, _) in columns)
            {
                bulk.ColumnMappings.Add(name, name);
            }

            using var chunk = new DataTable();
            foreach (var (name, type) in columns)
            {
                chunk.Columns.Add(name, ClrType(type));
            }

            while (reader.ReadBoolean())
            {
                var values = new object[count];
                for (var i = 0; i < count; i++)
                {
                    values[i] = reader.ReadBoolean() ? Read(reader, columns[i].Type) : DBNull.Value;
                }

                chunk.Rows.Add(values);
                if (chunk.Rows.Count == ChunkRows)
                {
                    await bulk.WriteToServerAsync(chunk, cancellationToken);
                    chunk.Clear();
                }
            }

            if (chunk.Rows.Count > 0)
            {
                await bulk.WriteToServerAsync(chunk, cancellationToken);
            }
        }

        // the backup was one consistent picture: every foreign key holds again, checked before the commit
        foreach (var table in tables)
        {
            await ExecuteAsync(connection, transaction, $"ALTER TABLE {table} WITH CHECK CHECK CONSTRAINT ALL", cancellationToken);
        }
    }

    private static async Task<List<string>> ColumnsAsync(SqlConnection connection, SqlTransaction transaction, string table, CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(
            """
            SELECT c.name FROM sys.columns c JOIN sys.types t ON c.user_type_id = t.user_type_id
            WHERE c.object_id = OBJECT_ID(@table) AND c.is_computed = 0 AND t.name NOT IN ('timestamp', 'rowversion')
            ORDER BY c.column_id
            """, connection, transaction);
        command.Parameters.AddWithValue("@table", table);
        var columns = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            columns.Add(reader.GetString(0));
        }

        return columns.Count > 0 ? columns : throw new InvalidOperationException($"The table {table} has no columns to copy.");
    }

    private static void Write(BinaryWriter writer, ColumnType type, object value)
    {
        switch (type)
        {
            case ColumnType.String: writer.Write((string)value); break;
            case ColumnType.Guid: writer.Write(((Guid)value).ToByteArray()); break;
            case ColumnType.Boolean: writer.Write((bool)value); break;
            case ColumnType.Byte: writer.Write((byte)value); break;
            case ColumnType.Int16: writer.Write((short)value); break;
            case ColumnType.Int32: writer.Write((int)value); break;
            case ColumnType.Int64: writer.Write((long)value); break;
            case ColumnType.Decimal: writer.Write((decimal)value); break;
            case ColumnType.Double: writer.Write((double)value); break;
            case ColumnType.Single: writer.Write((float)value); break;
            case ColumnType.DateTime: writer.Write(((DateTime)value).Ticks); writer.Write((byte)((DateTime)value).Kind); break;
            case ColumnType.DateTimeOffset: writer.Write(((DateTimeOffset)value).Ticks); writer.Write((short)((DateTimeOffset)value).Offset.TotalMinutes); break;
            case ColumnType.TimeSpan: writer.Write(((TimeSpan)value).Ticks); break;
            case ColumnType.Bytes: writer.Write(((byte[])value).Length); writer.Write((byte[])value); break;
            default: throw new NotSupportedException(type.ToString());
        }
    }

    private static object Read(BinaryReader reader, ColumnType type) => type switch
    {
        ColumnType.String => reader.ReadString(),
        ColumnType.Guid => new Guid(reader.ReadBytes(16)),
        ColumnType.Boolean => reader.ReadBoolean(),
        ColumnType.Byte => reader.ReadByte(),
        ColumnType.Int16 => reader.ReadInt16(),
        ColumnType.Int32 => reader.ReadInt32(),
        ColumnType.Int64 => reader.ReadInt64(),
        ColumnType.Decimal => reader.ReadDecimal(),
        ColumnType.Double => reader.ReadDouble(),
        ColumnType.Single => reader.ReadSingle(),
        ColumnType.DateTime => new DateTime(reader.ReadInt64(), (DateTimeKind)reader.ReadByte()),
        ColumnType.DateTimeOffset => new DateTimeOffset(reader.ReadInt64(), TimeSpan.FromMinutes(reader.ReadInt16())),
        ColumnType.TimeSpan => new TimeSpan(reader.ReadInt64()),
        ColumnType.Bytes => reader.ReadBytes(reader.ReadInt32()),
        _ => throw new InvalidDataException($"The backup holds an unknown column type {type}."),
    };

    private static Type ClrType(ColumnType type) => Types.First(t => t.Value == type).Key;

    private static async Task ExecuteAsync(SqlConnection connection, SqlTransaction transaction, string sql, CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(sql, connection, transaction) { CommandTimeout = 0 };
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<T?> ScalarAsync<T>(SqlConnection connection, SqlTransaction? transaction, string sql, CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(sql, connection, transaction);
        return await command.ExecuteScalarAsync(cancellationToken) is T value ? value : default;
    }
}
