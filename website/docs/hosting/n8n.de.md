# n8n

[n8n](https://n8n.io/) ist Workflow-Automatisierung im Browser: Hunderte Konnektoren (Mail, Slack, Teams, ERP- und CRM-Systeme, Datenbanken, KI-Modelle), die Administratoren ohne Deployment verbinden. `options.UseN8n()` startet n8n neben der App, angemeldet über den Auth-Server der App, und sagt ihm alles, was es über das System wissen muss.

**n8n oder Workflows (Elsa)?** n8n ist der Klebstoff zu *anderen* Systemen: eine Mail senden, wenn eine Bestellung verschickt wird, in einen Chat schreiben, Kunden in ein CRM übernehmen, eine KI-Kette über ein Dokument laufen lassen, alles von Administratoren gebaut und geändert. Die *eigenen* Geschäftsprozesse der App (Freigaben, Zustandsautomaten, lange laufende Prozesse auf ihren Daten, mit Berechtigungen und Audit) gehören in [Workflows](../modules/workflows.md) und Elsa: sie sind Code der App, mit ihr versioniert und getestet.

## Einschalten

```csharp
var app = builder.AddCoworkeeApp("myapp", options =>
{
    // der Besitzer von n8n ist beim Entwickeln der Administrator der App; ein Deployment nimmt den Administrator seiner Parameter
    options.Administrator = new("admin@myapp.local", "Passw0rd!");
    options.UseN8n();
});
```

`coworkee new --n8n`, `coworkee add n8n` (und `coworkee remove n8n`), die Option `"n8n": true` einer Spec und die Karte *n8n* im Studio tun dasselbe. Mit den Beispielen und dem Webhooks-Modul legt die Vorlage einen [Beispiel-Workflow](#der-beispiel-workflow) an.

Was der AppHost startet:

| Ressource | |
|---|---|
| `n8n` | n8n (Image `n8nio/n8n:3.4.3`, festgelegt) mit seinem Datenverzeichnis in einem Volume, ohne festen Host-Port |
| `n8n-signin` | oauth2-proxy davor, der Weg hinein für Browser ([Anmeldung](#anmeldung)) |
| `n8n-db` | die Datenbank von n8n: auf dem Postgres-Server der App; neben SQL Server oder einer eigenen Datenbank in einem eigenen Postgres-Container `n8n-pg` (mit Volume); neben SQLite das eigene SQLite von n8n in seinem Volume |

Der Schlüssel, mit dem n8n Zugangsdaten verschlüsselt (`{app}-n8n-encryption-key`), ist ein erzeugtes Geheimnis: in den User Secrets des AppHosts abgelegt und in einem Deployment ein Parameter, den `coworkee deploy` einmal erzeugt und behält. Er darf sich nie ändern, sonst kann n8n seine gespeicherten Zugangsdaten nicht mehr lesen.

## Anmeldung

Die Community-Edition von n8n hat kein OpenID Connect, SAML oder LDAP (das gehört zur lizenzierten Edition) und vertraut keinen Benutzer-Headern. Der AppHost verbindet zwei Teile, damit sich Administratoren **einmal** anmelden, wie bei den anderen Tools:

1. **oauth2-proxy** (`n8n-signin`) meldet den Browser am Auth-Server der App an. Nur Administratoren des System-Mandanten kommen hinein (der Client `{app}-n8n` ist `SystemAdministratorsOnly`).
2. **Die Auto-Anmeldung von n8n**: ein n8n-External-Hook (über den Startbefehl des Containers mitgegeben, ohne eigenes Image) beantwortet `GET /rest/login` des Editors, wenn der Browser keine n8n-Sitzung hat. Er fragt `/oauth2/auth` des Proxys mit den Cookies des Browsers; bürgt der Proxy für sie, meldet der Hook über n8ns eigenes `POST /rest/login` als Besitzer an, mit dem Header `browser-id` des Browsers (n8n bindet sein Sitzungstoken daran), und gibt dem Browser das Sitzungs-Cookie von n8n.

Besitzer von n8n ist der Administrator der App: `options.Administrator` beim Entwickeln, die Parameter `{app}-admin-email` und `{app}-admin-password` in einem Deployment. n8n richtet den Besitzer bei jedem Start daraus ein (`N8N_INSTANCE_OWNER_MANAGED_BY_ENV`), sein Passwort in n8n kann also nicht abweichen.

**Abmelden** in n8n beendet die Sitzung am Auth-Server und am Proxy: die Abmeldeseite von n8n führt zum End-Session-Endpunkt des Auth-Servers, der zu `/oauth2/sign_out` des Proxys zurückkehrt, und der nächste Besuch beginnt an der Anmeldeseite. Ohne das würde der nächste Seitenaufruf den Browser sofort wieder anmelden.

**Webhooks bleiben offen.** Andere Systeme rufen `/webhook/…`, `/webhook-test/…`, `/webhook-waiting/…`, `/form/…`, `/form-test/…`, `/form-waiting/…` und den MCP-Trigger (`/mcp/…`) ohne Browser-Sitzung auf: der Proxy lässt diese Pfade ohne Anmeldung durch, die Workflows schützen sie selbst (Webhook-Authentifizierung, Signaturen wie im [Beispiel](#der-beispiel-workflow)).

!!! note "Grenzen"
    - Jeder, den der Proxy hineinlässt, arbeitet als Besitzer von n8n: es gibt keine Anmeldung pro Benutzer, und das Audit von n8n zeigt den Besitzer. Single Sign-on pro Benutzer braucht die lizenzierte Edition von n8n.
    - Die Auto-Anmeldung nutzt n8ns internes `/rest/login`; deshalb ist das Image festgelegt und der Hook durch Tests abgedeckt. Nach einem neueren Image-Tag die Anmeldung prüfen.
    - Wer den eigenen Port von n8n direkt erreicht (lokal ein Loopback-Port, im Deployment nur im Netzwerk), wird nicht automatisch angemeldet: nur Anfragen mit einer Sitzung des Proxys.
    - Lizenz: n8n steht unter der [Sustainable Use License](https://docs.n8n.io/sustainable-use-license/): frei für die eigene Nutzung und die des eigenen Unternehmens, nicht um n8n selbst anderen als gehosteten Dienst anzubieten.

## Was n8n vom System weiß

Workflows lesen die Adressen mit `{{ $env.NAME }}` (die Variables von n8n gehören zur lizenzierten Edition, deshalb erlaubt der AppHost `$env` mit `N8N_BLOCK_ENV_ACCESS_IN_NODE=false`):

| Variable | |
|---|---|
| `APP_NAME` | der Anzeigename der App |
| `APP_API_URL` | die API, wie n8n sie erreicht (Container-Netzwerk; im Deployment einfaches http) |
| `APP_WEB_URL`, `APP_AUTH_URL` | Web-App und Auth-Server, wie Browser sie erreichen, für Links in Nachrichten |
| `APP_N8N_URL` | die eigene öffentliche Adresse von n8n (der Anmelde-Proxy) |
| `APP_OLLAMA_URL` | Ollama, wenn der AppHost eine Ressource namens `ollama` hat |
| `APP_REDIS_HOST`, `APP_REDIS_PORT` | der Redis-Container der App |
| `APP_RABBITMQ_HOST`, `APP_RABBITMQ_PORT` | der Broker von `UseRabbitMq()` |
| `APP_WEBHOOK_SECRET` | das Signaturgeheimnis der Endpunkte von `SendWebhooksToN8n` (lokaler Lauf) |

n8n bekommt außerdem **Zugangsdaten**, vor jedem Start geschrieben (Änderungen im Editor von n8n ersetzt der nächste Start; eigene Zugangsdaten daneben anlegen):

| Zugangsdaten | Typ | |
|---|---|---|
| *{App} API* (`coworkeeapi00001`) | Header Auth | `X-Api-Key` mit einem [persönlichen API-Schlüssel](../security/api-keys.md) des Administrators |
| *Ollama* (`coworkeeollama01`) | Ollama | die Basisadresse des Ollama des AppHosts |
| *RabbitMQ* (`coworkeerabbit01`) | RabbitMQ | Host, Port, Benutzer und Passwort des Brokers (der RabbitMQ-Trigger von n8n hört die Nachrichten der App) |

Der API-Schlüssel: der AppHost erzeugt das Geheimnis (`{app}-n8n-api-key`), die Migrationen halten damit einen Schlüssel namens `n8n` für den Administrator (`Coworkee:ApiKeys:Provisioned:n8n`, gespeichert wird nur sein Hash, das Ablaufdatum wird bei jedem Lauf erneuert), und n8n bekommt dasselbe Geheimnis. Der Schlüssel handelt als Administrator, n8n kann in der API also, was der Administrator kann; auf den Admin-Seiten widerrufen bleibt er widerrufen, bis sich das Geheimnis ändert. Postgres und Redis bekommen keine Zugangsdaten: ein Workflow, der die Tabellen der App direkt schreibt, umginge Berechtigungen, Audit und Realtime-Aktualisierungen, er nimmt die API.

`$env` zeigt jede Variable des Containers, auch das Datenbankpasswort und den Schlüssel; die eigenen Geheimnisse der Einrichtung (das Passwort des Besitzers, die Werte der Zugangsdaten) entfernt der AppHost, bevor n8n startet. n8n erreichen nur Administratoren des System-Mandanten.

## Der Beispiel-Workflow

Mit `--n8n`, `--samples` und `--webhooks` legt die Vorlage `src/MyApp.AppHost/n8n/coworkee-products.json` an und:

```csharp
options.UseN8n(n8n =>
{
    // bei jedem Start eines lokalen Laufs importiert (und veröffentlicht)
    n8n.WithWorkflowsFromDirectory(Path.Combine(builder.AppHostDirectory, "n8n"));
    n8n.WithEnvironment("APP_OLLAMA_MODEL", "llama3.2");   // mit dem Anbieter Ollama
});
// solange er läuft, schickt die App neue Produkte signiert dorthin
options.SendWebhooksToN8n("coworkee-products", "products.created");
```

Der Workflow *{App}: describe new products*:

1. **App event**: der Webhook-Knoten von n8n unter `/webhook/coworkee-products` mit *Raw Body*.
2. **Verify signature**: ein Code-Knoten prüft die [Standard-Webhooks-Signatur](../modules/webhooks.md#die-signatur-prufen) mit `$env.APP_WEBHOOK_SECRET` und den Zeitstempel und hält bei Produkten an, die schon eine Beschreibung haben.
3. **Write a description**: ein Satz vom lokalen Modell, wenn der AppHost Ollama hat, sonst ein einfacher Satz.
4. **Save it in the app**: `PUT {APP_API_URL}/api/v1/products/{id}` mit den Zugangsdaten *{App} API*.

Ein Produkt ohne Beschreibung bekommt einen Moment später eine; der Lauf steht in n8n unter *Executions*, die Zustellung auf der Webhook-Seite der App. Das Speichern sendet `products.updated`, das der Endpunkt nicht nimmt, also keine Schleife.

`SendWebhooksToN8n(path, events)` gilt, solange der AppHost läuft: die Migrationen halten den Endpunkt `{n8n}/webhook/{path}` im Mandanten des Administrators, ihm gehörend (`Coworkee:Webhooks:Provisioned`), und die Dienste dürfen an die lokale Adresse von n8n zustellen (`Coworkee:Webhooks:TrustedUrls`; http, ein Port und Loopback werden für jede andere Adresse abgelehnt). Ein Deployment legt seine Endpunkte auf der Webhook-Seite an, mit der öffentlichen https-Adresse von n8n.

Die Workflows von `WithWorkflowsFromDirectory` werden bei jedem Start eines lokalen Laufs importiert und ersetzen den Workflow mit derselben Id: eine Kopie ändern, nicht das Beispiel. Ein Deployment importiert keine; gebaute Workflows exportieren (*Download* in n8n oder `n8n export:workflow`) und in den Ordner legen, um sie beim Code zu behalten.

## Eigene Einstellungen

Der Callback von `UseN8n` bekommt die n8n-Ressource von [Nextended.Aspire.Hosting.N8n](https://fgilde.github.io/Nextended/de/projects/aspire-n8n):

```csharp
options.UseN8n(n8n => n8n
    .WithTimezone("Europe/Berlin")
    .WithEnvironment("N8N_LOG_LEVEL", "debug")
    // Zugangsdaten mit einem Wert, den nur der AppHost kennt
    .WithCredential("crmapi0000000001", "CRM", "httpHeaderAuth", new Dictionary<string, object>
    {
        ["name"] = "Authorization",
        ["value"] = ReferenceExpression.Create($"Bearer {crmToken}"),
    }));
```

`options.WithoutN8n()` nimmt n8n wieder heraus; der AppHost selbst bietet `app.N8n` und `app.N8nSignIn`.

## Deployment

n8n geht wie die anderen Tools mit (`coworkee deploy … --without n8n` lässt es weg): n8n nur im Netzwerk, der Anmelde-Proxy mit der öffentlichen Adresse `{app}-n8n-signin-url` (Docker Compose `127.0.0.1:8103`), Webhooks und Formulare ebenfalls unter dieser Adresse. Seine Daten liegen in `{app}-n8n-data`, die Datenbank auf dem Postgres-Server der App (oder dem eigenen). Auf Azure Container Apps bekommt n8n 1 CPU und 2 GiB und prüft die Rechte seiner Einstellungsdatei nicht (Azure Files zeigt jede Datei als 0777); das eigene Postgres von n8n (neben SQL Server) behält seine Daten dort im Container, wie RabbitMQ.

Die Parameter `{app}-n8n-encryption-key` und `{app}-n8n-api-key` erzeugt `coworkee deploy` einmal und behält sie. Administrator und Besitzer von n8n sind die Parameter `{app}-admin-email` und `-admin-password`; Auto-Anmeldung, verwalteter Besitzer und Zugangsdaten kommen ohne Bind-Mounts aus und funktionieren deshalb in jedem Deployment-Ziel.

## Die App kennt n8n

Die Admin-Seite **Dienste** zeigt *n8n* mit seinem Zustand (die Adresse des Anmelde-Proxys), das Aspire-Dashboard verlinkt `n8n-signin`. Die Webhooks der App erreichen die Produktions-Webhooks von n8n, und n8n ruft die API mit seinem Schlüssel auf.
