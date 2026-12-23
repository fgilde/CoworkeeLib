using System.Text.Json;
using Coworkee.Contracts.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Configuration;
using Yarp.ReverseProxy.Forwarder;
using Yarp.ReverseProxy.Transforms;

namespace Coworkee.Bff;

/// <summary>
/// MCP clients reach the API's MCP server under the app's address with their API key or an access token of the auth server (OAuth clients such as
/// ChatGPT and Claude). Only their own credential and the MCP headers go along: never the browser session, its cookies or its token, and no path
/// that could step out of the MCP route. The protected resource metadata (RFC 9728) is answered here with the app's address, so OAuth clients find
/// the auth server from the app's MCP address as well.
/// </summary>
internal static class McpForwarding
{
    // plus every Mcp-* header: the protocol adds its own (2026-07-28: Mcp-Method, Mcp-Name), and the API's MCP server refuses requests without them
    private static readonly string[] Allowed = ["Accept", "X-Api-Key", "Last-Event-ID", "User-Agent"];

    private const string ResourceMetadataPath = "/.well-known/oauth-protected-resource";

    public static void MapMcpForwarder(WebApplication app, BffOptions options, ForwarderRequestConfig config)
    {
        // the same keys as the API's CoworkeeMcpOptions
        if (!app.Configuration.GetValue("Coworkee:Mcp:Enabled", true))
        {
            return;
        }

        var path = app.Configuration["Coworkee:Mcp:Path"] is { Length: > 1 } configured && configured[0] == '/' ? configured.TrimEnd('/') : "/mcp";
        // the app's address as the app host configured it; the Host header only without one (development)
        var resource = app.Configuration["Coworkee:Mcp:Resource"];
        string Absolute(HttpContext context, string at) => McpResourceAddress.Under(resource, path, at) ?? Requested(context, at);
        // the same document as the API's (AiMcpServer), for the app's address: the auth server and the API scope of the web's own sign-in
        var metadata = (HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            return Results.Json(new
        {
            resource = Absolute(context, path),
            authorization_servers = new[] { new Uri(options.Authority).AbsoluteUri },
            scopes_supported = options.Scopes.Append("offline_access").Distinct(StringComparer.Ordinal).ToArray(),
            bearer_methods_supported = new[] { "header" },
        }, JsonSerializerOptions.Default);
        };
        app.MapGet(ResourceMetadataPath + path, metadata).AllowAnonymous();
        app.MapGet(ResourceMetadataPath, metadata).AllowAnonymous();
        app.MapForwarder(path + "/{**catch-all}", options.ApiAddress, config, transforms =>
        {
            // the API's 401 names its own metadata; the client asked the app's address, so it gets the app's
            transforms.AddResponseTransform(transform =>
            {
                if (transform.HttpContext.Response.StatusCode == StatusCodes.Status401Unauthorized)
                {
                    transform.HttpContext.Response.Headers.WWWAuthenticate = $"Bearer resource_metadata=\"{Absolute(transform.HttpContext, ResourceMetadataPath + path)}\"";
                }

                return ValueTask.CompletedTask;
            });
            transforms.CopyRequestHeaders = false;
            transforms.AddRequestTransform(transform =>
            {
                var request = transform.HttpContext.Request;
                foreach (var (name, value) in request.Headers)
                {
                    if ((name.StartsWith("Mcp-", StringComparison.OrdinalIgnoreCase) || Allowed.Contains(name, StringComparer.OrdinalIgnoreCase)) && value.ToString().Length > 0)
                    {
                        transform.ProxyRequest.Headers.TryAddWithoutValidation(name, value.ToArray());
                    }
                }

                // the client's own key or access token; the browser session's token lives in the session, never in this header
                if (request.Headers.Authorization.ToString() is var authorization && authorization.StartsWith("Bearer ", StringComparison.Ordinal))
                {
                    transform.ProxyRequest.Headers.TryAddWithoutValidation("Authorization", authorization);
                }

                if (request.ContentType is { Length: > 0 } contentType)
                {
                    transform.ProxyRequest.Content?.Headers.TryAddWithoutValidation("Content-Type", contentType);
                }

                return ValueTask.CompletedTask;
            });
        }).Add(endpoint =>
        {
            var next = endpoint.RequestDelegate!;
            endpoint.RequestDelegate = context => IsPlainPath(context) ? next(context) : Reject(context);
        });
    }

    private static string Requested(HttpContext context, string path) =>
        UriHelper.BuildAbsolute(context.Request.Scheme, context.Request.Host, context.Request.PathBase, path);

    // dot segments, backslashes and encoded slashes or dots could lead the forwarded path out of the MCP route
    internal static bool IsPlainPath(HttpContext context)
    {
        var raw = context.Features.Get<IHttpRequestFeature>()?.RawTarget ?? context.Request.Path.Value ?? string.Empty;
        var path = context.Request.Path.Value ?? string.Empty;
        return !raw.Contains('\\') && !path.Contains('\\')
            && !raw.Contains("%2e", StringComparison.OrdinalIgnoreCase) && !raw.Contains("%2f", StringComparison.OrdinalIgnoreCase)
            && !raw.Contains("%5c", StringComparison.OrdinalIgnoreCase)
            && !path.Split('/').Any(segment => segment is "." or "..")
            && !raw.Split('?')[0].Split('/').Any(segment => segment is "." or "..");
    }

    private static Task Reject(HttpContext context)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return Task.CompletedTask;
    }
}
