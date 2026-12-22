using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.AspNetCore.Authentication;

public static class ApiAuthenticationExtensions
{
    /// <summary>
    /// Validates bearer tokens of the Coworkee auth server (<see cref="ApiAuthenticationOptions"/>, set by the Aspire app host)
    /// and the users' API keys (<see cref="ApiKeyForwarding.AddCoworkeeApiKeys"/>). On the realtime hub's path (<see cref="RealtimeHubMethods.Path"/>)
    /// the token may also come as query parameter <c>access_token</c>: browsers cannot send a header with a WebSocket, so SignalR clients outside
    /// the app (widgets on other sites) put it there. Every other route ignores a token in the query. Tokens for the MCP server (<see cref="McpTokens"/>) work on its route only.
    /// </summary>
    public static IServiceCollection AddCoworkeeApiAuthentication(this IServiceCollection services, IConfiguration configuration, string audience)
    {
        var options = configuration.GetSection(ApiAuthenticationOptions.Section).Get<ApiAuthenticationOptions>() ?? new ApiAuthenticationOptions();
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(jwt =>
            {
                jwt.Authority = options.Authority;
                jwt.Audience = options.Audience ?? audience;
                jwt.MapInboundClaims = false;
                jwt.RequireHttpsMetadata = !options.Authority.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
            });
        // after every Configure, so a handler the app sets there runs first instead of replacing this one
        var mcpPath = configuration["Coworkee:Mcp:Path"] is { Length: > 1 } path && path[0] == '/' ? path.TrimEnd('/') : "/mcp";
        var mcpResources = McpTokens.Resources(configuration);
        services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, jwt =>
        {
            McpTokens.Apply(jwt, mcpResources, mcpPath);
            var previous = jwt.Events.OnMessageReceived;
            jwt.Events.OnMessageReceived = async context =>
            {
                await previous(context);
                if (context.Token is null && context.Request.Path.StartsWithSegments(RealtimeHubMethods.Path, StringComparison.OrdinalIgnoreCase)
                    && context.Request.Query["access_token"].ToString() is { Length: > 0 } token)
                {
                    context.Token = token;
                }
            };
        });
        return services.AddCoworkeeApiKeys();
    }
}
