# n8n

[n8n](https://n8n.io/) ist Workflow-Automatisierung im Browser. Es hat Hunderte Konnektoren (Mail, Slack, Teams, ERP- und CRM-Systeme, Datenbanken, KI-Modelle), die Administratoren ohne Deployment miteinander verbinden. `options.UseN8n()` startet n8n neben der App, meldet dich über den Auth-Server der App an und gibt n8n die Adressen und Zugangsdaten, die es braucht.

**n8n oder Workflows (Elsa)?** Mit n8n verbindest du *andere* Systeme: eine Mail senden, wenn eine Bestellung verschickt wird, in einen Chat schreiben, Kunden in ein CRM übernehmen, eine KI-Kette über ein Dokument laufen lassen. All das bauen und ändern Administratoren selbst. Die *eigenen* Geschäftsprozesse der App (Genehmigungen, Zustandsautomaten, lange laufende Prozesse auf ihren Daten, mit Berechtigungen und Audit) gehören in [Workflows](../modules/workflows.md) und Elsa: Sie sind Code der App, mit ihr versioniert und getestet.

## Einschalten

```csharp
var app = builder.AddCoworkeeApp("myapp", options =>
{
    // der Besitzer von n8n ist beim Entwickeln der Administrator der App; ein Deployment nimmt den Administrator seiner Parameter
    options.Administrator = new("admin@myapp.local", "Passw0rd!");
    options.UseN8n();
});
```

`coworkee new --n8n`, `coworkee add n8n` (und `coworkee remove n8n`), die Option `"n8n": true` einer Spezifikation und die Karte *n8n* im Studio tun dasselbe. Mit den Beispielen und dem Webhooks-Modul legt das Template einen [Beispiel-Workflow](#der-beispiel-workflow) an.

Was der AppHost startet:

| Ressource | |
|---|---|
| `n8n` | n8n (Image `n8nio/n8n:3.4.3`, festgelegt) mit seinem Datenverzeichnis in einem Volume, ohne festen Host-Port |
| `n8n-signin` | oauth2-proxy davor, der Weg hinein für Browser ([Anmeldung](#anmeldung)) |
| `n8n-db` | die Datenbank von n8n auf dem Postgres-Server der App, im Besitz einer eigenen Rolle `n8n` (nicht des Admins des Servers; Passwort `{app}-n8n-db-password`). Neben SQL Server, SQLite oder einer eigenen Datenbank speichert n8n sein SQLite in seinem Daten-Volume (auf Azure Files mit `nobrl`, wie Grafana; ein Replikat) |

Der Schlüssel, mit dem n8n Zugangsdaten verschlüsselt (`{app}-n8n-encryption-key`), ist ein erzeugtes Secret. Er liegt in den User-Secrets des AppHosts; in einem Deployment ist er ein Parameter, den `coworkee deploy` einmal erzeugt und behält. Er darf sich nie ändern, sonst kann n8n seine gespeicherten Zugangsdaten nicht mehr lesen.

## Anmeldung

Die Community-Edition von n8n hat kein OpenID Connect, SAML oder LDAP (das gehört zur lizenzierten Edition) und vertraut keinen Benutzer-Headern. Der AppHost verbindet zwei Teile, damit sich Administratoren **einmal** anmelden, wie bei den anderen Tools:

1. **oauth2-proxy** (`n8n-signin`) meldet den Browser am Auth-Server der App an. Nur Administratoren des System-Mandanten kommen hinein (der Client `{app}-n8n` ist `SystemAdministratorsOnly`).
2. **Die Auto-Anmeldung von n8n** ist ein External Hook von n8n, der über den Startbefehl des Containers dazukommt, ein eigenes Image ist also nicht nötig. Er beantwortet `GET /rest/login` des Editors, wenn der Browser keine n8n-Sitzung hat. Der Hook fragt mit den Cookies des Browsers `/oauth2/auth` des Proxys ab. Akzeptiert der Proxy sie, meldet sich der Hook über n8ns eigenes `POST /rest/login` als Besitzer an, mit dem Header `browser-id` des Browsers (n8n bindet sein Sitzungstoken daran), und gibt dem Browser das Sitzungs-Cookie von n8n.

Besitzer von n8n ist der Administrator der App: `options.Administrator` beim Entwickeln, die Parameter `{app}-admin-email` und `{app}-admin-password` in einem Deployment. n8n richtet den Besitzer bei jedem Start daraus ein (`N8N_INSTANCE_OWNER_MANAGED_BY_ENV`), das Passwort in n8n stimmt also immer überein.

**Abmelden** in n8n beendet die Sitzung am Auth-Server und am Proxy. Die Abmeldeseite von n8n führt zum End-Session-Endpunkt des Auth-Servers, der zu `/oauth2/sign_out` des Proxys zurückkehrt, und der nächste Besuch beginnt an der Anmeldeseite. Sonst würde der nächste Seitenaufruf den Browser sofort wieder anmelden.

**Sitzungen werden alle fünf Minuten neu geprüft.** Der Proxy hat ein Refresh-Token und erneuert die Sitzung alle fünf Minuten am Auth-Server (`--cookie-refresh`). Der prüft den Benutzer dann erneut: noch Administrator des System-Mandanten, aktiv, Sitzung nicht beendet. Wer die Rolle oder das Konto verliert, verliert binnen Minuten auch den Zugang zu n8n. Die anderen Anmelde-Proxys (Kibana, SigNoz, Redis-Tools, Prometheus) tun dasselbe.

**Webhooks bleiben offen.** Andere Systeme rufen diese Pfade ohne Browser-Sitzung auf: `/webhook/…`, `/webhook-test/…`, `/webhook-waiting/…`, `/form/…`, `/form-test/…`, `/form-waiting/…`, den MCP-Trigger (`/mcp/…`) und die Linkvorschau eines Formulars `/static/og_image.png`. Der Proxy lässt sie ohne Anmeldung durch, die Workflows schützen sie selbst (Webhook-Authentifizierung, Signaturen wie im [Beispiel](#der-beispiel-workflow)).

!!! warning "Ein öffentlicher Trigger veröffentlicht, was sein Workflow kann"
    Ein Webhook-, Formular- oder MCP-Server-Trigger mit Authentifizierung *None* ist für jeden erreichbar, der seine Adresse kennt, und der Workflow dahinter handelt mit seinen Zugangsdaten. Ein Workflow, der *{App} API* nutzt, gibt dem Aufrufer die Berechtigungen des Service-Benutzers von n8n.

    - Gib jedem solchen Trigger eine Authentifizierung: Header Auth mit einem Secret, Basic Auth oder eine Signaturprüfung wie im Beispiel.
    - Beschränke `WithN8nPermissions` auf das, was die Workflows brauchen.
    - Denk daran, dass im Audit der App *n8n@service.invalid* steht, wenn der Service-Benutzer etwas tut, und nicht die Person, die den Workflow gebaut hat.

    Um das sofort zu stoppen, widerruf den Schlüssel `n8n` unter *Administration › Identität › API-Schlüssel* (er bleibt widerrufen, bis sich das Secret des AppHosts ändert) oder deaktiviere den Benutzer.

!!! note "Grenzen"
    - Jeder, den der Proxy hineinlässt, arbeitet als Besitzer von n8n. Es gibt keine Anmeldung pro Benutzer, und das Audit von n8n zeigt immer den Besitzer. Single Sign-on pro Benutzer braucht die lizenzierte Edition von n8n.
    - n8n erlaubt fünf Anmeldungen pro Minute und E-Mail (nicht einstellbar). Jede neue Browser-Sitzung ist eine, und alle laufen auf den Besitzer. Die Auto-Anmeldung wartet auf n8ns `Retry-After` und versucht es erneut; öffnen mehrere Administratoren n8n gleichzeitig, warten sie also ein paar Sekunden.
    - Die Auto-Anmeldung nutzt n8ns internes `/rest/login`; deshalb ist das Image festgelegt und der Hook durch Tests abgedeckt. Prüfe die Anmeldung, wenn du das Image-Tag anhebst.
    - Wer den eigenen Port von n8n direkt erreicht (lokal ein Loopback-Port, im Deployment nur im internen Netz), wird nicht automatisch angemeldet: Das gilt nur für Anfragen mit einer Sitzung des Proxys.
    - Lizenz: n8n steht unter der [Sustainable Use License](https://docs.n8n.io/sustainable-use-license/): frei für dich und dein eigenes Unternehmen, aber nicht, um n8n selbst anderen als gehosteten Dienst anzubieten.

![Wer n8n öffnet, landet auf der Anmeldeseite der App; danach öffnet sich der Editor ohne das Formular von n8n](../assets/screenshots/tools-signin-dark.webp){ .shot loading=lazy }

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
| `APP_WEBHOOK_SECRET` | das Signatur-Secret der Endpunkte von `SendWebhooksToN8n` (lokaler Lauf) |

n8n bekommt außerdem **Zugangsdaten**, die vor jedem Start geschrieben werden. Änderungen daran im Editor von n8n ersetzt der nächste Start, leg eigene Zugangsdaten also daneben an:

| Zugangsdaten | Typ | |
|---|---|---|
| *{App} API* (`coworkeeapi00001`) | Header Auth | `X-Api-Key` mit dem [API-Schlüssel](../security/api-keys.md#schlussel-fur-die-tools-des-systems) des Service-Benutzers von n8n |
| *Ollama* (`coworkeeollama01`) | Ollama | die Basisadresse des Ollama des AppHosts |
| *RabbitMQ* (`coworkeerabbit01`) | RabbitMQ | Host, Port, Benutzer und Passwort des Brokers (der RabbitMQ-Trigger von n8n empfängt die Nachrichten der App) |

Der API-Schlüssel gehört dem **Service-Benutzer** `n8n@service.invalid` des System-Mandanten. Er hat kein Passwort, niemand meldet sich als er an.

- Der AppHost erzeugt das Secret (`{app}-n8n-api-key`), und n8n bekommt dasselbe Secret.
- Die Migrationen halten Benutzer, Schlüssel und Berechtigungen aktuell (`Coworkee:ApiKeys:Provisioned:n8n`, gespeichert wird nur der Hash des Schlüssels).
- Die laufenden Dienste erneuern den Schlüssel vor seinem Ablauf.

Der Benutzer hat genau die Berechtigungen, die du ihm gibst, sonst nichts; das Audit zeigt *n8n*:

```csharp
options.UseN8n();
// was n8n in der API darf; die Migrationen halten die Berechtigungen gleich (andere werden entfernt)
options.WithN8nPermissions("Catalog.Products.View", "Catalog.Products.Edit");
```

Ohne `WithN8nPermissions` darf der Schlüssel nur, was jeder angemeldete Benutzer darf. Ergänze Berechtigungen hier und nicht auf den Admin-Seiten, denn dort nähme sie der nächste Start wieder zurück. Widerrufst du den Schlüssel auf den Admin-Seiten, bleibt er widerrufen, bis sich das Secret ändert.

Für Postgres und Redis gibt es keine Zugangsdaten. Ein Workflow, der direkt in die Tabellen der App schreibt, würde Berechtigungen, Audit und Realtime-Aktualisierungen umgehen; lass ihn deshalb die API verwenden.

`$env` zeigt kein Secret. Der Startbefehl übergibt n8n das Datenbankpasswort, den Verschlüsselungsschlüssel und den Hash des Besitzerpassworts als Dateien (`DB_POSTGRESDB_PASSWORD_FILE`, `N8N_ENCRYPTION_KEY_FILE`, ...) und entfernt die Variablen. Auch seine eigenen entfernt er (Passwort des Besitzers, Werte der Zugangsdaten, Admin des Datenbankservers). Die Datei-Knoten von n8n erreichen nur `~/.n8n-files`, und sein Execute-Command-Knoten ist aus, Workflows können diese Dateien also auch nicht lesen.

## KI-Modelle in n8n

Die KI-Knoten von n8n (Anthropic Chat Model, OpenAI Chat Model, AI Agent, ...) arbeiten mit Anbieter und Schlüssel der [KI-Einstellungen](../modules/ai.md#einstellungen) der App. Dafür schreibt die API passende Zugangsdaten, *{Anbieter} (AI settings)*, in n8n, und zwar beim Start und immer, wenn Anbieter, Endpunkt oder Schlüssel auf der KI-Seite gespeichert werden. Workflows wählen sie im Knoten oder verweisen über ihre feste Id darauf:

| Anbieter der KI-Einstellungen | n8n-Zugangsdaten (Typ) | Id |
|---|---|---|
| Anthropic | Anthropic (`anthropicApi`: Schlüssel, Adresse) | `coworkeeanthro01` |
| OpenAI, Together AI, Fireworks AI, LM Studio mit Schlüssel, Custom | OpenAI (`openAiApi`: Schlüssel, Basisadresse) | `coworkeeopenai01` |
| Azure OpenAI | Azure OpenAI (`azureOpenAiApi`: Schlüssel, Ressourcenname und Endpunkt aus der Endpunkt-Einstellung) | `coworkeeazureai1` |
| Google Gemini | Google Gemini (`googlePalmApi`) | `coworkeegemini01` |
| Mistral | Mistral Cloud (`mistralCloudApi`) | `coworkeemistral1` |
| Groq | Groq (`groqApi`) | `coworkeegroq0001` |
| DeepSeek | DeepSeek (`deepSeekApi`) | `coworkeedeepsek1` |
| OpenRouter | OpenRouter (`openRouterApi`) | `coworkeeopenrtr1` |
| xAI Grok | xAI (`xAiApi`) | `coworkeexai00001` |

Löschst du den Schlüssel oder wechselst zu einem Anbieter ohne Schlüssel (Ollama, LM Studio), werden die Zugangsdaten gelöscht. Wechselst du zu einem anderen Anbieter, werden die des alten Typs gelöscht und die des neuen geschrieben. Ein für Anthropic gebauter Workflow zeigt seine Zugangsdaten also als fehlend, sobald die App auf OpenAI umgestellt ist. Änderungen an den Zugangsdaten im Editor von n8n ersetzt das nächste Speichern oder der nächste Start.

Den Schlüssel gibt es dann zweimal: in den Einstellungen der App und in den Zugangsdaten von n8n (jeweils mit eigenem Schlüssel verschlüsselt). Jeder, der in n8n arbeitet, kann ihn in Workflows nutzen, und ein öffentlicher Trigger, dessen Workflow ihn nutzt, verbraucht das KI-Budget der App für jeden, der ihn aufruft.

So kommen die Zugangsdaten nach n8n:

1. Der AppHost gibt n8n einen Schlüssel für n8ns eigene öffentliche API, der als Besitzer von n8n handelt, aber nur Zugangsdaten anlegen, ändern und löschen darf (`{app}-n8n-public-api-key`, in n8n bei jedem Start als *{App} services* hinterlegt, `WithOwnerApiKey` von Nextended).
2. Er gibt der API die Adresse von n8n und diesen Schlüssel (`Coworkee:N8n:Url`, `Coworkee:N8n:ApiKey`).
3. Ein Change-Sink bemerkt, wenn eine Änderung an `Ai.Provider`, `Ai.Endpoint` oder `Ai.ApiKey` gespeichert ist, und ein Hintergrunddienst der API schreibt die Zugangsdaten (`/api/v1/credentials`).

Ohne n8n hat die API keine der beiden Einstellungen und schreibt nichts. Solange n8n nicht erreichbar ist (es startet nach der API), versucht die API es alle 30 Sekunden erneut. Lehnt n8n ab, protokolliert die API die Meldung von n8n, nie den Schlüssel.

!!! note "Grenzen"
    - Einige Einstellungen werden nicht übernommen: der Endpunkt von Anbietern, für die n8n eine feste Adresse hat (Gemini, Mistral, Groq, DeepSeek, OpenRouter, xAI), zusätzliche Header und der Schlüssel-Header. Ollama bekommt stattdessen die Zugangsdaten *Ollama* des AppHosts.
    - Nur die API schreibt die Zugangsdaten, auch mit mehreren Instanzen (jede schreibt beim Start dasselbe).

## Der Beispiel-Workflow

Mit `--n8n`, `--samples` und `--webhooks` legt das Template `src/MyApp.AppHost/n8n/coworkee-products.json` an und ergänzt:

```csharp
options.UseN8n(n8n =>
{
    // bei jedem Start eines lokalen Laufs importiert (und veröffentlicht)
    n8n.WithWorkflowsFromDirectory(Path.Combine(builder.AppHostDirectory, "n8n"));
    n8n.WithEnvironment("APP_OLLAMA_MODEL", "llama3.2");   // mit dem Anbieter Ollama
});
// solange er läuft, schickt die App neue Produkte signiert dorthin
options.SendWebhooksToN8n("coworkee-products", "products.created");
// die Produkte lesen, von denen es hört, und ihre Beschreibung schreiben
options.WithN8nPermissions("Catalog.Products.View", "Catalog.Products.Edit");
```

Der Workflow *{App}: describe new products*:

1. **App event**: der Webhook-Knoten von n8n unter `/webhook/coworkee-products` mit *Raw Body*.
2. **Verify signature**: ein Code-Knoten prüft die [Standard-Webhooks-Signatur](../modules/webhooks.md#die-signatur-prufen) mit `$env.APP_WEBHOOK_SECRET` und den Zeitstempel und hält bei Produkten an, die schon eine Beschreibung haben.
3. **Write a description**: Das lokale Modell schreibt einen Satz, wenn der AppHost Ollama hat; sonst ist es ein fester, einfacher Satz.
4. **Read the product now**: `GET {APP_API_URL}/api/v1/products/{id}` mit den Zugangsdaten *{App} API* (das Modell braucht vielleicht eine Weile; jemand könnte das Produkt inzwischen bearbeitet haben).
5. **Only if still empty** und **Save it in the app**: `PUT` des aktuellen Produkts mit der neuen Beschreibung, wird übersprungen, wenn es inzwischen eine hat.

Legst du ein Produkt ohne Beschreibung an, bekommt es einen Moment später eine. Der Lauf steht in n8n unter *Executions*, die Zustellung auf der Webhook-Seite der App. Das Speichern sendet `products.updated`, das der Endpunkt nicht abonniert hat, deshalb entsteht keine Schleife.

`SendWebhooksToN8n(path, events)` gilt, solange der AppHost läuft. Die Migrationen halten den Endpunkt `{n8n}/webhook/{path}` im System-Mandanten aktuell. Er gehört dem Service-Benutzer von n8n, die Ereignisse enthalten also, was dieser lesen darf (`Coworkee:Webhooks:Provisioned`). Der Proxy bekommt bei jedem Start einen anderen Port; der Endpunkt wird über seine Beschreibung und seine Adresse ohne Port gefunden und dann aktualisiert statt neu angelegt.

Die Dienste dürfen an die lokale Adresse von n8n zustellen (`Coworkee:Webhooks:TrustedUrls`), obwohl http, ein Port und Loopback für jede andere Adresse abgelehnt werden. Dieses Vertrauen gibt es nur im lokalen Lauf, nie im Deployment, und es gilt für diese eine Adresse in jedem Mandanten der lokalen App. Im Deployment legst du die Endpunkte auf der Webhook-Seite an, mit der öffentlichen https-Adresse von n8n.

Produkte anderer Mandanten senden dem Beispiel nichts, weil sein Endpunkt zum System-Mandanten gehört.

Die Workflows von `WithWorkflowsFromDirectory` werden bei jedem Start eines lokalen Laufs importiert und ersetzen den Workflow mit derselben Id. Ändere deshalb eine Kopie, nicht das Beispiel. Ein Deployment importiert keine. Willst du selbst gebaute Workflows beim Code behalten, exportiere sie (*Download* in n8n oder `n8n export:workflow`) in den Ordner.

![Der Beispiel-Workflow im Editor von n8n: App event, Verify signature, Write a description, Read the product now, Only if still empty, Save it in the app](../assets/screenshots/n8n-workflow-light.webp){ .shot loading=lazy }

![Ein Lauf des Beispiel-Workflows: jeder Knoten hat ein Element weitergegeben, dunkel](../assets/screenshots/n8n-execution-dark.webp){ .shot loading=lazy }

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

n8n wird wie die anderen Tools mit deployt (`coworkee deploy … --without n8n` lässt es weg). n8n selbst ist nur im internen Netz erreichbar. Der Anmelde-Proxy hat die öffentliche Adresse `{app}-n8n-signin-url` (Docker Compose `127.0.0.1:8103`), die auch Webhooks und Formulare verwenden.

Die Daten liegen in `{app}-n8n-data`. Die Datenbank liegt auf dem Postgres-Server der App; ihre Rolle `n8n` und die Datenbank legt der Startbefehl von n8n an, auch wo Aspire keine Datenbanken anlegt. Neben SQL Server verwendet n8n sein SQLite in diesem Volume.

Auf Azure Container Apps bekommt n8n 1 CPU und 2 GiB und prüft die Rechte seiner Einstellungsdatei nicht, weil Azure Files jede Datei als 0777 zeigt. Sein Volume wird wie jedes Azure-Files-Volume der App mit `nobrl` eingebunden, so behält SQLite seine Daten über Neustarts hinweg (ein Replikat). n8n vertraut dort zwei Proxys (`N8N_PROXY_HOPS=2`: Ingress oder Reverse-Proxy, dann oauth2-proxy), im lokalen Lauf einem.

`coworkee deploy` erzeugt die Parameter `{app}-n8n-encryption-key`, `{app}-n8n-api-key`, `{app}-n8n-public-api-key` und `{app}-n8n-db-password` einmal und behält sie. Besitzer von n8n ist der Administrator aus den Parametern `{app}-admin-email` und `-admin-password`. Ohne Auth-Server bekommt n8n selbst die öffentliche Adresse `{app}-n8n-url` (Compose `127.0.0.1:8103`), und du meldest dich als sein Besitzer an.

Auto-Anmeldung, verwalteter Besitzer und Zugangsdaten kommen ohne Bind-Mounts aus und funktionieren deshalb in jedem Deployment-Ziel.

## n8n in der App

Die Admin-Seite **Dienste** zeigt *n8n* mit seinem Zustand (die Adresse des Anmelde-Proxys), das Aspire-Dashboard verlinkt `n8n-signin`. Die Webhooks der App erreichen die Produktions-Webhooks von n8n, und n8n ruft die API mit seinem Schlüssel auf.

![Die Ausführungen in n8n: ein erfolgreicher Lauf je neuem Produkt](../assets/screenshots/n8n-executions-light.webp){ .shot loading=lazy }
