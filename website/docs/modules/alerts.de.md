# Regelalarme

`Coworkee.Alerts` behält die Daten für dich im Blick. Eine Regel wählt ein Entity-Set und eine Bedingung, zum Beispiel *Sendungen, deren Ankunft seit einem Tag überfällig ist, solange keine tatsächliche Ankunft eingetragen ist*, und nennt, wer davon erfährt. Jede Zeile, die die Regel erfüllt, löst einmal einen Alarm aus: Die Empfänger bekommen eine Benachrichtigung in der App und per Mail (wie ihre Benachrichtigungseinstellungen es sagen), der Alarm bleibt offen, bis die Zeile die Regel nicht mehr erfüllt, und kann zwischendurch bestätigt werden.

![Offene Alarme mit Bestätigung](../assets/screenshots/alerts-open-light.webp)

Mit der CLI: `coworkee new Shop --alerts true` oder `coworkee add alerts` (standardmäßig aus; braucht die Benachrichtigungen, die standardmäßig an sind). Von Hand:

```csharp
[DependsOn(typeof(CoworkeeNotificationsModule), typeof(CoworkeeAlertsModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddCoworkeeAlerts(alerts => alerts
            .AddAllEntities()            // jedes Entity-Set der App mit Guid-Id, auch die externer DbContexts
            .Exclude<AuditNote>());      // ...außer diesen
    }
}
```

Statt `AddAllEntities()` kannst du die Sets einzeln mit `Entity<Shipment>()` nennen. Die eigenen Sets der Bibliothek (Benutzer, Dateien, Audit-Einträge) bleiben außen vor. Das Modul hängt von den Modulen Identity, Background Jobs, Benachrichtigungen und OData und vom Outbox-Prozessor ab, die jede generierte App hat. Es legt die Tabellen `cw.AlertRules`, `cw.AlertRuleStates` und `cw.AlertOccurrences` an: Lege danach eine Migration an (`coworkee migrations add AddAlerts`).

## Regeln

Eine Regel hat einen Namen, eine Schwere (Info, Warnung, Kritisch), das Entity-Set, das sie beobachtet, einen Filter und eine Bedingung:

| Bedingung | Eine Zeile löst aus, wenn | Beispiel |
|---|---|---|
| Jede passende Zeile | sie den Filter erfüllt | Aufträge im Status *Angehalten* |
| Überfällig | ein Datum länger als eine Frist zurückliegt, optional solange ein anderes Feld noch leer ist | `Eta` seit 1 Tag überfällig, solange `Ata` leer ist; das `ExpectedDate` eines Meilensteins überfällig, solange `ActualDate` leer ist |
| Keine Aktualisierung (`Stale`) | ein Datum älter als eine Frist ist | `LastEventDateTime` älter als 5 Tage |
| Geändert | ein Feld sich um mehr als eine Frist (Datum) oder einen Betrag (Zahl) geändert hat; ohne beides jede Änderung | `Eta` verschiebt sich um mehr als 2 Tage |

Der Filter ist der Abfrage-Editor der [Datenfilter](../features/data-filters.md): dieselben Felder, Operatoren, Werteingaben und Zeilenauswahlen, als JSON gespeichert und genauso in SQL übersetzt (auch Webhook-Filter nutzen ihn). Felder der Bedingung sind eigene Eigenschaften des Sets; der Filter kann auch verknüpfte Zeilen erreichen (`Customer.Country`).

![Der Regel-Editor mit Live-Vorschau](../assets/screenshots/alerts-editor-dark.webp)

Der Editor zeigt kurz nach jeder Änderung, wie viele Zeilen die Regel jetzt findet und die ersten zehn davon, gelesen mit deinen Berechtigungen. Regeln auf Änderungen zeigen die Zeilen, die den Filter erfüllen; sie lösen aus, wenn sich das Feld ändert.

![Die Bedingung Changed: Rate wird beobachtet, Änderung um mehr als 25, die Live-Vorschau zählt die Zeilen, die den Filter passieren (Mint)](../assets/screenshots/alerts-editor-changed-light.webp){ .shot loading=lazy }

## Wie eine Regel läuft

