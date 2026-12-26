# Datenbank-Backups

`Coworkee.Backup` sichert die ganze Datenbank als ein Zip im [Dateispeicher](storage.md) und stellt sie wieder her. Das Modul arbeitet mit Postgres und SQL Server (auch Azure SQL). Bei SQLite kopierst du einfach die Datei.

![Backup-Seite mit zwei Backups, Upload backup und Create backup, dunkel (Code)](../assets/screenshots/backups-dark.webp){ .shot loading=lazy }

```csharp
[DependsOn(typeof(CoworkeeBackupModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

Das Modul hängt vom Storage-Modul ab. Das Template fügt es mit der Option `backup` (standardmäßig an) hinzu, wenn die Datenbank Postgres oder SQL Server ist. Willst du eine lokale Datenbank von außerhalb der App sichern, nimm `coworkee db backup` und `coworkee db restore` der [CLI](../getting-started/cli.md); sie funktionieren mit jeder Datenbank.

- Auf Postgres wird jede Tabelle des Modells mit `COPY ... (FORMAT BINARY)` geschrieben. Auf SQL Server werden die Zeilen in einer kompakten Binärform geschrieben, ohne berechnete und Rowversion-Spalten. Ein Manifest hält die Tabellen, die zuletzt angewendete Migration und die Engine fest.
- Erlaubt eine SQL-Server-Datenbank Snapshot-Isolation, wie es Azure SQL tut, werden alle Tabellen in einer Snapshot-Transaktion gelesen. Sonst wird jede Tabelle so gelesen, wie sie in diesem Moment ist. Ein Backup, das entsteht, während die App schreibt, kann dann Zeilen enthalten, deren Elternzeile erst später hinzukam, und die Wiederherstellung lehnt es beim Prüfen der Fremdschlüssel ab. Um das zu vermeiden, schalte `ALLOW_SNAPSHOT_ISOLATION` ein oder lege Backups an, während niemand schreibt.
- Eine Wiederherstellung ersetzt alle Tabellen in einer Transaktion. Sie lehnt Backups ab, die mit einer anderen Migration, anderen Tabellen oder der anderen Engine erstellt wurden. Auf SQL Server schaltet sie die Fremdschlüssel ab, löscht alle Zeilen, lädt die Tabellen mit `SqlBulkCopy` (Identity-Werte bleiben erhalten) und prüft vor dem Commit alle Fremdschlüssel erneut.
- Ein heruntergeladenes Zip kannst du mit *Backup hochladen* oder durch Ablegen auf der Liste wieder hochladen, auch in eine andere Installation. Es erscheint dann in der Liste und wird wie jedes andere Backup wiederhergestellt. Ein Upload ohne Manifest wird abgelehnt. Ob das Backup zur Datenbank passt, wird erst bei der Wiederherstellung geprüft.
- Nach einer Wiederherstellung werden die Caches geleert.
- Backups enthalten die Daten aller Mandanten. Deshalb sehen sie nur Benutzer des System-Mandanten mit `Backups.Manage`; andere Mandanten bekommen `403` (`backup.system_only`). Die Admin-Seite ist *Administration > System > Backups* (`/cw/admin/backups`).
- Passen Migration oder Tabellen nicht, antwortet die Wiederherstellung mit `409` (`backup.mismatch`). Der Name einer hochgeladenen Datei muss 1 bis 200 Zeichen haben; die Größe des Uploads ist nicht begrenzt.
- Mit dem Modul [Aufbewahrung](retention.md) löscht das Ziel `backups` alte Backups samt Zip. Das neueste Backup bleibt immer erhalten.

![Die Rückfrage vor einer Wiederherstellung, dunkel (Code)](../assets/screenshots/backups-restore-dark.webp){ .shot loading=lazy }

| Endpunkt | |
|---|---|
| `GET /api/v1/backups` | Liste |
| `POST /api/v1/backups` | erstellen |
| `GET /api/v1/backups/{id}/download` | Zip |
| `POST /api/v1/backups/upload?name=` | Zip hochladen (der Body ist die Datei) |
| `POST /api/v1/backups/{id}/restore` | wiederherstellen |
| `DELETE /api/v1/backups/{id}` | löschen |

!!! warning "Datenbankrechte"
    Auf Postgres lädt die Wiederherstellung die Tabellen mit `session_replication_role = replica`. Dadurch werden Fremdschlüssel nicht geprüft, und die Reihenfolge beim Laden ist egal. Der Datenbankbenutzer muss das setzen dürfen: als Superuser, wie im Aspire-Setup, oder über eine Rolle mit diesem Recht. Auf SQL Server braucht der Benutzer `ALTER` auf den Tabellen, um ihre Fremdschlüssel ab- und einzuschalten; der Eigentümer der App-Datenbank hat es.

Die Tabelle `cw.DatabaseBackups` gehört nicht zum Backup, die Liste bleibt also bei einer Wiederherstellung erhalten.
