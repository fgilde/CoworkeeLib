# Externe APIs

`Coworkee.ExternalApis` (Server) und `Coworkee.Client.Blazor.ExternalApis` (Client) senden Datensätze der App an die APIs anderer Systeme: einen Auftrag an einen Spediteur, eine Rechnung an ein Portal, eine Meldung an eine Behörde. Administratoren legen eine **Verbindung** an (Basisadresse und Anmeldung), ihre **Operationen** (aus einem OpenAPI-Dokument importiert oder von Hand eingetragen) und **Bindungen** einer Operation an ein Entity Set, mit einer Formel pro Parameter und Feld des Inhalts. Benutzer senden dann die ausgewählten Datensätze aus der Liste oder von der Datensatzseite; der Server ruft die API als **Job** im Hintergrund auf, wiederholt, was unterwegs scheitert, fragt bei lang laufender Arbeit nach dem Status und protokolliert jede Anfrage und Antwort.

Es funktioniert mit jedem Entity Set, kompiliert oder [dynamisch](dynamic-entities.md), und braucht keines davon. Ausgehende Aufrufe teilen Schutz und Technik mit den [Webhooks](webhooks.md#schutz-vor-ssrf).

## Einschalten

- **Neue App:** `coworkee new MyApp --external-apis` (*Everything* enthält es).
- **Bestehende App:** `coworkee add externalApis` fügt die Pakete, das Modul, die Client-Registrierung, die Router-Assembly und die Migration `AddExternalApis` hinzu.
- **Von Hand:**

```csharp
// API und Migrationen: Tabellen, Endpunkte, Berechtigungen, der Job-Runner
[DependsOn(typeof(CoworkeeExternalApisModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

```csharp
// WebAssembly-Client: die Seite Externe APIs, das Sendemenü in Listen und auf Datensatzseiten
builder.Services.AddCoworkeeExternalApis(baseAddress);
```

`typeof(Coworkee.Client.Blazor.ExternalApis.ExternalApisClientExtensions).Assembly` kommt in die Assemblies des Routers (`Routes.Assemblies`), dann eine Migration: Sie legt `cw.ExternalApiConnections`, `cw.ExternalApiOperations`, `cw.ExternalApiBindings`, `cw.ExternalApiJobs` und `cw.ExternalApiCalls` an.

## Verbindungen

*Administration → System → Externe APIs*, Tab *Verbindungen* (`ExternalApis.Manage`). Eine Verbindung hat einen **Schlüssel** (`ofd`, Buchstaben, Ziffern, `-` und `_`), einen Titel, eine **Basisadresse** und eine **Anmeldung**:

| Anmeldung | Was gesendet wird |
|---|---|
| Keine | nichts |
| Bearer-Token | `Authorization: Bearer <token>` |
| API-Schlüssel | der Schlüssel in einer Kopfzeile oder einem Abfrageparameter mit dem angegebenen Namen |
| Benutzer und Passwort | `Authorization: Basic ...` |
| OAuth-Client-Credentials | ein Token von der Token-Adresse (Client-ID und -Geheimnis, optional Scope), einmal geholt und bis kurz vor Ablauf behalten |

Das Geheimnis (Token, Schlüssel, Passwort, Client-Geheimnis) wird wie die Geheimnisse der Webhooks mit ASP.NET Core Data Protection geschützt gespeichert und nie wieder angezeigt; ein leeres Feld beim Speichern lässt es unverändert, außer Basisadresse, Service, Token-Adresse oder Anmeldung (Art, Name, Ort des Schlüssels) ändern sich: dann muss das Geheimnis neu eingegeben werden, damit ein gespeichertes Geheimnis nie an ein neues Ziel geht. In Protokollen steht `***`, auch für einen Schlüssel in der Abfrage und für jede Kopfzeile von Anfrage und Antwort, deren Name nach Zugangsdaten aussieht (`Authorization`, `Cookie`, `Set-Cookie`, `...-Token`, `...-Key`). Zugangsdaten gehören an die Verbindung, nicht als feste Kopfzeilenwerte an eine Operation.

Die Basisadresse darf Platzhalter `{setting:Name}` enthalten (oder `{{Name}}`, wie andere Werkzeuge sie schreiben), bei jedem Aufruf durch den Wert einer [Einstellung](settings.md) ersetzt (`https://{setting:Ofd.Host}/v1`) oder, wenn keine Einstellung so heißt, einer [Konstante](dynamic-entities.md#konstanten), die Administratoren mit den dynamischen Entitäten anlegen (`{{OFD_URL}}/v1`: der Wert des Zeitraums, der heute gilt). Einstellungen gehen vor und dürfen nicht verschlüsselt sein; ein Name, der weder Einstellung noch Konstante ist, wird beim Speichern der Verbindung abgelehnt (*There is no setting or constant 'OFD_URL'.*), eine Konstante ohne Wert für heute lässt den Aufruf scheitern (*The constant 'OFD_URL' has no value today.*). Eine Konstante braucht keinen Code: Ein Administrator legt sie unter *Wertelisten → Konstanten* an, auch um die Adresse später zu ändern. Statt einer Adresse kann eine Verbindung einen Service der Seite *Services* nennen: Dessen Adresse gilt, und die Basisadresse wird ein Pfad darunter. Jede Adresse (Basis, Token, aufgelöster Service) durchläuft beim Speichern und bei jedem Aufruf die URL-Prüfung der Webhooks.

Ein lokaler Endpunkt wie `http://127.0.0.1:8799` wird beim Speichern abgelehnt („The address needs https.“, „The address points into a private network.“), wie bei einem Webhook. Um eine Verbindung ohne eigene API auszuprobieren, eine Basisadresse unterhalb des Capture-Listeners von [Midway](../hosting/midway.md) angeben (die Adresse, die der Webhook-Dialog als *An Midway senden* anbietet, mit einem eigenen letzten Segment wie `/carrier`): Der URL-Schutz lässt genau diesen Listener durch, er beantwortet jeden Aufruf mit `200 {"ok":true}`, und Midway zeigt jede Anfrage mit Kopfzeilen und Body. Der Port des Listeners ändert sich mit jedem Start des AppHosts; eine solche Verbindung ist nur zum Ausprobieren.

![Die Verbindungen: Carrier mit API-Schlüssel, an den Capture-Listener von Midway](../assets/screenshots/external-apis-connections-light.webp){ .shot loading=lazy }

![Eine Verbindung zu einer lokalen http-Adresse wird abgelehnt: The address needs https.](../assets/screenshots/external-apis-connection-blocked-dark.webp){ .shot loading=lazy }

## Operationen

Tab *Operationen*. Eine Operation ist ein Aufruf einer Verbindung: **Schlüssel** (Code nennt sie `<verbindung>.<operation>`, etwa `ofd.submit`), Titel, Methode, Pfad unter der Basisadresse und **Parameter**: Name, wohin er gehört (Pfad, Abfrage, Kopfzeile), Pflicht, ein fester Wert. `{name}` im Pfad ist ein Pfadparameter.

**OpenAPI importieren** liest ein OpenAPI-3- oder Swagger-2-Dokument als JSON oder YAML (höchstens 5 MB; externe Verweise werden nicht geladen) und legt eine Operation pro Pfad und Methode an, den Schlüssel aus der `operationId` oder aus Methode und Pfad, mit ihren Pfad-, Abfrage- und Kopfzeilenparametern und den Feldern eines JSON-Inhalts. Ein erneuter Import aktualisiert Operationen mit gleichem Schlüssel und behält ihre Statuseinstellungen, den Idempotenzschlüssel und die festen Werte noch vorhandener Parameter.

Der Dialog nimmt das Dokument auf drei Wegen:

| Quelle | |
|---|---|
| Datei | eine `.json`-, `.yaml`- oder `.yml`-Datei bis 5 MB, im Browser gelesen; der Text bleibt vor dem Import bearbeitbar |
| Adresse | der Server holt das Dokument ab (`ExternalApiImportRequest.Url`): eine absolute Adresse oder ein Pfad wie `/swagger.yaml` unter der Basisadresse der Verbindung (mit ihrem Service und ihren Einstellungen); `{{Name}}` und `{setting:Name}` nehmen den Wert einer Einstellung oder Konstante, wie in der Basisadresse. Der Abruf läuft durch die URL-Prüfung ausgehender Aufrufe (https, keine privaten Netze, erlaubte Ports, keine Weiterleitungen) mit dem Timeout der Webhooks und liest höchstens 5 Millionen Zeichen. *Mit der Verbindung anmelden* (`WithAuth`) schickt die Zugangsdaten der Verbindung mit, nur an den Host ihrer Basisadresse (Schema, Host und Port); für einen anderen Host wird der Import abgelehnt |
| Einfügen | der JSON- oder YAML-Text |

Eine Adresse aus einem anderen Werkzeug wie `{{WAY2OFD_URL}}/API/swagger.yaml` funktioniert unverändert, wenn die App eine Einstellung oder Konstante `WAY2OFD_URL` hat; ist die Basisadresse der Verbindung schon dieses System, genügt `/API/swagger.yaml`.

![OpenAPI von einer Adresse importieren: {{WAY2OFD_URL}}/API/swagger.yaml, mit der Anmeldung der Verbindung (Mint)](../assets/screenshots/external-apis-import-address-light.webp){ .shot loading=lazy }

![OpenAPI aus einer YAML-Datei importieren: Der Text bleibt vor dem Import bearbeitbar, dunkel](../assets/screenshots/external-apis-import-file-dark.webp){ .shot loading=lazy }

![OpenAPI aus eingefügtem YAML importieren](../assets/screenshots/external-apis-import-paste-light.webp){ .shot loading=lazy }

```csharp
// aus Code, wie der Dialog
await dispatcher.SendAsync(new ImportExternalApiOperationsCommand(new ExternalApiImportRequest(connectionId, null, "/API/swagger.yaml", WithAuth: true)), ct);
```

Der **Inhalt** ist einer von:

| Inhalt | Aufrufe | Was gesendet wird |
|---|---|---|
| Kein Inhalt | einer pro Datensatz | nichts |
| Ein Aufruf pro Datensatz | einer pro Datensatz | das Objekt des Datensatzes |
| Ein Aufruf, die Datensätze als Array | einer für alle | `[ {...}, {...} ]` |
| Ein Aufruf, die Datensätze in einem Objekt | einer für alle | `{ "data": { "items": [ ... ] } }` für den Pfad `data.items` |

Pfad-, Abfrage- und Kopfzeilenparameter eines Aufrufs für alle Datensätze nehmen die Werte des ersten Datensatzes.

Die **Antwort** ist entweder **direkt** (die Antwort des Aufrufs ist das Ergebnis) oder **wartet auf das Ergebnis**: Ein Pfad in der Antwort liefert die ID der Arbeit (`id`, `ticket.id`), die Statusadresse (`/jobs/{id}`, `{id}` ist diese ID) fragt der Server ab, bis das Statusfeld einen der Werte für erledigt oder fehlgeschlagen enthält. Die erste Frage kommt nach 10 Sekunden, danach verdoppelt sich die Wartezeit bis 10 Minuten; nach 24 Stunden ohne endgültigen Status scheitert der Job.

**Idempotenzschlüssel senden** fügt dem Aufruf `Idempotency-Key: <Job-ID>` hinzu, bei jedem Versuch dieselbe ID, damit eine API, die das unterstützt, einen wiederholten Aufruf erkennt. Nur dann wird ein POST oder PATCH nach einer Zeitüberschreitung oder einer 5xx-Antwort erneut versucht; ohne ihn scheitert ein POST oder PATCH, der die API erreicht haben kann, sofort (*Erneut senden* wiederholt ihn von Hand). GET, PUT und DELETE werden immer wiederholt, ebenso jeder Aufruf, der nie hinausging (blockiert, keine Verbindung) oder 429 antwortete.

![Eine aus OpenAPI importierte Operation: POST /bookings mit der Kopfzeile X-Depot, ein Aufruf je Datensatz, ein Idempotenzschlüssel](../assets/screenshots/external-apis-operation-dark.webp){ .shot loading=lazy }

Eine Operation kann einer anderen **folgen**: Sobald ein Job jener Operation erfolgreich war, bietet sein Dialog die Folgeoperation an (das Dokument einer Meldung holen, eine Buchung stornieren). Die Folgeoperation bekommt die Ergebnis-ID des Jobs als `id` und die Mitglieder der obersten Ebene des Ergebnisses als Werte ihrer Parameter.

## Bindungen

Tab *Bindungen*. Eine Bindung legt eine Operation unter einem Titel, dem Eintrag des Sendemenüs, auf ein Entity Set (`Orders`, `Customers`, ein dynamisches `Moves`). Ihre **Regeln** geben jedem Ziel eine Formel in der [Formelsprache](dynamic-entities.md#formeln) über den Datensatz: einem Parameter über seinen Namen, einem Feld des Inhalts als `body.<pfad>`:

```text
orderId          = {Number}
body.recipient   = {Customer.Name}
body.total       = round({Total} * 1.19, 2)
X-Reference      = 'APP-' & {Number}
```

Eine Regel liest nur, was der sendende Benutzer lesen darf (Eigenschaften mit Leseberechtigung, Datenfilter, Sets, die er nicht sehen darf), wie die Regeln der [Zuordnungen](dynamic-entities.md#zuordnungen): Eine Regel, die mehr liest, wird beim Speichern abgelehnt, wenn der Speichernde es nicht lesen darf, und ein Senden scheitert mit Datensatz und Grund, wenn der Datensatz nicht gelesen werden kann. Pflicht- und Pfadparameter brauchen eine Regel oder einen festen Wert.

Eine Bindung auf einem kompilierten Set liest dessen Referenzen und Sammlungen genauso ([aus einem kompilierten Set](dynamic-entities.md#aus-einem-kompilierten-set)). Sendungen in einem Aufruf, `items` mit einem Inhalt je Sendung (Operation mit Inhalt *Object*, Elementpfad `items`; höchstens 500 Datensätze je Senden):

```text
body.number      = {Number}
body.pol         = {PortOfLoading.UnLoCode}
body.polName     = {PortOfLoading.Name}
body.pod         = {PortOfDischarge.UnLoCode}
body.mode        = {Mode}
body.containers  = count(children("Containers"))
body.weight      = sum(children("Containers").Weight)
```

```json
{ "items": [ { "number": "S-1", "pol": "DEHAM", "polName": "Hamburg", "pod": "CNSHA", "mode": "Sea", "containers": 2, "weight": 14.5 }, ... ] }
```

Ein Hafen, den der sendende Nutzer nicht sehen darf, ist im Inhalt `null`; ein Nutzer ohne die Berechtigung für Häfen kann mit diesen Regeln nicht senden (das Senden nennt Datensatz und Regel).

![Eine Bindung an Umzüge: eine Formel je Kopfzeile und Body-Feld](../assets/screenshots/external-apis-binding-light.webp){ .shot loading=lazy }

## Senden

Das **Sendemenü** (Wolkensymbol) erscheint in der Liste und auf der Datensatzseite eines Sets nur, wenn es dafür eine Bindung gibt und der Benutzer `ExternalApis.Send` hat. In einer Liste sendet es die ausgewählten Zeilen (höchstens 500), auf einer Datensatzseite diesen Datensatz; die Bestätigung nennt Anzahl und Ziel und sagt, dass es sich nicht rückgängig machen lässt. Jeder Aufruf wird ein Job; eine Meldung sagt, dass die Ergebnisse unter *Externe APIs* erscheinen, das der Menüeintrag *Jobs* öffnet.

Die Liste zeigt das Menü nur bei Tabellen mit Mehrfachauswahl (alle Listen der Bibliothek und der dynamischen Sets haben sie); eine eigene Tabelle der App ohne sie hat dort keine Sendeaktion, die Datensatzseite schon.

## Jobs

Der Tab *Jobs* listet die Jobs: Sender sehen ihre eigenen, `ExternalApis.Manage` alle. Status: *In Warteschlange*, *Läuft*, *Wartet auf das Ergebnis*, *Erfolgreich*, *Fehlgeschlagen*. Der Job-Dialog zeigt das Ergebnis, die Ergebnis-ID, die Datensätze und jeden **Aufruf** (Senden, Statusfrage, Token) mit Anfrage, Antwort, Statuscode und Dauer; Inhalte werden nach 16.000 Zeichen abgeschnitten, Geheimnisse maskiert.

![Die Jobs: gesendete Umzüge, erfolgreich und fehlgeschlagen](../assets/screenshots/external-apis-jobs-dark.webp){ .shot loading=lazy }

- **Wiederholungen.** Ein Aufruf, der unterwegs scheitert (Netzwerk, Zeitüberschreitung, 408, 429, 5xx), wird nach 30 Sekunden erneut versucht, dann nach 60, insgesamt höchstens 3 Versuche; andere Antworten (400, 422, ...) lassen den Job sofort scheitern. Ein POST oder PATCH wird nur mit Idempotenzschlüssel wiederholt (siehe [Operationen](#operationen)). Eine Statusfrage, die bei ihren ersten drei Versuchen 404 oder 425 antwortet, gilt als „noch nicht bekannt“; sie trägt die Kopfzeilenparameter der Operation.
- **Ein Lauf pro Job.** Ein Job wird vor dem Senden beansprucht; ein zweiter Lauf desselben Jobs (eine Warteschlange, die doppelt liefert, der Durchlauf, zwei Server) tut nichts. Ein abgebrochener Lauf scheitert mit seiner Meldung, eine Statusfrage geht später weiter.
- **Liegengebliebene Jobs.** Alle 5 Minuten stellt der Server einen Job erneut in die Warteschlange, der *In Warteschlange* steht oder *Wartet auf das Ergebnis* und sich länger als `MaxDelay` plus 5 Minuten nicht geändert hat (das Einreihen scheiterte nach dem Speichern, ein geplanter Lauf ging mit einem Neustart verloren).
- **Erneut senden** startet einen fehlgeschlagenen Job von vorn mit der Anfrage, mit der er angelegt wurde.
- **Fehler erklären** lässt das [KI-Modell](ai.md) der App den fehlgeschlagenen Aufruf in der Sprache des Benutzers erklären (aus Anfrage, Antwort und Status); ohne KI-Modell gibt es den Knopf nicht.
- Seiten aktualisieren sich live: Der Fortschritt eines Jobs erreicht seinen Sender und die Verwalter, Änderungen an Verbindungen, Operationen und Bindungen jede offene Seite.

![Ein fehlgeschlagener Job: drei Versuche an einen unbekannten Host, jeder Aufruf mit seiner Anfrage, und Erneut senden](../assets/screenshots/external-apis-job-light.webp){ .shot loading=lazy }

## Aus Code und Workflows

```csharp
public sealed class SubmitOrders(IExternalApis externalApis)
{
    public Task<Result<IReadOnlyList<ExternalApiJobDto>>> RunAsync(IEnumerable<OrderDto> orders, CancellationToken ct) =>
        externalApis.SendAsync("ofd.submit", orders, ct);
}
```

`SendAsync(operation, records)` serialisiert jedes Objekt als JSON: Parameter lesen das Mitglied ihres Namens, der Inhalt ist das Objekt (oder alle Objekte, je nach Inhaltsart). `SendAsync(bindingId, ids)` sendet Datensätze über eine Bindung wie das Sendemenü. Beide laufen als aktueller Benutzer mit `ExternalApis.Send` und liefern die Jobs.

Jede Operation ist ein Dispatcher-Request mit `[RequiresPermission]`, also erreichen sie auch der [MCP-Server](mcp.md), der Assistent und Workflows: `GetExternalApiConnectionsQuery`, `SaveExternalApiConnectionCommand`, `DeleteExternalApiConnectionCommand`, `GetExternalApiOperationsQuery`, `SaveExternalApiOperationCommand`, `DeleteExternalApiOperationCommand`, `ImportExternalApiOperationsCommand`, `GetExternalApiBindingsQuery`, `SaveExternalApiBindingCommand`, `DeleteExternalApiBindingCommand`, `GetExternalApiOffersQuery`, `SendExternalApiCommand`, `SendExternalApiRecordsCommand`, `GetExternalApiJobsQuery`, `GetExternalApiJobQuery`, `RetryExternalApiJobCommand`, `StartExternalApiFollowUpCommand`, `ExplainExternalApiJobCommand`. Die Commands mit Zugangsdaten sind keine KI-Werkzeuge.

In einem [Elsa-Workflow](workflows-elsa.md) sendet die Aktivität *Send command* `SendExternalApiRecordsCommand` mit `{"operation": "ofd.submit", "records": [ ... ]}` als der Benutzer, als der sie läuft.

REST unter `/api/v1/external-apis`: `connections`, `operations` (`?connectionId=`), `operations/import`, `bindings` (`?entitySet=`), jeweils mit `POST`, `PUT .../{id}` und `DELETE .../{id}`; `GET offers/{entitySet}`, `POST bindings/{id}/send` (Inhalt: die IDs), `GET jobs` (`?entitySet=&recordId=&take=`), `GET jobs/{id}`, `POST jobs/{id}/retry`, `POST jobs/{id}/explain`, `POST jobs/{id}/follow-up/{operationId}`.

## Berechtigungen und Mandanten

| Berechtigung | Erlaubt |
|---|---|
| `ExternalApis.Send` | das Sendemenü, Senden über Bindungen und aus Code, die eigenen Jobs, deren Wiederholung und Erklärung. Code und Workflows können damit beliebiges JSON an jede Operation des Mandanten senden (`SendExternalApiRecordsCommand`): nur Rollen geben, denen man alle Verbindungen anvertraut |
| `ExternalApis.Manage` | Verbindungen, Operationen, Bindungen und alle Jobs; schließt Send ein |

Verbindungen, Operationen, Bindungen und Jobs gehören einem Mandanten: Jeder Mandant verbindet seine eigenen Systeme mit eigenen Zugangsdaten und sieht nur seine eigenen Jobs.

## Konfiguration

`Coworkee:ExternalApis` in der Konfiguration:

| Option | Standard | |
|---|---|---|
| `MaxAttempts` | `3` | Versuche eines Aufrufs, der unterwegs scheitert, der erste eingeschlossen |
| `FirstRetryDelay` | `00:00:30` | Wartezeit vor dem zweiten Versuch, für jeden weiteren verdoppelt |
| `FirstPollDelay` | `00:00:10` | Wartezeit vor der ersten Statusfrage, für jede weitere verdoppelt |
| `MaxDelay` | `00:10:00` | die längste Wartezeit zwischen Versuchen oder Fragen |
| `PollFor` | `24:00:00` | wie lange der Server nach dem Status fragt, bevor der Job scheitert |
| `LogBodyLimit` | `16000` | Zeichen eines Inhalts, die das Protokoll behält |
| `MostRecords` | `500` | Datensätze eines Sendens |

Der Netzwerkschutz ist der der Webhooks (`Coworkee:Webhooks`: `RequireHttps`, `AllowPrivateNetworks`, `AllowedPorts`, die Zeitüberschreitung), und ihre [Einstellungsseite](webhooks.md#einstellungen) gilt für beide. Wer private Netze für einen Webhook-Test einschaltet, lässt also auch Verbindungen ins innere Netz. Tests gegen einen lokalen Server setzen `RequireHttps=false`, `AllowPrivateNetworks=true` und dessen Port in `AllowedPorts`.

## Grenzen

- Nur JSON-APIs: Inhalte gehen als `application/json` hinaus. Antworten werden bis 1.000.000 Zeichen gelesen und nach Ergebnis-ID und Status durchsucht; das Protokoll behält die ersten `LogBodyLimit`. Eine Adresse mit den Werten des Datensatzes darf 6000 Zeichen haben, ein Inhalt 10.000.000.
- Der OpenAPI-Import nimmt Dokumente bis 5 MB (5 Millionen Zeichen von einer Adresse), keine externen Verweise; eine Adresse wird ohne Weiterleitungen abgerufen.
- Kein eigener Zeitplan: Senden zu einer Zeit oder bei einem Ereignis geht über einen [Workflow](workflows-elsa.md) oder Code.
- Jobs und Aufrufe bleiben, bis sie mit ihrem Mandanten gelöscht werden; eine Aufbewahrungsregel für sie gibt es noch nicht.
- Änderungen an Verbindungen, Operationen und Bindungen werden nicht auf gleichzeitige Bearbeitung geprüft: Das letzte Speichern gewinnt.
