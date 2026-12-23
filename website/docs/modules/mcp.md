# MCP server of the app

Every Coworkee app is an [MCP](https://modelcontextprotocol.io) server: Claude Desktop, Claude Code, VS Code, Cursor and other MCP clients connect to it and use the app's tools as the user who owns the API key. The tools are the same as those of the [AI assistant](ai.md); no model or AI provider is needed for MCP. New apps get it with the template option `mcp` (`coworkee new --mcp`, on by default, independent of the assistant `ai`; `coworkee add mcp` / `coworkee remove mcp` later): it brings the module `Coworkee.Ai` without an AI provider. An app with the assistant but without `mcp` starts with `Mcp.Enabled` off.

- **Transport**: Streamable HTTP, stateless, so every request is authenticated on its own; protocol revisions up to 2026-07-28 (ChatGPT uses it: every request carries `MCP-Protocol-Version`, `Mcp-Method` and, for tools, `Mcp-Name`).
- **Address**: the API maps it under `/mcp`. The web host forwards it as well, so clients use the address of the app (`https://myapp.example/mcp`). The web host passes on only the client's own credential (an API key as `Authorization: Bearer cwk_…` or `X-Api-Key`, or an access token of the auth server) and the MCP headers: never the browser session, its cookies or its token, and no path with dot segments or encoded slashes.
- **Who**: users with the permission `Ai.Chat`. With an [API key](../security/api-keys.md), `Ai.Chat` must be among the key's permissions. OAuth clients such as ChatGPT and Claude sign the user in and send the access token instead; see [below](#chatgpt-claude-and-other-oauth-clients).
- **Rate limit**: the `ai` policy (30 requests a minute per user by default, `Coworkee:RateLimiting:Policies:ai`), shared with the assistant.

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

`Enabled` is on by default; `false` maps no MCP endpoint at all. Set both keys on the API and the web host, which forwards the same path.

At runtime, host administrators switch the server off with the global setting `Mcp.Enabled` (*MCP server enabled* on *Administration > System > AI*, `/cw/admin/ai-settings`, default on): then `tools/list` is empty and `tools/call` runs nothing, also with valid keys. It is independent of `Ai.Enabled`: MCP needs no model.

## Tools

The tools come from the same places as the assistant's:

- requests registered with `services.AddAiTool<TRequest>("name", "description")`,
- every request of a loaded module that returns a `Result` and carries `[RequiresPermission]` or `[AiTool]`; `[AiTool(Exclude = true)]` keeps one out,
- the tools of the library: `list_data_sets` (the sets the user may read, with their fields and types), `query_data` (rows of a set with `filter`, `orderBy`, `select`, `top` up to 50 and `skip`, with the permissions, row filters and hidden properties of the tables) and `global_search` with the OData module, `generate_report` with Reporting; see [the tools of the assistant](ai.md#tools).

`tools/list` names only the tools the caller may use: with `Ai.Chat` and every permission of the request's `[RequiresPermission]` attributes. Queries are marked read only. Every command, which changes data, is marked destructive, so clients ask their user before they run it; a command that only adds or can safely run twice opts out with `NonDestructive`:

```csharp
[AiTool("Pins a product to the start page.", NonDestructive = true)]
[RequiresPermission(CatalogPermissions.Products.Edit)]
public sealed record PinProductCommand(Guid Id) : ICommand<Result>;
```

Every call runs through the dispatcher as the calling user: permissions, tenant, validation and the unit of work apply as in the API, and response filters shape the result as they shape the API's answers. The answer is cut after 20,000 characters. Each call lands in the AI tool call audit with the channel `mcp`, the user and the API key.

## Connecting a client

Create a key under *Account > API keys*, with the permission *Use the assistant and the MCP server* and the permissions the tools need. The page shows the key once, together with the address and a ready configuration.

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

Versions without remote servers in the configuration file go through `mcp-remote`:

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

`.vscode/mcp.json` – VS Code asks for the key once and stores it:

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

Transport *Streamable HTTP*, URL `https://myapp.example/mcp`, header `Authorization` with `Bearer cwk_...`.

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

![Account > API keys shows the MCP setup with the new key](../assets/screenshots/mcp-api-keys-light.png){ .shot }

## ChatGPT, Claude and other OAuth clients

Clients that connect a remote MCP server with OAuth (ChatGPT's apps and connectors, Claude's custom connectors, VS Code without a key) sign the user in at the app's auth server and use the access token instead of a key. They find the auth server on their own (MCP authorization, 2025-06-18):

- A `401` of `/mcp` names the protected resource metadata (RFC 9728): `WWW-Authenticate: Bearer resource_metadata="https://myapp.example/.well-known/oauth-protected-resource/mcp"`.
- The metadata, anonymous at `/.well-known/oauth-protected-resource/mcp` and `/.well-known/oauth-protected-resource`, names the server's address (`resource`), the auth server (`authorization_servers`, the issuer the API validates tokens of, `Coworkee:ApiAuth:Authority`), the scopes (`scopes_supported`: the API scope, `{app}_api` from the app host, and `offline_access`) and `bearer_methods_supported: ["header"]`.
- The auth server answers `/.well-known/oauth-authorization-server` (RFC 8414) and `/.well-known/openid-configuration` with the same endpoints: `/connect/authorize`, `/connect/token`, PKCE with `S256`. It takes the `resource` parameter (RFC 8707) these clients send only for the app's own MCP servers (`Coworkee:Auth:McpResources`, which the app host fills with `https://<web>/mcp` and `https://<api>/mcp`); any other address is refused with `invalid_target`.

A token for the MCP server carries its address as its only audience (`aud: "https://myapp.example/mcp"`) and works **on `/mcp` only**: every other route of the API answers `401`, so a token a connector holds cannot be replayed against the REST API. The `mcp` client and self-registered clients always get such tokens, also when they send no `resource`; other clients get the API's audience as before. A client you made by hand for a connector therefore gets a full API token when it omits `resource` (ChatGPT and Claude send it): use the `mcp` client or let the connector register itself.

```json
{ "Coworkee": { "Auth": { "McpResources": ["https://myapp.example/mcp", "https://api.myapp.example/mcp"] } } }
```

The API takes only tokens for its own MCP addresses: `Coworkee:Mcp:Resource` (its own) and `Coworkee:Mcp:Audiences` (the web hosts that forward `/mcp` to it). The app host sets both; without them the API takes no MCP token, and a token for another app's MCP server of the same auth server is refused. An API scope whose resource is an address is no MCP server: its tokens stay API tokens.

The web host answers the metadata for the app's address itself and passes the client's access token on, so the app's address (`https://myapp.example/mcp`) works for OAuth too; the API's own address does as well. Both name the address of `Coworkee:Mcp:Resource` (the app host sets it per host), not the `Host` header of the request, and send the metadata with `Cache-Control: no-store`.

```http
GET /.well-known/oauth-protected-resource/mcp

{
  "resource": "https://myapp.example/mcp",
  "authorization_servers": ["https://auth.myapp.example/"],
  "bearer_methods_supported": ["header"],
  "scopes_supported": ["myapp_api", "offline_access"]
}
```

The auth server creates the public client **`mcp`** at its first start: PKCE with `S256`, authorization code and refresh token, the scopes `openid profile email offline_access` and the API scope, the redirect URIs of ChatGPT and Claude, and explicit consent: any MCP server may name the client id `mcp`, so the user confirms each connection (*Use MyApp through MCP with your permissions*). It is created only when no client of that id exists and never changed afterwards, so administrators may edit it; deleted, it comes back at the next start. Clients made by hand (such as a `chatgpt-mcp`) stay untouched.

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

Empty `RedirectUris` take ChatGPT's `https://chatgpt.com/connector_platform_oauth_redirect` (the stable one, for auth servers that return `iss`, RFC 9207, which this one does) and Claude's `https://claude.ai/api/mcp/auth_callback` and `https://claude.com/api/mcp/auth_callback`; empty `Scopes` the API scopes named like their resource (`myapp_api`, not aliases). `Enabled: false` creates none.

### Clients that register themselves

With dynamic client registration (RFC 7591) ChatGPT and Claude need no client id at all: they read `registration_endpoint` from the auth server's metadata, register a client of their own at `/connect/register` and sign the user in with it. It is off unless the app turns it on; the template does so with the option `dynamicRegistration` (`--dynamic-registration`, on by default, needs `mcp`; `coworkee remove dynamicRegistration` takes the line out again):

```csharp
app.AddAuthServer<Projects.MyApp_Auth>().WithSetting(s => s.Coworkee.Auth.DynamicRegistration.Enabled, true);
```

```json
{ "Coworkee": { "Auth": { "DynamicRegistration": { "Enabled": true, "RedirectUris": [], "AllowLoopback": true, "MaxClients": 500, "UnusedFor": "1.00:00:00" } } } }
```

Administrators switch it off again with the global setting `Clients.DynamicRegistration` (*Settings > System > Applications*, on by default): the endpoint then answers `404` and the metadata no longer names it. What a client may register is fixed:

- only public clients (`token_endpoint_auth_method` `none` or left out; a secret method is refused) with PKCE (`S256`),
- only the grants `authorization_code` and `refresh_token`, the response type `code`, the scopes `openid profile email offline_access` and the API scope,
- only redirect URIs of the allowlist, exactly (the same string: case, default ports and escapes count; no path with `.`/`..` segments, backslashes or `%`): empty `RedirectUris` take those of ChatGPT and Claude (as for the `mcp` client), and with `AllowLoopback` `http://localhost`, `127.0.0.1` and `[::1]` on any port (RFC 8252, for local clients such as Claude Code). Anything else is refused with `invalid_redirect_uri`, other metadata with `invalid_client_metadata`,
- at most 16 KB per request and 10 redirect URIs; the `client_name` keeps printable characters only (100 at most), `logo_uri` and `client_uri` are ignored; requests count against a rate limit of their own (`clientRegistration`, 20 per minute and IP address),
- at most `MaxClients` (500) self-registered clients at once; at the limit a registration removes the oldest client nobody ever used (no authorization, no token), and only while every one is in use the endpoint answers `503` with `temporarily_unavailable` until the retention or an administrator removes some. A flood of registrations therefore cannot lock ChatGPT and Claude out;
- a client nobody used within `UnusedFor` (24 hours) is removed at the next registration: a connection never finished.

```http
POST /connect/register
Content-Type: application/json

{ "client_name": "ChatGPT", "redirect_uris": ["https://chatgpt.com/connector_platform_oauth_redirect"], "token_endpoint_auth_method": "none" }

201 Created
{ "client_id": "dcr_…", "client_id_issued_at": 1798000000, "client_name": "ChatGPT", "redirect_uris": ["https://chatgpt.com/connector_platform_oauth_redirect"],
  "grant_types": ["authorization_code", "refresh_token"], "response_types": ["code"], "token_endpoint_auth_method": "none",
  "scope": "openid profile email offline_access myapp_api" }
```

A registered client always asks the user's consent; the consent page adds that it registered itself, that its name is not verified, and where the answer returns to (the hosts of its registered redirect URIs); one that returns to this computer (a loopback address) gets a visible warning to allow it only if the user just started it. The API scope reads *Everything you may do in MyApp, with your permissions*, not only its technical name. While `Clients.DynamicRegistration` is off, clients registered before get no code and no token either. On *Administration > Identity > Applications* it carries the chip *self-registered* (when, for which host) and can be deleted; the list follows every change live. The retention job of the retention module removes self-registered clients that got no token for 30 days (*Unused self-registered applications*, days adjustable under *Retention*); one an administrator changed is his and stays (*kept* in the chip's tooltip). Without the retention module they stay until deleted; `MaxClients` bounds them either way. The list is paged and searchable. The metadata of the auth server also lists `none` among `token_endpoint_auth_methods_supported`, for public clients.

![The consent page names a client that registered itself](../assets/screenshots/mcp-consent-self-registered-dark.png){ .shot }

![A self-registered client on the Applications page](../assets/screenshots/mcp-clients-self-registered-dark.png){ .shot }

### A client of your own

A client of your own goes under *Administration > Identity > Applications* (`/cw/admin/clients`):

| Field | Value |
|---|---|
| Client ID | e.g. `chatgpt-mcp` or `claude-mcp` (or use `mcp`) |
| Type | confidential (both clients keep the secret on their servers); public works where the client sends no secret |
| Grant types | Authorization code, Refresh token (for `offline_access`, so the connection stays) |
| Scopes | the API scope (`myapp_api`) and `offline_access`; `openid`, `profile`, `email` if the client asks for them |
| Redirect URIs | ChatGPT: `https://chatgpt.com/connector_platform_oauth_redirect`; Claude: `https://claude.ai/api/mcp/auth_callback` and `https://claude.com/api/mcp/auth_callback` |

**ChatGPT** (developer mode, *Settings > Apps & Connectors > Create*): MCP server URL `https://myapp.example/mcp`, authentication *OAuth*, client ID and secret of the client above. Where it asks for the addresses itself: authorization URL `https://auth.myapp.example/connect/authorize`, token URL `https://auth.myapp.example/connect/token`, base URL of the authorization server `https://auth.myapp.example/`, scopes `myapp_api offline_access`, token endpoint auth method `client_secret_post` (or `none` for a public client); registration URL stays empty (with dynamic registration ChatGPT finds it itself: leave client ID and secret empty). With *OIDC* switched on: configuration URL `https://auth.myapp.example/.well-known/openid-configuration`, user info `https://auth.myapp.example/connect/userinfo`, scopes `openid profile email`.

**Claude** (*Settings > Connectors > Add custom connector*): URL `https://myapp.example/mcp`, under *Advanced settings* the client ID (`mcp`) and, for a confidential client, the secret; with dynamic registration nothing else.

*Account > API keys* lists these values under **OAuth (ChatGPT, Claude, …)** in the MCP block, each with a copy button, in the order ChatGPT asks for them: MCP server URL, client ID (the `mcp` client, while it exists), client secret (empty), token endpoint auth method `none`, authorization URL, token URL, registration URL (while clients may register themselves, else empty), base URL of the authorization server, scopes, and for OIDC the configuration URL, the user info endpoint and its scopes. The values come from the auth server's metadata (`GET /api/v1/identity/mcp-oauth`, any signed-in user: all of them are public); the section shows only while a client can connect (the `mcp` client exists or registration is on) and follows the client and the setting live.

![The OAuth values for ChatGPT and Claude, each with a copy button](../assets/screenshots/mcp-oauth-light.png){ .shot }

The user signs in on the app's sign-in page, the client acts as that user: `Ai.Chat` and the user's permissions apply as for a key.

## Security

- Only JSON bodies reach the tools, and requests signed in with a cookie from a foreign browser origin are refused (`403`): a cross site form cannot use a signed-in user.
- Only requests signed in with an API key may carry a foreign `Origin` (desktop clients that send one); a key header alone is not enough. The server sends no CORS headers, so web pages of other sites cannot read MCP answers.
- A key acts with at most the permissions of its user, and only with those it was given; see [API keys](../security/api-keys.md).
- Keep keys out of repositories: use the inputs of VS Code, environment variables or the secret store of the client.
