# Aufbewahrung

`Coworkee.Retention` legt fest, wie lange Daten aufbewahrt werden. Module melden die Datenarten, die ohne Ende wachsen (Audit-Trail, Outbox, Protokolle, gelöschte Datensätze, Dateien, Tokens). Ein nächtlicher Job löscht, was älter ist als die Tage, die für die Datenart eingestellt sind. Auf der Admin-Seite *Aufbewahrung* (`/cw/admin/retention`) stellst du die Tage ein und kannst sofort löschen.

Neue Apps enthalten das Modul (Option `retention` in Template, CLI und Studio, standardmäßig an). So fügst du es von Hand hinzu:

```csharp
[DependsOn(typeof(CoworkeeRetentionModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

Das Modul hängt von den Modulen Settings und Background Jobs ab und bringt die Tabelle `cw.RetentionRuns` (letzter Lauf pro Datenart) mit: **Lege eine Migration an**, wenn du es in eine bestehende App aufnimmst.

## Datenarten

Jede Datenart wird über alle Mandanten hinweg gelöscht. Ein Update der Bibliothek beginnt nie von selbst zu löschen: Was bisher unbegrenzt aufbewahrt wurde, bleibt es, bis jemand Tage einstellt. Es gibt nur zwei Ausnahmen. Das Zustellprotokoll der Webhooks behält seine 30 Tage, und abgelaufene Zugriffstokens sowie Anhänge endgültig gelöschter Datensätze werden nach einem Tag entfernt (sie nützen niemandem mehr).

| Schlüssel | Modul | Daten | Alter nach | Standard |
|---|---|---|---|---|
| `audit` | Retention | Audit-Trail (`cw.AuditEntries`) | `OccurredAt` | nie |
| `snapshots` | Retention | ältere Revisionen versionierter Entities (`cw.EntitySnapshots`), die neueste jeder Entity bleibt | `CreatedAt` | nie |
| `outbox` | Retention | verarbeitete Outbox-Nachrichten, ausstehende bleiben | `ProcessedAt` | nie |
| `access-tokens` | Retention | abgelaufene anonyme Tokens: temporäre Dateilinks, Export-Downloads | `ExpiresAt` | 1 Tag |
| `security-events` | Retention | das [Sicherheitsprotokoll](auditing.md#sicherheitsprotokoll) (`cw.SecurityEvents`) | `At` | 365 Tage |
| `request-log` | Auditing | das [Request-Log](auditing.md#request-log) (`cw.RequestLog`) | `At` | 30 Tage |
| `soft-deleted` | Retention | jeder weich gelöschte Typ des Modells außer Dateien | `DeletedAt` | nie |
| `inbox` | EventBus | verarbeitete Integrations-Events (`cw.InboxMessages`) | `ProcessedAt` | nie |
| `ai-tool-calls` | Ai | Audit der Tool-Aufrufe | `At` | nie |
| `ai-sessions` | Ai | Unterhaltungen mit dem KI-Assistenten samt Nachrichten | `UpdatedAt` | nie |
| `webhook-deliveries` | Webhooks | Zustellprotokoll ohne ausstehende Zustellungen | `CreatedAt` | `LogRetentionDays` (30) |
| `mail-log` | Mailing | gesendete, fehlgeschlagene und übersprungene Mails | `QueuedAt` | nie |
| `notifications` | Notifications | In-App-Benachrichtigungen | `CreatedAt` | nie |
| `data-transfer-jobs` | OData | beendete Importe und Exporte mit ihren Dateien | `FinishedAt` | nie |
| `orphaned-attachments` | Files | [Anhänge an Datensätzen](attachments.md), deren Datensatz endgültig weg ist, mit ihren Blobs | `CreatedAt` | 1 Tag |
| `deleted-files` | Files | weich gelöschte Dateien mit ihren Blobs, danach leere weich gelöschte Ordner | `DeletedAt` | nie |
| `backups` | Backup | Datenbank-Backups mit ihrer ZIP-Datei, das neueste Backup bleibt immer | `CreatedAt` | nie |
| `auth-tokens` | AuthServer | was der Prune von OpenIddict entfernt: Tokens, die weder gültig noch inaktiv sind, zu einer ungültigen Autorisierung gehören oder abgelaufen sind; Autorisierungen ohne Tokens, die ungültig oder ad hoc sind | Erstellung | nie |

- `audit`: Entity-Historie und Wiederherstellen lesen den Audit-Trail. Ältere Änderungen lassen sich dann nicht mehr anzeigen oder rückgängig machen.
- `snapshots`: Versionshistorie und Wiederherstellen versionierter Entities (etwa Mail-Vorlagen) lesen sie; ältere Versionen lassen sich dann nicht mehr anzeigen oder wiederherstellen.
- `soft-deleted`: Jeder konkrete weich gelöschte Typ des Modells wird bereinigt, einer nach dem anderen, auch unter einer Wurzel, die nicht weich gelöscht wird. Ein Typ in einer Table-per-Hierarchy löscht genau seine eigenen Zeilen. Manche Typen lassen sich nicht löschen: Ein Fremdschlüssel hält sie noch fest (ein weich gelöschter Besitzer, dessen Kinder bleiben), oder EF kann sie nicht in Masse löschen (Table per Type). Der Lauf meldet das als Fehler und macht mit dem nächsten Typ weiter. Typen, die mit `AddRetentionOwnedType<T>()` registriert sind, und ihre abgeleiteten Typen werden ausgelassen.
- `access-tokens`: die Tokens temporärer [Datei- und Anhang-Links](files.md#temporare-links) und von Export-Downloads (`cw.AccessTokens`). Ohne das Retention-Modul werden abgelaufene Tokens gelöscht, sobald ein anderes Token eingelöst wird.
- `deleted-files`: Ein Blob, der sich nicht löschen lässt, hält den Lauf nicht auf; er wird geloggt und im Fehler des Laufs genannt (die Zeile ist dann schon weg).
- `auth-tokens`: Der Prune von OpenIddict löscht 1000 Zeilen pro Anweisung. Die Zählung lässt Autorisierungen aus, die erst im selben Prune ihre letzten Tokens verlieren.
- `data-transfer-jobs`: Ein Import, dessen Job weg ist, lässt sich nicht mehr rückgängig machen.

Neue Apps aus dem Template starten mit technischen Standards in `src/MyApp.Api/appsettings.json`: `outbox`, `inbox` und `auth-tokens` 14 Tage, `data-transfer-jobs` 30 Tage.

## Einstellungen

Jede Datenart hat die globale Einstellung `Retention.{key}.Days` (leer oder `0`: alles behalten; höchstens 36500). Die Einstellungen stehen auf der Admin-Seite *Aufbewahrung*, nicht in den Einstellungs-Tabs. Der Standard kommt vom Modul oder aus der Konfiguration:

```json
{
  "Coworkee": {
    "Settings": {
      "Defaults": {
        "Retention.audit.Days": "365",
        "Retention.mail-log.Days": "90"
      }
    }
  }
}
```

Das Webhook-Modul liest `Coworkee:Webhooks:LogRetentionDays` weiterhin als Standard von `Retention.webhook-deliveries.Days`. Hosts ohne das Retention-Modul behalten die bisherige tägliche Bereinigung des Webhook-Protokolls. Mit dem Modul tut diese Bereinigung nichts; stattdessen löscht der nächtliche Retention-Job.

## Die Admin-Seite

*Monitoring → Aufbewahrung*, für Benutzer des System-Mandanten mit `Retention.Manage` (Administratoren bekommen sie wie jede andere Berechtigung). Eine Zeile pro Datenart:

- **Behalten (Tage)**: leer behält alles; schon beim Tippen zählt *Betroffen jetzt*, was diese Tage löschen würden. *Speichern* speichert alle geänderten Zeilen.
- **Letzter Lauf**: wann er lief, wie viele Zeilen er gelöscht hat und gegebenenfalls sein Fehler. Eine laufende Zeile zeigt einen Fortschrittsbalken. Die Seite fragt alle 2 Sekunden den Laufzustand ab (`?counts=false`, ohne Zählung) und zählt neu, sobald der Lauf fertig ist.
- **Jetzt löschen** arbeitet nur mit den gespeicherten Tagen: Solange eine Zeile ungespeicherte Änderungen hat, ist die Schaltfläche deaktiviert (*Erst speichern*). Sie nennt die Anzahl der Zeilen und fragt nach (*12.480 Einträge älter als 365 Tage löschen?*), dann läuft das Löschen als Hintergrundjob. Das Log und die Tabelle halten fest, wer ihn gestartet hat.

Der Abschnitt *Aufbewahrung* der Systemstatus-Seite (`/cw/admin/system-status`) zeigt den letzten Lauf und die Fehler jeder Datenart.

| Endpunkt | |
|---|---|
| `GET /api/v1/retention` | Datenarten mit Tagen, Standard (nach der Konfiguration), betroffenen Zeilen, letztem Lauf; `?counts=false` lässt die Zählung weg |
| `GET /api/v1/retention/{key}/count?days=N` | Zeilen älter als `N` Tage (1 bis 36500) |
| `PUT /api/v1/retention` | `{ "audit": 365, "mail-log": null }` speichert die Tage (höchstens 36500; `null` oder `0` behält alles) |
| `POST /api/v1/retention/{key}/run` | Body `{ "days": N }` (1 bis 36500): `202` und ein Hintergrundjob, `409`, solange der Schlüssel läuft |

Alle brauchen `Retention.Manage` und den System-Mandanten (sonst `403` mit `retention.system_only`).

## Eigene Datenart

Implementiere `IRetentionTarget` und registriere es. Die Datenart erscheint dann auf der Seite und im nächtlichen Lauf.

```csharp
internal sealed class SensorReadingRetention(CoworkeeDbContext db) : IRetentionTarget
{
    public string Key => "sensor-readings";

