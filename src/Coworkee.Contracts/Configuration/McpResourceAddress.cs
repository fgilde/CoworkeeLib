namespace Coworkee.Contracts.Configuration;

/// <summary>Addresses next to a configured MCP server address (<c>Coworkee:Mcp:Resource</c>), shared by the API and the web host.</summary>
public static class McpResourceAddress
{
    /// <summary>
    /// <paramref name="path"/> on the host of <paramref name="resource"/> (an absolute address ending in <paramref name="mcpPath"/>), below the same path
    /// base: <c>https://app.example/base/mcp</c> with <c>/.well-known/oauth-protected-resource/mcp</c> is <c>https://app.example/base/.well-known/…</c>. Null
    /// without a usable configured address.
    /// </summary>
    public static string? Under(string? resource, string mcpPath, string path)
    {
        if (!Uri.TryCreate(resource, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            || !uri.AbsolutePath.TrimEnd('/').EndsWith(mcpPath, StringComparison.Ordinal))
        {
            return null;
        }

        var pathBase = uri.AbsolutePath.TrimEnd('/')[..^mcpPath.Length];
        return new UriBuilder(uri.Scheme, uri.Host, uri.Port, pathBase + path).Uri.AbsoluteUri;
    }
}
