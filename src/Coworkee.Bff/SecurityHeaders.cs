using Coworkee.Contracts.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Coworkee.Bff;

public static class SecurityHeaders
{
    internal const string Marker = "coworkee:bff:security-headers";

    // Blazor WebAssembly needs wasm-unsafe-eval, BlazorJS (MudBlazor.Extensions) evaluates script strings, MudBlazor positions with inline styles;
    // MudExFileDisplay shows files from blob and data URLs in img, video, audio, object (PDF) and iframe and loads viewers from FileViewerCdns;
    // img-src https: covers the map tiles. Its inline onerror fallback differs per viewer id, so no hash can allow it: without it only that fallback stays silent
    private static readonly (string Directive, string[] Sources)[] Defaults =
    [
        ("default-src", ["'self'"]),
        ("script-src", ["'self'", "'wasm-unsafe-eval'", "'unsafe-eval'"]),
        ("style-src", ["'self'", "'unsafe-inline'"]),
        ("img-src", ["'self'", "data:", "blob:", "https:"]),
        ("media-src", ["'self'", "data:", "blob:"]),
        ("font-src", ["'self'", "data:"]),
        ("connect-src", ["'self'"]),
        ("frame-src", ["'self'", "data:", "blob:"]),
        ("worker-src", ["'self'", "blob:"]),
        ("object-src", ["'self'", "data:", "blob:"]),
        ("base-uri", ["'self'"]),
        ("form-action", ["'self'"]),
    ];

    // Visual Studio's browser link and hot reload talk to their own localhost ports
    private static readonly string[] DevelopmentConnect = ["http://localhost:*", "ws://localhost:*", "wss://localhost:*"];

    /// <summary>
    /// Sends a Content-Security-Policy for the Blazor WebAssembly app (frame-ancestors from <see cref="BffOptions.FrameAncestors"/>),
    /// <c>X-Content-Type-Options: nosniff</c> and a Referrer-Policy with every answer. Call it before <c>UseStaticFiles</c> and <c>MapCoworkeeBff</c>.
    /// </summary>
    public static WebApplication UseCoworkeeSecurityHeaders(this WebApplication app, Action<BffSecurityHeadersOptions>? configure = null)
    {
        var options = app.Services.GetRequiredService<IOptions<BffOptions>>().Value;
        configure?.Invoke(options.SecurityHeaders);
        var policy = ContentSecurityPolicy(options, app.Environment.IsDevelopment());
        // who may frame this host's pages, as its own policy says (Bff:FrameAncestors or the replaced policy)
        var ancestors = policy.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault(d => d.StartsWith("frame-ancestors", StringComparison.OrdinalIgnoreCase)) ?? "frame-ancestors 'self'";
        var referrer = options.SecurityHeaders.ReferrerPolicy;
        var frames = app.Services.GetService<NavigationFrameSources>();
        ((IApplicationBuilder)app).Properties[Marker] = true;
        app.Use((context, next) =>
        {
            var headers = context.Response.Headers;
            // set when the answer starts, so headers the reverse proxy copies from the API do not show up twice
            context.Response.OnStarting(async () =>
            {
                headers.XContentTypeOptions = "nosniff";
                // only for answers without an own policy: files from the API keep their sandbox, the loading screen logo its own;
                // an own policy whose frame-ancestors is 'self' (Scalar's) gets this host's choice, a stricter one stays
                headers.TryAdd("Referrer-Policy", referrer);
                if (WithFrameAncestors(headers.ContentSecurityPolicy.ToString(), ancestors) is { } framed)
                {
                    headers.ContentSecurityPolicy = framed;
                }
                else if (!headers.ContainsKey("Content-Security-Policy"))
                {
                    // the app's pages show the navigation's own links to other sites in a frame
                    var page = frames is not null && context.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true;
                    headers.ContentSecurityPolicy = page ? WithFrameSources(policy, await frames!.GetAsync(context)) : policy;
                }
            });
            return next(context);
        });
        return app;
    }

    /// <summary>
    /// The policy with its frame-ancestors directive replaced by <paramref name="ancestors"/>; null when it has none.
    /// Only the default <c>'self'</c> (Scalar's) is widened: any other own value stays, unless <paramref name="ancestors"/> allows no more than it.
    /// </summary>
    internal static string? WithFrameAncestors(string policy, string ancestors)
    {
        var directives = policy.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var at = directives.FindIndex(d => d.Equals("frame-ancestors", StringComparison.OrdinalIgnoreCase) || d.StartsWith("frame-ancestors ", StringComparison.OrdinalIgnoreCase));
        if (at < 0)
        {
            return null;
        }

        var own = Sources(directives[at]);
        var host = Sources(ancestors);
        if (own.SetEquals(["'self'"]) || host.SetEquals(["'none'"]) || host.IsSubsetOf(own))
        {
            directives[at] = ancestors;
        }

        return string.Join("; ", directives);

        static HashSet<string> Sources(string directive) =>
            new(directive.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The policy with <paramref name="sources"/> added to its <c>frame-src</c>; a policy without one (a replaced policy) stays as it is.</summary>
    internal static string WithFrameSources(string policy, IReadOnlyList<string> sources)
    {
        var directives = policy.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        var at = directives.FindIndex(d => d.Equals("frame-src", StringComparison.OrdinalIgnoreCase) || d.StartsWith("frame-src ", StringComparison.OrdinalIgnoreCase));
        if (at < 0 || sources.Count == 0)
        {
            return policy;
        }

        var own = directives[at].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        directives[at] = string.Join(' ', own.Concat(sources.Where(s => !own.Contains(s, StringComparer.OrdinalIgnoreCase))));
        return string.Join("; ", directives);
    }

    internal static string ContentSecurityPolicy(BffOptions options, bool development)
    {
        var headers = options.SecurityHeaders;
        if (headers.ContentSecurityPolicy is { Length: > 0 } replaced)
        {
            return replaced;
        }

        var directives = Defaults.ToDictionary(d => d.Directive, d => d.Sources.ToList(), StringComparer.OrdinalIgnoreCase);
        if (development)
        {
            directives["connect-src"].AddRange(DevelopmentConnect);
        }

        // the preview of the sign-in page on the Themes page frames the auth server's /Account/Preview (via /bff/sign-in-preview)
        if (Uri.TryCreate(options.Authority, UriKind.Absolute, out var authority) && authority.Scheme is "https" or "http")
        {
            directives["frame-src"].Add(authority.GetLeftPart(UriPartial.Authority));
        }

        foreach (var directive in new[] { "script-src", "style-src", "connect-src" })
        {
            directives[directive].AddRange(headers.FileViewerCdns);
        }

        foreach (var (directive, sources) in headers.Sources)
        {
            directives.TryAdd(directive, []);
            directives[directive].AddRange(sources);
            // a WebSocket server is asked over https too (livekit-client checks /rtc/validate there when the connection fails): wss://host allows https://host
            if (directive.Equals("connect-src", StringComparison.OrdinalIgnoreCase))
            {
                directives[directive].AddRange(sources.Where(source => source.StartsWith("wss://", StringComparison.OrdinalIgnoreCase)).Select(source => "https://" + source[6..]));
            }
        }

        var parts = directives.Select(d => $"{d.Key} {string.Join(' ', d.Value.Distinct())}").ToList();
        parts.Add(BffExtensions.FrameAncestors(options) ?? "frame-ancestors 'self'");
        return string.Join("; ", parts);
    }
}
