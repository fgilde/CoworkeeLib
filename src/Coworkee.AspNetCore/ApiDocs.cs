using System.Text;
using System.Text.Json.Nodes;
using Coworkee.Contracts.ApiDocs;
using Coworkee.Contracts.Theming;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;
using Scalar.AspNetCore;

namespace Coworkee.AspNetCore;

/// <summary>
/// The reference UIs of <see cref="ApiDocsOptions.Uis"/> (Swagger UI, Scalar, Redoc) and their entry <c>/api-docs</c>: for users with
/// <see cref="ApiDocsPermissions.View"/>, or for everyone while <see cref="IApiDocsAccess"/> says so. The OpenAPI document itself stays anonymous
/// for SDK generators.
/// </summary>
internal static class ApiDocs
{
    private const string Scheme = "Bearer";

    private const string ApiKeyScheme = "ApiKey";

    /// <summary>Leads to the developer portal while it is on, else (and with <c>?reference</c>) to the default reference UI.</summary>
    public const string Entry = "/api-docs";

    /// <summary>The developer portal, a page of the Blazor client.</summary>
    public const string Portal = "/developer";

    private const string Script = Entry + "/docs.js";

    private const string ScalarModule = Entry + "/scalar.js";

    // through the BFF the document names the API host as server: requests are sent to the page origin. A signed-in visitor acts with the session
    // and its CSRF header; one who is not (public docs) sends neither cookies nor that header, so no session of this browser acts for the page: he
    // brings an API key. A plain function on one line without backslashes: Swashbuckle puts it into a JSON string and splits it at the parentheses
    private const string RequestInterceptor =
        "function (request) { const url = new URL(request.url, location.href); request.url = location.origin + url.pathname + url.search; if (window.coworkeeSession) { request.headers['X-CSRF'] = '1'; } else { request.credentials = 'omit'; } return request; }";

    // inline styles pass the web host's content security policy, inline scripts do not: the script is served from Script
    private const string Style = """
        <style>
          html.dark { filter: invert(88%) hue-rotate(180deg); background: #fff; }
          html.dark img { filter: invert(100%) hue-rotate(180deg); }
          #theme-toggle { position: fixed; top: 14px; right: 16px; z-index: 10; width: 32px; height: 32px; border: 0; border-radius: 50%; font-size: 18px; cursor: pointer; background: #fff; }
          #api-version { position: fixed; top: 16px; right: 60px; z-index: 10; height: 28px; }
          /* Swagger UI 5 has a dark mode of its own (html.dark-mode, on when the system prefers dark): docs.js keeps it off, the toggle above decides */
          .swagger-ui .topbar .dark-mode-toggle { display: none; }
          html.redoc-dark h5 { color: #a8abb0; }
          /* the chevron of "Authorizations" gets no colour from Redoc: its polygon stayed black */
          html.redoc-dark h5 + svg polygon { fill: #a8abb0; }
        </style>
        """;

