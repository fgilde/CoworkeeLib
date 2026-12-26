# Midway

[Midway](https://fgilde.github.io/Midway/de/) ist ein Debugging-Proxy wie Fiddler. Seine Oberfläche zeigt jeden Aufruf, den es weiterreicht, mit Headern und Inhalten, und mit Regeln kannst du Aufrufe anhalten, ändern, simulieren, verzögern oder scheitern lassen. `options.UseMidway()` startet es neben der App. Solange ein Administrator die Einstellung eingeschaltet hat, laufen die ausgehenden Aufrufe der Dienste (Webhook-Zustellungen, externe APIs) darüber. Sein Capture-Listener ist ein Ziel für Webhook-Tests.

## Einschalten

```csharp
var app = builder.AddCoworkeeApp("myapp", options => options.UseMidway());
```

`coworkee new --midway`, `coworkee add midway` (und `coworkee remove midway`), die Option `"midway": true` einer Spezifikation und die Karte *Midway* im Studio tun dasselbe. `UseMidway(midway => ...)` bietet dir alles, was [Nextended.Aspire.Hosting.Midway](https://fgilde.github.io/Nextended/de/projects/aspire-midway) kann, zum Beispiel Regeln:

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

Midway meldet den Browser selbst am Auth-Server der App an (OpenID Connect, wie Grafana und WebDataStudio). Nur Administratoren des System-Mandanten kommen hinein, als Admins von Midway:

- Der Client `{app}-midway` ist `SystemAdministratorsOnly`.
- `MIDWAY_OIDC_ADMINS=admin` macht sie zu Admins, `MIDWAY_OIDC_DEFAULT_ROLE=none` weist alle anderen ab.
- `MIDWAY_REQUIRE_AUTH` sorgt dafür, dass Midway ohne Anmeldung nicht startet.

Die Anmeldung schützt nur die Oberfläche und ihre API. Der Capture-Pfad `/capture/capture/...` unter derselben Adresse bleibt offen, damit andere Systeme ihre Webhooks dorthin schicken können, ebenso die Zertifizierungsstelle (`/api/ca.crt`). Siehe [Tools melden sich am Auth-Server an](aspire.md#tools-melden-sich-am-auth-server-an).

![Wer Midway öffnet, landet auf der Anmeldeseite der App (dem Auth-Server), dunkel](../assets/screenshots/tools-signin-dark.webp){ .shot loading=lazy }

## Ausgehende Aufrufe über Midway

Die Dienste bekommen die Adressen von Midway vom AppHost (`Coworkee:Midway`):

| Schlüssel | |
|---|---|
| `Url` | Oberfläche und API von Midway, wie die Dienste sie erreichen; die Zertifizierungsstelle kommt von `{Url}/api/ca.crt` |
| `ProxyUrl` | der Forward-Proxy |
| `CaptureUrl` | der Capture-Listener auf dem Port der Oberfläche (`{Url}/capture/capture`) |
| `RouteOutgoingRequests` | der Standardwert der Einstellung unten (`false`) |

Mit diesen Adressen zeigt der Reiter *System* der Einstellungsseite (*Administration > System > App-Einstellungen* in einer generierten App, `/cw/admin/settings`) die Gruppe **Midway** mit der Einstellung **Ausgehende Aufrufe über Midway leiten** (`Midway.RouteOutgoingRequests`, global, standardmäßig aus). Ohne sie (kein Midway im AppHost oder ein Deployment ohne Midway) gibt es die Einstellung nicht, und nichts läuft über Midway.

Ist die Einstellung an, schicken die Clients von `IHttpClientFactory` in jedem Dienst ihre Aufrufe über den Forward-Proxy von Midway: Webhook-Zustellungen, Aufrufe externer APIs, alles, was der Code der App mit einem Client der Factory sendet. Mit `new HttpClient()` erzeugte Clients sind nicht betroffen; `MidwayRouting.Attach(handler)` gibt so einem Handler denselben Schalter.

Die Einstellung wirkt zur Laufzeit, ohne Neustart: Jeder Dienst liest sie alle paar Sekunden (sofort auf der Instanz, die gespeichert hat, über Redis auf den anderen). Aufrufe innerhalb des Systems gehen weiterhin direkt hinaus: Loopback, Hostnamen ohne Punkt (`demo-api`), `*.internal`, `*.local` und Midway selbst.

Änderungen an der Einstellung stehen wie bei jeder anderen im Audit, und die Einstellungsseite jedes Administrators zeigt den neuen Wert sofort. Der Dienst schreibt eine Warnung ins Log, sobald Aufrufe über Midway laufen und sobald sie wieder direkt hinausgehen.

!!! warning "Midway zeichnet alles auf"
    Midway behält Header und Inhalte jedes Aufrufs, den es weiterreicht: Tokens, API-Schlüssel, personenbezogene Daten. Wer die Einstellung einschaltet, ist dafür verantwortlich; schalte sie nach dem Debuggen wieder aus. Aufgezeichnete Aufrufe liegen nur im Speicher von Midway (*Clear recording* im Dashboard oder in der Oberfläche leert ihn).

**Vorrang**: Ein Wert, den ein Administrator gespeichert hat, gilt zuerst. Ohne ihn ist `Coworkee:Midway:RouteOutgoingRequests` (Konfiguration, oder `services.Configure<CoworkeeMidwayOptions>(o => o.RouteOutgoingRequests = true)` im Code) der Standardwert, und *Zurücksetzen* kehrt zu ihm zurück. Steht der Standardwert auf `true`, obwohl es im AppHost kein Midway gibt, schreibt der Dienst beim Start eine Warnung ins Log und schickt alles direkt.

![Die Gruppe Midway auf dem Reiter System der Einstellungsseite (Forest)](../assets/screenshots/midway-setting-light.webp){ .shot loading=lazy }

### HTTPS

Midway entschlüsselt HTTPS: Es beantwortet den TLS-Handshake mit einem Zertifikat seiner eigenen Zertifizierungsstelle, damit es den Aufruf aufzeichnen und weiterreichen kann. Dieser CA wird nicht systemweit vertraut. Stattdessen lädt jeder Dienst sie beim Einschalten von `{Url}/api/ca.crt` und merkt sie sich.

Ein Client, der über Midway geht, nimmt ein Zertifikat, das die normale Prüfung nicht besteht, nur an, wenn all das zutrifft:

- Die unbekannte Kette ist sein einziger Fehler.
- Midway leitet in diesem Moment.
- Die Kette endet genau in dieser CA.

Ein falscher Hostname und jeder andere Fehler werden weiterhin abgelehnt, und ein Client mit eigener Zertifikatsprüfung behält sie (sie läuft zuerst). Lässt sich die CA nicht laden, scheitern HTTPS-Aufrufe über Midway, bis die Einstellung erneut eingeschaltet wird (der Dienst schreibt den Grund ins Log).

![Eine Webhook-Zustellung über den Forward-Proxy, HTTPS entschlüsselt: TLS 1.3, SNI example.com, die signierten Header](../assets/screenshots/midway-outbound-dark.webp){ .shot loading=lazy }

### Webhooks

Webhook-Zustellungen behalten ihren Netzwerkschutz, auch wenn sie über Midway laufen. Das Ziel der Zustellung wird wie immer geprüft (nur öffentliche Adressen, außer private Netze sind erlaubt). Erst dann wird die Verbindung aufgebaut, und zwar ausschließlich zum Forward-Proxy von Midway. Zum Capture-Listener siehe [Testen mit Midway](../modules/webhooks.md#testen-mit-midway).

![Der Capture-Listener hat eine Zustellung products.updated mit ihrem JSON-Body aufgezeichnet](../assets/screenshots/midway-capture-dark.webp){ .shot loading=lazy }

## Deployment

Midway wird mit deployt, wenn die App einen Auth-Server hat (`--without midway` lässt es weg). Ohne Auth-Server ist es im Deployment nicht dabei, und die Einstellung gibt es dort nicht.

| Ziel | |
|---|---|
| Azure Container Apps | die Oberfläche ist der externe Ingress der Container-App (`https://midway.<Umgebungsdomain>`, auf der Seite *Dienste* aufgeführt), mit ihrer Anmeldung; Webhooks anderer Systeme gehen an `https://midway.<Umgebungsdomain>/capture/capture/...`. Forward-Proxy und der eigene Port des Capture-Listeners sind `additionalPortMappings` mit reinem TCP (ein HTTP-Ingress reicht `CONNECT` nicht weiter), nur intern: `http://midway:9000` und `http://midway:9001` innerhalb der Umgebung. Ein Replikat, das Datenverzeichnis auf Azure Files |
| Docker Compose | `midway` lauscht mit seiner Oberfläche auf `127.0.0.1:8104` für den Reverse-Proxy davor, seine Listener nur im Compose-Netz. Daten in `<app>-midway-data` |

## Grenzen

- Nur Clients von `IHttpClientFactory` laufen über Midway (und Handler, die `MidwayRouting.Attach` bekommen); eine Bibliothek mit eigenem `HttpClient` ruft direkt auf.
- Der Capture-Pfad nimmt Aufrufe von jedem an, der die Adresse von Midway kennt; was dort ankommt, wird wie jeder Aufruf aufgezeichnet. Die Antwort ist immer die feste des Listeners.
- Das Image-Tag ist fest (`v0.1.5`); `UseMidway(m => m.WithImageTag("..."))` setzt ein anderes.
