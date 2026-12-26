# Deployment

Der AppHost, der die App auf deinem Rechner startet, beschreibt auch ihr Deployment. `coworkee deploy` veröffentlicht ihn für ein Ziel: Docker Compose für einen einzelnen Linux-Host, Azure Container Apps als Bicep, Kubernetes als Helm-Chart.

Die Tools, die dein AppHost nutzt, werden mit deployt (Keycloak, Grafana mit Prometheus, SigNoz, WebDataStudio, LibreTranslate, Ollama, Open WebUI, Kibana, AspireUI, Redis Commander, RedisInsight, die Management-Oberfläche von RabbitMQ, n8n, Midway, Uptime Kuma, Stirling-PDF, Elsa Studio). Ein Tool, das Daten speichert, bekommt ein Volume, eines mit Weboberfläche eine öffentliche Adresse.

| Ziel | Befehl | Stand |
|---|---|---|
| Docker Compose | `coworkee deploy compose` | geprüft: eine generierte App mit Keycloak, Grafana, WebDataStudio und LibreTranslate läuft aus den veröffentlichten Dateien hinter einem HTTPS-Proxy; der angelegte Administrator meldet sich mit Passwort und über Keycloak an, Grafana zeigt die Daten der App, WebDataStudio öffnet die Datenbank, die maschinelle Übersetzung funktioniert. Ollama und AspireUI werden veröffentlicht und in den Dateien geprüft, aber nicht gestartet |
| Azure Container Apps | `coworkee deploy azure` (`--apply` deployt, `--github` schreibt einen Deploy-Workflow) | Bicep mit den Tools erzeugt, jede Datei kompiliert mit `az bicep build`; `--apply` hat eine echte App mit allen Tools (Dienste, SQL Server, Keycloak, Grafana, WebDataStudio) nach Azure Container Apps deployt |
| Kubernetes | `coworkee deploy k8s` | Helm-Chart mit den Tools erzeugt, `helm lint` und `kubeconform -strict` laufen durch; auf keinem Cluster installiert |

## Was sich im Deployment ändert

Beim Veröffentlichen läuft der AppHost im Publish-Modus mit der Umgebung `Production`. Die App unterscheidet sich dann so vom lokalen Lauf:

