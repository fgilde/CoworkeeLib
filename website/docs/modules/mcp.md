# MCP server of the app

Every Coworkee app is an [MCP](https://modelcontextprotocol.io) server: Claude Desktop, Claude Code, VS Code, Cursor and other MCP clients connect to it and use the app's tools as the user who owns the API key. The tools are the same as those of the [AI assistant](ai.md); no model or AI provider is needed for MCP.

- **Transport**: Streamable HTTP, stateless, so every request is authenticated on its own.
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
- The auth server answers `/.well-known/oauth-authorization-server` (RFC 8414) and `/.well-known/openid-configuration` with the same endpoints: `/connect/authorize`, `/connect/token`, PKCE with `S256`. It takes the `resource` parameter (RFC 8707) these clients send; the token's audience still comes from the scopes.

The web host answers the metadata for the app's address itself and passes the client's access token on, so the app's address (`https://myapp.example/mcp`) works for OAuth too; the API's own address does as well.

```http
GET /.well-known/oauth-protected-resource/mcp

{
  "resource": "https://myapp.example/mcp",
  "authorization_servers": ["https://auth.myapp.example/"],
  "bearer_methods_supported": ["header"],
  "scopes_supported": ["myapp_api", "offline_access"]
}
```

The auth server creates the public client **`mcp`** at its first start: PKCE with `S256`, authorization code and refresh token, the scopes `openid profile email offline_access` and the API scope, the redirect URIs of ChatGPT and Claude. It is created only when no client of that id exists and never changed afterwards, so administrators may edit it; deleted, it comes back at the next start. Clients made by hand (such as a `chatgpt-mcp`) stay untouched.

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

A client of your own goes under *Administration > Identity > Applications* (`/cw/admin/clients`):

| Field | Value |
|---|---|
| Client ID | e.g. `chatgpt-mcp` or `claude-mcp` (or use `mcp`) |
| Type | confidential (both clients keep the secret on their servers); public works where the client sends no secret |
| Grant types | Authorization code, Refresh token (for `offline_access`, so the connection stays) |
| Scopes | the API scope (`myapp_api`) and `offline_access`; `openid`, `profile`, `email` if the client asks for them |
| Redirect URIs | ChatGPT: `https://chatgpt.com/connector_platform_oauth_redirect`; Claude: `https://claude.ai/api/mcp/auth_callback` and `https://claude.com/api/mcp/auth_callback` |

**ChatGPT** (developer mode, *Settings > Apps & Connectors > Create*): MCP server URL `https://myapp.example/mcp`, authentication *OAuth*, client ID and secret of the client above. Where it asks for the addresses itself: authorization URL `https://auth.myapp.example/connect/authorize`, token URL `https://auth.myapp.example/connect/token`, base URL of the authorization server `https://auth.myapp.example/`, scopes `myapp_api offline_access`, token endpoint auth method `client_secret_post` (or `none` for a public client); registration URL stays empty. With *OIDC* switched on: configuration URL `https://auth.myapp.example/.well-known/openid-configuration`, user info `https://auth.myapp.example/connect/userinfo`, scopes `openid profile email`.

**Claude** (*Settings > Connectors > Add custom connector*): URL `https://myapp.example/mcp`, under *Advanced settings* the client ID and secret.

The user signs in on the app's sign-in page, the client acts as that user: `Ai.Chat` and the user's permissions apply as for a key.

## Security

- Only JSON bodies reach the tools, and requests signed in with a cookie from a foreign browser origin are refused (`403`): a cross site form cannot use a signed-in user.
- Only requests signed in with an API key may carry a foreign `Origin` (desktop clients that send one); a key header alone is not enough. The server sends no CORS headers, so web pages of other sites cannot read MCP answers.
- A key acts with at most the permissions of its user, and only with those it was given; see [API keys](../security/api-keys.md).
- Keep keys out of repositories: use the inputs of VS Code, environment variables or the secret store of the client.
