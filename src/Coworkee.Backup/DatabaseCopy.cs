using System.IO.Compression;
using System.Text.Json;
using Coworkee.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Coworkee.Backup;

/// <summary>
/// Every table of the model in one zip, next to a manifest with the migration it fits and the engine it came from: Postgres binary COPY data, or the rows
/// of SQL Server (<see cref="SqlServerCopy"/>). A backup restores onto the same engine only.
/// </summary>
internal sealed class DatabaseCopy(CoworkeeDbContext db)
{
    private const string ManifestEntry = "manifest.json";

    public const string Postgres = "postgres";

    public const string SqlServer = "sqlServer";

    public async Task<BackupManifest> WriteAsync(Stream zip, CancellationToken cancellationToken)
    {
        var engine = Engine();
        var manifest = new BackupManifest(await MigrationAsync(cancellationToken), Tables(engine), engine);
        await db.Database.OpenConnectionAsync(cancellationToken);
        using var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true);
        await using (var entry = archive.CreateEntry(ManifestEntry).Open())
        {
            await JsonSerializer.SerializeAsync(entry, manifest, cancellationToken: cancellationToken);
        }

        if (db.Database.GetDbConnection() is SqlConnection sql)
        {
            await SqlServerCopy.WriteAsync(sql, archive, manifest.Tables, cancellationToken);
            return manifest;
        }

        var connection = Npgsql();
        foreach (var table in manifest.Tables)
        {
            await using var entry = archive.CreateEntry(table, CompressionLevel.Fastest).Open();
            await using var copy = await connection.BeginRawBinaryCopyAsync($"COPY {table} TO STDOUT (FORMAT BINARY)", cancellationToken);
            await copy.CopyToAsync(entry, cancellationToken);
        }

        return manifest;
    }

    /// <returns>Why the backup does not fit this database, or null after it replaced every table.</returns>
    public async Task<string?> RestoreAsync(Stream zip, CancellationToken cancellationToken)
    {
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read);
        var manifest = await ManifestAsync(archive, cancellationToken);
        var engine = Engine();
        if (manifest is not null && (manifest.Engine ?? Postgres) != engine)
        {
            return $"The backup was made of a {Name(manifest.Engine ?? Postgres)} database, this one is {Name(engine)}.";
        }

        if (manifest is null || !manifest.Tables.ToHashSet().SetEquals(Tables(engine)) || manifest.Tables.Any(t => archive.GetEntry(t) is null))
        {
            return "The backup does not contain the tables of this database.";
        }

        if (manifest.Migration != await MigrationAsync(cancellationToken))
        {
            return $"The backup was made at migration '{manifest.Migration}', the database is at '{await MigrationAsync(cancellationToken)}'.";
        }

        await db.Database.OpenConnectionAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        if (db.Database.GetDbConnection() is SqlConnection sql)
        {
            await SqlServerCopy.RestoreAsync(sql, (SqlTransaction)transaction.GetDbTransaction(), archive, manifest.Tables, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        var connection = Npgsql();
        // ponytail: replica mode skips foreign key triggers while tables load in any order; needs a superuser or the table owner with that right
        await ExecuteAsync(connection, "SET LOCAL session_replication_role = replica", cancellationToken);
        await ExecuteAsync(connection, $"TRUNCATE {string.Join(", ", manifest.Tables)}", cancellationToken);
        foreach (var table in manifest.Tables)
        {
            await using var entry = archive.GetEntry(table)!.Open();
            await using var copy = await connection.BeginRawBinaryCopyAsync($"COPY {table} FROM STDIN (FORMAT BINARY)", cancellationToken);
            await entry.CopyToAsync(copy, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return null;
    }

    /// <returns>The manifest of an uploaded zip, or null when it is no backup.</returns>
    public static async Task<BackupManifest?> ReadManifestAsync(Stream zip, CancellationToken cancellationToken)
    {
        try
        {
            using var archive = new ZipArchive(zip, ZipArchiveMode.Read, leaveOpen: true);
            return await ManifestAsync(archive, cancellationToken);
        }
        catch (Exception e) when (e is InvalidDataException or JsonException)
        {
            return null;
        }
    }

    private static async Task<BackupManifest?> ManifestAsync(ZipArchive archive, CancellationToken cancellationToken)
    {
        if (archive.GetEntry(ManifestEntry) is not { } entry)
        {
            return null;
        }

        await using var stream = entry.Open();
        return await JsonSerializer.DeserializeAsync<BackupManifest>(stream, cancellationToken: cancellationToken) is { Tables: not null } manifest ? manifest : null;
    }

    private string Engine() => db.Database.GetDbConnection() switch
    {
        SqlConnection => SqlServer,
        NpgsqlConnection => Postgres,
        _ => throw new NotSupportedException("Database backups need PostgreSQL or SQL Server; copy the SQLite file instead."),
    };

    private static string Name(string engine) => engine == SqlServer ? "SQL Server" : "PostgreSQL";

    private List<string> Tables(string engine) =>
    [
        .. db.Model.GetEntityTypes()
            .Where(t => t.GetTableName() is not null && t.GetViewName() is null && t.ClrType != typeof(DatabaseBackup))
            .Select(t => engine == SqlServer ? SqlServerCopy.Quote(t.GetSchema(), t.GetTableName()!) : $"\"{t.GetSchema() ?? "public"}\".\"{t.GetTableName()}\"")
            .Distinct()
            .Order(StringComparer.Ordinal),
    ];

    private async Task<string?> MigrationAsync(CancellationToken cancellationToken) =>
        (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).LastOrDefault();

    private NpgsqlConnection Npgsql() => (NpgsqlConnection)db.Database.GetDbConnection();

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
