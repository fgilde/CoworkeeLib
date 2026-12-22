namespace Coworkee.Contracts.Identity;

public static class ClientSettings
{
    /// <summary>Global: MCP clients may register themselves (RFC 7591) where the app allows it (Coworkee:Auth:DynamicRegistration:Enabled).</summary>
    public const string DynamicRegistration = "Clients.DynamicRegistration";
}

/// <summary>A payload-free signal: an application (OpenID Connect client) was created, changed or deleted; the Applications page reloads.</summary>
public static class ClientEvents
{
    // global: clients belong to the installation, not to an organisation; the signal names no client
    public const string Topic = "global:clients";
}
