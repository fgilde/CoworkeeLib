# MCP-Server der App

Jede Coworkee-App ist ein [MCP](https://modelcontextprotocol.io)-Server: Claude Desktop, Claude Code, VS Code, Cursor und andere MCP-Clients verbinden sich damit und nutzen die Werkzeuge der App als der Benutzer, dem der API-Schlüssel gehört. Es sind dieselben Werkzeuge wie beim [KI-Assistenten](ai.md); für MCP braucht es kein Modell und keinen KI-Anbieter. Neue Apps bekommen ihn mit der Template-Option `mcp` (`coworkee new --mcp`, standardmäßig an, unabhängig vom Assistenten `ai`; später `coworkee add mcp` / `coworkee remove mcp`): sie bringt das Modul `Coworkee.Ai` ohne KI-Anbieter mit. Eine App mit Assistent, aber ohne `mcp` startet mit ausgeschaltetem `Mcp.Enabled`.

- **Transport**: Streamable HTTP, zustandslos, jede Anfrage wird für sich angemeldet; Protokollversionen bis 2026-07-28 (ChatGPT nutzt sie: jede Anfrage trägt `MCP-Protocol-Version`, `Mcp-Method` und bei Werkzeugen `Mcp-Name`).
- **Adresse**: die API stellt ihn unter `/mcp` bereit. Der Web-Host leitet ihn ebenfalls weiter, Clients nutzen also die Adresse der App (`https://myapp.example/mcp`). Der Web-Host gibt nur die eigene Anmeldung des Clients (einen API-Schlüssel als `Authorization: Bearer cwk_…` oder `X-Api-Key`, oder ein Access Token des Auth-Servers) und die MCP-Header weiter: nie die Browser-Sitzung, ihre Cookies oder ihr Token, und keinen Pfad mit Punkt-Segmenten oder kodierten Schrägstrichen.
- **Wer**: Benutzer mit der Berechtigung `Ai.Chat`. Mit einem [API-Schlüssel](../security/api-keys.md) muss `Ai.Chat` unter den Berechtigungen des Schlüssels sein. OAuth-Clients wie ChatGPT und Claude melden den Benutzer an und schicken stattdessen das Access Token; siehe [unten](#chatgpt-claude-und-andere-oauth-clients).
- **Ratenlimit**: die Policy `ai` (standardmäßig 30 Anfragen pro Minute und Benutzer, `Coworkee:RateLimiting:Policies:ai`), gemeinsam mit dem Assistenten.

```json
{
  "Coworkee": {
    "Mcp": {
      "Enabled": true,
      "Path": "/mcp"
    }
  }
}
```

`Enabled` ist standardmäßig an; mit `false` gibt es keinen MCP-Endpunkt. Setz beide Werte für die API und den Web-Host, der denselben Pfad weiterleitet.

Zur Laufzeit schalten Host-Administratoren den Server mit der globalen Einstellung `Mcp.Enabled` ab (*MCP-Server aktiv* auf *Administration > System > KI*, `/cw/admin/ai-settings`, standardmäßig an): dann ist `tools/list` leer und `tools/call` führt nichts aus, auch mit gültigen Schlüsseln. Sie hängt nicht an `Ai.Enabled`: MCP braucht kein Modell.

## Werkzeuge

Die Werkzeuge kommen aus denselben Quellen wie die des Assistenten:

- Requests, registriert mit `services.AddAiTool<TRequest>("name", "description")`,
- jeder Request eines geladenen Moduls, der ein `Result` liefert und `[RequiresPermission]` oder `[AiTool]` trägt; `[AiTool(Exclude = true)]` hält einen heraus,
- die Werkzeuge der Bibliothek: `list_data_sets` (die Sets, die der Benutzer lesen darf, mit Feldern und Typen), `query_data` (Zeilen eines Sets mit `filter`, `orderBy`, `select`, `top` bis 50 und `skip`, mit den Berechtigungen, Zeilenfiltern und ausgeblendeten Eigenschaften der Tabellen) und `global_search` mit dem OData-Modul, `generate_report` mit Reporting; siehe [die Werkzeuge des Assistenten](ai.md#werkzeuge).

`tools/list` nennt nur die Werkzeuge, die der Aufrufer nutzen darf: mit `Ai.Chat` und jeder Berechtigung der `[RequiresPermission]`-Attribute des Requests. Queries sind als nur lesend markiert. Jedes Command, das Daten ändert, ist als destruktiv markiert, Clients fragen ihren Benutzer, bevor sie es ausführen; ein Command, das nur hinzufügt oder gefahrlos zweimal laufen kann, nimmt sich mit `NonDestructive` aus:

```csharp
[AiTool("Pins a product to the start page.", NonDestructive = true)]
[RequiresPermission(CatalogPermissions.Products.Edit)]
public sealed record PinProductCommand(Guid Id) : ICommand<Result>;
```

Jeder Aufruf läuft als der aufrufende Benutzer durch den Dispatcher: Berechtigungen, Mandant, Validierung und Unit of Work gelten wie in der API, und Response-Filter formen das Ergebnis wie die Antworten der API. Die Antwort wird nach 20.000 Zeichen gekürzt. Jeder Aufruf landet im Audit der KI-Werkzeugaufrufe mit dem Kanal `mcp`, dem Benutzer und dem API-Schlüssel.

## Einen Client verbinden

Unter *Konto > API-Schlüssel* einen Schlüssel anlegen, mit der Berechtigung *Den Assistenten und den MCP-Server nutzen* und den Berechtigungen, die die Werkzeuge brauchen. Die Seite zeigt den Schlüssel einmal, zusammen mit der Adresse und einer fertigen Konfiguration.

### Claude Desktop

`claude_desktop_config.json`:

```json
{
  "mcpServers": {
    "myapp": {
      "type": "http",
      "url": "https://myapp.example/mcp",
      "headers": { "Authorization": "Bearer cwk_..." }
    }
  }
}
```

Versionen ohne entfernte Server in der Konfigurationsdatei gehen über `mcp-remote`:

```json
{
  "mcpServers": {
    "myapp": {
      "command": "npx",
      "args": ["mcp-remote", "https://myapp.example/mcp", "--header", "Authorization: Bearer ${MYAPP_KEY}"],
      "env": { "MYAPP_KEY": "cwk_..." }
    }
  }
}
```

### Claude Code

```bash
claude mcp add --transport http myapp https://myapp.example/mcp --header "Authorization: Bearer cwk_..."
```

### VS Code

`.vscode/mcp.json` – VS Code fragt einmal nach dem Schlüssel und speichert ihn:

```json
{
  "servers": {
    "myapp": {
      "type": "http",
      "url": "https://myapp.example/mcp",
      "headers": { "Authorization": "Bearer ${input:myapp-key}" }
    }
  },
  "inputs": [
    { "type": "promptString", "id": "myapp-key", "description": "MyApp API key", "password": true }
  ]
}
```

### Cursor

`~/.cursor/mcp.json`:

```json
{
  "mcpServers": {
    "myapp": {
      "url": "https://myapp.example/mcp",
      "headers": { "Authorization": "Bearer cwk_..." }
    }
  }
}
```

### MCP Inspector

```bash
npx @modelcontextprotocol/inspector
```

Transport *Streamable HTTP*, URL `https://myapp.example/mcp`, Header `Authorization` mit `Bearer cwk_...`.

### C#

```csharp
using ModelContextProtocol.Client;

var http = new HttpClient();
http.DefaultRequestHeaders.Authorization = new("Bearer", Environment.GetEnvironmentVariable("MYAPP_KEY"));
await using var client = await McpClient.CreateAsync(new HttpClientTransport(
    new HttpClientTransportOptions { Endpoint = new Uri("https://myapp.example/mcp"), TransportMode = HttpTransportMode.StreamableHttp }, http));

foreach (var tool in await client.ListToolsAsync())
{
    Console.WriteLine($"{tool.Name}: {tool.Description}");
}

var result = await client.CallToolAsync("query_data", new Dictionary<string, object?> { ["entitySet"] = "Products", ["top"] = 5 });
```

![Konto > API-Schlüssel zeigt die MCP-Einrichtung mit dem neuen Schlüssel](../assets/screenshots/mcp-api-keys-light.png){ .shot }

## ChatGPT, Claude und andere OAuth-Clients

Clients, die einen entfernten MCP-Server mit OAuth verbinden (Apps und Connectors von ChatGPT, eigene Connectors von Claude, VS Code ohne Schlüssel), melden den Benutzer am Auth-Server der App an und nutzen das Access Token statt eines Schlüssels. Den Auth-Server finden sie selbst (MCP Authorization, 2025-06-18):

- Ein `401` von `/mcp` nennt die Protected Resource Metadata (RFC 9728): `WWW-Authenticate: Bearer resource_metadata="https://myapp.example/.well-known/oauth-protected-resource/mcp"`.
- Die Metadaten, anonym unter `/.well-known/oauth-protected-resource/mcp` und `/.well-known/oauth-protected-resource`, nennen die Adresse des Servers (`resource`), den Auth-Server (`authorization_servers`, der Issuer, dessen Tokens die API prüft, `Coworkee:ApiAuth:Authority`), die Scopes (`scopes_supported`: der API-Scope, `{app}_api` aus dem App-Host, und `offline_access`) und `bearer_methods_supported: ["header"]`.
- Der Auth-Server beantwortet `/.well-known/oauth-authorization-server` (RFC 8414) und `/.well-known/openid-configuration` mit denselben Endpunkten: `/connect/authorize`, `/connect/token`, PKCE mit `S256`. Den Parameter `resource` (RFC 8707), den diese Clients schicken, nimmt er nur für die eigenen MCP-Server der App (`Coworkee:Auth:McpResources`, vom App-Host mit `https://<web>/mcp` und `https://<api>/mcp` gefüllt); jede andere Adresse lehnt er mit `invalid_target` ab.

Ein Token für den MCP-Server trägt dessen Adresse als einzige Audience (`aud: "https://myapp.example/mcp"`) und gilt **nur auf `/mcp`**: Jede andere Route der API antwortet `401`, ein Token, das ein Connector hält, lässt sich also nicht gegen die REST-API verwenden. Der Client `mcp` und selbst registrierte Clients bekommen immer solche Tokens, auch ohne `resource`; andere Clients bekommen wie bisher die Audience der API. Ein von Hand für einen Connector angelegter Client bekommt deshalb ohne `resource` ein volles API-Token (ChatGPT und Claude senden es): Nutzen Sie den Client `mcp` oder lassen Sie den Connector sich selbst registrieren.

```json
{ "Coworkee": { "Auth": { "McpResources": ["https://myapp.example/mcp", "https://api.myapp.example/mcp"] } } }
```

Die API nimmt nur Tokens für ihre eigenen MCP-Adressen: `Coworkee:Mcp:Resource` (ihre eigene) und `Coworkee:Mcp:Audiences` (die Web-Hosts, die `/mcp` an sie weitergeben). Der App-Host setzt beide; ohne sie nimmt die API kein MCP-Token, und ein Token für den MCP-Server einer anderen App desselben Auth-Servers wird abgelehnt. Ein API-Scope, dessen Ressource eine Adresse ist, ist kein MCP-Server: Seine Tokens bleiben API-Tokens.

Der Web-Host beantwortet die Metadaten für die Adresse der App selbst und gibt das Access Token des Clients weiter, die Adresse der App (`https://myapp.example/mcp`) funktioniert also auch mit OAuth; die eigene Adresse der API ebenso. Beide nennen die Adresse aus `Coworkee:Mcp:Resource` (der App-Host setzt sie je Host), nicht den `Host`-Header der Anfrage, und schicken die Metadaten mit `Cache-Control: no-store`.

```http
GET /.well-known/oauth-protected-resource/mcp

{
  "resource": "https://myapp.example/mcp",
  "authorization_servers": ["https://auth.myapp.example/"],
  "bearer_methods_supported": ["header"],
  "scopes_supported": ["myapp_api", "offline_access"]
}
```

Der Auth-Server legt beim ersten Start den öffentlichen Client **`mcp`** an: PKCE mit `S256`, Authorization Code und Refresh Token, die Scopes `openid profile email offline_access` und den API-Scope, die Redirect-URIs von ChatGPT und Claude, und ausdrückliche Zustimmung: Jeder MCP-Server kann die Client-ID `mcp` nennen, also bestätigt der Benutzer jede Verbindung (*MyApp über MCP mit Ihren Berechtigungen verwenden*). Er entsteht nur, wenn es keinen Client dieser ID gibt, und wird danach nie geändert, Administratoren dürfen ihn also bearbeiten; gelöscht, kommt er beim nächsten Start wieder. Von Hand angelegte Clients (etwa ein `chatgpt-mcp`) bleiben unberührt.

```json
{
  "Coworkee": {
    "Auth": {
      "McpClient": {
        "Enabled": true,
        "ClientId": "mcp",
        "RedirectUris": [],
        "Scopes": []
      }
    }
  }
}
```

Leere `RedirectUris` nehmen ChatGPTs `https://chatgpt.com/connector_platform_oauth_redirect` (die stabile, für Auth-Server, die `iss` zurückgeben, RFC 9207, wie dieser) und Claudes `https://claude.ai/api/mcp/auth_callback` und `https://claude.com/api/mcp/auth_callback`; leere `Scopes` die API-Scopes, die wie ihre Ressource heißen (`myapp_api`, keine Aliase). `Enabled: false` legt keinen an.

### Clients, die sich selbst registrieren

Mit dynamischer Client-Registrierung (RFC 7591) brauchen ChatGPT und Claude gar keine Client-ID: sie lesen `registration_endpoint` aus den Metadaten des Auth-Servers, registrieren unter `/connect/register` einen eigenen Client und melden den Benutzer damit an. Sie ist aus, solange die App sie nicht einschaltet; das Template tut das mit der Option `dynamicRegistration` (`--dynamic-registration`, standardmäßig an, braucht `mcp`; `coworkee remove dynamicRegistration` nimmt die Zeile wieder heraus):

```csharp
app.AddAuthServer<Projects.MyApp_Auth>().WithSetting(s => s.Coworkee.Auth.DynamicRegistration.Enabled, true);
```

```json
{ "Coworkee": { "Auth": { "DynamicRegistration": { "Enabled": true, "RedirectUris": [], "AllowLoopback": true, "MaxClients": 500, "UnusedFor": "1.00:00:00" } } } }
```

Administratoren schalten sie mit der globalen Einstellung `Clients.DynamicRegistration` wieder aus (*Einstellungen > System > Anwendungen*, standardmäßig an): der Endpunkt antwortet dann `404`, die Metadaten nennen ihn nicht mehr. Was ein Client registrieren darf, steht fest:

- nur öffentliche Clients (`token_endpoint_auth_method` `none` oder weggelassen; eine Methode mit Secret wird abgelehnt) mit PKCE (`S256`),
- nur die Grants `authorization_code` und `refresh_token`, der Response-Type `code`, die Scopes `openid profile email offline_access` und der API-Scope,
- nur Redirect-URIs der Erlaubnisliste, exakt (dieselbe Zeichenkette: Groß-/Kleinschreibung, Standardports und Escapes zählen; kein Pfad mit `.`/`..`-Segmenten, Backslashes oder `%`): leere `RedirectUris` nehmen die von ChatGPT und Claude (wie beim Client `mcp`), mit `AllowLoopback` dazu `http://localhost`, `127.0.0.1` und `[::1]` auf jedem Port (RFC 8252, für lokale Clients wie Claude Code). Alles andere wird mit `invalid_redirect_uri` abgelehnt, andere Metadaten mit `invalid_client_metadata`,
- höchstens 16 KB je Anfrage und 10 Redirect-URIs; `client_name` behält nur druckbare Zeichen (höchstens 100), `logo_uri` und `client_uri` werden ignoriert; Anfragen zählen gegen ein eigenes Rate-Limit (`clientRegistration`, 20 pro Minute und IP-Adresse),
- höchstens `MaxClients` (500) selbst registrierte Clients zugleich; an der Grenze entfernt eine Registrierung den ältesten Client, den nie jemand benutzt hat (keine Autorisierung, kein Token), und nur solange jeder in Benutzung ist, antwortet der Endpunkt `503` mit `temporarily_unavailable`, bis die Aufbewahrung oder ein Administrator welche entfernt. Eine Flut von Registrierungen sperrt ChatGPT und Claude also nicht aus;
- ein Client, den innerhalb von `UnusedFor` (24 Stunden) niemand benutzt hat, wird bei der nächsten Registrierung entfernt: eine nie abgeschlossene Verbindung.

```http
POST /connect/register
Content-Type: application/json

{ "client_name": "ChatGPT", "redirect_uris": ["https://chatgpt.com/connector_platform_oauth_redirect"], "token_endpoint_auth_method": "none" }

201 Created
{ "client_id": "dcr_…", "client_id_issued_at": 1798000000, "client_name": "ChatGPT", "redirect_uris": ["https://chatgpt.com/connector_platform_oauth_redirect"],
  "grant_types": ["authorization_code", "refresh_token"], "response_types": ["code"], "token_endpoint_auth_method": "none",
  "scope": "openid profile email offline_access myapp_api" }
```

Ein registrierter Client fragt immer nach der Zustimmung des Benutzers; die Zustimmungsseite sagt dazu, dass er sich selbst registriert hat, dass sein Name nicht geprüft ist und wohin die Antwort zurückgeht (die Hosts seiner registrierten Redirect-URIs); einer, der zu diesem Computer zurückkehrt (Loopback-Adresse), bekommt eine sichtbare Warnung, ihn nur zu erlauben, wenn der Benutzer ihn gerade selbst gestartet hat. Der API-Scope lautet *Alles, was Sie in MyApp dürfen, mit Ihren Berechtigungen*, nicht nur sein technischer Name. Solange `Clients.DynamicRegistration` aus ist, bekommen auch vorher registrierte Clients keinen Code und kein Token. Unter *Administration > Identität > Anwendungen* trägt er den Chip *selbst registriert* (wann, für welchen Host) und lässt sich löschen; die Liste folgt jeder Änderung live. Der Aufbewahrungs-Job des Aufbewahrungsmoduls entfernt selbst registrierte Clients, die 30 Tage kein Token bekamen (*Ungenutzte selbst registrierte Anwendungen*, Tage unter *Aufbewahrung* einstellbar); einer, den ein Administrator geändert hat, gehört ihm und bleibt (*bleibt erhalten* im Tooltip des Chips). Ohne das Aufbewahrungsmodul bleiben sie, bis jemand sie löscht; `MaxClients` begrenzt sie so oder so. Die Liste ist seitenweise und durchsuchbar. Die Metadaten des Auth-Servers nennen außerdem `none` unter `token_endpoint_auth_methods_supported`, für öffentliche Clients.

![Die Zustimmungsseite nennt einen Client, der sich selbst registriert hat](../assets/screenshots/mcp-consent-self-registered-dark.png){ .shot }

![Ein selbst registrierter Client auf der Seite Anwendungen](../assets/screenshots/mcp-clients-self-registered-dark.png){ .shot }

### Ein eigener Client

Ein eigener Client gehört unter *Administration > Identität > Anwendungen* (`/cw/admin/clients`):

| Feld | Wert |
|---|---|
| Client-ID | z. B. `chatgpt-mcp` oder `claude-mcp` (oder `mcp` nutzen) |
| Typ | vertraulich (beide Clients halten das Secret auf ihren Servern); öffentlich geht, wo der Client kein Secret schickt |
| Grant Types | Authorization Code, Refresh Token (für `offline_access`, damit die Verbindung bleibt) |
| Scopes | der API-Scope (`myapp_api`) und `offline_access`; `openid`, `profile`, `email`, wenn der Client sie anfragt |
| Redirect-URIs | ChatGPT: `https://chatgpt.com/connector_platform_oauth_redirect`; Claude: `https://claude.ai/api/mcp/auth_callback` und `https://claude.com/api/mcp/auth_callback` |

**ChatGPT** (Entwicklermodus, *Einstellungen > Apps & Connectors > Erstellen*): MCP-Server-URL `https://myapp.example/mcp`, Authentifizierung *OAuth*, Client-ID und Secret des Clients oben. Wo es die Adressen selbst abfragt: Autorisierungs-URL `https://auth.myapp.example/connect/authorize`, Token-URL `https://auth.myapp.example/connect/token`, Basis-URL des Autorisierungsservers `https://auth.myapp.example/`, Scopes `myapp_api offline_access`, Authentifizierungsmethode am Token-Endpunkt `client_secret_post` (bzw. `none` für einen öffentlichen Client); die Registrierungs-URL bleibt leer (mit dynamischer Registrierung findet ChatGPT sie selbst: Client-ID und Secret leer lassen). Mit *OIDC* eingeschaltet: Konfigurations-URL `https://auth.myapp.example/.well-known/openid-configuration`, UserInfo `https://auth.myapp.example/connect/userinfo`, Scopes `openid profile email`.

**Claude** (*Einstellungen > Connectors > Eigenen Connector hinzufügen*): URL `https://myapp.example/mcp`, unter *Erweiterte Einstellungen* die Client-ID (`mcp`) und, für einen vertraulichen Client, das Secret; mit dynamischer Registrierung sonst nichts.

*Konto > API-Schlüssel* listet diese Werte im MCP-Block unter **OAuth (ChatGPT, Claude, …)**, jeden mit Kopier-Knopf, in der Reihenfolge, in der ChatGPT sie abfragt: MCP-Server-URL, Client-ID (der Client `mcp`, solange es ihn gibt), Client-Secret (leer), Authentifizierungsmethode des Token-Endpunkts `none`, Autorisierungs-URL, Token-URL, Registrierungs-URL (solange Clients sich selbst registrieren dürfen, sonst leer), Basis-URL des Autorisierungsservers, Scopes und für OIDC die Konfigurations-URL, den UserInfo-Endpunkt und dessen Scopes. Die Werte kommen aus den Metadaten des Auth-Servers (`GET /api/v1/identity/mcp-oauth`, jeder angemeldete Benutzer: alle sind öffentlich); der Abschnitt erscheint nur, solange sich ein Client verbinden kann (der Client `mcp` existiert oder die Registrierung ist an), und folgt Client und Einstellung live.

![Die OAuth-Werte für ChatGPT und Claude, jeder mit Kopier-Knopf](../assets/screenshots/mcp-oauth-light.png){ .shot }

Der Benutzer meldet sich auf der Anmeldeseite der App an, der Client handelt als dieser Benutzer: `Ai.Chat` und die Berechtigungen des Benutzers gelten wie bei einem Schlüssel.

## Sicherheit

- Nur JSON-Bodies erreichen die Werkzeuge, und mit einem Cookie angemeldete Anfragen von fremden Browser-Origins werden abgewiesen (`403`): Ein Formular einer fremden Seite kann keinen angemeldeten Benutzer benutzen.
- Nur Anfragen, die mit einem API-Schlüssel angemeldet sind, dürfen eine fremde `Origin` tragen (Desktop-Clients, die eine schicken); ein Schlüssel-Header allein genügt nicht. Der Server sendet keine CORS-Header, Webseiten anderer Sites können MCP-Antworten also nicht lesen.
- Ein Schlüssel handelt höchstens mit den Berechtigungen seines Benutzers und nur mit denen, die er bekommen hat; siehe [API-Schlüssel](../security/api-keys.md).
- Schlüssel gehören nicht in Repositories: Inputs von VS Code, Umgebungsvariablen oder den Secret-Speicher des Clients nutzen.