    // window.coworkeeSession is prepended per request. data-theme adds the dark mode toggle: Swagger UI turns dark by a filter, Redoc (data-redoc,
    // its document) starts with a dark theme of its own; its toggle loads the page again, since Redoc cannot be unmounted (Redoc.destroy makes a
    // new React root instead of unmounting the one init made): a second init left the first instance with its listeners behind a detached node. data-versions adds the version switch of Redoc. Addresses are relative to the
    // app's base, which is where this script lives (base/api-docs/docs.js)
    private const string DocsScript = """
        (() => {
          const script = document.currentScript, data = script.dataset, root = document.documentElement;
          const base = new URL('..', script.src).href;
          // ?theme=dark|light: the developer portal frames the page in its own colour mode
          const key = 'swagger-dark', stored = localStorage.getItem(key), asked = new URLSearchParams(location.search).get('theme');
          let dark = asked ? asked === 'dark' : stored ? stored === '1' : matchMedia('(prefers-color-scheme: dark)').matches;
          const redocDark = {
            colors: {
              primary: { main: '#8ab4f8' },
              text: { primary: '#e3e3e3', secondary: '#a8abb0' },
              border: { dark: '#3c4043', light: '#2d2f31' },
              gray: { 50: '#26282b', 100: '#303236' },
            },
            schema: { nestedBackground: '#26282b', linesColor: '#5f6368', typeNameColor: '#a8abb0', typeTitleColor: '#e3e3e3' },
            typography: { links: { color: '#8ab4f8', visited: '#8ab4f8', hover: '#aecbfa' }, code: { color: '#f6aea9', backgroundColor: '#303236' } },
            sidebar: { backgroundColor: '#202124', textColor: '#e3e3e3', activeTextColor: '#8ab4f8' },
            rightPanel: { backgroundColor: '#26282b', textColor: '#e3e3e3' },
          };
          const apply = () => {
            if (data.redoc === undefined) {
              root.classList.toggle('dark', dark);
              return;
            }

            // Redoc colours its section labels (h5) itself, not from the theme
            root.classList.toggle('redoc-dark', dark);
            document.body.style.background = dark ? '#1b1c1e' : '';
            Redoc.init(new URL(data.redoc, location.href).href, { hideHostname: true, theme: dark ? redocDark : {} }, document.getElementById('redoc-container'));
          };

          if (data.theme !== undefined) {
            if (data.redoc === undefined) {
              apply();
              // Swagger UI adds its own dark mode when the system prefers dark; under the filter it turned the page light again
              // (remove only when present: remove writes the attribute and would wake the observer again)
              new MutationObserver(() => root.classList.contains('dark-mode') && root.classList.remove('dark-mode')).observe(root, { attributes: true, attributeFilter: ['class'] });
            }

            addEventListener('DOMContentLoaded', () => {
              if (data.redoc !== undefined) {
                apply();
              }

              const button = Object.assign(document.createElement('button'), { id: 'theme-toggle', title: 'Dark mode', textContent: '◐' });
              button.onclick = () => {
                dark = !dark;
                localStorage.setItem(key, dark ? '1' : '0');
                if (data.redoc === undefined) {
                  apply();
                  return;
                }

                // framed by the portal the address asks for a mode: it follows the toggle
                const url = new URL(location.href);
                if (asked) {
                  url.searchParams.set('theme', dark ? 'dark' : 'light');
                }

                location.replace(url.href);
              };
              document.body.append(button);
            });
          }

          const versions = (data.versions ?? '').split(',').filter(v => v.length > 0);
          if (versions.length > 1) {
            addEventListener('DOMContentLoaded', () => {
              const select = Object.assign(document.createElement('select'), { id: 'api-version', title: 'API version' });
              select.append(...versions.map(v => new Option('v' + v, base + 'redoc/v' + v + '/', false, location.href.startsWith(base + 'redoc/v' + v + '/'))));
              select.onchange = () => location.assign(select.value);
              document.body.append(select);
            });
          }
        })();
        """;

    // Scalar's fetch: with a signed-in visitor's session and its CSRF header, else without cookies (as RequestInterceptor). ?theme=dark|light
    // (the developer portal frames the page in its own colour mode) holds Scalar in that mode, whatever the system prefers or Scalar stored
    private const string ScalarScript = """
        const theme = new URLSearchParams(location.search).get('theme');
        export default {
          ...(theme === 'dark' || theme === 'light' ? { forceDarkModeState: theme, hideDarkModeToggle: true } : {}),
          async customFetch(input, init) {
            const request = new Request(input, init);
            const headers = new Headers(request.headers);
            if (window.coworkeeSession) {
              headers.set('X-CSRF', '1');
            }

            const body = request.method === 'GET' || request.method === 'HEAD' ? undefined : await request.arrayBuffer();
            return fetch(request.url, { method: request.method, headers, body, signal: request.signal, credentials: window.coworkeeSession ? 'same-origin' : 'omit' });
          },
        };
        """;

    // Scalar's page starts with an inline module: the API answers with an own policy carrying its nonce; the web host keeps it and puts in its own
    // frame-ancestors (Bff:FrameAncestors)
    private const string ScalarPolicy =
        "default-src 'self'; script-src 'self' 'nonce-{0}'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob: https:; font-src 'self' data:; "
        + "connect-src 'self'; worker-src 'self' blob:; base-uri 'self'; form-action 'self'; frame-ancestors 'self'";

    // Swashbuckle's page without the web fonts it loads from Google; Script starts Redoc with the theme
    private const string RedocIndex = """
        <!DOCTYPE html>
        <html>
        <head>
            <title>%(DocumentTitle)</title>
            <meta charset="utf-8" />
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <link href="index.css" rel="stylesheet" type="text/css">
            %(HeadContent)
        </head>
        <body>
            <div id="redoc-container"></div>
            <script src="redoc.standalone.js"></script>
        </body>
        </html>
        """;

