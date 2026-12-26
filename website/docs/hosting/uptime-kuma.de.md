# Uptime Kuma

[Uptime Kuma](https://uptime.kuma.pet/) (MIT) überwacht, ob die Dienste der App antworten, und zeigt es auf einer öffentlichen Statusseite. `options.UseUptimeKuma()` startet es neben der App. Bei jedem Start wird es automatisch eingerichtet: der Administrator der App, ein Monitor für jeden Dienst und jedes Tool und die Statusseite.

## Einschalten

```csharp
var app = builder.AddCoworkeeApp("myapp", options => options.UseUptimeKuma());
```

`coworkee new --uptime-kuma`, `coworkee add uptimeKuma` (und `coworkee remove uptimeKuma`), die Option `"uptimeKuma": true` einer Spezifikation und die Karte *Uptime Kuma* im Studio tun dasselbe. `UseUptimeKuma(kuma => ...)` lässt dich den Container anpassen, etwa ein anderes Image-Tag oder ein Volume auf Azure:

```csharp
options.UseUptimeKuma(kuma => kuma.WithImageTag("2.5.13"));
```

Was der AppHost startet:

| Ressource | |
|---|---|
| `uptimekuma` | Uptime Kuma (Image `louislam/uptime-kuma:2.5.13-slim`, `CoworkeeApp.UptimeKumaImage`/`UptimeKumaTag`) mit SQLite im Volume `<app>-uptimekuma-data` (keines mit `--Coworkee:EphemeralInfrastructure=true`) |
| `uptimekuma-signin` | oauth2-proxy davor, nur mit dem Auth-Server (siehe [Anmeldung](#anmeldung)) |

## Was eingerichtet wird

Uptime Kuma hat keine REST-API zum Einrichten; seine Oberfläche spricht über socket.io mit ihm. Der AppHost ersetzt deshalb den Befehl des Containers durch ein kurzes Skript (`node -e`, das Skript selbst steht base64-kodiert in der Variable `COWORKEE_KUMA_SETUP`). Das Skript startet Kuma im selben Prozess und benutzt danach diese socket.io-API so wie der Browser. Es läuft bei jedem Start und ändert nur, was abweicht:

| | |
|---|---|
| Administrator | Der einzige Benutzer von Kuma ist der Administrator der App (`options.Administrator`, im Deployment `<app>-admin-email` und `<app>-admin-password`). Ändern sich Passwort oder E-Mail, setzt der nächste Start sie wieder, wie bei Grafana |
| Monitore | ein HTTP-Monitor für jeden Eintrag der Seite *Dienste*: die Dienste (`<app>-api`, `<app>-auth`, `<app>-web`, ...) über ihren Health-Check `/health` (2xx gilt als erreichbar), die Tools (Keycloak, Grafana, die Anmelde-Proxys von n8n, Redis Commander, ...) über ihre Adresse, wo jede Antwort unter 500 zählt (eine Anmeldeseite oder eine Weiterleitung heißt, das Tool läuft). Jede Minute, ein zweiter Versuch, bevor ein Monitor als ausgefallen gilt. Kuma erreicht sie über das Container-Netzwerk, nicht über die Adressen des Browsers |
| Statusseite | `/status/<app>` mit dem Titel der App und der Gruppe **Services**, die die Monitore auflistet |
| Einstellungen | hinter dem Anmelde-Proxy ist Kumas eigene Anmeldung ausgeschaltet (*Settings > Security > Disable Auth*); die Primary Base URL (Links in Benachrichtigungen) ist die Adresse von Kuma oder seinem Proxy |

Die beim Einrichten angelegten Monitore haben die Beschreibung *Provisioned by Coworkee*. Gibt es einen Dienst nicht mehr (ein abgeschaltetes Tool), wird sein Monitor beim nächsten Start entfernt; ändert sich eine Adresse, wird der Monitor ersetzt (sein Verlauf beginnt neu).

Monitore, die du selbst anlegst, andere Gruppen der Statusseite sowie ihre Texte, ihr Logo und ihre Farben bleiben, wie du sie eingestellt hast; nur die Gruppe **Services** folgt der App. Benachrichtigungen (Mail, Slack, Teams, Telegram, Webhooks und viele mehr) richtest du in Kuma unter *Settings > Notifications* ein und weist sie den Monitoren zu.

![Die Statusseite der App: die Dienste und Tools mit ihrer Verfügbarkeit, ohne Anmeldung offen (hell)](../assets/screenshots/uptime-kuma-status-light.webp){ .shot loading=lazy }

## Anmeldung

Uptime Kuma hat kein Single Sign-on. Mit dem Auth-Server meldet oauth2-proxy (`uptimekuma-signin`) den Browser dort an: Nur Administratoren des System-Mandanten kommen hinein (der Client `{app}-uptimekuma` ist `SystemAdministratorsOnly`), und hinter dem Proxy ist Kumas eigene Anmeldung ausgeschaltet, sodass jeder Administrator als dessen einziger Benutzer arbeitet. Siehe [Tools melden sich am Auth-Server an](aspire.md#tools-melden-sich-am-auth-server-an).

Diese Pfade lässt der Proxy ohne Anmeldung durch, damit jeder die Statusseite öffnen kann: `/status/...`, `/api/status-page/...` (die Daten der Seite), `/api/badge/...` (Badges für eine README) und die Dateien der Seite (`/assets/`, `/upload/`, Icons, `manifest.json`, `/api/entry-page`). Kumas socket.io-API, also alles, was das Dashboard tut, verlangt immer die Anmeldung.

Ohne Auth-Server behält Kuma seine eigene Anmeldung, mit dem Administrator der App.

![Das Dashboard von Uptime Kuma hinter der Anmeldung: jeder Dienst der App mit seinen Heartbeats (dunkel)](../assets/screenshots/uptime-kuma-dashboard-dark.webp){ .shot loading=lazy }

## Deployment

Uptime Kuma wird bei jedem Ziel mit deployt (`--without uptimekuma` lässt es weg). Die Monitore zeigen auf die Adressen des Deployments.

| Ziel | |
|---|---|
| Docker Compose | `uptimekuma-signin` lauscht auf `127.0.0.1:8106` für den Reverse-Proxy davor (`<app>-uptimekuma-signin-url`), ohne Auth-Server Kuma selbst (`<app>-uptimekuma-url`). Daten in `<app>-uptimekuma-data`. Die Monitore benutzen die Namen des Compose-Netzwerks (`http://<app>-api:8080/health`) |
| Azure Container Apps | der Proxy ist der externe Ingress (`https://uptimekuma-signin.<Umgebungsdomäne>`, auf der Seite *Dienste* aufgeführt), Kuma intern, ein Replikat. Die Monitore benutzen die Adressen der Apps in der Umgebung. **Kein Volume**: Kuma schreibt sein SQLite im WAL-Modus, der gemeinsamen Speicher braucht, den eine Dateifreigabe über SMB nicht bietet (derselbe Grund, aus dem SigNoz' ClickHouse keines hat). Das Einrichten baut bei jedem Start alles wieder auf, aber der Verlauf der Verfügbarkeit, Vorfälle und was du von Hand geändert hast, gehen bei einem Neustart oder einer neuen Revision verloren |
| Kubernetes | der Container mit einem persistenten Volume für `/app/data`, wie die anderen Tools |

Um den Verlauf auf Azure zu behalten, bindest du in `UseUptimeKuma(kuma => ...)` eine NFS-Freigabe (Azure Files Premium, eine Umgebung in einem virtuellen Netzwerk) unter `/app/data` ein; SMB-Freigaben sind dafür nicht sicher.

## Grenzen

- Ein Benutzer: Kuma kennt keine Benutzer mit Rollen. Jeder Administrator, der sich über den Proxy anmeldet, arbeitet als dieser Benutzer.
- Das Einrichten kennt die Dienste des AppHosts. Monitore externer Systeme (ein Zahlungsanbieter, der Mailserver) legst du in Kuma an; sie bleiben erhalten.
- Das Image-Tag ist fest (`2.5.13-slim`, ohne eingebettetes MariaDB und Chromium); das Einrichten benutzt Kumas socket.io-API, die eine neue Hauptversion ändern kann. Teste ein neues Tag, bevor du es setzt.
