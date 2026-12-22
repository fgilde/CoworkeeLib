namespace Coworkee.Ai.Mcp;

/// <summary>The MCP server of the app (section Coworkee:Mcp): on by default under /mcp, for users and API keys with Ai.Chat.</summary>
public sealed class CoworkeeMcpOptions
{
    public const string Section = "Coworkee:Mcp";

    public bool Enabled { get; set; } = true;

    public string Path { get; set; } = "/mcp";

    /// <summary>
    /// The server's public address as OAuth clients name it (<c>https://app.example/mcp</c>; the Aspire app host sets it): the protected resource metadata
    /// and the 401's <c>resource_metadata</c> use it instead of the request's host. Empty: from the request (behind trusted proxies only).
    /// </summary>
    public string? Resource { get; set; }
}
