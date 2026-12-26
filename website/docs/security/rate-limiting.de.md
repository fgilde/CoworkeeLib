# Rate Limiting

Coworkee begrenzt, wie viele Anfragen ein Aufrufer senden darf. Ein Limit gilt pro Route, pro [Richtlinie](#eingebaute-regeln) oder für alle Routen, in einem festen oder gleitenden Zeitfenster, und wird je Aufrufer oder je IP-Adresse gezählt. Administratoren des System-Mandanten ändern die Limits zur Laufzeit auf der Seite *Ratenlimits*. Dort können sie auch ausgewählten Rollen und Gruppen mehr geben und sehen für jede Route der API, was für wen gilt. Die Regeln liegen in der Datenbank und gelten innerhalb von Sekunden auf jeder Instanz. Mit Redis teilen sich alle Instanzen ein Budget pro Aufrufer.

![Die Seite Ratenlimits: die Regeln für alle Routen und Richtlinien, die Suche über die Routen und die Routen der Produkte mit ihren Limits, eine Anhebung für Partner in Grün](../assets/screenshots/rate-limits-light.webp){ .shot loading=lazy }

## Wie eine Anfrage begrenzt wird

Eine **Regel** hat ein Ziel, ein Limit (Anfragen pro Zeitfenster), ein Zeitfenster von einer Sekunde bis zu einem Tag, einen Algorithmus, eine Partition, optional eine Zielgruppe, einen Schalter und eine Notiz.

| Ziel | Gilt für |
|---|---|
| *Alle API-Routen* | jede Anfrage, zusätzlich zum eigenen Limit der Route; nicht die SignalR-Hubs (Long Polling sendet eine Anfrage pro Nachricht) |
| *Richtlinie* | die Endpunkte einer benannten Richtlinie, `RequireCoworkeeRateLimit("ai")` |
| *Route* | ein Routenmuster, wie die Routenliste es zeigt (`/api/v1/products/{id:guid}`), eine Methode oder alle; ein Schrägstrich am Ende spielt keine Rolle |

Für eine Anfrage gelten bis zu zwei **Limits**: das Limit für alle Routen und das Limit ihrer Route oder ihrer Richtlinie. Sie werden getrennt gezählt, und eine Anfrage muss beide einhalten. Eine Route, die 120 pro Minute erlaubt, stoppt trotzdem einen Aufrufer, der die 1.000 pro Minute für alle Routen verbraucht hat.

Innerhalb eines Limits gilt für den Aufrufer **die großzügigste Regel, die auf ihn zutrifft**:

- Eine Regel ohne Zielgruppe ist die **Grundregel**: Sie gilt für alle.
- Eine Regel mit **Zielgruppe** (Rollen, Gruppen) gilt für Benutzer, die eine der Rollen haben oder in einer der Gruppen oder ihren Untergruppen sind. Sie kann eine Grundregel nur **anheben**. Editor und API lehnen eine Zielgruppen-Regel ab, deren Ziel keine Grundregel hat (für alle Routen, die Richtlinie oder die Route bzw. ihre Richtlinie). Wird die Grundregel später entfernt oder abgeschaltet, markiert die Seite die Zielgruppen-Regel.
- **Anonyme Aufrufer** bekommen nur die Grundregel.
- Eine Routen-Regel ohne Zielgruppe **ersetzt** die Grundregel der Richtlinie der Route; die Zielgruppen-Regeln der Richtlinie gelten weiter für die Route.

Zielgruppen sind **Rollen und Gruppen des System-Mandanten**. Rollen- und Gruppen-Ids gehören zu einem Mandanten, die Regeln gelten aber für die ganze Installation. In einer App mit mehreren Mandanten erreicht eine Regel für die Rolle *Partner* deshalb nur die Partner des System-Mandanten. Für Benutzer anderer Mandanten gilt die Grundregel, auch wenn sie eine gleichnamige Rolle haben. Der Editor weist neben den Auswahlfeldern darauf hin.

Eine Anhebung auf einer Route hebt nicht das Limit für alle Routen an. Partner, die 600 Produktabfragen pro Minute senden dürfen, brauchen auch eine Regel für alle Routen, wenn das Limit für alle Routen niedriger ist.

**Nie begrenzt** werden Endpunkte mit `DisableRateLimiting()`, Health Checks und die Probes `/health`, `/alive` und `/metrics` mit allen Pfaden darunter, auch ohne Endpunkt (eine Metrics-Middleware). Das gilt auch für deine eigenen Routen unter diesen Pfaden, API-Routen gehören also unter `/api`. Eine Catch-all-Route (`MapFallback`, `{*path}`), die einen solchen Pfad beantwortet, zählt wie jede andere Route.

### Partitionen und Algorithmen

| Partition | Wessen Budget eine Anfrage nutzt |
|---|---|
| *Je Aufrufer* | der API-Schlüssel der Anfrage, sonst der angemeldete Benutzer, sonst der Service-Client (Client Credentials, pro Mandant), sonst die IP-Adresse |
| *Je IP-Adresse* | die IP-Adresse, auch für angemeldete Aufrufer |
| *Je Herkunft* | die Herkunft der Anfrage (ihr `Origin`-Header), für anonyme [Web-Komponenten](../web/web-components.md#anonyme-nutzung) auf fremden Websites: Alle Besucher einer Website teilen sich ein Budget. Die eigenen Herkünfte der App (ihre öffentliche Adresse, `Coworkee:Widgets:AppOrigins`, Schema und Host der Anfrage selbst) zählen stattdessen je IP-Adresse, damit sich die Besucher der eigenen Seiten keines teilen. Eine Anfrage ohne `Origin` zählt als die Website `none` |

Hinter einem Proxy ist die IP-Adresse die des Clients, soweit den Proxys vertraut wird: der am weitesten rechts stehende Eintrag von `X-Forwarded-For`, den kein vertrauenswürdiger Proxy geschrieben hat (`Coworkee:ForwardedHeaders:TrustedProxies`, standardmäßig Loopback und die privaten Netze), siehe [IP- und Domain-Beschränkungen](ip-and-domain-restrictions.md#die-client-adresse-hinter-proxys). Das Backend for Frontend hängt die Adresse an, von der es die Anfrage bekommen hat (hinter einem Ingress hat dieser die des Browsers angehängt). Aufrufe über die Web-App zählen also je Browser.

Erreichen Clients die API direkt von privaten Adressen, können sie sich diese Adresse mit den Standard-Proxys selbst aussuchen. Trag in diesem Fall die genauen Proxys ein, siehe [Wann die Standards unsicher sind](ip-and-domain-restrictions.md#die-client-adresse-hinter-proxys).

Ein IPv6-Aufrufer zählt je /64-Subnetz (der Block, den ein Anschluss meist bekommt), seine vielen Adressen teilen sich also ein Budget. Eine in IPv6 abgebildete IPv4-Adresse zählt als die IPv4-Adresse.

| Algorithmus | |
|---|---|
| *Festes Zeitfenster* | das ganze Kontingent erneuert sich auf einmal, ein Zeitfenster nach der ersten Anfrage |
| *Gleitendes Zeitfenster* | die Anfragen des vorigen Fensters zählen anteilig, je nachdem, wie viel davon noch im Zeitfenster liegt (Näherung über zwei Fenster); so gibt es keinen Schwall an der Grenze zweier Fenster |

### Zähler

Mit Redis (Coworkee.Realtime und ein Connection-String `redis`, wie im Template) liegen die Zähler in Redis. Gezählt wird mit einem Skript pro Anfrage und nach der Uhr von Redis, sodass sich alle Instanzen der API ein Budget pro Aufrufer teilen. Ohne Redis zählt jede Instanz für sich: Bei drei Instanzen bekommt ein Aufrufer bis zum Dreifachen des Limits.

Antwortet Redis nicht, werden Anfragen nicht abgewiesen: Jede Instanz zählt für kurze Zeit selbst, schreibt eine Warnung pro Ausfall ins Log und versucht es dann wieder mit Redis. Ein Ratenlimit wird nie zu einem `500`.

Die Zähler im Speicher (ohne Redis oder während eines Ausfalls) halten höchstens `MaxMemoryCounters` Aufrufer und Regeln mit laufendem Zeitfenster gleichzeitig, standardmäßig 100.000. Viele wechselnde IP-Adressen unter einer Regel je IP-Adresse mit langem Zeitfenster füllen den Speicher also nicht.

Solange die Zähler voll sind, werden Anfragen neuer Aufrufer ungezählt durchgelassen, und bereits gezählte Aufrufer behalten ihr Budget. Einmal pro Minute steht dann eine Warnung im Log, und die Seite *Ratenlimits* zeigt einen Hinweis, solange die Zähler der antwortenden Instanz voll sind (`GET /api/v1/rate-limits/status`, `CountersFull`). Abgelaufene Zähler werden im Hintergrund entfernt.

### Antwort und Header

Eine abgewiesene Anfrage bekommt `429 Too Many Requests` als Problem Details mit dem Code `rate_limited` und einem `Retry-After`-Header (Sekunden). Bei jeder Anfrage auf einer begrenzten Route stehen die Limits, die sie eingehalten hat, in den Headern des IETF-Entwurfs *RateLimit header fields for HTTP*, ein Eintrag pro Limit:

```http
RateLimit-Policy: "global";q=1000;w=60, "ai";q=30;w=60
RateLimit: "global";r=998;t=41, "ai";r=29;t=60
```

`q` ist das Limit, `w` das Zeitfenster in Sekunden, `r` die verbleibenden Anfragen und `t` die Sekunden, bis sich das Fenster erneuert. Davor steht der Name der eingebauten Regel oder die Id einer eigenen Regel.

## Eingebaute Regeln

Die benannten Richtlinien früherer Versionen sind **eingebaute Regeln**. Wenn du nichts änderst, begrenzt eine App dieselben Endpunkte mit denselben Werten wie bisher:

| Regel | Standard | Gilt für |
|---|---|---|
| `auth` | 60 pro Minute | Anmelde-, Registrierungs- und Passwortseiten des Auth-Servers, `POST /api/v1/identity/me/email`, `PUT /api/v1/identity/me/password` |
| `ai` | 30 pro Minute | Assistenten-Sitzungen (`/api/v1/ai/sessions`), Modelle auflisten und eine KI-Verbindung testen, `/mcp` und jedes [`@AI` in einem Chat](../modules/chat.md#der-assistent-im-chat) |
| `apiKeys` | 10 pro Minute | API-Schlüssel anlegen (`POST /api/v1/identity/api-keys`) |
| `clientRegistration` | 20 pro Minute, je IP-Adresse | Dynamic Client Registration von MCP-Clients (`POST /connect/register`) |
| `upload` | 120 pro Minute | nichts Eingebautes; für eigene Upload-Endpunkte |
| `tokens` | 120 pro Minute | anonyme Token-Links: temporäre Datei- und Anhang-Links, Export-Downloads |
| `widgets` | 60 pro Minute, je IP-Adresse | mit `AllowWidgetAnonymous()` geöffnete Endpunkte: der Boot-Aufruf, Captcha- und Herkunftsprüfung der Web-Komponenten und deine anonymen Endpunkte |
| `widgetsOrigin` | 600 pro Minute, je Herkunft | dieselben Endpunkte, je Herkunft |
| `global` | aus | jede Anfrage, sobald `Global` konfiguriert ist |

Einem Endpunkt gibst du eine Richtlinie wie bisher:

```csharp
uploads.MapPost("/", ...).RequireCoworkeeRateLimit(CoworkeeRateLimitOptions.Upload);
```

Ein Endpunkt kann mehrere Richtlinien haben; jede Anfrage zählt gegen jede davon, zum Beispiel je Besucher und je Herkunft:

```csharp
quotes.MapPost("/", ...).RequireCoworkeeRateLimits(CoworkeeRateLimitOptions.Widgets, CoworkeeRateLimitOptions.WidgetsOrigin);
```

Die Routenseite nennt die erste Richtlinie eines solchen Endpunkts. Eine Zielgruppen-Regel auf der Route findet ihre Grundregel in jeder davon.

Das Budget je Herkunft verlässt sich auf den `Origin`-Header, und den senden nur Browser ehrlich. Ein Skript außerhalb eines Browsers kann die Herkunft einer anderen Website senden und deren Budget nutzen, oder die der App selbst und dann je Adresse zählen. Das Budget je IP-Adresse gilt für das Skript in jedem Fall, deshalb nutzt `AllowWidgetAnonymous` beide.

Die Konfigurationsschlüssel gelten weiter. Sie ändern die eingebauten Regeln oder fügen Richtlinien hinzu:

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

Die Werte für die anonymen Web-Komponenten können aus mehreren Quellen kommen. Es gilt die erste vorhandene:

1. eine auf der Seite *Ratenlimits* gespeicherte Regel
2. `Coworkee:RateLimiting:Policies:widgets` (oder `widgetsOrigin`)
3. `Coworkee:Widgets:Anonymous:PermitLimit` (60) und `OriginPermitLimit` (600)
4. die Standards

`Enabled: false` lässt die Middleware weg; die Seite behält die Regeln und sagt, dass nichts begrenzt wird.

Auf der Seite hat eine eingebaute Regel eine dieser Kennzeichnungen:

- *Eingebaut*: die Werte der Bibliothek.
- *Eingerichtet*: Werte aus der Konfiguration.
- *Eingebaut, geändert*: Ein Administrator hat sie geändert. *Auf Standard zurücksetzen* holt die Werte der Bibliothek oder der Konfiguration zurück, *Eingebaute Regeln zurücksetzen* macht das für alle; beide fragen vorher.
- *Verwaist*: eine Änderung einer Richtlinie, die die Konfiguration nicht mehr hat, oder von `global`, nachdem es entfernt wurde. Sie wird nicht angewendet, und du kannst sie löschen.

Administratoren können Limit, Zeitfenster, Algorithmus, Partition, Schalter und Notiz einer eingebauten Regel ändern. Ihr Ziel bleibt, und sie hat keine Zielgruppe: Sollen ausgewählte Rollen mehr bekommen, leg eine eigene Regel auf derselben Richtlinie an. Eine eingebaute Regel lässt sich nicht löschen.

Manche Arbeit kommt nicht als eigene Anfrage an. Du zählst sie mit `RateLimitPolicyCounter.AcquireAsync(services, policy, caller, ct)` gegen eine Richtlinie. Dabei gelten dieselbe Regel und derselbe Zähler wie bei den Endpunkten der Richtlinie für diesen Aufrufer. Zurück kommt `null`, wenn die Arbeit erlaubt ist, sonst die Wartezeit (Regeln für alle Routen zählen dort nicht). Der Chat zählt so jedes `@AI` gegen `ai`:

```csharp
if (await RateLimitPolicyCounter.AcquireAsync(services, CoworkeeRateLimitOptions.Ai, currentUser, ct) is { } wait)
{
    return Error.Conflict("reports.busy", $"Try again in {wait.TotalSeconds:0} seconds.");
}
```

Der Token-Endpunkt ist nicht begrenzt, weil hinter dem Backend for Frontend alle Refreshes von einer Adresse kommen.

## Die Seite Ratenlimits

*Administration > System > Ratenlimits* (`/cw/admin/rate-limits`, Seitenschlüssel `rate-limits`, Berechtigung `RateLimits.Manage`). Die Limits gelten für jeden Mandanten, deshalb verwaltest du die Seite im System-Mandanten. In anderen Mandanten bietet das Menü sie nicht an, und die Seite selbst erklärt nur, warum. Die Systemadministrator-Rolle hat die Berechtigung.

- **Regeln für alle Routen und Richtlinien**: stehen oben, jede mit ihrem Limit-Chip (`60/min · je Aufrufer`), Zielgruppe, Algorithmus, Herkunft und Notiz und mit Schaltflächen zum Ab- und Anschalten, Bearbeiten, Zurücksetzen (eingebaut) oder Löschen (eigene).
- **Routen**: jede Route des API-Hosts mit Methode, Muster, Modul (dem ersten OpenAPI-Tag), den Limits, die ein Aufrufer ohne Zielgruppe bekommt (das Limit für alle Routen ist mit einem Globus markiert), den Anhebungen für Rollen und Gruppen in Grün, *Nie begrenzt* und der Herkunft des eigenen Limits der Route. Mit Suche, Modulfilter, *Nur begrenzte* und *Nach Modul* grenzt du die Liste ein und gruppierst sie. Ein Klick auf eine Zeile öffnet ihre eigenen Regeln, das Plus legt eine Regel für die Route an, vorbelegt mit ihrem aktuellen Limit. Auf dem Smartphone ist jede Route eine kompakte Karte.
- **Wer bekommt was**: Wähl einen Benutzer, und die Spalte Limits zeigt, was dieser Benutzer mit seinen Rollen und Gruppen bekommt; angehobene Limits sind grün.

Nach einem Update wirken die eingebauten Regeln weiter, auch wenn die App die Migration von `cw.RateLimits` noch nicht angelegt hat. Bis dahin melden die Seite, `GET /api/v1/rate-limits` und jede Änderung einer Regel, dass die Migration fehlt (`409`, Code `rate_limits.table_missing`). Die Routen, die Limits im Request-Log und die Vorschau antworten weiter mit den eingebauten Regeln, denn die gelten ja.

Die Routenliste zeigt die Routen des API-Hosts. Die Anmeldeseiten des Auth-Servers stehen nicht darin. Für sie gilt die eingebaute Regel `auth`, und Änderungen daran wirken auch dort.

Im **Regel-Editor** legst du das Ziel fest (eine Route aus den Routen der API, gefiltert nach der Methode; eine Richtlinie; alle API-Routen), das Limit mit Vorgaben (1 s, 1 min, 1 h, 1 d) oder einem eigenen Zeitfenster, Algorithmus, Partition, Rollen und Gruppen, den Schalter und eine Notiz. Beim Tippen prüft er dasselbe wie der Server: 1 bis 1.000.000 Anfragen, eine ganze Zahl Sekunden von einer Sekunde bis zu einem Tag und eine Grundregel für eine Zielgruppen-Regel. *Speichern* bleibt gesperrt, bis die Regel gültig ist.

![Der Regel-Editor mit Zielgruppe: 5.000 Anfragen pro Minute für alle Routen für die Rolle Partners, dunkel](../assets/screenshots/rate-limit-editor-dark.webp){ .shot loading=lazy }

![Wer bekommt was: die Limits, die Paula Weber mit der Rolle Partners bekommt, angehobene Limits in Grün](../assets/screenshots/rate-limits-preview-light.webp){ .shot loading=lazy }

![Die Routen auf dem Smartphone, eine Karte pro Route](../assets/screenshots/rate-limits-phone-dark.webp){ .shot loading=lazy }

### Änderungen live

Eine gespeicherte Regel gilt innerhalb von Sekunden auf jeder Instanz. Die API hält die Regeln eine Minute im Cache; beim Speichern wird dieser Cache auf der eigenen Instanz geleert und über Redis auch auf den anderen (ohne Redis übernehmen die anderen Instanzen die Regel innerhalb einer Minute). Rollen und Gruppen des Aufrufers liegen pro Benutzer im Cache, der bei Änderungen an Berechtigungen und Gruppen geleert wird. Nach der ersten Anfrage wird deshalb keine Datenbank mehr gelesen. Die Seite selbst lädt neu, wenn ein anderer Administrator eine Regel ändert. Jede Änderung ist eine auditierte Entity-Änderung von `RateLimit` (das Audit-Log zeigt die Enums mit Namen).

## Im Request-Log

Das [Request-Log](../modules/auditing.md#request-log) zeigt die Route jeder Anfrage mit den Limits, die ein Aufrufer ohne Zielgruppe dort bekommt, mit denselben Chips wie auf der Routenseite. Abgewiesene Anfragen (`429`) fallen mit rotem Balken, roter Tönung und rotem Status-Chip auf. Um die Chips zu sehen, brauchst du nur `Audit.Requests`, im System-Mandanten; Mandanten sehen die Limits der ganzen Installation nie. Mit `RateLimits.Manage` steht daneben **Limit für diese Route anlegen**. Das öffnet den Regel-Editor, vorbelegt mit Route, Methode und aktuellem Limit.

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

Enums werden mit ihrem Namen übertragen (`AllRoutes`, `Policy`, `Route`; `FixedWindow`, `SlidingWindow`; `Caller`, `IpAddress`, `Origin`). Die Endpunkte lösen Application-Requests aus (`GetRateLimitRules`, `CreateRateLimitRule`, ...), Assistent und MCP können sie also mit derselben Berechtigung nutzen.

Willst du ganz andere Regeln, registriere eine eigene `IRateLimitRuleSource` (`GetAsync` liefert ein `RateLimitRuleSet`). Coworkee.Settings registriert die gespeicherten Regeln; ein Host ohne dieses Modul wendet nur die Konfiguration an.
