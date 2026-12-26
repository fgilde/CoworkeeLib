# Database backups

`Coworkee.Backup` saves the whole database as one zip in the [file storage](storage.md) and restores it. It works with Postgres and SQL Server (including Azure SQL). With SQLite, just copy the file.

![Backups page with two backups, Upload backup and Create backup, dark (Code)](../assets/screenshots/backups-dark.webp){ .shot loading=lazy }

```csharp
[DependsOn(typeof(CoworkeeBackupModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

The module depends on the storage module. The template adds it with the option `backup` (on by default) when the database is Postgres or SQL Server. If you want to back up a local database from outside the app, use `coworkee db backup` and `coworkee db restore` of the [CLI](../getting-started/cli.md); they work with every database.

- On Postgres, every table of the model is written with `COPY ... (FORMAT BINARY)`. On SQL Server the rows are written in a compact binary form, without computed and rowversion columns. A manifest records the tables, the last applied migration and the engine.
- If a SQL Server database allows snapshot isolation, as Azure SQL does, all tables are read in one snapshot transaction. Otherwise each table is read as it is at that moment. A backup taken while the app writes may then contain rows whose parent row was added later, and the restore refuses it when it checks the foreign keys. To avoid this, switch on `ALLOW_SNAPSHOT_ISOLATION` or back up while nobody writes.
- A restore replaces every table in one transaction. It refuses a backup made at another migration, with other tables or from the other engine. On SQL Server it switches the foreign keys off, deletes every row, loads the tables with `SqlBulkCopy` (identity values are kept) and checks every foreign key again before the commit.
- You can upload a downloaded zip again, also into another installation, with *Upload backup* or by dropping it on the list. It then appears in the list and is restored like any other backup. An upload without a manifest is refused. Whether the backup fits the database is only checked at the restore.
- Caches are cleared after a restore.
- Backups contain the data of every tenant, so only users of the system tenant with `Backups.Manage` see them; other tenants get `403` (`backup.system_only`). The admin page is *Administration > System > Backups* (`/cw/admin/backups`).
- If the migration or the tables do not match, the restore answers `409` (`backup.mismatch`). The name of an uploaded file must have 1 to 200 characters; the size of the upload is not limited.
- With the [Retention](retention.md) module, the target `backups` deletes old backups together with their zip. The newest backup always stays.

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
    On Postgres the restore loads the tables with `session_replication_role = replica`. This skips the foreign key checks, so the tables can be loaded in any order. The database user needs the right to set it: a superuser, as in the Aspire setup, or a role with that right. On SQL Server the user needs `ALTER` on the tables to switch their foreign keys off and on; the owner of the app's database has it.

The table `cw.DatabaseBackups` is not part of a backup, so the list survives a restore.
