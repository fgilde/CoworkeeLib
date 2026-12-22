using Coworkee.Contracts.Configuration;
using OpenIddict.Abstractions;

namespace Coworkee.AuthServer.Clients;

/// <summary>The clients whose tokens are for the MCP server only: the seeded <see cref="McpClientOptions.ClientId"/> and every self-registered one.</summary>
internal static class McpClients
{
    public static async Task<bool> IsMcpAsync(IOpenIddictApplicationManager applications, object application, AuthServerOptions options, CancellationToken cancellationToken) =>
        await applications.GetClientIdAsync(application, cancellationToken) == options.McpClient.ClientId
        || IsSelfRegistered(await applications.GetPropertiesAsync(application, cancellationToken));

    public static bool IsSelfRegistered(System.Collections.Immutable.ImmutableDictionary<string, System.Text.Json.JsonElement> properties) =>
        DynamicRegistration.Read(properties) is not null;
}
