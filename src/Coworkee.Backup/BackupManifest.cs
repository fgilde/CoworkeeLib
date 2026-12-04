namespace Coworkee.Backup;

/// <param name="Engine">The database engine the backup was made of (<see cref="DatabaseCopy.Postgres"/>, <see cref="DatabaseCopy.SqlServer"/>); older backups have none and are Postgres.</param>
internal sealed record BackupManifest(string? Migration, IReadOnlyList<string> Tables, string? Engine = null);