- **Überfällig, Keine Aktualisierung, Jede passende Zeile** prüft der Job `coworkee-alerts` jede Minute: Jede Regel, deren nächste Prüfung fällig ist (alle 15 Minuten, wenn die Regel nichts anderes sagt), läuft einmal, Mandant für Mandant (nur aktive Mandanten), unter der verteilten Sperre, sodass mehrere Instanzen der API jede Regel einmal prüfen. Jede Regel läuft in einer eigenen Unit of Work unter einer eigenen Sperre: Eine Regel, die fehlschlägt (eine Abfrage läuft in einen Timeout, ein Set ist weg), hält fest warum (*Fehlgeschlagen* im Tab Regeln, der Grund als Tooltip) und wartet das Doppelte ihres Intervalls, dann das Vierfache und so weiter bis zu einem Tag, während die anderen Regeln weiterlaufen. *Jetzt prüfen* im Tab Regeln führt eine Regel sofort aus; prüft der Job sie gerade, antwortet es mit *409* und du versuchst es einen Moment später. Eine Prüfung überschreibt nie eine Regel, die währenddessen gespeichert wurde: Ihr Speichern schlägt fehl, und die Regel läuft in der nächsten Minute mit dem Gespeicherten. Prüfungen schreiben nur den Zustand der Regel (eine eigene Tabelle), nie die Regel und ihre Audit-Stempel.
- **Geändert**-Regeln werden geprüft, wenn sich das Feld ändert. Zeilen, die die App selbst speichert, speisen sie von allein: Ein Speichern, das ein beobachtetes Feld ändert, schreibt in derselben Transaktion ein Signal in die Outbox; nach dem Commit stellt die Outbox einen Hintergrund-Job ein, der die Regeln außerhalb des Outbox-Batches prüft, und der Job-Server wiederholt ihn, wenn eine Regel die Änderung nicht prüfen konnte. Zeilen, die ein anderes System schreibt (ein ERP, das Tracking eines Spediteurs), laufen nie durch das `SaveChanges` der App; ihre Änderungen meldet die App mit `IAlertSignals`, zum Beispiel aus den Nachrichten dieses Systems:

```csharp
internal sealed class CarrierShipmentChangedHandler(IAlertSignals alerts) : IIntegrationEventHandler<ShipmentChanged>
{
    public async Task HandleAsync(ShipmentChanged message, CancellationToken cancellationToken)
    {
        if (message.Property == "Eta")
        {
            // Entity-Set oder Typname; Datum, Zahl oder ISO-Text; ohne Mandant prüfen die Regeln jedes Mandanten auf dem Set
            await alerts.ChangedAsync("Shipments", message.ShipmentId, "Eta", message.OldValue, message.NewValue, cancellationToken);
        }
    }
}
```

Hier ist `ShipmentChanged` ein Integration-Event (`IIntegrationEvent`), das über den [Event-Bus](../fundamentals/events.md) ankommt; ein Consumer eines anderen Brokers ruft `ChangedAsync` genauso auf, in einem eigenen DI-Scope. Werte werden als Typ der Eigenschaft gelesen: Datum, Zahl, Enum (nach Namen) und Text (`00123` einer Text-Eigenschaft bleibt Text). Alarme schreiben sie invariant: Datum in UTC auf die Minute, Zahlen ohne die nachgestellten Nullen der Spaltengenauigkeit (`119`, nicht `119.0000`), damit beide Seiten von *changed from ... to ...* gleich aussehen. `ChangedAsync` wirft eine `AggregateException`, wenn eine Regel die Änderung nicht prüfen konnte; ruf es erneut auf (ein schon ausgelöster Alarm wird nicht doppelt ausgelöst). Eine Änderung ist groß genug, wenn sich ein Datum um mehr als die Frist der Regel verschoben hat (in beide Richtungen) oder eine Zahl um mehr als ihren Betrag; eine Änderung von oder zu einem leeren Wert zählt nur bei Regeln ohne Frist und Betrag. Die Zeile muss den Filter der Regel weiterhin erfüllen.

## Alarme

