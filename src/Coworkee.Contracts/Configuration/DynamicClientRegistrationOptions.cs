namespace Coworkee.Contracts.Configuration;

/// <summary>
/// OAuth dynamic client registration (RFC 7591) at <c>/connect/register</c> (section Coworkee:Auth:DynamicRegistration), for MCP clients that register
/// themselves (ChatGPT, Claude). Off unless the app turns it on; administrators then switch it with the global setting <c>Clients.DynamicRegistration</c>.
/// Only public clients with PKCE, the authorization code and refresh token grants and the standard and API scopes; redirect URIs from <see cref="RedirectUris"/>
/// or a loopback address (RFC 8252).
/// </summary>
public sealed class DynamicClientRegistrationOptions
{
    public bool Enabled { get; set; }

    /// <summary>The redirect URIs a registered client may name, exactly; empty: <see cref="McpClientOptions.DefaultRedirectUris"/> (ChatGPT, Claude).</summary>
    public List<string> RedirectUris { get; set; } = [];

    /// <summary><c>http://localhost</c>, <c>127.0.0.1</c> or <c>[::1]</c> on any port and path (local MCP clients such as Claude Code, RFC 8252).</summary>
    public bool AllowLoopback { get; set; } = true;

    /// <summary>
    /// The most self-registered clients the server holds at once; at the limit <c>/connect/register</c> answers 503 until the retention or an administrator
    /// removes some. Each client is a row and a consent screen anyone can request, so the number stays bounded.
    /// </summary>
    public int MaxClients { get; set; } = 500;
}