    // a property that can never be null is always in the payload: generated clients then type it as non-optional
    public static void RequireNonNullableProperties(OpenApiOptions options) => options.AddSchemaTransformer((schema, context, _) =>
    {
        if (schema.Properties is { Count: > 0 } && context.JsonPropertyInfo is null)
        {
            foreach (var property in context.JsonTypeInfo.Properties.Where(p => !p.IsGetNullable && schema.Properties.ContainsKey(p.Name)))
            {
                (schema.Required ??= new HashSet<string>()).Add(property.Name);
            }
        }

        return Task.CompletedTask;
    });

    // SignInBlocks travels as a list of block names (SignInBlocksJsonConverter); without this the document says one string
    public static void DescribeSignInBlocks(OpenApiOptions options)
    {
        options.AddSchemaTransformer((schema, context, _) =>
        {
            if (context.JsonPropertyInfo is null && schema.Properties is { Count: > 0 })
            {
                foreach (var property in context.JsonTypeInfo.Properties.Where(p => p.PropertyType == typeof(SignInBlocks) && schema.Properties.ContainsKey(p.Name)))
                {
                    schema.Properties[property.Name] = new OpenApiSchema { Type = JsonSchemaType.Array, Items = schema.Properties[property.Name] };
                }
            }

            return Task.CompletedTask;
        });
        options.AddDocumentTransformer((document, _, _) =>
        {
            if (document.Components?.Schemas?.TryGetValue(nameof(SignInBlocks), out var blocks) == true && blocks is OpenApiSchema names)
            {
                names.Type = JsonSchemaType.String;
                names.Enum = [.. Enum.GetNames<SignInBlocks>().Select(name => (JsonNode)JsonValue.Create(name))];
            }

            return Task.CompletedTask;
        });
    }

