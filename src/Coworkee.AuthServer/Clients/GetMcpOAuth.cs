using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;

namespace Coworkee.AuthServer.Clients;

/// <summary>
/// The OAuth values to set up ChatGPT, Claude and other MCP clients with, for the MCP section of the API keys page. No permission: every value is public
/// (the anonymous metadata of the auth server), only gathered in one place. Null where the API validates no tokens of an auth server.
/// </summary>
public sealed record GetMcpOAuth : IQuery<Result<McpOAuthDto?>>;

internal sealed class GetMcpOAuthHandler(
    IOptionsMonitor<JwtBearerOptions> bearer, IOptions<AuthServerOptions> auth, IOpenIddictApplicationManager applications, IHttpClientFactory http,
    ILogger<GetMcpOAuthHandler> logger) : IHandler<GetMcpOAuth, Result<McpOAuthDto?>>
{
    public const string HttpClientName = "coworkee-oauth-metadata";

    public async Task<Result<McpOAuthDto?>> HandleAsync(GetMcpOAuth request, CancellationToken cancellationToken)
    {
        var options = bearer.Get(JwtBearerDefaults.AuthenticationScheme);
        if (!Uri.TryCreate(options.Authority, UriKind.Absolute, out var authority))
        {
            return Result<McpOAuthDto?>.Success(null);
        }

        // the issuer as the protected resource metadata names it (AiMcpServer), with the trailing slash
        var issuer = new Uri(authority.AbsoluteUri.TrimEnd('/') + "/");
        var metadata = await MetadataAsync(issuer, cancellationToken);
        string Endpoint(string name, string path) =>
            metadata is { } m && m.TryGetProperty(name, out var value) && value.GetString() is { Length: > 0 } url ? url : new Uri(issuer, path).AbsoluteUri;

        var mcp = auth.Value.McpClient;
        var clientId = mcp.Enabled && await applications.FindByClientIdAsync(mcp.ClientId, cancellationToken) is not null ? mcp.ClientId : null;
        string[] scopes = options.Audience is { Length: > 0 } audience ? [audience, OpenIddictConstants.Scopes.OfflineAccess] : [OpenIddictConstants.Scopes.OfflineAccess];
        return new McpOAuthDto(
            issuer.AbsoluteUri,
            Endpoint("authorization_endpoint", "connect/authorize"),
            Endpoint("token_endpoint", "connect/token"),
            Endpoint("userinfo_endpoint", "connect/userinfo"),
            new Uri(issuer, ".well-known/openid-configuration").AbsoluteUri,
            scopes,
            [OpenIddictConstants.Scopes.OpenId, OpenIddictConstants.Scopes.Profile, OpenIddictConstants.Scopes.Email],
            clientId,
            metadata is { } found && found.TryGetProperty("registration_endpoint", out var registration) ? registration.GetString() : null);
    }

    // the metadata the clients read (RFC 8414): whether clients may register themselves right now; without it the usual addresses of the auth server
    private async Task<JsonElement?> MetadataAsync(Uri issuer, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            return await http.CreateClient(HttpClientName).GetFromJsonAsync<JsonElement>(new Uri(issuer, ".well-known/oauth-authorization-server"), timeout.Token);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or NotSupportedException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "The metadata of the auth server {Issuer} could not be read.", issuer);
            return null;
        }
    }
}