    public string Title => "Sensor readings";   // englischer Text, zugleich Lokalisierungs-Key

    public string? Description => "Raw readings of the devices; the daily sums stay.";

    public int? DefaultDays => null;            // null: alles behalten, bis jemand Tage einstellt

    public Task<long> CountAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        Older(before).LongCountAsync(cancellationToken);

    public Task<long> DeleteAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        Older(before).OrderBy(r => r.At).ExecuteDeleteInBatchesAsync(cancellationToken);

    private IQueryable<SensorReading> Older(DateTimeOffset before) =>
        db.Set<SensorReading>().IgnoreQueryFilters().Where(r => r.At < before);
}

services.AddRetentionTarget<SensorReadingRetention>();
```

- Über alle Mandanten löschen: `IgnoreQueryFilters()`.
- `ExecuteDeleteInBatchesAsync` (`Coworkee.Infrastructure.Persistence`) löscht 1000 Zeilen pro Anweisung, damit keine Anweisung eine große Tabelle lange sperrt. Wie jedes `ExecuteDelete` umgeht es den Change Tracker: kein Audit-Eintrag, keine Realtime-Nachricht.
- Zeilen mit Blob: erst die Zeile löschen, dann den Blob.
- Wenn dein Target einen weich gelöschten Typ selbst aufräumt, nimm den Typ mit `services.AddRetentionOwnedType<T>()` aus `soft-deleted` heraus.
- Hat ein Target manche Zeilen gelöscht, andere aber nicht löschen können, wirft es `RetentionIncompleteException(deleted, message)`; der Lauf hält beides fest.

## Job und Grenzen

`coworkee-retention` läuft nach `Coworkee:Retention:Cron` (Standard `41 2 * * *`, UTC). Der Job arbeitet die Datenarten mit eingestellten Tagen nacheinander ab, jede in einem eigenen Scope. Ein Fehler wird im Lauf vermerkt und hält die anderen nicht auf.

Ist ein Lauf mit seinem Prozess abgestürzt, wird er nach zwei Stunden aufgegeben, und ein anderer Lauf kann übernehmen. Jede Reservierung hat ihr eigenes Token. Wird der erste Lauf doch noch fertig, gibt er deshalb nie die Reservierung des Laufs frei, der übernommen hat.

- Die Tage gelten systemweit; je Mandant lassen sich keine anderen Tage einstellen.
- Es gibt kein Archiv: Gelöschte Daten sind weg.
- Die Job-Historie von Hangfire und die Instanzen von Elsa haben eigene Ablaufzeiten und stehen nicht auf der Seite; nie gesendete Chat-Anhänge werden weiterhin stündlich bereinigt.
