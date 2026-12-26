# Externe APIs

`Coworkee.ExternalApis` (Server) und `Coworkee.Client.Blazor.ExternalApis` (Client) senden Datensätze der App an die APIs anderer Systeme: einen Auftrag an einen Spediteur, eine Rechnung an ein Portal, eine Meldung an eine Behörde. Administratoren richten das in drei Schritten ein:

- eine **Verbindung** mit Basisadresse und Anmeldung,
- ihre **Operationen**, aus einem OpenAPI-Dokument importiert oder von Hand eingetragen,
- **Bindungen** einer Operation an ein Entity-Set, mit einer Formel pro Parameter und Feld des Inhalts.

Benutzer senden dann die ausgewählten Datensätze aus der Liste oder einen einzelnen von seiner Datensatzseite. Der Server ruft die API als **Job** im Hintergrund auf. Er wiederholt Aufrufe, die unterwegs scheitern, fragt bei lang laufender Arbeit nach dem Status und protokolliert jede Anfrage und Antwort.

Das funktioniert mit jedem Entity-Set, kompiliert oder [dynamisch](dynamic-entities.md); das Modul für dynamische Entitäten brauchst du dafür nicht. Für ausgehende Aufrufe gilt derselbe Schutz wie bei den [Webhooks](webhooks.md#schutz-vor-ssrf).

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

Füge `typeof(Coworkee.Client.Blazor.ExternalApis.ExternalApisClientExtensions).Assembly` zu den Assemblies des Routers hinzu (`Routes.Assemblies`). Lege dann eine Migration an; sie bringt `cw.ExternalApiConnections`, `cw.ExternalApiOperations`, `cw.ExternalApiBindings`, `cw.ExternalApiJobs` und `cw.ExternalApiCalls`.

## Verbindungen

Verbindungen findest du im Reiter *Verbindungen* unter *Administration → System → Externe APIs* (`ExternalApis.Manage`). Eine Verbindung hat einen **Schlüssel** (etwa `ofd`; Buchstaben, Ziffern, `-` und `_`), einen Titel, eine **Basisadresse** und eine **Anmeldung**:

| Anmeldung | Was gesendet wird |
|---|---|
| Keine | nichts |
| Bearer-Token | `Authorization: Bearer <token>` |
| API-Schlüssel | der Schlüssel in einer Kopfzeile oder einem Abfrageparameter mit dem angegebenen Namen |
| Benutzer und Passwort | `Authorization: Basic ...` |
| OAuth-Client-Credentials | ein Token von der Token-Adresse (Client-ID und -Geheimnis, optional Scope), einmal geholt und bis kurz vor dem Ablauf wiederverwendet |

Das Geheimnis (Token, Schlüssel, Passwort, Client-Geheimnis) wird wie die Geheimnisse der Webhooks mit ASP.NET Core Data Protection geschützt gespeichert und nie wieder angezeigt. Lässt du das Feld beim Speichern leer, bleibt das Geheimnis, wie es ist. Änderst du Basisadresse, Service, Token-Adresse oder Anmeldung (Art, Name oder Ort des Schlüssels), musst du es neu eingeben, damit ein gespeichertes Geheimnis nie an ein neues Ziel geht.

Protokolle zeigen statt des Geheimnisses `***`, auch bei einem Schlüssel in der Abfrage. Dasselbe gilt für jede Kopfzeile von Anfrage und Antwort, deren Name nach Zugangsdaten aussieht (`Authorization`, `Cookie`, `Set-Cookie`, `...-Token`, `...-Key`). Trag Zugangsdaten an der Verbindung ein und nicht als feste Kopfzeilenwerte einer Operation.

Die Basisadresse darf Platzhalter enthalten, geschrieben als `{setting:Name}` oder, wie in anderen Werkzeugen, als `{{Name}}`. Sie werden bei jedem Aufruf ersetzt:

- zuerst durch den Wert einer [Einstellung](settings.md) (`https://{setting:Ofd.Host}/v1`), die nicht verschlüsselt sein darf;
- gibt es keine solche Einstellung, durch den Wert einer [Konstante](dynamic-entities.md#konstanten), die Administratoren mit den dynamischen Entitäten anlegen (`{{OFD_URL}}/v1`). Es gilt der Wert des Zeitraums, in den der heutige Tag fällt.

Ist ein Name weder Einstellung noch Konstante, lässt sich die Verbindung nicht speichern (*There is no setting or constant 'OFD_URL'.*). Hat eine Konstante für heute keinen Wert, scheitert der Aufruf (*The constant 'OFD_URL' has no value today.*). Eine Konstante braucht keinen Code: Administratoren legen sie unter *Wertelisten → Konstanten* an und können die Adresse dort später ändern.

Statt einer Adresse kann eine Verbindung einen Service der Seite *Dienste* nennen. Dann gilt dessen Adresse, und die Basisadresse wird zu einem Pfad darunter. Jede Adresse (Basis, Token, aufgelöster Service) durchläuft die URL-Prüfung der Webhooks, beim Speichern und bei jedem Aufruf.

Wie bei einem Webhook wird ein lokaler Endpunkt wie `http://127.0.0.1:8799` beim Speichern abgelehnt („The address needs https.“, „The address points into a private network.“).

Um eine Verbindung ohne eigene API auszuprobieren, nimm den Capture-Listener von [Midway](../hosting/midway.md). Verwende die Adresse, die der Webhook-Dialog als *An Midway senden* anbietet, und häng ein eigenes letztes Segment wie `/carrier` an. Für diesen Listener macht die URL-Prüfung eine Ausnahme. Er beantwortet jeden Aufruf mit `200 {"ok":true}`, und Midway zeigt jede Anfrage mit Kopfzeilen und Body. Der Port des Listeners ändert sich mit jedem Start des AppHosts, eine solche Verbindung eignet sich also nur zum Ausprobieren.

![Die Verbindungen: Carrier mit API-Schlüssel, an den Capture-Listener von Midway](../assets/screenshots/external-apis-connections-light.webp){ .shot loading=lazy }

![Eine Verbindung zu einer lokalen http-Adresse wird abgelehnt: The address needs https.](../assets/screenshots/external-apis-connection-blocked-dark.webp){ .shot loading=lazy }

## Operationen

Eine Operation (Reiter *Operationen*) ist ein Aufruf einer Verbindung. Sie hat einen **Schlüssel**, einen Titel, eine Methode, einen Pfad unter der Basisadresse und **Parameter**. Im Code sprichst du sie als `<verbindung>.<operation>` an, etwa `ofd.submit`. Ein Parameter hat einen Namen und einen Ort (Pfad, Abfrage, Kopfzeile); er kann Pflicht sein und einen festen Wert haben. `{name}` im Pfad ist ein Pfadparameter.

**OpenAPI importieren** liest ein OpenAPI-3- oder Swagger-2-Dokument als JSON oder YAML (höchstens 5 MB; externe Verweise werden nicht geladen). Es legt pro Pfad und Methode eine Operation an, mit den Pfad-, Abfrage- und Kopfzeilenparametern und den Feldern eines JSON-Inhalts. Der Schlüssel kommt aus der `operationId`, ohne sie aus Methode und Pfad. Importierst du erneut, werden Operationen mit gleichem Schlüssel aktualisiert. Sie behalten ihre Statuseinstellungen, den Idempotenzschlüssel und die festen Werte der Parameter, die es noch gibt.

Der Dialog nimmt das Dokument auf drei Wegen an:

| Quelle | |
|---|---|
| Datei | eine `.json`-, `.yaml`- oder `.yml`-Datei bis 5 MB, im Browser gelesen; der Text bleibt vor dem Import bearbeitbar |
| Adresse | der Server holt das Dokument ab (`ExternalApiImportRequest.Url`). Nimm eine absolute Adresse oder einen Pfad wie `/swagger.yaml` unter der Basisadresse der Verbindung (mit ihrem Service und ihren Einstellungen). `{{Name}}` und `{setting:Name}` stehen wie in der Basisadresse für eine Einstellung oder Konstante. Der Abruf läuft durch die URL-Prüfung ausgehender Aufrufe (https, keine privaten Netze, erlaubte Ports, keine Weiterleitungen) mit dem Timeout der Webhooks und liest höchstens 5 Millionen Zeichen. *Mit der Verbindung anmelden* (`WithAuth`) schickt die Zugangsdaten der Verbindung mit, aber nur an den Host ihrer Basisadresse (Schema, Host und Port); für einen anderen Host wird der Import abgelehnt |
| Einfügen | der JSON- oder YAML-Text |

Eine Adresse aus einem anderen Werkzeug wie `{{WAY2OFD_URL}}/API/swagger.yaml` funktioniert unverändert, wenn die App eine Einstellung oder Konstante `WAY2OFD_URL` hat. Zeigt die Basisadresse der Verbindung schon auf dieses System, genügt `/API/swagger.yaml`.

![OpenAPI von einer Adresse importieren: {{WAY2OFD_URL}}/API/swagger.yaml, mit der Anmeldung der Verbindung (Mint)](../assets/screenshots/external-apis-import-address-light.webp){ .shot loading=lazy }

![OpenAPI aus einer YAML-Datei importieren: Der Text bleibt vor dem Import bearbeitbar, dunkel](../assets/screenshots/external-apis-import-file-dark.webp){ .shot loading=lazy }

![OpenAPI aus eingefügtem YAML importieren](../assets/screenshots/external-apis-import-paste-light.webp){ .shot loading=lazy }

```csharp
// aus Code, wie der Dialog
await dispatcher.SendAsync(new ImportExternalApiOperationsCommand(new ExternalApiImportRequest(connectionId, null, "/API/swagger.yaml", WithAuth: true)), ct);
```

Für den **Inhalt** gibt es vier Arten:

| Inhalt | Aufrufe | Was gesendet wird |
|---|---|---|
| Kein Inhalt | einer pro Datensatz | nichts |
| Ein Aufruf pro Datensatz | einer pro Datensatz | das Objekt des Datensatzes |
| Ein Aufruf, die Datensätze als Array | einer für alle | `[ {...}, {...} ]` |
| Ein Aufruf, die Datensätze in einem Objekt | einer für alle | `{ "data": { "items": [ ... ] } }` für den Pfad `data.items` |

Sendet ein Aufruf alle Datensätze, bekommen seine Pfad-, Abfrage- und Kopfzeilenparameter die Werte des ersten Datensatzes.

Die **Antwort** ist entweder **direkt**, die Antwort des Aufrufs ist also das Ergebnis, oder die Operation **wartet auf das Ergebnis**. Dann liefert ein Pfad in der Antwort die ID der Arbeit (`id`, `ticket.id`). Der Server fragt die Statusadresse ab (`/jobs/{id}`, wobei `{id}` diese ID ist), bis das Statusfeld einen der Werte für erledigt oder fehlgeschlagen enthält. Er fragt zum ersten Mal nach 10 Sekunden und verdoppelt danach die Wartezeit bis auf 10 Minuten. Nach 24 Stunden ohne endgültigen Status scheitert der Job.

**Idempotenzschlüssel senden** fügt dem Aufruf `Idempotency-Key: <Job-ID>` hinzu. Die ID ist bei jedem Versuch dieselbe, so erkennt eine API, die den Header unterstützt, einen wiederholten Aufruf. Nur mit diesem Schlüssel wird ein POST oder PATCH nach einer Zeitüberschreitung oder einer 5xx-Antwort erneut versucht. Ohne ihn scheitert ein POST oder PATCH, der die API erreicht haben könnte, sofort, und *Erneut senden* wiederholt ihn von Hand. GET, PUT und DELETE werden immer wiederholt, ebenso jeder Aufruf, der gar nicht erst gesendet wurde (blockiert, keine Verbindung) oder mit 429 beantwortet wurde.

![Eine aus OpenAPI importierte Operation: POST /bookings mit der Kopfzeile X-Depot, ein Aufruf je Datensatz, ein Idempotenzschlüssel](../assets/screenshots/external-apis-operation-dark.webp){ .shot loading=lazy }

Eine Operation kann einer anderen **folgen**. Sobald ein Job der ersten Operation erfolgreich war, bietet sein Dialog die Folgeoperation an, zum Beispiel um das Dokument einer Meldung zu holen oder eine Buchung zu stornieren. Die Folgeoperation bekommt die Ergebnis-ID des Jobs als `id` und die Mitglieder der obersten Ebene des Ergebnisses als Werte für ihre Parameter.

## Bindungen

Eine Bindung (Reiter *Bindungen*) macht eine Operation auf einem Entity-Set verfügbar (`Orders`, `Customers`, ein dynamisches `Moves`). Ihr Titel ist der Eintrag im Sendemenü. Ihre **Regeln** geben jedem Ziel eine Formel in der [Formelsprache](dynamic-entities.md#formeln), die aus dem Datensatz berechnet wird. Einen Parameter sprichst du über seinen Namen an, ein Feld des Inhalts als `body.<pfad>`:

```text
orderId          = {Number}
body.recipient   = {Customer.Name}
body.total       = round({Total} * 1.19, 2)
X-Reference      = 'APP-' & {Number}
```

Wie die Regeln der [Zuordnungen](dynamic-entities.md#zuordnungen) liest eine Regel nur, was der sendende Benutzer lesen darf: Leseberechtigungen von Eigenschaften, Datenfilter und die Leseberechtigung der Sets gelten. Eine Bindung mit einer Regel, die mehr liest, kann nur speichern, wer das auch lesen darf. Lässt sich ein Datensatz beim Senden nicht lesen, scheitert das Senden und nennt Datensatz und Grund. Pflicht- und Pfadparameter brauchen eine Regel oder einen festen Wert.

Eine Bindung auf einem kompilierten Set liest Referenzen und Sammlungen genauso ([aus einem kompilierten Set](dynamic-entities.md#aus-einem-kompilierten-set)). Das folgende Beispiel sendet Sendungen in einem Aufruf, mit einem Eintrag je Sendung in `items`. Die Operation hat den Inhalt *Object* und den Elementpfad `items`; auf einmal lassen sich höchstens 500 Datensätze senden:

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

Darf der sendende Benutzer einen Hafen nicht sehen, steht im Inhalt `null`. Ohne die Berechtigung für Häfen kann ein Benutzer mit diesen Regeln gar nicht senden; die Fehlermeldung nennt Datensatz und Regel.

![Eine Bindung an Umzüge: eine Formel je Kopfzeile und Body-Feld](../assets/screenshots/external-apis-binding-light.webp){ .shot loading=lazy }

## Senden

Das **Sendemenü** (Wolkensymbol) erscheint in der Liste und auf der Datensatzseite eines Sets, wenn es dafür eine Bindung gibt und der Benutzer `ExternalApis.Send` hat. In einer Liste sendet es die ausgewählten Zeilen (höchstens 500), auf einer Datensatzseite diesen Datensatz. Die Bestätigung zeigt Anzahl und Ziel und warnt, dass sich das Senden nicht rückgängig machen lässt. Jeder Aufruf wird zu einem Job. Eine Meldung sagt danach, dass die Ergebnisse unter *Externe APIs* erscheinen; der Menüeintrag *Jobs* öffnet diese Seite.

In Listen erscheint das Menü nur, wenn die Tabelle Mehrfachauswahl hat; bei allen Listen der Bibliothek und der dynamischen Sets ist das so. Hat eine eigene Tabelle deiner App keine, können Benutzer trotzdem von der Datensatzseite aus senden.

## Jobs

Der Reiter *Jobs* führt die Jobs auf. Absender sehen ihre eigenen, Benutzer mit `ExternalApis.Manage` alle. Der Status ist *In Warteschlange*, *Läuft*, *Wartet auf das Ergebnis*, *Erfolgreich* oder *Fehlgeschlagen*. Der Job-Dialog zeigt das Ergebnis, die Ergebnis-ID, die Datensätze und jeden **Aufruf** (Senden, Statusfrage, Token) mit Anfrage, Antwort, Statuscode und Dauer. Inhalte werden nach 16.000 Zeichen abgeschnitten, Geheimnisse maskiert.

![Die Jobs: gesendete Umzüge, erfolgreich und fehlgeschlagen](../assets/screenshots/external-apis-jobs-dark.webp){ .shot loading=lazy }

- **Wiederholungen.** Ein Aufruf, der unterwegs scheitert (Netzwerk, Zeitüberschreitung, 408, 429, 5xx), wird nach 30 Sekunden erneut versucht, dann nach 60, insgesamt höchstens 3 Mal. Jeder andere Fehler (400, 422, ...) lässt den Job sofort scheitern. Ein POST oder PATCH wird nur mit Idempotenzschlüssel wiederholt (siehe [Operationen](#operationen)). Wird eine Statusfrage in ihren ersten drei Versuchen mit 404 oder 425 beantwortet, gilt das als „noch nicht bekannt“. Statusfragen werden mit den Kopfzeilenparametern der Operation gesendet.
- **Ein Lauf pro Job.** Ein Lauf reserviert seinen Job, bevor er etwas sendet. Ein zweiter Lauf desselben Jobs tut nichts, egal ob er von einer Warteschlange kommt, die doppelt liefert, vom regelmäßigen Durchlauf oder von einem anderen Server. Bricht ein Lauf ab, scheitert der Job mit der Fehlermeldung; eine Statusfrage wird später fortgesetzt.
- **Hängende Jobs.** Alle 5 Minuten sucht der Server nach Jobs, die in der Warteschlange stehen oder auf das Ergebnis warten und sich länger als `MaxDelay` plus 5 Minuten nicht geändert haben, und stellt sie erneut ein. Dazu kommt es, wenn das Einreihen nach dem Speichern scheiterte oder ein geplanter Lauf bei einem Neustart verloren ging.
- **Erneut senden** startet einen fehlgeschlagenen Job von vorn, mit seiner ursprünglichen Anfrage.
- **Fehler erklären** lässt das [KI-Modell](ai.md) der App den fehlgeschlagenen Aufruf in der Sprache des Benutzers erklären, anhand von Anfrage, Antwort und Status. Ohne KI-Modell ist die Schaltfläche ausgeblendet.
- **Live-Updates.** Absender und Verwalter sehen den Fortschritt eines Jobs live. Änderungen an Verbindungen, Operationen und Bindungen erreichen jede offene Seite.

![Ein fehlgeschlagener Job: drei Versuche an einen unbekannten Host, jeder Aufruf mit seiner Anfrage, und Erneut senden](../assets/screenshots/external-apis-job-light.webp){ .shot loading=lazy }

## Aus Code und Workflows

```csharp
public sealed class SubmitOrders(IExternalApis externalApis)
{
    public Task<Result<IReadOnlyList<ExternalApiJobDto>>> RunAsync(IEnumerable<OrderDto> orders, CancellationToken ct) =>
        externalApis.SendAsync("ofd.submit", orders, ct);
}
```

`SendAsync(operation, records)` serialisiert jedes Objekt als JSON. Jeder Parameter liest das Mitglied mit seinem Namen; der Inhalt ist das Objekt oder, je nach Art des Inhalts, alle Objekte. `SendAsync(bindingId, ids)` sendet Datensätze über eine Bindung wie das Sendemenü. Beide laufen als aktueller Benutzer, der `ExternalApis.Send` braucht, und liefern die Jobs zurück.

Alles hier ist ein Dispatcher-Request mit `[RequiresPermission]`. Deshalb können es auch der [MCP-Server](mcp.md), der Assistent und Workflows nutzen: `GetExternalApiConnectionsQuery`, `SaveExternalApiConnectionCommand`, `DeleteExternalApiConnectionCommand`, `GetExternalApiOperationsQuery`, `SaveExternalApiOperationCommand`, `DeleteExternalApiOperationCommand`, `ImportExternalApiOperationsCommand`, `GetExternalApiBindingsQuery`, `SaveExternalApiBindingCommand`, `DeleteExternalApiBindingCommand`, `GetExternalApiOffersQuery`, `SendExternalApiCommand`, `SendExternalApiRecordsCommand`, `GetExternalApiJobsQuery`, `GetExternalApiJobQuery`, `RetryExternalApiJobCommand`, `StartExternalApiFollowUpCommand`, `ExplainExternalApiJobCommand`. Die Commands mit Zugangsdaten stehen nicht als KI-Tools zur Verfügung.

In einem [Elsa-Workflow](workflows-elsa.md) sendet die Aktivität *Send command* den Command `SendExternalApiRecordsCommand` mit `{"operation": "ofd.submit", "records": [ ... ]}`. Er läuft als der Benutzer der Aktivität.

REST unter `/api/v1/external-apis`: `connections`, `operations` (`?connectionId=`), `operations/import`, `bindings` (`?entitySet=`), jeweils mit `POST`, `PUT .../{id}` und `DELETE .../{id}`; `GET offers/{entitySet}`, `POST bindings/{id}/send` (Inhalt: die IDs), `GET jobs` (`?entitySet=&recordId=&take=`), `GET jobs/{id}`, `POST jobs/{id}/retry`, `POST jobs/{id}/explain`, `POST jobs/{id}/follow-up/{operationId}`.

## Berechtigungen und Mandanten

| Berechtigung | Erlaubt |
|---|---|
| `ExternalApis.Send` | das Sendemenü nutzen, über Bindungen und aus Code senden, die eigenen Jobs sehen, sie erneut senden und ihre Fehler erklären lassen. Code und Workflows können damit beliebiges JSON an jede Operation des Mandanten senden (`SendExternalApiRecordsCommand`). Gib die Berechtigung deshalb nur Rollen, denen du alle Verbindungen anvertraust |
| `ExternalApis.Manage` | Verbindungen, Operationen und Bindungen verwalten und alle Jobs sehen; schließt Send ein |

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
| `MostRecords` | `500` | wie viele Datensätze auf einmal gesendet werden können |

Der Netzwerkschutz ist der der Webhooks (`Coworkee:Webhooks`: `RequireHttps`, `AllowPrivateNetworks`, `AllowedPorts`, die Zeitüberschreitung), und die [Einstellungsseite](webhooks.md#einstellungen) dort gilt für beide. Erlaubst du private Netze, um einen Webhook zu testen, erreichen also auch Verbindungen das interne Netz. Für Tests gegen einen lokalen Server setzt du `RequireHttps=false` und `AllowPrivateNetworks=true` und trägst seinen Port in `AllowedPorts` ein.

## Grenzen

- Unterstützt werden nur JSON-APIs; Inhalte werden als `application/json` gesendet. Antworten werden bis 1.000.000 Zeichen gelesen, um Ergebnis-ID und Status zu finden; das Protokoll behält die ersten `LogBodyLimit`. Eine Adresse samt den Werten des Datensatzes darf 6000 Zeichen haben, ein Inhalt 10.000.000.
- Der OpenAPI-Import nimmt Dokumente bis 5 MB (5 Millionen Zeichen von einer Adresse) ohne externe Verweise an. Beim Abruf einer Adresse folgt er keinen Weiterleitungen.
- Einen eigenen Zeitplan gibt es nicht. Um zu einer bestimmten Zeit oder bei einem Ereignis zu senden, nimm einen [Workflow](workflows-elsa.md) oder Code.
- Jobs und Aufrufe bleiben, bis sie mit ihrem Mandanten gelöscht werden; eine Aufbewahrungsregel für sie gibt es noch nicht.
- Verbindungen, Operationen und Bindungen werden nicht auf gleichzeitige Bearbeitung geprüft: Das letzte Speichern gewinnt.
