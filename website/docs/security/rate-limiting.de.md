# Rate Limiting

Coworkee begrenzt, wie viele Anfragen ein Aufrufer senden darf: pro Route, pro [Policy](#eingebaute-regeln) oder für alle Routen, in einem festen oder gleitenden Zeitfenster, gezählt je Aufrufer oder je IP-Adresse. Administratoren des System-Mandanten ändern die Limits zur Laufzeit auf der Seite *Ratenlimits*, geben ausgewählten Rollen und Gruppen mehr und sehen für jede Route der API, was für wen gilt. Die Regeln liegen in der Datenbank, gelten innerhalb von Sekunden auf jeder Instanz, und mit Redis teilen sich alle Instanzen ein Budget pro Aufrufer.

![Die Seite Ratenlimits: die Regeln für alle Routen und Richtlinien, die Suche über die Routen und die Routen der Produkte mit ihren Limits, eine Anhebung für Partner in Grün](../assets/screenshots/rate-limits-light.webp){ .shot loading=lazy }

## Wie eine Anfrage begrenzt wird

Eine **Regel** hat ein Ziel, ein Limit (Anfragen pro Zeitfenster), ein Zeitfenster von einer Sekunde bis zu einem Tag, einen Algorithmus, eine Partition, optional eine Zielgruppe, einen Schalter und eine Notiz.

| Ziel | Gilt für |
|---|---|
| *Alle API-Routen* | jede Anfrage, zusätzlich zum eigenen Limit der Route; nicht die SignalR-Hubs (Long Polling sendet eine Anfrage pro Nachricht) |
| *Richtlinie* | die Endpunkte einer benannten Policy, `RequireCoworkeeRateLimit("ai")` |
| *Route* | ein Routenmuster, wie die Routenliste es zeigt (`/api/v1/products/{id:guid}`), eine Methode oder alle; ein Schrägstrich am Ende spielt keine Rolle |

Eine Anfrage passiert bis zu zwei **Limits**: das Limit für alle Routen und das Limit ihrer Route oder ihrer Policy. Sie werden getrennt gezählt, und eine Anfrage muss beide passieren: Eine Route, die 120 pro Minute erlaubt, stoppt trotzdem einen Aufrufer, der die 1.000 pro Minute für alle Routen verbraucht hat.

Innerhalb eines Limits bekommt der Aufrufer **die großzügigste Regel, die für ihn gilt**:

- Eine Regel ohne Zielgruppe ist die **Grundregel**: Sie gilt für alle.
- Eine Regel mit **Zielgruppe** (Rollen, Gruppen) gilt für Benutzer, die eine der Rollen haben oder in einer der Gruppen oder ihren Untergruppen sind. Sie **hebt** eine Grundregel nur **an**: Editor und API lehnen eine Zielgruppen-Regel ab, deren Ziel keine Grundregel hat (für alle Routen, die Policy oder die Route bzw. ihre Policy), und die Seite markiert eine Zielgruppen-Regel, deren Grundregel entfernt oder abgeschaltet wurde.
- **Anonyme Aufrufer** bekommen nur die Grundregel.
- Eine Routen-Regel ohne Zielgruppe **ersetzt** die Grundregel der Policy der Route; die Zielgruppen-Regeln der Policy gelten weiter für die Route.

Zielgruppen sind **Rollen und Gruppen des System-Mandanten**. Rollen- und Gruppen-Ids gehören zu einem Mandanten, und die Regeln gelten für die ganze Installation: In einer App mit mehreren Mandanten erreicht eine Regel für die Rolle *Partner* nur die Partner des System-Mandanten, Benutzer anderer Mandanten bekommen die Grundregel, auch mit einer gleichnamigen Rolle. Der Editor sagt das neben den Auswahlfeldern.

Eine Anhebung auf einer Route hebt nicht das Limit für alle Routen an. Partner, die 600 Produktabfragen pro Minute senden dürfen, brauchen auch eine Regel für alle Routen, wenn das Limit für alle Routen niedriger ist.

**Nie begrenzt**: Endpunkte mit `DisableRateLimiting()`, Health Checks und die Probes `/health`, `/alive` und `/metrics` mit allen Pfaden darunter, auch ohne Endpunkt (eine Metrics-Middleware). Routen der App unter diesen Pfaden werden ebenfalls nie begrenzt, API-Routen gehören also unter `/api`. Eine Catch-all-Route (`MapFallback`, `{*path}`), die einen solchen Pfad beantwortet, zählt wie jede andere Route.

### Partitionen und Algorithmen

| Partition | Wessen Budget eine Anfrage nutzt |
|---|---|
| *Je Aufrufer* | der API-Schlüssel der Anfrage, sonst der angemeldete Benutzer, sonst der Service-Client (Client Credentials, pro Mandant), sonst die IP-Adresse |
| *Je IP-Adresse* | die IP-Adresse, auch für angemeldete Aufrufer |
| *Je Herkunft* | die Herkunft der Anfrage (ihr `Origin`-Header), für anonyme [Web-Komponenten](../web/web-components.md#anonyme-nutzung) auf fremden Websites: Alle Besucher einer Website teilen sich ein Budget. Die eigenen Herkünfte der App (ihre öffentliche Adresse, `Coworkee:Widgets:AppOrigins`, Schema und Host der Anfrage selbst) zählen stattdessen je IP-Adresse, damit sich die Besucher der eigenen Seiten keines teilen. Eine Anfrage ohne `Origin` zählt als die Website `none` |

Hinter einem Proxy ist die IP-Adresse die des Clients, so weit den Proxys vertraut wird: der rechte Eintrag von `X-Forwarded-For`, den kein vertrauenswürdiger Proxy geschrieben hat (`Coworkee:ForwardedHeaders:TrustedProxies`, standardmäßig Loopback und die privaten Netze), siehe [IP- und Domain-Beschränkungen](ip-and-domain-restrictions.md#die-client-adresse-hinter-proxys). Das Backend for Frontend hängt die Adresse an, von der es die Anfrage bekam (hinter einem Ingress hat der die des Browsers angehängt), Aufrufe über die Web-App zählen also je Browser. Erreichen Clients die API direkt von privaten Adressen, lassen die Standard-Proxys sie diese Adresse wählen: die genauen Proxys eintragen, siehe [Wann die Standards unsicher sind](ip-and-domain-restrictions.md#die-client-adresse-hinter-proxys). Ein IPv6-Aufrufer zählt je /64-Subnetz (der Block, den ein Anschluss meist bekommt), seine vielen Adressen teilen sich also ein Budget; eine in IPv6 abgebildete IPv4-Adresse zählt als die IPv4-Adresse.

| Algorithmus | |
|---|---|
| *Festes Zeitfenster* | die Anfragen erneuern sich alle auf einmal, ein Zeitfenster nach der ersten Anfrage |
| *Gleitendes Zeitfenster* | die Anfragen des vorigen Fensters zählen mit dem Anteil, der noch im Fenster liegt (Näherung über zwei Fenster): kein Schwall an der Grenze zweier Fenster |

### Zähler

Mit Redis (Coworkee.Realtime und ein Connection String `redis`, wie in der Vorlage) liegen die Zähler in Redis, gezählt mit einem Skript pro Anfrage und der Uhr von Redis, sodass sich alle Instanzen der API ein Budget pro Aufrufer teilen. Ohne Redis zählt jede Instanz für sich: Mit drei Instanzen bekommt ein Aufrufer bis zum Dreifachen des Limits.

Antwortet Redis nicht, werden Anfragen nicht abgewiesen: Jede Instanz zählt für kurze Zeit selbst, schreibt eine Warnung pro Ausfall ins Log und versucht es dann wieder mit Redis. Ein Ratenlimit wird nie zu einem `500`.

Die Zähler im Speicher (ohne Redis oder während eines Ausfalls) halten höchstens `MaxMemoryCounters` Aufrufer und Regeln mit laufendem Zeitfenster gleichzeitig, standardmäßig 100.000. Viele wechselnde IP-Adressen unter einer Regel je IP-Adresse mit langem Zeitfenster füllen den Speicher also nicht: Solange die Zähler voll sind, passieren Anfragen neuer Aufrufer ungezählt, bereits gezählte Aufrufer behalten ihr Budget, und einmal pro Minute geht eine Warnung ins Log; die Seite *Ratenlimits* zeigt einen Hinweis, solange die Zähler der antwortenden Instanz voll sind (`GET /api/v1/rate-limits/status`, `CountersFull`). Abgelaufene Zähler räumt ein Hintergrundlauf weg.

### Antwort und Header

Eine abgewiesene Anfrage bekommt `429 Too Many Requests` als Problem Details mit dem Code `rate_limited` und einem `Retry-After`-Header (Sekunden). Jede Anfrage auf einer begrenzten Route trägt die Limits, die sie passiert hat, in den Headern des IETF-Entwurfs *RateLimit header fields for HTTP*, ein Eintrag pro Limit:

```http
RateLimit-Policy: "global";q=1000;w=60, "ai";q=30;w=60
RateLimit: "global";r=998;t=41, "ai";r=29;t=60
```

`q` ist das Limit, `w` das Zeitfenster in Sekunden, `r` die verbleibenden Anfragen und `t` die Sekunden, bis sich das Fenster erneuert. Der Name ist der Name der eingebauten Regel oder die Id einer eigenen Regel.

## Eingebaute Regeln

Die benannten Policies früherer Versionen sind **eingebaute Regeln**. Ohne Änderungen begrenzt eine App dieselben Endpunkte mit denselben Werten wie bisher:

| Regel | Standard | Gilt für |
|---|---|---|
| `auth` | 60 pro Minute | Anmelde-, Registrierungs- und Passwortseiten des Auth-Servers, `POST /api/v1/identity/me/email`, `PUT /api/v1/identity/me/password` |
| `ai` | 30 pro Minute | Assistenten-Sitzungen (`/api/v1/ai/sessions`), Modelle auflisten und eine KI-Verbindung testen, `/mcp` und jedes [`@AI` in einem Chat](../modules/chat.md#der-assistent-im-chat) |
| `apiKeys` | 10 pro Minute | API-Schlüssel anlegen (`POST /api/v1/identity/api-keys`) |
| `clientRegistration` | 20 pro Minute, je IP-Adresse | Dynamic Client Registration von MCP-Clients (`POST /connect/register`) |
| `upload` | 120 pro Minute | nichts Eingebautes; für eigene Upload-Endpunkte |
| `tokens` | 120 pro Minute | anonyme Token-Links: temporäre Datei- und Anhang-Links, Export-Downloads |
| `widgets` | 60 pro Minute, je IP-Adresse | mit `AllowWidgetAnonymous()` geöffnete Endpunkte: der Boot-Aufruf, Captcha- und Herkunftsprüfung der Web-Komponenten und Ihre anonymen Endpunkte |
| `widgetsOrigin` | 600 pro Minute, je Herkunft | dieselben Endpunkte, je Herkunft |
| `global` | aus | jede Anfrage, sobald `Global` konfiguriert ist |

Endpunkte bekommen eine Policy wie bisher:

```csharp
uploads.MapPost("/", ...).RequireCoworkeeRateLimit(CoworkeeRateLimitOptions.Upload);
```

Ein Endpunkt kann mehrere Policies haben; jede Anfrage zählt gegen jede davon, zum Beispiel je Besucher und je Herkunft:

```csharp
quotes.MapPost("/", ...).RequireCoworkeeRateLimits(CoworkeeRateLimitOptions.Widgets, CoworkeeRateLimitOptions.WidgetsOrigin);
```

Die Routenseite nennt die erste Policy eines solchen Endpunkts; eine Zielgruppenregel auf der Route findet ihre Grundlage in jeder davon. Das Herkunftsbudget vertraut dem `Origin`-Header, den nur Browser ehrlich senden: Ein Skript außerhalb eines Browsers kann die Herkunft einer anderen Website senden und deren Budget nutzen, oder den eigenen der App und je Adresse zählen. Das Budget je IP-Adresse gilt für es trotzdem, deshalb nutzt `AllowWidgetAnonymous` beide.

Die Konfigurationsschlüssel gelten weiter; sie ändern die eingebauten Regeln oder fügen Policies hinzu:

```json title="appsettings.json"
{
  "Coworkee": {
    "RateLimiting": {
      "Enabled": true,
      "MaxMemoryCounters": 100000,
      "Global": { "PermitLimit": 1000, "Window": "00:01:00" },
      "Policies": { "ai": { "PermitLimit": 10 }, "reports": { "PermitLimit": 5, "Window": "00:10:00" } }
    }
  }
}
```

Die Werte für die anonymen Web-Komponenten kommen aus drei Quellen, die erste vorhandene gewinnt: eine auf der Seite *Ratenlimits* gespeicherte Regel, dann `Coworkee:RateLimiting:Policies:widgets` (oder `widgetsOrigin`), dann `Coworkee:Widgets:Anonymous:PermitLimit` (60) und `OriginPermitLimit` (600), dann die Standards.

`Enabled: false` lässt die Middleware weg; die Seite behält die Regeln und sagt, dass nichts begrenzt wird. Auf der Seite zeigt eine eingebaute Regel *Eingebaut* (die Werte der Bibliothek), *Eingerichtet* (Werte aus der Konfiguration), *Eingebaut, geändert* (ein Administrator hat sie geändert; *Auf Standard zurücksetzen* holt die Werte der Bibliothek oder der Konfiguration zurück, *Eingebaute Regeln zurücksetzen* alle, beide fragen vorher) oder *Verwaist* (eine Änderung einer Policy, die die Konfiguration nicht mehr hat, oder von `global`, nachdem es entfernt wurde: wird nicht angewendet, löschen). Administratoren ändern Limit, Zeitfenster, Algorithmus, Partition, Schalter und Notiz einer eingebauten Regel; ihr Ziel bleibt, und sie hat keine Zielgruppe: Mehr für ausgewählte Rollen ist eine eigene Regel auf derselben Policy. Eine eingebaute Regel lässt sich nicht löschen.

Arbeit, die nicht als eigene Anfrage kommt, zählt mit `RateLimitPolicyCounter.AcquireAsync(services, policy, caller, ct)` gegen eine Policy: dieselbe Regel und derselbe Zähler wie bei den Endpunkten der Policy für diesen Aufrufer, `null` wenn erlaubt, sonst wie lange zu warten ist (Regeln für alle Routen zählen dort nicht). Der Chat zählt so jedes `@AI` gegen `ai`:

```csharp
if (await RateLimitPolicyCounter.AcquireAsync(services, CoworkeeRateLimitOptions.Ai, currentUser, ct) is { } wait)
{
    return Error.Conflict("reports.busy", $"Try again in {wait.TotalSeconds:0} seconds.");
}
```

Der Token-Endpunkt ist nicht begrenzt: Hinter dem Backend for Frontend kommen alle Refreshes von einer Adresse.

## Die Seite Ratenlimits

*Administration > System > Ratenlimits* (`/cw/admin/rate-limits`, Seitenschlüssel `rate-limits`, Berechtigung `RateLimits.Manage`). Die Limits gelten für jeden Mandanten, deshalb wird die Seite aus dem System-Mandanten verwaltet; in anderen Mandanten bietet das Menü sie nicht an, und die Seite sagt nur, warum. Die Systemadministrator-Rolle hat die Berechtigung.

- **Regeln für alle Routen und Richtlinien** oben, jede mit ihrem Limit-Chip (`60/min · je Aufrufer`), Zielgruppe, Algorithmus, Herkunft und Notiz; Knöpfe zum Ab- und Anschalten, Bearbeiten, Zurücksetzen (eingebaut) oder Löschen (eigene).
- **Routen**: jede Route des API-Hosts mit Methode, Muster, Modul (dem ersten OpenAPI-Tag), den Limits, die ein Aufrufer ohne Zielgruppe bekommt (das Limit für alle Routen mit einem Globus markiert), den Anhebungen für Rollen und Gruppen in Grün, *Nie begrenzt* und der Herkunft des eigenen Limits der Route. Suche, Modulfilter, *Nur begrenzte* und *Nach Modul* grenzen die Liste ein und gruppieren sie; eine Zeile öffnet ihre eigenen Regeln, das Plus legt eine Regel für die Route an, vorbelegt mit ihrem aktuellen Limit. Auf dem Smartphone ist jede Route eine kompakte Karte.
- **Wer bekommt was**: einen Benutzer wählen, und die Spalte Limits zeigt, was dieser Benutzer mit seinen Rollen und Gruppen bekommt; angehobene Limits sind grün.

Nach einem Update, bevor die App die Migration von `cw.RateLimits` angelegt hat, wirken die eingebauten Regeln weiter, und die Seite, `GET /api/v1/rate-limits` und jede Änderung einer Regel sagen, dass die Migration fehlt (`409`, Code `rate_limits.table_missing`). Die Routen, die Limits im Request-Log und die Vorschau antworten weiter mit den eingebauten Regeln, die ja gelten.

Die Routenliste zeigt die Routen des API-Hosts. Die Anmeldeseiten des Auth-Servers stehen nicht darin; sie begrenzt die eingebaute Regel `auth`, und Änderungen daran gelten auch dort.

Der **Regel-Editor** bietet das Ziel (eine Route mit den Routen der API zur Auswahl, gefiltert nach der Methode; eine Richtlinie; alle API-Routen), das Limit mit Vorgaben (1 s, 1 min, 1 h, 1 d) oder einem eigenen Zeitfenster, Algorithmus, Partition, Rollen und Gruppen, den Schalter und eine Notiz. Er prüft beim Tippen, was der Server prüft: 1 bis 1.000.000 Anfragen, eine ganze Zahl Sekunden von einer Sekunde bis zu einem Tag und eine Grundregel für eine Zielgruppen-Regel; *Speichern* bleibt gesperrt, bis die Regel gültig ist.

![Der Regel-Editor mit Zielgruppe: 5.000 Anfragen pro Minute für alle Routen für die Rolle Partners, dunkel](../assets/screenshots/rate-limit-editor-dark.webp){ .shot loading=lazy }

![Wer bekommt was: die Limits, die Paula Weber mit der Rolle Partners bekommt, angehobene Limits in Grün](../assets/screenshots/rate-limits-preview-light.webp){ .shot loading=lazy }

![Die Routen auf dem Smartphone, eine Karte pro Route](../assets/screenshots/rate-limits-phone-dark.webp){ .shot loading=lazy }

### Änderungen live

Eine gespeicherte Regel gilt innerhalb von Sekunden auf jeder Instanz: Die API hält die Regeln eine Minute im Cache, ein Speichern leert diesen Cache auf der eigenen Instanz und über Redis auf den anderen (ohne Redis übernehmen die anderen Instanzen sie innerhalb einer Minute). Rollen und Gruppen des Aufrufers liegen pro Benutzer im Cache und werden mit Änderungen an Berechtigungen und Gruppen geleert, sodass eine Anfrage nach der ersten keine Datenbank liest. Die Seite selbst lädt neu, wenn ein anderer Administrator eine Regel ändert. Jede Änderung ist eine auditierte Entity-Änderung von `RateLimit` (das Audit-Log zeigt die Enums mit Namen).

## Im Request-Log

Das [Request-Log](../modules/auditing.md#request-log) zeigt die Route jeder Anfrage mit den Limits, die ein Aufrufer ohne Zielgruppe dort bekommt, dieselben Chips wie auf der Routenseite. Abgewiesene Anfragen (`429`) fallen mit rotem Balken, roter Tönung und rotem Status-Chip auf. Die Chips brauchen nur `Audit.Requests`, im System-Mandanten: Mandanten sehen die Limits der ganzen Installation nie. Inhaber von `RateLimits.Manage` bekommen daneben **Limit für diese Route anlegen**, das den Regel-Editor mit Route, Methode und aktuellem Limit vorbelegt öffnet.

![Das Request-Log mit der Route und ihren Limits, drei 429-Zeilen hervorgehoben, dunkel](../assets/screenshots/request-log-limits-dark.webp){ .shot loading=lazy }

Die Hervorhebung kommt aus `RowClassFunc` von [`CoworkeeDataTable`](../ui/data-table.md#zeilenklassen), mit der Klasse `cw-row-error`.

## API

`/api/v1/rate-limits` (Tag *Rate limits* im OpenAPI-Dokument), Berechtigung `RateLimits.Manage`, nur im System-Mandanten (sonst `403`):

| Endpunkt | |
|---|---|
| `GET /` | alle Regeln: eingebaute (wie geändert), eigene, verwaiste (`RateLimitRuleDto`) |
| `POST /`, `PUT /{id}`, `DELETE /{id}` | eine eigene Regel anlegen, ändern, löschen (`RateLimitRuleRequest`); `DELETE` entfernt auch eine verwaiste Änderung |
| `PUT /built-in/{name}` | eine eingebaute Regel ändern (Ziel und Zielgruppe bleiben) |
| `DELETE /built-in/{name}`, `DELETE /built-in` | eine eingebaute Regel zurücksetzen, alle |
| `GET /status` | ob Ratenlimits eingeschaltet sind (`Coworkee:RateLimiting:Enabled`, `RateLimitingStatusDto`) |
| `GET /routes` | jede Route mit den Regeln, die gelten, und den wirksamen Limits (`RateLimitRouteDto`) |
| `GET /routes/effective` | nur lesend für das Request-Log: Routen mit ihren wirksamen Limits, ohne Regeln und Notizen; stattdessen Berechtigung `Audit.Requests` |
| `GET /preview?userId=&tenantId=&route=&method=` | pro Limit die Regel, die ein Benutzer (keiner: anonym) auf einer Route bekommt |

```json title="POST /api/v1/rate-limits"
{
  "target": "Route",
  "route": "/api/v1/products/{id:guid}",
  "method": "GET",
  "permitLimit": 600,
  "window": "00:01:00",
  "algorithm": "SlidingWindow",
  "partition": "Caller",
  "roleIds": ["0193f1a2-…"],
  "note": "Partner integrations"
}
```

Enums gehen mit Namen über die Leitung (`AllRoutes`, `Policy`, `Route`; `FixedWindow`, `SlidingWindow`; `Caller`, `IpAddress`, `Origin`). Die Anfragen sind Application-Requests (`GetRateLimitRules`, `CreateRateLimitRule`, ...), Assistent und MCP können sie also mit derselben Berechtigung nutzen.

Code, der ganz andere Regeln will, registriert eine eigene `IRateLimitRuleSource` (`GetAsync` liefert ein `RateLimitRuleSet`); Coworkee.Settings registriert die gespeicherten Regeln, ein Host ohne das Modul wendet nur die Konfiguration an.
