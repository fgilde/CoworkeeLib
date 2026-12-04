# Database backups

`Coworkee.Backup` saves the whole database as one zip in the [file storage](storage.md) and restores it. It works with Postgres and SQL Server (Azure SQL included); on SQLite copy the file.

![Backups page with two backups, Upload backup and Create backup, dark (Code)](../assets/screenshots/backups-dark.webp){ .shot loading=lazy }

```csharp
[DependsOn(typeof(CoworkeeBackupModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

The module depends on the storage module. The template adds it with the option `backup` (on by default) when the database is Postgres or SQL Server. For a local database outside the app, `coworkee db backup` and `coworkee db restore` of the [CLI](../getting-started/cli.md) work with every database.

- Every table of the model is written with Postgres `COPY ... (FORMAT BINARY)`, on SQL Server as its rows in a compact binary form (read in one snapshot transaction when the database allows snapshot isolation, as Azure SQL does; without it each table is read as it is at that moment, and a backup taken while the app writes may hold rows whose parent row came later, which the restore refuses when it checks the foreign keys again: switch on `ALLOW_SNAPSHOT_ISOLATION` or back up while nobody writes; computed and rowversion columns are left out); a manifest records the tables, the last applied migration and the engine.
- A restore replaces every table in one transaction. It refuses a backup made at another migration, with other tables or of the other engine. On SQL Server it switches the foreign keys off, deletes every row, loads the tables with `SqlBulkCopy` (identity values kept) and checks every foreign key again before the commit.
- A downloaded zip can be uploaded again (also into another installation) with *Upload backup* or by dropping it on the list: it shows up in the list and is restored like any other backup. An upload without a manifest is refused; whether it fits the database is checked at the restore.
- Caches are cleared after a restore.
- Backups hold every tenant, so only users of the system tenant with `Backups.Manage` see them; other tenants get `403` (`backup.system_only`). The admin page is *Administration > System > Backups* (`/cw/admin/backups`).
- A restore onto another migration or other tables answers `409` (`backup.mismatch`); an uploaded file name needs 1 to 200 characters, the upload itself has no size limit.
- With the [Retention](retention.md) module the target `backups` deletes old backups with their zip; the newest backup always stays.

![The confirmation before a restore, dark (Code)](../assets/screenshots/backups-restore-dark.webp){ .shot loading=lazy }

| Endpoint | |
|---|---|
| `GET /api/v1/backups` | list |
| `POST /api/v1/backups` | create |
| `GET /api/v1/backups/{id}/download` | zip |
| `POST /api/v1/backups/upload?name=` | upload a zip (the body is the file) |
| `POST /api/v1/backups/{id}/restore` | restore |
| `DELETE /api/v1/backups/{id}` | delete |

!!! warning "Database rights"
    On Postgres the restore loads tables with `session_replication_role = replica`, which skips foreign key checks while tables load in any order. The database user needs the right to set it (superuser, as in the Aspire setup, or a role with that right). On SQL Server the user needs `ALTER` on the tables (switching their foreign keys off and on), as the app's owner has.

The table `cw.DatabaseBackups` itself is not part of a backup, so the list survives a restore.
