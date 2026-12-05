# Midway

[Midway](https://fgilde.github.io/Midway/de/) ist ein Debugging-Proxy wie Fiddler: Seine Oberfläche zeigt jeden Aufruf, den es weiterreicht, mit Headern und Inhalten, und seine Regeln halten Aufrufe an, ändern, simulieren, verzögern sie oder lassen sie scheitern. `options.UseMidway()` startet es neben der App. Solange ein Administrator die Einstellung einschaltet, laufen die ausgehenden Aufrufe der Dienste (Webhook-Zustellungen, externe APIs) darüber, und sein Capture-Listener ist ein Ziel für Webhook-Tests.

## Einschalten

```csharp
var app = builder.AddCoworkeeApp("myapp", options => options.UseMidway());
```

`coworkee new --midway`, `coworkee add midway` (und `coworkee remove midway`), die Option `"midway": true` einer Spec und die Karte *Midway* im Studio tun dasselbe. `UseMidway(midway => ...)` nimmt alles, was [Nextended.Aspire.Hosting.Midway](https://fgilde.github.io/Nextended/de/projects/aspire-midway) bietet, zum Beispiel Regeln:

```csharp
options.UseMidway(midway => midway
    .WithLatency("POST https://api.partner.example/**", TimeSpan.FromSeconds(2))
    .WithMaxExchanges(20_000));
```

Was der AppHost startet:

| Ressource | |
|---|---|
| `midway` | Midway (Image `ghcr.io/fgilde/midway:v0.1.5`, `CoworkeeApp.MidwayImageTag`) mit Oberfläche und API, einem Forward-Proxy (Listener `outbound`, HTTPS entschlüsselt) und einem Capture-Listener (`capture`, beantwortet jeden Aufruf mit `200 {"ok":true}`, auch auf dem Port der Oberfläche unter `/capture/capture/...`). Sein Datenverzeichnis (Regeln, Einstellungen und die Zertifizierungsstelle, mit der HTTPS entschlüsselt wird) liegt im Volume der App, damit die CA gleich bleibt |

## Anmeldung

Midway meldet den Browser selbst am Auth-Server der App an (OpenID Connect, wie Grafana und WebDataStudio): Nur Administratoren des System-Mandanten kommen hinein, als Admins von Midway (der Client `{app}-midway` ist `SystemAdministratorsOnly`; `MIDWAY_OIDC_ADMINS=admin`, alle anderen weist `MIDWAY_OIDC_DEFAULT_ROLE=none` ab, und `MIDWAY_REQUIRE_AUTH` lässt Midway ohne Anmeldung nicht starten). Die Anmeldung schützt nur Oberfläche und API. Der Capture-Pfad `/capture/capture/...` unter derselben Adresse bleibt offen, damit andere Systeme ihre Webhooks dorthin schicken können, ebenso die Zertifizierungsstelle (`/api/ca.crt`). Siehe [Tools melden sich am Auth-Server an](aspire.md#tools-melden-sich-am-auth-server-an).

![Wer Midway öffnet, landet auf der Anmeldeseite der App (dem Auth-Server), dunkel](../assets/screenshots/tools-signin-dark.webp){ .shot loading=lazy }

## Ausgehende Aufrufe über Midway

Die Dienste bekommen die Adressen von Midway vom AppHost (`Coworkee:Midway`):

| Schlüssel | |
|---|---|
| `Url` | Oberfläche und API von Midway, wie die Dienste sie erreichen; die Zertifizierungsstelle kommt von `{Url}/api/ca.crt` |
| `ProxyUrl` | der Forward-Proxy |
| `CaptureUrl` | der Capture-Listener auf dem Port der Oberfläche (`{Url}/capture/capture`) |
| `RouteOutgoingRequests` | der Standardwert der Einstellung unten (`false`) |

Damit zeigt der Reiter *System* der Einstellungsseite (*Administration > System > App-Einstellungen* in einer generierten App, `/cw/admin/settings`) die Gruppe **Midway** mit der Einstellung **Ausgehende Aufrufe über Midway leiten** (`Midway.RouteOutgoingRequests`, global, standardmäßig aus). Ohne sie (kein Midway im AppHost, oder ein Deployment ohne Midway) gibt es die Einstellung nicht, und nichts läuft über Midway.

Eingeschaltet schicken die Clients von `IHttpClientFactory` in jedem Dienst ihre Aufrufe über den Forward-Proxy von Midway: Webhook-Zustellungen, Aufrufe externer APIs, alles, was der Code der App mit einem Client der Factory sendet. Das gilt zur Laufzeit, ohne Neustart: Jeder Dienst liest die Einstellung alle paar Sekunden (sofort auf der Instanz, die gespeichert hat, über Redis auf den anderen). Aufrufe innerhalb des Systems gehen direkt hinaus: Loopback, Hostnamen ohne Punkt (`demo-api`), `*.internal`, `*.local` und Midway selbst. Mit `new HttpClient()` gebaute Clients sind nicht betroffen; `MidwayRouting.Attach(handler)` gibt so einem Handler denselben Schalter.

Das Speichern der Einstellung wird wie jede Einstellung auditiert, und die Einstellungsseite jedes Administrators zeigt den neuen Wert sofort. Der Dienst schreibt eine Warnung ins Log, wenn Aufrufe über Midway zu laufen beginnen, und wenn sie wieder direkt hinausgehen.

!!! warning "Midway zeichnet alles auf"
    Midway behält Header und Inhalte jedes Aufrufs, den es weiterreicht: Tokens, API-Schlüssel, personenbezogene Daten. Wer die Einstellung einschaltet, ist dafür verantwortlich; schalten Sie sie nach dem Debuggen wieder aus. Aufgezeichnete Aufrufe liegen nur im Speicher von Midway (*Clear recording* im Dashboard oder in der Oberfläche leert ihn).

**Vorrang**: Ein Wert, den ein Administrator gespeichert hat, gewinnt. Ohne ihn ist `Coworkee:Midway:RouteOutgoingRequests` (Konfiguration, oder `services.Configure<CoworkeeMidwayOptions>(o => o.RouteOutgoingRequests = true)` im Code) der Standardwert, zu dem *Zurücksetzen* zurückkehrt. Steht er auf `true`, ohne dass der AppHost ein Midway verdrahtet hat, schreibt der Dienst beim Start eine Warnung ins Log und schickt alles direkt.

![Die Gruppe Midway auf dem Tab System der Einstellungsseite (Forest)](../assets/screenshots/midway-setting-light.webp){ .shot loading=lazy }

### HTTPS

Midway entschlüsselt HTTPS: Es beantwortet den TLS-Handshake mit einem Zertifikat seiner eigenen Zertifizierungsstelle, damit es den Aufruf aufzeichnen und weiterreichen kann. Nichts vertraut dieser CA systemweit. Beim Einschalten lädt jeder Dienst die CA von `{Url}/api/ca.crt` und merkt sie sich; ein Client, der über Midway geht, nimmt dann ein Zertifikat, das die normale Prüfung nicht besteht, nur an, wenn sein einziger Fehler die unbekannte Kette ist, Midway in diesem Moment leitet und die Kette genau in dieser CA endet. Ein falscher Hostname und jeder andere Fehler bleiben abgelehnt, und ein Client mit eigener Zertifikatsprüfung behält sie (sie läuft zuerst). Lässt sich die CA nicht laden, scheitern HTTPS-Aufrufe über Midway, bis die Einstellung erneut eingeschaltet wird (der Dienst schreibt den Grund ins Log).

![Eine Webhook-Zustellung über den Forward-Proxy, HTTPS entschlüsselt: TLS 1.3, SNI example.com, die signierten Header](../assets/screenshots/midway-outbound-dark.webp){ .shot loading=lazy }

### Webhooks

Webhook-Zustellungen behalten ihren Netzwerkschutz, auch wenn sie über Midway laufen: Das Ziel der Zustellung wird wie immer geprüft (nur öffentliche Adressen, außer private Netze sind erlaubt), und erst dann geht die Verbindung zu genau dem Forward-Proxy von Midway. Zum Capture-Listener siehe [Testen mit Midway](../modules/webhooks.md#testen-mit-midway).

![Der Capture-Listener hat eine Zustellung products.updated mit ihrem JSON-Body aufgezeichnet](../assets/screenshots/midway-capture-dark.webp){ .shot loading=lazy }

## Deployment

Midway geht mit, wenn die App einen Auth-Server hat (`--without midway` lässt es weg); ohne ihn lässt ein Deployment Midway weg, und die Einstellung gibt es dort nicht.

| Ziel | |
|---|---|
| Azure Container Apps | die Oberfläche ist der externe Ingress der Container-App (`https://midway.<Umgebungsdomain>`, auf der Seite *Dienste* gelistet), mit ihrer Anmeldung; Webhooks anderer Systeme gehen an `https://midway.<Umgebungsdomain>/capture/capture/...`. Forward-Proxy und der eigene Port des Capture-Listeners sind `additionalPortMappings` mit reinem TCP (ein HTTP-Ingress reicht `CONNECT` nicht weiter), nur intern: `http://midway:9000` und `http://midway:9001` innerhalb der Umgebung. Ein Replikat, das Datenverzeichnis auf Azure Files |
| Docker Compose | `midway` lauscht mit seiner Oberfläche auf `127.0.0.1:8104` für den Reverse-Proxy davor, seine Listener nur im Compose-Netz. Daten in `<app>-midway-data` |

## Grenzen

- Nur Clients von `IHttpClientFactory` laufen über Midway (und Handler, die `MidwayRouting.Attach` bekommen); eine Bibliothek mit eigenem `HttpClient` ruft direkt hinaus.
- Der Capture-Pfad nimmt Aufrufe von jedem an, der die Adresse von Midway kennt; was dort ankommt, wird wie jeder Aufruf aufgezeichnet. Seine Antwort ist immer die feste des Listeners.
- Der Image-Tag ist fest (`v0.1.5`); `UseMidway(m => m.WithImageTag("..."))` nimmt einen anderen.
