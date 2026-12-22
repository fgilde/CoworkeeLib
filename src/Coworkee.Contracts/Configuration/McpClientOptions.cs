namespace Coworkee.Contracts.Configuration;

/// <summary>
/// The public client the auth server creates for remote MCP clients (ChatGPT, Claude) that take a client id instead of registering themselves
/// (section Coworkee:Auth:McpClient). Created once when no client of <see cref="ClientId"/> exists and never changed afterwards: administrators may edit it,
/// a client of another id stays untouched.
/// </summary>
public sealed class McpClientOptions
{
    /// <summary>Default redirect URIs: ChatGPT's stable one (an auth server that returns <c>iss</c>, RFC 9207) and Claude's on claude.ai and claude.com.</summary>
    public static readonly string[] DefaultRedirectUris =
        ["https://chatgpt.com/connector_platform_oauth_redirect", "https://claude.ai/api/mcp/auth_callback", "https://claude.com/api/mcp/auth_callback"];

    public bool Enabled { get; set; } = true;

    public string ClientId { get; set; } = "mcp";

    public string DisplayName { get; set; } = "MCP clients (ChatGPT, Claude)";

    /// <summary>Empty: <see cref="DefaultRedirectUris"/>.</summary>
    public List<string> RedirectUris { get; set; } = [];

    /// <summary>The API scopes the client may ask for besides openid, profile, email and offline_access; empty: the API scopes named like their resource (<c>{app}_api</c>, not aliases).</summary>
    public List<string> Scopes { get; set; } = [];
}