Pro Regel und Zeile ist höchstens ein Alarm offen (ein eindeutiger Index, sodass zwei Instanzen, die dieselbe Änderung finden, einen schreiben). Die Zeile löst erst wieder aus, nachdem ihr Alarm beendet ist:

- Ein Alarm von **Überfällig**, **Keine Aktualisierung** oder **Jede passende Zeile** endet bei der ersten Prüfung, die die Zeile nicht mehr findet (die tatsächliche Ankunft wurde eingetragen, ein Tracking-Update kam, der Status änderte sich). Bestätigen markiert ihn als gesehen, offen bleibt er bis dahin.
- Ein Alarm von **Geändert** ist ein Ereignis: Er endet mit dem Bestätigen oder von selbst, wenn sich die Zeile `ChangedClearAfter` lang (einen Tag) nicht wieder geändert hat, und die Zeile löst bei ihrer nächsten genügend großen Änderung wieder aus. Solange er offen ist, aktualisieren weitere Änderungen ihn, ohne jemanden erneut zu benachrichtigen.

Die Seite *Monitoring > Alarme* (Berechtigung `Alerts.View`) listet die offenen Alarme mit dem Grund (*Eta war fällig am 2026-12-01 10:00 UTC*), seit wann und wer sie bestätigt hat; markiere mehrere, um sie auf einmal zu bestätigen. Der Tab *Regeln* zeigt jede Regel mit Bedingung, Empfängern, offenen Alarmen und letzter Prüfung (gefundene Zeilen, ein Hinweis, wenn die Obergrenze die Liste abgeschnitten hat, der Fehler, wenn sie fehlschlug); mit `Alerts.Manage` legst du dort Regeln an, bearbeitest, schaltest, prüfst und löschst sie. Der Tab *Verlauf* listet die beendeten Alarme. Jede Änderung einer Regel oder eines Alarms, auf jeder Instanz und von jedem, aktualisiert die Listen jeder offenen Seite.

![Regeln mit ihrer letzten Prüfung](../assets/screenshots/alerts-rules-light.webp)

![Offene Alarme dreier Regeln mit Schweregrad, Zeile, Grund und seit wann (Mint)](../assets/screenshots/alerts-open-mint-light.webp){ .shot loading=lazy }

![Der Tab Verlauf: beendete Alarme mit Beginn, Ende und wer sie bestätigt hat](../assets/screenshots/alerts-history-light.webp){ .shot loading=lazy }

## Empfänger und Benachrichtigungen

Empfänger sind Benutzer, Rollen (mit den Benutzern, die sie direkt oder über eine Gruppe haben) und Gruppen (mit ihren Untergruppen); erreicht werden nur aktive Benutzer des Mandanten der Regel. Beim Speichern einer Regel werden sie geprüft: eine Rolle, die nicht genau so heißt (*Administrator*, während die Rolle *admin* heißt), ein unbekannter oder inaktiver Benutzer oder eine unbekannte Gruppe wird mit 400 abgelehnt und der Empfänger genannt, statt einer Regel, die niemanden benachrichtigt. Die Vorschau prüft sie nicht. Sie bekommen den Benachrichtigungstyp `alert` (*Regelalarme* in ihren Benachrichtigungseinstellungen: in der App, per Mail, aus), außer die Regel nennt einen anderen Typ, den deine App registriert. Die Benachrichtigung sagt *Alarm: {Regel}* und warum (*S-1001: Eta war fällig am 2026-12-01 10:00 UTC*) und führt zum Link der Regel (eine Adresse in der App, `{id}` ist die Id der Zeile, z. B. `/shipments/{id}`: ein Schrägstrich am Anfang, keine Leerzeichen, Tabs oder Zeilenumbrüche). Ohne Link führt sie zur Alarmseite, aber nur für Empfänger mit `Alerts.View`; die anderen bekommen keinen Link, gib Regeln für sie also einen Link auf die Seite der Zeile. Wer aus einer Prüfung mehr als drei neue Alarme bekommt, erhält stattdessen eine Zusammenfassung.

![Alarm-Benachrichtigungen in der Glocke, dunkel (Vampire)](../assets/screenshots/alerts-notifications-dark.webp){ .shot loading=lazy }

