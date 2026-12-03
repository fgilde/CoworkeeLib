# Datenbank-Backups

`Coworkee.Backup` sichert die ganze Datenbank als ein Zip im [Dateispeicher](storage.md) und stellt sie wieder her. Das Modul braucht Postgres; bei SQL Server nutzt du dessen eigene Sicherungen, bei SQLite kopierst du die Datei.

![Backup-Seite](../assets/screenshots/backups.png){ .shot }

```csharp
[DependsOn(typeof(CoworkeeBackupModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

Das Modul hängt vom Speichermodul ab. Die Vorlage fügt es mit der Option `backup` (standardmäßig an) hinzu, wenn die Datenbank Postgres ist. Für eine lokale Datenbank außerhalb der App funktionieren `coworkee db backup` und `coworkee db restore` der [CLI](../getting-started/cli.md) mit jeder Datenbank.

- Jede Tabelle des Modells wird mit Postgres `COPY ... (FORMAT BINARY)` geschrieben; ein Manifest hält die Tabellen und die zuletzt angewendete Migration fest.
- Eine Wiederherstellung ersetzt alle Tabellen in einer Transaktion. Sie lehnt Backups ab, die auf einer anderen Migration oder mit anderen Tabellen erstellt wurden.
- Ein heruntergeladenes Zip lässt sich mit *Backup hochladen* oder durch Ablegen auf der Liste wieder hochladen (auch in eine andere Installation): Es erscheint in der Liste und wird wie jedes Backup wiederhergestellt. Ein Upload ohne Manifest wird abgelehnt; ob es zur Datenbank passt, prüft die Wiederherstellung.
- Nach einer Wiederherstellung werden die Caches geleert.
- Backups enthalten alle Mandanten, deshalb sehen sie nur Benutzer des System-Mandanten mit `Backups.Manage`; andere Mandanten bekommen `403` (`backup.system_only`). Die Admin-Seite ist *Administration > System > Backups* (`/cw/admin/backups`).
- Eine Wiederherstellung auf eine andere Migration oder andere Tabellen antwortet `409` (`backup.mismatch`); ein hochgeladener Dateiname braucht 1 bis 200 Zeichen, der Upload selbst hat keine Größengrenze.
- Mit dem Modul [Aufbewahrung](retention.md) löscht das Ziel `backups` alte Backups samt Zip; das neueste Backup bleibt immer.

| Endpunkt | |
|---|---|
| `GET /api/v1/backups` | Liste |
| `POST /api/v1/backups` | erstellen |
| `GET /api/v1/backups/{id}/download` | Zip |
| `POST /api/v1/backups/upload?name=` | Zip hochladen (der Body ist die Datei) |
| `POST /api/v1/backups/{id}/restore` | wiederherstellen |
| `DELETE /api/v1/backups/{id}` | löschen |

!!! warning "Datenbankrechte"
    Die Wiederherstellung lädt Tabellen mit `session_replication_role = replica`, damit Fremdschlüssel beim Laden in beliebiger Reihenfolge nicht geprüft werden. Der Datenbankbenutzer braucht das Recht dazu (Superuser wie im Aspire-Setup oder eine Rolle mit diesem Recht).

Die Tabelle `cw.DatabaseBackups` selbst gehört nicht zum Backup, die Liste übersteht also eine Wiederherstellung.