| Lokaler Lauf | Deployment |
|---|---|
| Jeder Dienst auf seinem https-Endpunkt | die öffentlichen Adressen hinter deinem Reverse-Proxy, als Parameter `<app>-auth-url` und `<app>-web-url` (und `<app>-airworks-url`, `<app>-elsastudio-url`) |
| Entwicklungszertifikate für die Tokens | zwei Zertifikate aus den Parametern `<app>-signing-certificate` und `<app>-encryption-certificate` (PKCS#12 als Base64), Issuer ist die öffentliche Adresse des Auth-Servers |
| Demo-Benutzer aus `DemoUsers.cs` | ein Administrator aus den Parametern `<app>-admin-email` und `<app>-admin-password`, den die Migrationen in einer leeren Datenbank anlegen (siehe [Der erste Administrator](#der-erste-administrator)) |
| Mailpit | dein Mailserver aus den Parametern `<app>-smtp-host`, `-smtp-port`, `-smtp-username`, `-smtp-password` und `-smtp-from`; Mailpit nur, wenn du es willst (siehe [Mail](#mail)) |
| Keycloak, Grafana, SigNoz, WebDataStudio, LibreTranslate, Ollama, Open WebUI, Kibana, AspireUI, Redis Commander, RedisInsight, RabbitMQ-Management, Prometheus, n8n, Midway, Uptime Kuma, Stirling-PDF | werden mit deployt, außer du lässt eins weg (siehe [Tools](#tools)) |
| Dateien in `.data/blobs` | ein Volume `<app>-files`, das sich die Dienste teilen (Docker Compose) |
| Volumes nach dem Ordner des AppHosts benannt | `<app>-postgres-data`, `<app>-redis-data`, ...: Veröffentlichst du aus einem anderen Checkout, findet das Deployment dieselben Daten |

Was gleich bleibt:

- Die Migrationen laufen einmal als eigener Dienst, bevor die anderen starten, und versuchen es eine Minute lang erneut, solange der Datenbankserver hochfährt. Auf Azure und Kubernetes werden sie zu einem Job.
- Jeder Dienst hat `/health` und `/alive`.
- Die Data-Protection-Schlüssel der Dienste mit Datenbank liegen in dieser Datenbank. API, Auth-Server und Worker teilen sich einen Schlüsselring unter dem Anwendungsnamen `Coworkee`, auch wenn eine Bibliothek wie Elsa einen eigenen Namen setzt.
- Die Web-App speichert ihre Anmeldesitzungen und deren Schlüsselring in Redis.
- Aspire setzt `ASPNETCORE_FORWARDEDHEADERS_ENABLED`, damit die Dienste Schema und Host vom Proxy übernehmen.

Die Migrationen legen auch den ersten Schlüssel dieses Rings an, bevor die Dienste starten. Würden API und Auth-Server gemeinsam mit einem leeren Ring starten, legte jeder einen eigenen Schlüssel an. Keiner könnte dann die Geheimnisse des anderen lesen (ein in der App gespeichertes Captcha- oder Mail-Passwort), bis sein Ring einen Tag später neu geladen wird. Laufen zwei Migrationen gleichzeitig (zwei Replikate), sorgt eine Datenbanksperre dafür, dass nur ein Schlüssel entsteht.

Trifft ein Dienst auf einen Schlüssel, den er nicht kennt, protokolliert er einen Fehler mit der Ursache. Entweder ist der Schlüssel im Speicher, aber der Dienst hat ihn noch nicht geladen (ein Neustart des Dienstes lädt den Ring neu), oder der Speicher hat den Schlüssel nicht (die Dienste teilen sich den Schlüsselspeicher nicht).

Aspire und Docker Compose starten die Dienste erst, wenn die Migrationen abgeschlossen sind (`service_completed_successfully`). Auf Azure startet `coworkee deploy` den Migrations-Job nach den Container-Apps, die Reihenfolge ist dort also nicht erzwungen. Das ist unkritisch: Die Dienste können keinen Schlüssel speichern, bevor der Job die Tabelle angelegt hat, und der Job legt den Schlüssel direkt nach der Migration an.

## Tools

Jedes Tool, das der AppHost nutzt, kommt ins Deployment. Du kannst eines für ein einzelnes Deployment oder dauerhaft weglassen:

```bash
coworkee deploy compose --without grafana --without ollama
```

```csharp
var app = builder.AddCoworkeeApp("shop", options => options.UseGrafana().DeployTool(CoworkeeTools.Grafana, false));
```

`--without` und `--with` setzen `Coworkee:Deploy:Tools:<tool>`, das Vorrang vor `DeployTool` hat. Die Tools heißen `keycloak`, `mailpit`, `libretranslate`, `grafana`, `signoz`, `webdatastudio`, `ollama`, `aspireui`, `kibana`, `openwebui`, `elsastudio` (der Workflow-Designer, ein Projekt der App), `rediscommander`, `redisinsight`, `rabbitmq`, `prometheus`, `n8n`, `midway`, `uptimekuma` und `stirlingpdf`.

`--without rabbitmq` lässt nur die öffentliche Adresse der Management-Oberfläche von RabbitMQ und ihre Anmeldung weg; der Broker des Event-Bus wird immer deployt. `--without prometheus` lässt den Anmelde-Proxy von Prometheus weg, nicht Prometheus selbst, das Grafana braucht. In eigenem Code im AppHost fragst du `app.Deploys(CoworkeeTools.Ollama)` ab, so wie es das Template für Ollama und AspireUI tut.

| Tool | Im Deployment |
|---|---|
| Keycloak | der Realm der App mit dem Client des Auth-Servers (die Tools melden sich am Auth-Server an, nicht im Realm), dazu der erste Administrator als Benutzer mit der Rolle `Administrator`; die Migrationen gleichen ihn bei jedem Deployment ab. Öffentliche Adresse `<app>-keycloak-url`, Daten in `<app>-keycloak-data` (Keycloaks eigene Dateidatenbank), seine Konsole als `admin` mit `KEYCLOAK_PASSWORD`. Demo-Benutzer und Login-Theme bleiben lokal |
| Grafana | mit Prometheus, Loki, Tempo und dem Collector; die Dashboards der App und die Konfiguration stecken in den Images (`<app>-grafana`, ...). Der Administrator meldet sich mit Passwort oder am Auth-Server an. Öffentliche Adresse `<app>-grafana-url`, Daten in `<app>-grafana-data`, `<app>-prometheus-data` und `<app>-loki-data`; Tempo speichert seine Traces im Container |
| SigNoz | mit Collector und ClickHouse; Konfiguration, Dashboards und Alert-Regeln stecken in den Images. Administratoren des System-Mandanten melden sich über oauth2-proxy am Auth-Server an (`<app>-signoz-signin-url`), ohne Auth-Server bei SigNoz selbst (`<app>-signoz-url`). Daten in `<app>-signoz-data` und `<app>-signoz-clickhouse-data`; auf Azure bekommt ClickHouse 1 CPU und 2 GiB und kein Volume (mit Azure Files über SMB scheitern seine Inserts, die Telemetrie ist nach einem Neustart weg) |
| Open WebUI | mit Ollama; der Administrator meldet sich mit Passwort oder am Auth-Server an. Öffentliche Adresse `<app>-openwebui-url`, Daten in `<app>-openwebui-data`, Schlüssel `<app>-openwebui-secret-key` |
| Kibana | hinter oauth2-proxy; Administratoren des System-Mandanten melden sich am Auth-Server an (seine öffentliche Adresse ist Issuer und Token-Endpunkt). Öffentliche Adresse `<app>-kibana-url`, Client-Secret `<app>-kibana-secret`, Cookie-Secret `<app>-kibana-cookie-secret`, Passwort von `kibana_system` `<app>-kibana-password` |
| WebDataStudio | mit der App-Datenbank verbunden; der Administrator meldet sich mit Passwort oder am Auth-Server an. Öffentliche Adresse `<app>-webdatastudio-url`, Daten in `<app>-webdatastudio-data` |
| LibreTranslate | der Übersetzungsdienst der App, nur im internen Netz; die Modelle liegen in `<app>-libretranslate-models`, der erste Start lädt sie herunter |
| Ollama | der Modellserver der App, nur im internen Netz, Modelle in `<app>-ollama-data`. Er braucht einen Host mit genug Arbeitsspeicher |
| AspireUI | mit der Anmeldung des Administrators und der des Auth-Servers, öffentliche Adresse `<app>-aspireui-url`, Daten in `<app>-aspireui-data`. Es steuert das Docker des Hosts über `/var/run/docker.sock` und wird deshalb nur mit Docker Compose deployt (`--with aspireui` erzwingt es, was der Kubernetes-Publisher ablehnt) |
| Redis Commander, RedisInsight | nur mit Auth-Server, jedes hinter oauth2-proxy (Administratoren des System-Mandanten melden sich am Auth-Server an). Öffentliche Adressen `<app>-rediscommander-signin-url` und `<app>-redisinsight-signin-url`; keine eigenen Daten (Redis Commander liest das Redis der App, RedisInsight speichert seine Einstellungen im Container) |
| Prometheus | mit Grafana und Auth-Server: die eigene Weboberfläche von Prometheus hinter oauth2-proxy, öffentliche Adresse `<app>-prometheus-signin-url` |
| n8n | hinter oauth2-proxy und der Auto-Anmeldung von n8n (Administratoren des System-Mandanten melden sich am Auth-Server an und arbeiten als Besitzer von n8n, der erste Administrator), öffentliche Adresse `<app>-n8n-signin-url`, die auch Webhooks und Formulare annimmt; ohne Auth-Server n8n selbst (`<app>-n8n-url`). Daten in `<app>-n8n-data`, seine Datenbank auf dem Postgres-Server der App (neben SQL Server ein eigenes Postgres), Parameter `<app>-n8n-encryption-key`, `<app>-n8n-api-key` (der API-Schlüssel, den es bekommt) und `<app>-n8n-public-api-key` (der Schlüssel für die API von n8n, mit dem die API der App die [KI-Zugangsdaten](n8n.md#ki-modelle-in-n8n) schreibt). Auf Azure 1 CPU und 2 GiB. Siehe [n8n](n8n.md#deployment) |
| Midway | nur mit Auth-Server, an dem es dich selbst anmeldet (Administratoren des System-Mandanten); öffentliche Adresse `<app>-midway-url`, die unter `/capture/capture/...` auch Webhooks anderer Systeme annimmt; Forward-Proxy und der eigene Port des Capture-Listeners bleiben im internen Netz (auf Azure interne TCP-Ports der App). Daten (Regeln, Einstellungen, die CA) in `<app>-midway-data`, ein Replikat. Siehe [Midway](midway.md#deployment) |
| Uptime Kuma | hinter oauth2-proxy (Administratoren des System-Mandanten melden sich am Auth-Server an, Kumas eigene Anmeldung ist aus), öffentliche Adresse `<app>-uptimekuma-signin-url`; die Statusseite `/status/<app>` ist für alle offen. Ohne Auth-Server Kuma selbst (`<app>-uptimekuma-url`). Monitore für jeden Dienst und jedes Tool und die Statusseite werden bei jedem Start eingerichtet. Daten in `<app>-uptimekuma-data`; auf Azure kein Volume (SQLite im WAL-Modus auf Azure Files über SMB ist nicht sicher), der Verlauf der Verfügbarkeit beginnt also nach einem Neustart neu. Siehe [Uptime Kuma](uptime-kuma.md#deployment) |
| Stirling-PDF | hinter oauth2-proxy (Benutzer mit `PdfTools.Use` melden sich am Auth-Server an, Stirlings eigene Anmeldung ist aus), öffentliche Adresse `<app>-stirlingpdf-signin-url`; Stirling selbst bleibt intern. Ohne Auth-Server wird es nicht deployt. Kein Volume; auf Azure 1 CPU und 2 GiB. Siehe [PDF-Werkzeuge](stirling-pdf.md#deployment) |
| RabbitMQ | der Broker von `UseRabbitMq()` wird immer deployt (AMQP nur im internen Netz), Daten in `<app>-rabbitmq-data`. Auf Azure hat er kein Volume: Azure Files bindet mit Modus 0777 ein, dort lehnt Erlang sein Cookie ab, und der Broker startet nicht. Ein Neustart des Containers verliert deshalb die Queues und die Nachrichten, die noch kein Dienst abgeholt hat (die Dienste legen ihre Queues beim Wiederverbinden neu an). Mit Auth-Server meldet dich die Management-Oberfläche selbst dort an (das OAuth-2.0-Backend von RabbitMQ, kein Proxy), öffentliche Adresse `<app>-rabbitmq-url`. Die öffentliche Adresse des Auth-Servers muss https sein: RabbitMQ holt die Schlüssel nur über https und prüft das Zertifikat gegen das CA-Bundle des Images |
| LiveKit | der eigene Medienserver der App für [Chat-Anrufe](../modules/chat.md#anrufe) (`UseChatCalls()`). Bei Docker Compose ein Container mit der Signalisierung auf `127.0.0.1:8105` hinter deinem Proxy (`<app>-livekit-url`, die wss://-Adresse) und den Medienports `7881/tcp` und `7882/udp` offen auf dem Host; auf Azure eine eigene Container-Instanz mit öffentlicher IP und Zertifikat (siehe [Azure Container Apps](#azure-container-apps)). Schlüssel und Secret (`<app>-livekit-key`, `<app>-livekit-secret`) werden erzeugt; die API bekommt sie, der Browser nur das kurzlebige Token. Kubernetes bekommt keinen: Trag in `<app>-chat-calls-url`, `-key` und `-secret` einen eigenen LiveKit-Server ein, das geht für jedes Ziel ([ein anderer LiveKit-Server](../modules/chat.md#ein-anderer-livekit-server)) |
| Mailpit | nur mit `--with mailpit`, für ein Test-Deployment: Jede Mail landet dort, seine Weboberfläche (`<app>-mail-url`) fragt nach E-Mail und Passwort des Administrators |

Jedes Tool mit Weboberfläche steht wie die Dienste hinter deinem Reverse-Proxy; seine öffentliche Adresse erscheint auch auf der Admin-Seite **Dienste** (`Coworkee:Services`).

## Der erste Administrator

Ist die Datenbank leer, legen die Migrationen den Administrator aus `<app>-admin-email` und `<app>-admin-password` an, mit dem Mandanten und den Einstellungen des Templates, und der Realm eines im Deployment enthaltenen Keycloak bekommt denselben Benutzer. `coworkee deploy compose` fragt nach der E-Mail (oder verwendet `--admin-email`, eine Umgebungsvariable `SHOP_ADMIN_EMAIL` oder `admin@<app>.local`), erzeugt das Passwort und gibt beides am Ende seiner Ausgabe aus, sonst nirgends. Mit derselben E-Mail und demselben Passwort meldest du dich an der App, an Keycloak, Grafana, WebDataStudio, Open WebUI, AspireUI und Mailpit an.

Lässt du beide Werte leer, wird nichts angelegt: Die App zeigt ihre Setup-Seite, auf der du mit `<app>-setup-token` Mandant und Administrator selbst einrichtest. Eine eingerichtete Datenbank bleibt, wie sie ist; ein geändertes Passwort in `.env` gilt für Keycloak und die Tools, aber nicht für das Konto in der App.

Jeder Lauf der Migrationen (jedes `docker compose up`, der Container-Apps-Job nach jedem Deployment, der Helm-Hook) führt auch die [Seed-Contributors](../fundamentals/persistence.md#seed-contributors) der App aus. So kommen Daten, die du in einem Seed ergänzt, in die deployte Datenbank. Schlägt ein Contributor fehl, endet der Lauf mit Exit-Code 1, und die Dienste starten nicht. Rollen und Berechtigungen, die du später in `DeploymentSeed` ergänzt, kommen nur mit `options.SyncRolesInDeployments = true` in eine deployte Datenbank.

## Mail

Ein Deployment verschickt Mails über deinen Mailserver. `coworkee deploy compose` fragt nach Host, Port, Benutzer, Passwort und Absender (oder liest `SHOP_SMTP_HOST`, ... aus der Umgebung) und schreibt sie in `.env`; was du leer lässt, trägst du später ein. Sie werden zu den Vorgaben der Mail-Einstellungen, die Administratoren auf der zugehörigen Seite ändern können. `UseMail(endpoint)` im AppHost verwendet stattdessen eine andere SMTP-Ressource, `--with mailpit` verwendet Mailpit.

## Docker Compose

```bash
coworkee deploy compose
```

Der Befehl schreibt `deploy/compose` in die Solution (`-o` für einen anderen Ordner):

- `docker-compose.yaml`: Postgres oder SQL Server, Redis, die Migrationen, Auth-Server, API, Web-App, die Tools und das Aspire-Dashboard für Logs und Traces (auf einem zufälligen Port des Hosts und ohne öffentliche Adresse, die Seite Dienste der App zeigt es also nur, wenn du `Coworkee:Services:dashboard:Url` setzt).
- `.env`: jeder Parameter. Die CLI füllt aus, was sie kann: zufällige Passwörter und das Setup-Token, den Administrator, die beiden Token-Zertifikate, das Schlüsselpaar für Web-Push (mit Benachrichtigungen und `pwa`), die Images und die Ports. Nach dem Mailserver fragt sie in der Konsole. Eine Umgebungsvariable gleichen Namens (`SHOP_WEB_URL=...`) wird übernommen. Werte eines früheren Laufs bleiben erhalten, ein zweites `coworkee deploy` ändert also weder Passwörter noch Zertifikate.
- die Images `<app>-migrations`, `<app>-auth`, `<app>-api`, `<app>-web` (`dotnet publish -t:PublishContainer`) und die der Tools, die Dateien der App enthalten (`<app>-grafana`, `<app>-prometheus`, ..., `docker build`), in deinem lokalen Docker; `--no-build` lässt das weg.

Am Ende listet die CLI jeden Dienst und jedes Tool mit Loopback-Port und öffentlicher Adresse auf und sagt dir, wie du dich anmeldest.

Die öffentlichen Adressen trägst du in `.env` ein:

```bash
SHOP_AUTH_URL=https://auth.example.com
SHOP_WEB_URL=https://shop.example.com
SHOP_KEYCLOAK_URL=https://login.example.com
SHOP_GRAFANA_URL=https://grafana.example.com
SHOP_WEBDATASTUDIO_URL=https://data.example.com
```

Die Dienste lauschen auf dem Loopback des Hosts, in der Reihenfolge, in der sie hinzugefügt wurden: Auth-Server `127.0.0.1:8080`, API `8081`, Web-App `8082` (AirWorks `8083`). Die Tools haben feste Ports:

| Tool | Port |
|---|---|
| Keycloak | `8090` |
| Grafana | `8091` |
| WebDataStudio | `8092` |
| AspireUI | `8093` |
| Mailpit | `8094` |
| Kibana | `8096` |
| Open WebUI | `8097` |
| SigNoz | `8098` |
| Redis Commander | `8099` (nur mit Auth-Server) |
| RedisInsight | `8100` (nur mit Auth-Server) |
| RabbitMQ-Management | `8101` (nur mit Auth-Server) |
| Prometheus | `8102` (nur mit Auth-Server) |
| n8n | `8103` |
| Midway | `8104` (nur mit Auth-Server) |
| LiveKit | `8105` (mit Chat-Anrufen; seine Medienports `7881/tcp` und `7882/udp` liegen direkt auf dem Host und müssen in der Firewall offen sein) |
| Uptime Kuma | `8106` |
| PDF-Werkzeuge | `8108` (nur mit Auth-Server) |

HTTPS übernimmt ein Reverse-Proxy davor, zum Beispiel Caddy, der sich die Zertifikate bei Let's Encrypt holt:

```caddyfile
auth.example.com {
	reverse_proxy 127.0.0.1:8080
}

shop.example.com {
	reverse_proxy 127.0.0.1:8082
}

login.example.com {
	reverse_proxy 127.0.0.1:8090
}

grafana.example.com {
	reverse_proxy 127.0.0.1:8091
}

data.example.com {
	reverse_proxy 127.0.0.1:8092
}

# Chat-Anrufe: SHOP_LIVEKIT_URL=wss://livekit.example.com
livekit.example.com {
	reverse_proxy 127.0.0.1:8105
}
```

Auch die Dienste verwenden die öffentliche Adresse des Auth-Servers: Die Web-App meldet sich dort an, die API prüft Tokens dagegen. Der Host muss den Namen also auflösen können und dem Zertifikat vertrauen, was bei einem öffentlichen Zertifikat der Fall ist.

Kopiere den Ordner auf den Host und lade die Images dort, oder baue sie dort mit `coworkee deploy compose`. Dann startest du alles auf dem Host:

```bash
docker compose up -d
```

Öffne die Web-Adresse und melde dich als der Administrator an, den `coworkee deploy` ausgegeben hat. Hast du den Administrator leer gelassen, zeigt die App stattdessen die Setup-Seite: Gib `SHOP_SETUP_TOKEN` aus `.env` ein, den Namen deines Mandanten und den ersten Administrator.

### Auf deinem Rechner ausprobieren

Docker Desktop reicht. Namen unter `localtest.me` zeigen auf `127.0.0.1`. Ein Caddy-Container mit eigener Zertifizierungsstelle übernimmt die Rolle des Reverse-Proxys, und die anderen Container erreichen ihn unter denselben Namen. Leg diese beiden Dateien neben `docker-compose.yaml`:

```caddyfile title="Caddyfile"
app.localtest.me:8443 {
	tls internal
	reverse_proxy shop-web:8080
}

auth.localtest.me:8443 {
	tls internal
	reverse_proxy shop-auth:8080
}

keycloak.localtest.me:8443 {
	tls internal
	reverse_proxy keycloak:8080
}

grafana.localtest.me:8443 {
	tls internal
	reverse_proxy grafana:3000
}

data.localtest.me:8443 {
	tls internal
	reverse_proxy webdatastudio:8080
}
```

```yaml title="compose.proxy.yaml"
services:
  caddy:
    image: caddy:2.10
    ports:
      - "8443:8443"
    volumes:
      - ./Caddyfile:/etc/caddy/Caddyfile:ro
      - caddy-data:/data
    networks:
      aspire:
        aliases: [app.localtest.me, auth.localtest.me, keycloak.localtest.me, grafana.localtest.me, data.localtest.me]
  shop-auth: &trust
    environment:
      SSL_CERT_FILE: /etc/ssl/caddy-root.crt
    volumes:
      - ./caddy-root.crt:/etc/ssl/caddy-root.crt:ro
    depends_on:
      caddy:
        condition: service_started
  shop-api: *trust
  shop-web: *trust
volumes:
  caddy-data: {}
```

```bash
# die Adressen als Umgebungsvariablen: coworkee deploy übernimmt sie in .env
export SHOP_AUTH_URL=https://auth.localtest.me:8443 SHOP_WEB_URL=https://app.localtest.me:8443 SHOP_KEYCLOAK_URL=https://keycloak.localtest.me:8443 \
  SHOP_GRAFANA_URL=https://grafana.localtest.me:8443 SHOP_WEBDATASTUDIO_URL=https://data.localtest.me:8443
coworkee deploy compose
cd deploy/compose
docker compose -f docker-compose.yaml -f compose.proxy.yaml up -d caddy
docker compose cp caddy:/data/caddy/pki/authorities/local/root.crt caddy-root.crt
docker compose -f docker-compose.yaml -f compose.proxy.yaml up -d
```

Die Dienste vertrauen Caddys eigener Zertifizierungsstelle über `caddy-root.crt`; der Browser warnt davor, das ist hier normal.

Manche Router (zum Beispiel eine Fritz!Box) lösen Namen nicht auf, die auf `127.0.0.1` zeigen. Dann trag die Namen mit `127.0.0.1` in deine hosts-Datei ein oder starte den Browser mit `--host-resolver-rules="MAP *.localtest.me 127.0.0.1"`.

Keycloak, Grafana und WebDataStudio kommunizieren über das Container-Netz miteinander, Caddy vertrauen müssen also nur Auth-Server, API und Web-App.

### Dein eigener Identity Provider

Willst du dich über ein Keycloak anmelden, das woanders läuft (oder über einen anderen OpenID-Connect-Provider), deploye ohne das Keycloak des AppHosts (`--without keycloak`) und trag deinen Provider beim Auth-Server und bei der API ein, in `docker-compose.yaml` oder einer Override-Datei:

```yaml
  shop-auth:
    environment:
      Coworkee__Auth__External__Mode: Both
      Coworkee__Auth__External__Providers__keycloak__DisplayName: Keycloak
      Coworkee__Auth__External__Providers__keycloak__Authority: https://login.example.com/realms/shop
      Coworkee__Auth__External__Providers__keycloak__ClientId: shop-auth
      Coworkee__Auth__External__Providers__keycloak__ClientSecret: ${KEYCLOAK_CLIENT_SECRET}
  shop-api:
    environment:
      Coworkee__Auth__External__Mode: Both
      Coworkee__Auth__External__Providers__keycloak__DisplayName: Keycloak
```

Der Client im Realm leitet auf `https://auth.example.com/signin-keycloak` zurück. Erreicht der Auth-Server den Provider unter einer anderen Adresse als der Browser, trägst du in `...__BrowserUrl` die Adresse des Browsers ein (für sein eigenes Keycloak setzt der AppHost sie selbst).

## Azure Container Apps

```bash
coworkee deploy azure
az bicep build --file deploy/azure/main.bicep
```

Der Befehl schreibt `main.bicep` mit einer Container-Apps-Umgebung und einer Registry, dazu eine Bicep-Datei pro Dienst. Die Postgres- und Redis-Container werden zu Container-Apps mit Volumes, die Migrationen zu einem Container-Apps-Job. Für die Produktion verwendest du die verwalteten Dienste und übergibst sie der App (mit `Aspire.Hosting.Azure.PostgreSQL` im AppHost):

```csharp
var database = builder.AddAzurePostgresFlexibleServer("postgres").RunAsContainer().AddDatabase("myapp");
var app = builder.AddCoworkeeApp("myapp", options => options.UseDatabase(database));
```

Dateien brauchen einen Speicher, den sich alle Replikate teilen: Erzeuge die App mit `--storage azureBlob`.

Du kannst auch mit `azd init` und `azd up` deployen. Dort setzt du die Parameter: die öffentlichen Adressen der Dienste und Tools, den Administrator, den Mailserver, die beiden Zertifikate und das Setup-Token (wie man sie erzeugt, zeigt `coworkee deploy compose`). Die Images der Tools, die Dateien der App enthalten, baut azd aus Dockerfiles unter `src/<App>.AppHost/observability/.generated/publish`. Der Migrations-Job läuft nur, wenn du ihn startest, also nach jedem Deployment: `az containerapp job start -n shop-migrations -g <ressourcengruppe>`.

**Nicht geprüft:** dieser Weg mit azd; das Bicep kompiliert. `coworkee deploy azure --apply` (oben) hat eine echte App deployt.

Mit [Chat-Anrufen](../modules/chat.md#anrufe) kommt `livekit.bicep` dazu. Es enthält eine Azure Container Instance in der Ressourcengruppe der App mit öffentlicher IP und dem DNS-Namen `livekit-<hash>.<region>.azurecontainer.io`. Darin laufen zwei Container:

- LiveKit, mit Medien auf `7881/tcp` und `7882/udp` und TURN auf `3478/udp` und über TLS auf 443
- Caddy vor der Signalisierung und TURN auf 80/443, mit einem Zertifikat von Let's Encrypt

In Container Apps kann LiveKit nicht laufen: Sie haben kein UDP, und TCP von außen nur in einer Umgebung mit eigenem virtuellen Netz. Die API bekommt die Adresse aus der Ausgabe der Bicep-Vorlage und Schlüssel und Secret als Container-App-Secrets; die Content-Security-Policy der Web-App erlaubt die Adresse.

Die Instanz läuft ständig (1,5 vCPU, 1,5 GiB). Ihr Zertifikat liegt auf einer Azure-Files-Freigabe eines Speicherkontos derselben Ressourcengruppe (mit dem Kontoschlüssel eingebunden). Dank des TURN-Servers von LiveKit kommen die Medien auch in Netzen an, die nur 443 hinauslassen. **Nicht geprüft:** Medien über TURN in einem echten Deployment; das Bicep wird von Tests geprüft, die Konfiguration von LiveKit und Caddy in Docker.

### Von deinem Rechner deployen

```bash
az login
coworkee deploy azure --resource-group shop-test --location germanywestcentral --apply
```

Der Befehl veröffentlicht den AppHost, prüft das Konto, mit dem die Azure CLI angemeldet ist, und lässt Aspire genau in diese Ressourcengruppe bauen, pushen und deployen. Fehlt die Gruppe, wird sie angelegt; im Abonnement selbst entsteht nichts. Danach startet die CLI den Migrations-Job und schreibt `.coworkee/deployments/<name>.json` mit den Adressen. Dazu gehört das Aspire-Dashboard der Umgebung (`aspire-dashboard`: `https://aspire-dashboard.ext.<Standarddomäne>`), wenn das veröffentlichte Bicep es deployt; die Seite Dienste der App zeigt es auch, siehe [Das Aspire-Dashboard auf der Seite Dienste](aspire.md#das-aspire-dashboard-auf-der-seite-dienste).

Die erzeugten Parameter (Administrator, Passwörter, Zertifikate, Push-Schlüssel) liegen in `.coworkee/deployments/<name>.secrets.json`, das Git ignoriert. Das nächste Deployment mit demselben Namen verwendet sie wieder, damit Datenbankpasswort und Token-Zertifikate gleich bleiben.

Die Schalter:

- `--name` benennt das Deployment (Standard: die Ressourcengruppe).
- `--subscription` wählt ein anderes Abonnement als das der Azure CLI.
- `--yes` überspringt die Rückfrage.
- `--admin-email` setzt den Administrator (Standard: das angemeldete Konto).

Umgebungsvariablen mit den Namen der `.env`-Schlüssel von Docker Compose (`SHOP_ADMIN_EMAIL`, `SHOP_ADMIN_PASSWORD`, `SHOP_SMTP_HOST`, ...) werden verwendet, solange noch kein Wert gespeichert ist.

**Mehrere Konten und Gast-Mandanten.** Die Azure CLI kann mit mehreren Konten gleichzeitig angemeldet sein. `az login` fügt eines hinzu, und `az login --tenant <Id oder Domain>` meldet dich in einem Mandanten an, in dem dein Konto Gast ist. `az account list --all` zeigt die Abonnements aller Konten mit `user.name` und `tenantId`.

`--subscription <id>` wählt das Abonnement und damit das Konto. Jeder `az`-Aufruf des Deployments übergibt `--subscription`, und auch der AppHost holt seine Tokens bei der Azure CLI mit `--subscription`, nicht nur mit dem Mandanten. Sonst würde `az` mit dem Konto seines Standardabonnements antworten, das auf das Ziel womöglich keinen Zugriff hat. Im Eintrag des Deployments stehen Abonnement, Mandant und Konto.

**Eigene Anmeldung pro App.** `--own-azure-sign-in` gibt der App eine eigene Anmeldung, getrennt von der globalen in `~/.azure`: Die CLI setzt `AZURE_CONFIG_DIR` auf `~/.coworkee/azure/<Ordnername der App>-<Hash des App-Pfads>`, für sich und jeden Prozess, den sie startet (`az`, den AppHost, das Azure-CLI-Credential von Aspire). Dort meldest du dich einmal an:

```bash
AZURE_CONFIG_DIR=~/.coworkee/azure/<ordner> az login     # die CLI nennt den Ordner, wenn er nicht angemeldet ist
coworkee deploy azure --resource-group shop-test --location germanywestcentral --apply --own-azure-sign-in
```

Der Eintrag vermerkt `"ownAzureSignIn": true` (nie den Ordner oder ein Token), sodass das nächste `coworkee deploy azure --apply --name <name>` ohne den Schalter dieselbe Anmeldung nutzt; `--own-azure-sign-in false` kehrt zur globalen zurück. Ist `AZURE_CONFIG_DIR` in der Umgebung schon gesetzt, nutzt das Deployment diesen Ordner, ohne es zu vermerken. Der Ordner enthält Tokens und liegt in deinem Benutzerprofil, nie im Repository.

**Das Credential des Deploy-Schritts.** `coworkee deploy` setzt `Azure:CredentialSource=AzureCli`. Damit verwendet Aspire (13.x) für Provisionierung, Registry-Login und Push `AzureCliCredential` und nicht Visual Studio, einen interaktiven Browser oder `DefaultAzureCredential` (auch Aspires Standard im Publish-Modus ist die Azure CLI). Dieses Credential startet `az account get-access-token` als Kindprozess mit der Umgebung des AppHosts, `AZURE_CONFIG_DIR` gilt also auch dort.

Aspires eigenes Credential fragt nur nach dem Mandanten. Sind beim Deployment nach Azure `Azure:CredentialSource=AzureCli` und `Azure:SubscriptionId` gesetzt, ersetzt `AddCoworkeeApp` es deshalb durch eines, das nach dem Abonnement fragt (`az account get-access-token --subscription <id>`).

In [Coworkee Studio](../getting-started/studio.md#deployen) führt **Deployen …** in der Übersicht einer App denselben Befehl als Assistent aus. Er prüft zuerst die Anmeldung der Azure CLI (die globale oder, wenn eingeschaltet, die [eigene der App](../getting-started/studio.md#eigene-anmeldung-pro-app)). Dann wählst du:

- das Abonnement aus denen aller angemeldeten Konten (**Mit einem anderen Konto anmelden** fügt eines hinzu, auch in einem Gast-Mandanten)
- die Ressourcengruppe, neu oder eine deiner Gruppen
- Region, Administrator und Tools

Die Zusammenfassung zeigt, dass alles in diese eine Ressourcengruppe geht. **Deployen** führt `coworkee deploy azure --apply --yes` mit diesen Werten aus und zeigt die Ausgabe live; **Aktualisieren** bei einem gespeicherten Deployment führt den Befehl mit den Werten seines Eintrags erneut aus.

![Der Deploy-Assistent von Coworkee Studio, Zusammenfassung](../assets/screenshots/studio-deploy-light-de.webp)

### Jeden Branch mit GitHub Actions deployen

```bash
coworkee deploy azure --github --location germanywestcentral --branches main develop 'release/*'
```

Der Befehl schreibt `.github/workflows/deploy-azure.yml`: Jeder Push auf einen der Branches deployt diesen Branch mit `coworkee deploy azure --apply` in eine eigene Ressourcengruppe. Denselben Workflow bekommst du mit der Option `deployWorkflow`, entweder beim Anlegen der App (`coworkee new --deploy-workflow azure`, die Spezifikation, die Gruppe *Werkzeuge* im Studio) oder später (`coworkee add deployWorkflow azure deployBranches main,develop`). Seine Einstellungen:

| Einstellung | `deploy azure --github` | Option | Standard |
|---|---|---|---|
| Präfix der Ressourcengruppen | `--resource-group-prefix` | `deployResourceGroupPrefix` | der Name der App in Kleinbuchstaben |
| Azure-Region | `--location` | `deployLocation` | `germanywestcentral` |
| Branches (`*` wie in GitHub) | `--branches` | `deployBranches` (durch Kommas getrennt) | `main` |
| Mit dem Branch löschen | `--teardown-on-delete true` | `deployTeardown` | `false` |

Sie liegen wie jede Option in `.coworkee/app.json`. `coworkee deploy azure --github` ohne Schalter schreibt den Workflow daraus neu, etwa nach einem `coworkee update`. Das Studio zeigt sie in der Deploy-Karte unter *GitHub-Deploy-Workflow …*, wo du sie änderst und den Workflow neu schreibst (unten zu sehen).

Die erste Zeile der Datei enthält einen Hash dessen, was coworkee geschrieben hat. Daran merkt coworkee, wenn du die Datei von Hand änderst:

- Die CLI überschreibt sie nur mit `--force`.
- Das Studio fragt, ob es deine Änderungen überschreiben oder deine Datei behalten soll.
- `coworkee add` lässt sie mit einer Warnung stehen.
- `coworkee remove deployWorkflow` löscht sie nur, wenn sie unverändert ist.

![Der GitHub-Deploy-Workflow in Coworkee Studio](../assets/screenshots/studio-deploy-workflow-light-de.webp)

Was ein Lauf tut:

- **Auslöser:** ein Push auf einen genannten Branch und *Run workflow* (`workflow_dispatch`) für den gewählten Branch; mit Teardown auch das Löschen eines Branches.
- **Eine Umgebung je Branch:** eine GitHub-Umgebung mit dem Namen des Branches (GitHub legt sie beim ersten Lauf an) und die Ressourcengruppe `<präfix>-<branch>`. Der Branch wird kleingeschrieben, jede Folge von Zeichen außer `a-z`, `0-9` und `-` wird zu einem `-`, und der Name wird auf die 90 Zeichen gekürzt, die Azure erlaubt: Aus `feature/Login_Page` wird `shop-feature-login-page`. Der Deployment-Name in `.coworkee/deployments` ist derselbe Branch-Name.
- **Schritte:** Checkout; .NET aus `global.json`; Node.js 22, wenn die App den AirWorks-Client hat; der Workload `wasm-tools`, wenn ein Projekt natives WebAssembly linkt (`WasmBuildNative`, `RunAOTCompilation`, die Client-Entities in SQLite); die Coworkee CLI als dotnet-Tool in der `CoworkeeVersion` aus `Directory.Packages.props` (von nuget.org: ein lokaler Entwicklungs-Feed erreicht den Runner nicht); `azure/login` mit OIDC; `coworkee deploy azure --resource-group <gruppe> --location <region> --name <branch> --apply --yes`.
- **Ein Lauf je Branch zur Zeit:** Ein zweiter Push wartet, bis das erste Deployment durch ist.

#### Werte, die von Lauf zu Lauf bleiben

Der Runner startet leer, ein Deployment darf aber nicht jedes Mal neue Werte bekommen: Postgres behält das Passwort des ersten Laufs in seinem Volume, und neue Token-Zertifikate würden alle abmelden. Deshalb speichert der Workflow die erzeugten Parameter jeder Umgebung in ihrem GitHub-Umgebungs-Secret `COWORKEE_DEPLOY_SECRETS` (der Inhalt von `<name>.secrets.json`). Vor dem Deployment legt er sie dorthin zurück, wo `coworkee deploy` sie sucht. Danach, auch nach einem fehlgeschlagenen Lauf, speichert er sie, wenn sie sich geändert haben (beim ersten Lauf oder mit einem neueren Coworkee, das neue Parameter hat).

Um ein Secret zu schreiben, braucht der Workflow ein Token: das Repository-Secret `COWORKEE_SECRETS_TOKEN`. Ein Lauf ohne dieses Token und ohne gespeicherte Werte bricht ab, bevor er etwas deployt.

Einige Werte kannst du selbst wählen, mit GitHub-Variablen und -Secrets, die wie die Docker-Compose-Schlüssel heißen. Du setzt sie für alle Umgebungen (auf Repository-Ebene) oder für eine (auf Umgebungs-Ebene). `SHOP` ist der Name der App in Großbuchstaben:

- für den ersten Administrator die Variable `SHOP_ADMIN_EMAIL` und das Secret `SHOP_ADMIN_PASSWORD`
- für den Mailserver die Variablen `SHOP_SMTP_HOST`, `SHOP_SMTP_PORT`, `SHOP_SMTP_USERNAME`, `SHOP_SMTP_FROM` und das Secret `SHOP_SMTP_PASSWORD`

Sie gelten beim ersten Lauf einer Umgebung; danach hat der gespeicherte Wert Vorrang. Setz das Passwort des Administrators selbst: Ein erzeugtes steht nur in `COWORKEE_DEPLOY_SECRETS`, und GitHub zeigt kein Secret an.

!!! warning "Mit dem Branch löschen"
    Mit `deployTeardown` (`--teardown-on-delete true`) verschwindet mit einem gelöschten Branch auch seine Ressourcengruppe **mit allem darin**: die Datenbank, die Dateien, die Secrets. Es gibt kein Zurück und kein Backup. Der Workflow tut das nie für den Standard-Branch und nur für Branches der Liste, aber ein versehentlich gelöschter Branch oder ein Pull Request, der mit *Delete branch* gemergt wird, genügt. Lass es für jede Umgebung aus, deren Daten zählen, und halte die Rollenzuweisungen aus dem nächsten Abschnitt eng, damit die Identität nicht mehr löschen kann als diese Gruppen.

#### Einmalige Einrichtung in Azure und GitHub

coworkee schreibt nur den Workflow, an Azure und GitHub ändert es nie etwas. Die Identität richtest du einmal selbst ein:

1. **Eine App-Registrierung** für den Workflow: `az ad app create --display-name shop-github-deploy`, dann `az ad sp create --id <appId>`. Sie bekommt kein Client-Secret.
2. **Eine Verbundanmeldeinformation (federated credential) je Branch-Umgebung**, damit sich ein Lauf dieses Branches als App-Registrierung anmelden darf: Aussteller `https://token.actions.githubusercontent.com`, Zielgruppe `api://AzureADTokenExchange`, Subjekt `repo:<owner>/<repo>:environment:<branch>`:

    ```bash
    az ad app federated-credential create --id <appId> --parameters '{"name":"shop-main","issuer":"https://token.actions.githubusercontent.com","subject":"repo:acme/shop:environment:main","audiences":["api://AzureADTokenExchange"]}'
    ```

    Eine App-Registrierung kann höchstens 20 Verbundanmeldeinformationen haben, und das Subjekt nennt genau eine Umgebung: Ein Muster wie `release/*` braucht eine pro passendem Branch (oder die flexiblen Verbundanmeldeinformationen von Entra, die Subjekte per Muster vergleichen).
3. **Rollenzuweisungen, so eng wie möglich.** Das Deployment legt Ressourcen in der Ressourcengruppe an und gibt der verwalteten Identität der Container-Apps Pull-Rechte auf die Registry. Deshalb braucht die Identität *Contributor* (Mitwirkender) und *Role Based Access Control Administrator*, letztere mit der Bedingung, dass sie nur die Rollen vergeben darf, die Aspire vergibt: AcrPull und die der Azure-Ressourcen, die dein AppHost hinzufügt. Wo du sie zuweist, entscheidet, was die Identität darf:
    - **Minimale Rechte (empfohlen):** Leg die Ressourcengruppe jeder Umgebung selbst an (`az group create -n shop-main -l germanywestcentral`) und weise beide Rollen nur auf dieser Gruppe zu. Die Identität kann außerhalb der Gruppen deiner Umgebungen nichts ändern, und der Teardown kann nichts anderes löschen. Ein neuer Branch braucht vorher seine Gruppe, seine Rollenzuweisungen und seine Verbundanmeldeinformation.
    - **Gruppen, die der Workflow anlegt:** Eine Ressourcengruppe, die es noch nicht gibt, lässt sich nur mit Rechten auf dem Abonnement anlegen, also werden beide Rollen dort zugewiesen. Dann deployt jeder Branch ohne Vorbereitung, aber die Identität kann alles im Abonnement ändern: Gib diesen Umgebungen ein eigenes Abonnement. Weise nie *Owner* (Besitzer) zu.
4. **In GitHub** (Settings, Secrets and variables, Actions): die Secrets `AZURE_CLIENT_ID` (die Anwendungs-ID der App-Registrierung), `AZURE_TENANT_ID` und `AZURE_SUBSCRIPTION_ID`, auf dem Repository oder je Umgebung (dann kann jeder Branch ein anderes Abonnement nutzen); `COWORKEE_SECRETS_TOKEN`, ein Fine-grained Personal Access Token nur für dieses Repository mit der Berechtigung *Environments: Read and write*; die Werte für Administrator und Mail von oben. Schutzregeln einer Umgebung (etwa erforderliche Reviewer für `main`) gelten für ihre Deployments.

**Nicht geprüft:** Der Workflow wird erzeugt und als Text getestet; gegen Azure ist er noch nicht gelaufen.

### Die Umgebungsansicht

Die [Seite Umgebung](../features/blazor-ui.md#umgebung) zeigt überall die eigenen Variablen der API. Damit sie jede Container-App und jeden Job des Deployments zeigt, schalte die Azure-Quelle im AppHost ein:

```csharp
var app = builder.AddCoworkeeApp("shop", options => options.EnvironmentView.Azure = true);
```

Das veröffentlichte Bicep gibt dann jeder API eine benutzerzugewiesene verwaltete Identität (`shop-api-identity`) und fügt ein Modul `shop-environment-reader` mit der Rolle und je API ein Modul `shop-api-environment-access` mit ihrer Zuweisung hinzu. Zusammen enthalten sie:

- eine **benutzerdefinierte Rolle** *Coworkee environment reader (&lt;Abonnement-Id&gt;/&lt;Ressourcengruppe&gt;)* (Namen benutzerdefinierter Rollen sind im ganzen Entra-Mandanten eindeutig) mit genau vier Aktionen, `Microsoft.App/containerApps/read`, `Microsoft.App/containerApps/listSecrets/action`, `Microsoft.App/jobs/read` und `Microsoft.App/jobs/listSecrets/action`. Sie hat keine Schreibaktion, und die Ressourcengruppe ist ihr einziger zuweisbarer Bereich;
- ihre Zuweisung an die Identität jeder API auf dieser Ressourcengruppe;
- die Id der Ressourcengruppe für die API (`Coworkee:EnvironmentView:ResourceGroupId`).

Mit der Identität liest die API die Container-Apps und Jobs dieser Gruppe über Azure Resource Manager. Ihre Secret-Werte liest sie nur, wenn ein Administrator einen aufdeckt oder kopiert. Azure speichert Rollendefinitionen unter dem Abonnement (die Id ist `/subscriptions/.../roleDefinitions/<guid>`), aber eine mit der Ressourcengruppe als zuweisbarem Bereich ist nur darin verwendbar. Nichts Bestehendes wird geändert.

Das Konto, das deployt, braucht `Microsoft.Authorization/roleDefinitions/write` und `roleAssignments/write` auf der Ressourcengruppe, also *Besitzer* oder *Benutzerzugriffsadministrator*. Mit einem *Mitwirkenden* schlägt das Deployment fehl, ebenso mit einer Identität, die nur *Administrator für rollenbasierte Zugriffssteuerung* mit der Bedingung aus der GitHub-Actions-Einrichtung oben hat. Fehlt die Rollenzuweisung oder lehnt ARM die Anfrage ab, zeigt die Seite wieder nur die eigenen Variablen der API und weist darauf hin, die Rollenzuweisung zu prüfen.

Lässt du die Option aus (der Standard), wird nichts davon deployt: Die Seite zeigt den eigenen Prozess der API und sagt, wie man die Azure-Quelle einschaltet. Docker Compose und Kubernetes ignorieren die Option. **Nicht geprüft:** ein Deployment mit eingeschalteter Option gegen Azure; das Bicep kompiliert und wird von Tests geprüft, die ARM-Aufrufe gegen aufgezeichnete Antworten.

## Kubernetes

```bash
coworkee deploy k8s
helm lint deploy/k8s
helm template deploy/k8s | kubeconform -strict -summary
```

Der Befehl schreibt ein Helm-Chart (`Chart.yaml`, `values.yaml`, `templates/`) mit einem Deployment und einem Service pro Dienst. Aspires Kubernetes-Publisher ist seit Aspire 17 stabil. `coworkee deploy` repariert weiterhin zwei Dinge in seiner Ausgabe: Einstellungsnamen mit Punkt werden mit `index` gelesen, und die Migrationen werden zu einem Job, den Helm nach jeder Installation und jedem Upgrade startet.

Fülle `values.yaml` aus: die öffentlichen Adressen (`shop_web_url`, `shop_auth_url`, `shop_keycloak_url`, ..., pro Dienst wiederholt), den Administrator, den Mailserver, die Secrets (Connection-Strings, Passwörter, Zertifikate, Setup-Token) und die Images, die du in deine Registry pushst (`dotnet publish -t:PublishContainer -p:ContainerRegistry=...`, `docker build` für die Tools). Ingress und TLS liefert dein Cluster: Richte die öffentlichen Adressen auf die Web-App, den Auth-Server und die Tools.

**Nicht geprüft:** Das Chart besteht Lint und Validierung, auf einem Cluster lief es noch nicht. Seine Volumes sind `emptyDir`, die Daten von Postgres, Redis und den Tools und die Dateien gehen also mit dem Pod verloren. Bevor du dich darauf verlässt, verwende verwaltete Datenbanken (`UseDatabase`, `UseRedis`) und Azure-Blob-Speicher, oder stell die Volumes auf Persistent Volume Claims um.

## Eine eigene Umgebung

`Coworkee:Deploy:Target` (`compose`, `azure`, `k8s`) wählt die Umgebung; `coworkee deploy` übergibt den Wert. Fügt der AppHost vor `AddCoworkeeApp` selbst eine Compute-Umgebung hinzu, bleibt es bei dieser, zum Beispiel `builder.AddDockerComposeEnvironment("compose").WithDashboard(false)`. `aspire publish` funktioniert auch, sobald die Aspire-CLI zur Aspire-Version des AppHosts passt; `coworkee deploy` startet den AppHost direkt und braucht sie nicht.