## Wer was sieht

Eine Regel wird mit den Berechtigungen ihres **Eigentümers** gelesen, der Person, die sie zuletzt gespeichert hat (wie ein Webhook-Endpunkt): Die Berechtigung ihres Sets, Zeilenfilter, Datenfilter und Mandant gelten, seine Gruppenauswahl schränkt nicht ein. Beim Speichern wird geprüft, dass er das Set und jedes Feld lesen darf, das die Regel nennt (Filter, Datum, leeres Feld, Bezeichnung); eine Regel auf ein vor ihm geschütztes Feld wird abgelehnt, der Editor bietet es nicht an.

Niemand erfährt von Zeilen, die er nicht lesen darf:

- jeder **Empfänger** wird als er selbst geprüft: Er erfährt nur von den neuen Zeilen, die er liest, und nur, wenn er jedes Feld der Regel lesen darf (eine Regel auf `Cost` erreicht nur, wer Kosten sieht, eine Regel über `Customer.Country` nur, wer Kunden liest);
- die **Listen** der Alarmseite zeigen jedem nur Alarme von Zeilen, die er liest, von denen er jedes Feld liest, mit dem der Alarm ausgelöst wurde (ein Alarm behält sein Set und seine Felder, wenn sich die Regel später ändert); Bestätigen lässt die anderen in Ruhe;
- der Tab **Regeln** zeigt Verwaltern (`Alerts.Manage`) jede Regel; Betrachter sehen nur Regeln, deren Set und Felder sie lesen, mit den offenen Alarmen, die sie lesen, und ohne die Zeilenzahlen und Fehler des Eigentümers;
- die **Vorschau** läuft mit den Berechtigungen des Bearbeitenden;
- **Webhook**-Endpunkte bekommen `alert.raised` und `alert.cleared` nur für Zeilen, die ihr Eigentümer liest, und ohne Bezeichnung und Werte, wenn er nicht jedes Feld der Regel lesen darf (siehe unten).

Kann der Eigentümer das Set oder ein Feld nicht mehr lesen (seine Rolle hat sich geändert) oder ist er kein aktiver Benutzer mehr (deaktiviert, gelöscht), hält die Regel an: Ihre letzte Prüfung sagt warum, ihre offenen Alarme bleiben unberührt, bis jemand mit den Rechten sie erneut speichert. Das Löschen eines Benutzers schaltet die Regeln ab, die ihm gehören, und nimmt ihn aus den Empfängern.

## Ereignisse: Webhooks und Workflows

Auslösen und Beenden eines Alarms veröffentlichen die Domain-Events `AlertRaised` und `AlertCleared` über die Outbox, nach dem Commit:

```csharp
public sealed record AlertRaised(Guid OccurrenceId, Guid RuleId, string RuleName, AlertSeverity Severity, string EntityType, Guid EntityId,
    string? Label, string? Value, string? Previous, string? Signal, DateTimeOffset RaisedAt) : IDomainEvent;
```

`EntityType` ist das Entity-Set (bei `AlertCleared` das Set, auf dem der Alarm ausgelöst wurde), `Fields` die Felder, mit denen er ausgelöst wurde. Beide implementieren `IEntityRowEvent` (Coworkee.Domain). Mit [Webhooks](webhooks.md) sind sie die Webhook-Ereignisse `alert.raised` und `alert.cleared` (unter den Domain-Events im Endpunkt-Dialog); ein Endpunkt bekommt sie nur für Zeilen, die sein Eigentümer liest, ohne Bezeichnung und Werte, wenn er nicht jedes Feld in `Fields` lesen darf; `alert.cleared` einer gelöschten Zeile geht ohne Bezeichnung an Eigentümer, die das Set lesen. Eigene Handler reagieren darauf wie auf jedes Domain-Event, z. B. um mit dem *Signal* der Regel (ein freier Name im Tab *Erweitert*) einen Workflow zu starten:

```csharp
internal sealed class EscalateAlerts(IMyWorkflows workflows) : IDomainEventHandler<AlertRaised>
{
    public Task HandleAsync(AlertRaised alert, CancellationToken cancellationToken) =>
        alert.Signal is { } signal ? workflows.StartAsync(signal, alert.EntityType, alert.EntityId, cancellationToken) : Task.CompletedTask;
}
```