    // either a token (signed in) or an API key: the reference UIs offer both, the key for visitors of public docs
    public static void AddSecuritySchemes(OpenApiOptions options) => options.AddDocumentTransformer((document, context, _) =>
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[Scheme] = new OpenApiSecurityScheme { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT" };
        document.Components.SecuritySchemes[ApiKeyScheme] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey, In = ParameterLocation.Header, Name = Contracts.Identity.ApiKeyDefaults.Header,
            Description = $"An API key ({Contracts.Identity.ApiKeyDefaults.Prefix}…).",
        };
        document.Security =
        [
            new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(Scheme, document)] = [] },
            new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(ApiKeyScheme, document)] = [] },
        ];

        // read through the web host, a server names the API host: only its path stays, so the reference UIs show (and call) the page's origin.
        // A web host under a path base (/app) forwards with X-Forwarded-Prefix: the browser reaches the API there, not at the API's own path base
        var prefix = ForwardedPrefix(context.ApplicationServices.GetService<IHttpContextAccessor>()?.HttpContext);
        foreach (var server in document.Servers ?? [])
        {
            server.Url = prefix ?? (Uri.TryCreate(server.Url, UriKind.Absolute, out var url) ? url.AbsolutePath : server.Url);
        }

        return Task.CompletedTask;
    });

    // a plain path ("/app"); anything else (an address, "//host", several values) is ignored. Also the SDK README's address (Coworkee.Developer)
    internal static string? ForwardedPrefix(HttpContext? context) =>
        context?.Request.Headers["X-Forwarded-Prefix"].ToString().TrimEnd('/') is { Length: > 1 } prefix && prefix[0] == '/' && prefix[1] != '/'
            && PathString.FromUriComponent(prefix).ToUriComponent() == prefix && !prefix.Contains(',') && !prefix.Contains('\\')
            ? prefix
            : null;

    public static void Map(WebApplication app, ApiDocsOptions docs)
    {
        var versions = app.Services.GetServices<Http.CoworkeeApiVersion>().Select(v => v.Version).Order().ToList();
        string[] guarded = [Entry, .. docs.Uis.Select(ui => "/" + ui)];
        app.UseWhen(context => guarded.Any(path => context.Request.Path.StartsWithSegments(path)), branch => branch.Use(RequireAccessAsync));
        // ?reference: a client without the portal page (AirWorks) wants the reference itself
        app.MapGet(Entry, (HttpContext context) => Results.Redirect(context.Request.PathBase
            + (docs.Portal && !context.Request.Query.ContainsKey("reference") ? Portal : docs.DefaultPath))).AllowAnonymous().ExcludeFromDescription();
        app.MapGet(Script, (HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var session = context.User.Identity?.IsAuthenticated == true ? "true" : "false";
            return Results.Text($"window.coworkeeSession = {session};\n{DocsScript}", "text/javascript");
        }).AllowAnonymous().ExcludeFromDescription();
        app.MapGet(ScalarModule, () => Results.Text(ScalarScript, "text/javascript")).AllowAnonymous().ExcludeFromDescription();
        // the client asks before it shows its navigation entry: 404 while the docs are off, 401/403 while this visitor may not read them
        app.MapGet("/api/v1/api-docs", async (HttpContext context) => await ApiDocsAccess.RefusedAsync(context) is { } status
            ? Results.StatusCode(status)
            : Results.Ok(new ApiDocsDto(docs.DefaultPath, docs.Uis, versions, docs.Portal))).AllowAnonymous().ExcludeFromDescription();

        if (docs.Uis.Contains("swagger"))
        {
            UseSwaggerUi(app, versions);
        }

        if (docs.Uis.Contains("scalar"))
        {
            MapScalar(app, versions);
        }

        if (docs.Uis.Contains("redoc"))
        {
            UseRedoc(app, versions);
        }
    }

    // addresses relative to the page (base/swagger/index.html): they hold under a path base
    private static void UseSwaggerUi(WebApplication app, IReadOnlyList<int> versions) => app.UseSwaggerUI(options =>
    {
        foreach (var version in versions)
        {
            options.SwaggerEndpoint($"../openapi/v{version}.json", $"v{version}");
        }

        options.DocumentTitle = app.Environment.ApplicationName;
        options.HeadContent = $"{Style}<script src=\"..{Script}\" data-theme></script>";
        options.UseRequestInterceptor(RequestInterceptor);
    });

    private static void MapScalar(WebApplication app, IReadOnlyList<int> versions)
    {
        app.UseWhen(context => context.Request.Path.StartsWithSegments("/scalar"), branch => branch.Use((context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                if (context.Items[ScalarOptions.NonceHttpContextItemKey] is string nonce)
                {
                    context.Response.Headers.ContentSecurityPolicy = string.Format(System.Globalization.CultureInfo.InvariantCulture, ScalarPolicy, nonce);
                }

                return Task.CompletedTask;
            });
            return next(context);
        }));
        app.MapScalarApiReference("/scalar", options =>
        {
            options.WithTitle(app.Environment.ApplicationName)
                .AddDocuments(versions.Select(v => $"v{v}"))
                // the page is base/scalar/ or base/scalar/{document}; Scalar resolves its module from the base
                .AddHeadContent($"<script src=\"..{Script}\"></script>")
                .WithJavaScriptConfiguration(ScalarModule.TrimStart('/'))
                .WithNonce();
            // the page's origin, not the API host the document names behind the BFF
            options.Servers = [new ScalarServer("/")];
            options.DynamicBaseServerUrl = true;
            // nothing leaves for Scalar's services: no telemetry, no AI agent, no toolbar with its hosted offers
            options.Telemetry = false;
            options.DisableAgent();
            options.DisableMcp();
            options.HideDeveloperTools();
            options.DisableDefaultFonts();
        }).AllowAnonymous();
    }

    private static void UseRedoc(WebApplication app, IReadOnlyList<int> versions)
    {
        var list = string.Join(',', versions);
        // Redoc shows one document: /redoc the first version, /redoc/v{n} each of them when there are more
        var pages = versions.Count > 1 ? versions.Select(v => ($"redoc/v{v}", v)).Prepend(("redoc", versions[0])) : [("redoc", versions[0])];
        foreach (var (prefix, version) in pages)
        {
            // addresses relative to the page (base/redoc[/vN]/index.html): they hold under a path base
            var up = string.Concat(Enumerable.Repeat("../", prefix.Count(c => c == '/') + 1));
            app.UseReDoc(options =>
            {
                options.RoutePrefix = prefix;
                options.DocumentTitle = app.Environment.ApplicationName;
                options.HeadContent = $"{Style}<script src=\"{up}{Script.TrimStart('/')}\" data-theme data-redoc=\"{up}openapi/v{version}.json\" data-versions=\"{list}\"></script>";
                options.IndexStream = () => new MemoryStream(Encoding.UTF8.GetBytes(RedocIndex));
            });
        }
    }

    private static async Task RequireAccessAsync(HttpContext context, RequestDelegate next)
    {
        if (await ApiDocsAccess.RefusedAsync(context) is { } status)
        {
            context.Response.StatusCode = status;
            return;
        }

        await next(context);
    }
}
