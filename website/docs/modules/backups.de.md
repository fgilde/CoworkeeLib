# Datenbank-Backups

`Coworkee.Backup` sichert die ganze Datenbank als ein Zip im [Dateispeicher](storage.md) und stellt sie wieder her. Das Modul arbeitet mit Postgres und SQL Server (auch Azure SQL); bei SQLite kopierst du die Datei.

![Backup-Seite mit zwei Backups, Upload backup und Create backup, dunkel (Code)](../assets/screenshots/backups-dark.webp){ .shot loading=lazy }

```csharp
[DependsOn(typeof(CoworkeeBackupModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

Das Modul hängt vom Speichermodul ab. Die Vorlage fügt es mit der Option `backup` (standardmäßig an) hinzu, wenn die Datenbank Postgres oder SQL Server ist. Für eine lokale Datenbank außerhalb der App funktionieren `coworkee db backup` und `coworkee db restore` der [CLI](../getting-started/cli.md) mit jeder Datenbank.

- Jede Tabelle des Modells wird mit Postgres `COPY ... (FORMAT BINARY)` geschrieben, auf SQL Server als ihre Zeilen in einer kompakten Binärform (in einer Snapshot-Transaktion gelesen, wenn die Datenbank Snapshot-Isolation erlaubt wie Azure SQL; ohne sie wird jede Tabelle so gelesen, wie sie in dem Moment ist, und eine Sicherung, während die App schreibt, kann Zeilen enthalten, deren Elternzeile erst später kam; die Wiederherstellung lehnt sie dann beim erneuten Prüfen der Fremdschlüssel ab: `ALLOW_SNAPSHOT_ISOLATION` einschalten oder sichern, während niemand schreibt; berechnete und Rowversion-Spalten bleiben weg); ein Manifest hält die Tabellen, die zuletzt angewendete Migration und die Engine fest.
- Eine Wiederherstellung ersetzt alle Tabellen in einer Transaktion. Sie lehnt Backups ab, die auf einer anderen Migration, mit anderen Tabellen oder von der anderen Engine erstellt wurden. Auf SQL Server schaltet sie die Fremdschlüssel ab, löscht alle Zeilen, lädt die Tabellen mit `SqlBulkCopy` (Identity-Werte bleiben) und prüft vor dem Commit jeden Fremdschlüssel wieder.
- Ein heruntergeladenes Zip lässt sich mit *Backup hochladen* oder durch Ablegen auf der Liste wieder hochladen (auch in eine andere Installation): Es erscheint in der Liste und wird wie jedes Backup wiederhergestellt. Ein Upload ohne Manifest wird abgelehnt; ob es zur Datenbank passt, prüft die Wiederherstellung.
- Nach einer Wiederherstellung werden die Caches geleert.
- Backups enthalten alle Mandanten, deshalb sehen sie nur Benutzer des System-Mandanten mit `Backups.Manage`; andere Mandanten bekommen `403` (`backup.system_only`). Die Admin-Seite ist *Administration > System > Backups* (`/cw/admin/backups`).
- Eine Wiederherstellung auf eine andere Migration oder andere Tabellen antwortet `409` (`backup.mismatch`); ein hochgeladener Dateiname braucht 1 bis 200 Zeichen, der Upload selbst hat keine Größengrenze.
- Mit dem Modul [Aufbewahrung](retention.md) löscht das Ziel `backups` alte Backups samt Zip; das neueste Backup bleibt immer.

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
    Auf Postgres lädt die Wiederherstellung Tabellen mit `session_replication_role = replica`, damit Fremdschlüssel beim Laden in beliebiger Reihenfolge nicht geprüft werden. Der Datenbankbenutzer braucht das Recht dazu (Superuser wie im Aspire-Setup oder eine Rolle mit diesem Recht). Auf SQL Server braucht der Benutzer `ALTER` auf den Tabellen (Fremdschlüssel ab- und einschalten), wie der Eigentümer der App-Datenbank es hat.

Die Tabelle `cw.DatabaseBackups` selbst gehört nicht zum Backup, die Liste übersteht also eine Wiederherstellung.