## Optionen

`Coworkee:Alerts` in der Konfiguration oder `AddCoworkeeAlerts` im Code:

| Option | Standard | |
|---|---|---|
| `MaxMatchesPerRule` | 5000 | Zeilen einer Regel, die eine Prüfung ansieht; mehr setzen den Hinweis der Regel *mehr Zeilen passen, als eine Prüfung ansieht* |
| `MaxRaisesPerRun` | 200 | neue Alarme pro Regel und Prüfung; der Rest folgt bei den nächsten Prüfungen |
| `MaxRulesPerRun` | 50 | fällige Regeln pro Lauf des Jobs (jede Minute), die am längsten wartenden zuerst |
| `NotificationsPerRecipient` | 3 | mehr neue Alarme aus einer Prüfung ergeben eine Zusammenfassung pro Empfänger |
| `ChangedClearAfter` | 1 Tag | ein Geändert-Alarm, dessen Zeile sich so lange nicht wieder geändert hat, endet von selbst; `null` oder null wartet auf das Bestätigen |
| `PreviewRows` | 10 | Zeilen, die die Vorschau des Editors zeigt |
| `HistoryDays` | 180 | Tage, die das Modul [Aufbewahrung](retention.md) den Verlauf behält (Ziel `alert-history`); ohne es bleibt der Verlauf |

## API

| Methode | Route | Berechtigung |
|---|---|---|
| `GET` | `/api/v1/alerts/rules` | `Alerts.View` |
| `POST`, `PUT`, `DELETE` | `/api/v1/alerts/rules`, `/api/v1/alerts/rules/{id}` | `Alerts.Manage` |
| `POST` | `/api/v1/alerts/rules/{id}/run` | `Alerts.Manage` |
| `GET` | `/api/v1/alerts/sets`, `/api/v1/alerts/fields/{set}` | `Alerts.Manage` |
| `POST` | `/api/v1/alerts/preview` | `Alerts.Manage` |
| `GET` | `/api/v1/alerts/occurrences?open=true&ruleId=&take=` | `Alerts.View` |
| `POST` | `/api/v1/alerts/occurrences/acknowledge` | `Alerts.View` |

Der Client registriert `IAlertsApi` mit den anderen API-Clients; der Seitenschlüssel ist `alerts` (siehe [Anpassen](../ui/customizing.md)).

## Grenzen

- Regeln beobachten Sets mit Guid-`Id`. Felder der Bedingung sind eigene Eigenschaften des Sets (Daten: `DateTimeOffset`, `DateTime` als UTC gelesen, `DateOnly`).
- Eine Prüfung liest höchstens `MaxMatchesPerRule` Zeilen, nach Id sortiert; solange mehr passen, werden offene Alarme jenseits der Liste per Id abgefragt, bevor sie als beendet gelten, neue jenseits davon folgen, sobald die ersten beendet sind.
- Ein Empfänger, dessen Zeilen kein Zeilenfilter einschränkt (ein Administrator, ein Disponent, der alles sieht), kostet keine Abfrage; jeder andere Empfänger eine Abfrage pro 500 neue Zeilen einer Prüfung. Empfänger werden nicht nach ihren Rechten gruppiert: Zeilenfilter können vom Benutzer selbst abhängen.
- Die Listen offen und Verlauf lesen die neuesten 200 Alarme und lassen dann Zeilen weg, die der Betrachter nicht lesen darf.
- Eine andere Instanz erfährt von einer gespeicherten Geändert-Regel innerhalb von 15 Sekunden; bis dahin melden ihre Speichervorgänge das neue Feld nicht. Können die beobachteten Felder nicht gelesen werden (die Tabelle fehlt, die Datenbank ist langsam), geht ein Speichern ohne Signale durch, statt zu scheitern; es wartet höchstens 2 Sekunden auf sie.
- Zeilen von Sets, die mit `AddRealtimeWatch` beobachtet werden, haben keinen alten Wert: Sie speisen Geändert-Regeln nur über `IAlertSignals`.
