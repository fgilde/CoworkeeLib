using System.Text.Json;
using Coworkee.AspNetCore.Http;
using Coworkee.AspNetCore.RateLimiting;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using ModelContextProtocol.Authentication;
using ModelContextProtocol.Protocol;

namespace Coworkee.Ai.Mcp;

/// <summary>
/// The tools of <see cref="AiToolRunner"/> over MCP (Streamable HTTP, stateless): every call runs as the calling user, signed in with a token
/// or an API key, through the dispatcher with its permission, validation and audit checks.
/// </summary>
internal static class AiMcpServer
{
    public static void AddCoworkeeMcp(this IServiceCollection services) =>
        services.AddMcpServer(options => options.ServerInfo = new Implementation { Name = "coworkee", Version = "1.0" })
            .WithHttpTransport(options => options.Stateless = true)
            .WithListToolsHandler(async (request, ct) =>
            {
                var runner = request.Services!.GetRequiredService<AiToolRunner>();
                if (!await IsOnAsync(request.Services!, ct))
                {
                    return new ListToolsResult { Tools = [] };
                }

                return new ListToolsResult
                {
                    Tools = [.. (await runner.AvailableAsync(ct)).Select(t => new Tool
                    {
                        Name = t.Name,
                        Description = t.Description,
                        InputSchema = JsonSerializer.SerializeToElement(runner.SchemaOf(t)),
                        Annotations = new ToolAnnotations { ReadOnlyHint = t.ReadOnly, DestructiveHint = t.Destructive, OpenWorldHint = false },
                    })],
                };
            })
            .WithCallToolHandler(async (request, ct) =>
            {
                // MCP clients ask their user before tools that are not read only (see the annotations above)
                if (!await IsOnAsync(request.Services!, ct))
                {
                    return new CallToolResult { Content = [new TextContentBlock { Text = "The MCP server of this app is switched off." }], IsError = true };
                }

                var runner = request.Services!.GetRequiredService<AiToolRunner>();
                var input = JsonSerializer.SerializeToElement(request.Params?.Arguments ?? new Dictionary<string, JsonElement>());
                var outcome = await runner.RunAsync(request.Params?.Name ?? string.Empty, input, AiChannels.Mcp, allowWrites: true, ct);
                return new CallToolResult { Content = [new TextContentBlock { Text = outcome.Output }], IsError = !outcome.Succeeded };
            });

    private static Task<bool> IsOnAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<Settings.ISettingProvider>().GetAsync<bool>(AiSettings.McpEnabled, cancellationToken);

    /// <summary>Where OAuth clients look for the protected resource metadata (RFC 9728) of the MCP server.</summary>
    internal const string ResourceMetadataPath = "/.well-known/oauth-protected-resource";

    public static void MapCoworkeeMcp(this WebApplication app, CoworkeeMcpOptions options)
    {
        // runs before authentication (modules configure first): a 401 of the MCP route names the metadata, so OAuth clients (ChatGPT, Claude) find the auth server
        app.UseWhen(context => context.Request.Path.StartsWithSegments(options.Path), branch => branch.Use((context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                if (context.Response.StatusCode == StatusCodes.Status401Unauthorized && OAuthOf(context) is not null)
                {
                    var current = context.Response.Headers.WWWAuthenticate.ToString();
                    var metadata = $"resource_metadata=\"{PublicUrl(context, options, ResourceMetadataPath + options.Path)}\"";
                    context.Response.Headers.WWWAuthenticate = current.StartsWith("Bearer ", StringComparison.Ordinal) ? $"{current}, {metadata}" : $"Bearer {metadata}";
                }

                return Task.CompletedTask;
            });
            return next(context);
        }));
        // the path-suffixed address (RFC 9728) and the bare one some clients try first
        app.MapGet(ResourceMetadataPath + options.Path, (HttpContext context) => ResourceMetadata(context, options)).AllowAnonymous().ExcludeFromDescription();
        app.MapGet(ResourceMetadataPath, (HttpContext context) => ResourceMetadata(context, options)).AllowAnonymous().ExcludeFromDescription();
        app.MapMcp(options.Path).RequireAuthorization().RequireCoworkeeRateLimit(CoworkeeRateLimitOptions.Ai).Add(endpoint =>
        {
            var next = endpoint.RequestDelegate!;
            endpoint.RequestDelegate = context => IsAllowedMcpRequest(context.Request) ? next(context) : Reject(context);
        });
    }

    private static IResult ResourceMetadata(HttpContext context, CoworkeeMcpOptions options) => OAuthOf(context) is { } oauth
        ? NoStore(context, Results.Json(new ProtectedResourceMetadata
        {
            Resource = PublicUrl(context, options, options.Path),
            AuthorizationServers = [oauth.Issuer],
            ScopesSupported = oauth.Scopes,
            BearerMethodsSupported = ["header"],
        }, McpJsonUtilities.DefaultOptions))
        : Results.NotFound();

    // the document names the host it was asked for unless the address is configured: no shared cache may keep it for another
    private static IResult NoStore(HttpContext context, IResult result)
    {
        context.Response.Headers.CacheControl = "no-store";
        return result;
    }

    /// <summary>
    /// The auth server and scopes the API's token validation names (Coworkee:ApiAuth); null when the API takes no tokens of an auth server (API keys only).
    /// The issuer as the auth server writes it (a trailing slash on a bare host); the scope is the token audience (the Aspire app host names both <c>{app}_api</c>), and
    /// offline_access keeps a connected client signed in with refresh tokens. ponytail: an app whose API scope is named apart from its audience needs a Coworkee:Mcp:Scopes option.
    /// </summary>
    private static (string Issuer, List<string> Scopes)? OAuthOf(HttpContext context)
    {
        var jwt = context.RequestServices.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get(JwtBearerDefaults.AuthenticationScheme);
        return Uri.TryCreate(jwt.Authority, UriKind.Absolute, out var authority)
            ? (authority.AbsoluteUri, [.. new[] { jwt.Audience }.OfType<string>(), "offline_access"])
            : null;
    }

    // the configured address (CoworkeeMcpOptions.Resource), else the one the client asked for, behind the ingress too (RequestOrigin trusts the forwarded
    // scheme, host and port of the configured proxies only)
    private static string PublicUrl(HttpContext context, CoworkeeMcpOptions options, string path) =>
        McpResourceAddress.Under(options.Resource, options.Path, path)
        ?? new UriBuilder(RequestOrigin.Scheme(context), RequestOrigin.Host(context), RequestOrigin.Port(context), context.Request.PathBase.Value + path).Uri.AbsoluteUri;

    /// <summary>
    /// JSON bodies only and no foreign browser origins: a cross site form or text/plain post must not reach the tools with the cookie of a
    /// signed-in user. A request signed in with an API key (no ambient credential) may carry another origin, e.g. from a desktop client;
    /// browsers still get no CORS answer, so web pages of other sites cannot read the results.
    /// </summary>
    internal static bool IsAllowedMcpRequest(HttpRequest request)
    {
        if (HttpMethods.IsPost(request.Method) && request.ContentType?.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) != true)
        {
            return false;
        }

        var origin = request.Headers.Origin.ToString();
        return origin.Length == 0
            || request.HttpContext.User.Identity is { IsAuthenticated: true, AuthenticationType: ApiKeyDefaults.Scheme }
            || (Uri.TryCreate(origin, UriKind.Absolute, out var uri) && string.Equals(uri.Authority, request.Host.Value, StringComparison.OrdinalIgnoreCase));
    }

    private static Task Reject(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }
}
