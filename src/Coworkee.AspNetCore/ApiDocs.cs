using System.Text;
using Coworkee.Application.Authorization;
using Coworkee.Contracts.ApiDocs;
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

    /// <summary>Leads to the default reference UI; the address of the navigation entry.</summary>
    public const string Entry = "/api-docs";

    private const string Script = Entry + "/docs.js";

    private const string ScalarModule = Entry + "/scalar.js";

    // through the BFF the document names the API host as server: requests are sent to the page origin, with the BFF's CSRF header; a visitor
    // who is not signed in (public docs) sends no cookies, so a session of this browser never acts for the page: he brings an API key.
    // a plain function on one line without backslashes: Swashbuckle puts it into a JSON string and splits it at the parentheses
    private const string RequestInterceptor =
        "function (request) { const url = new URL(request.url, location.href); request.url = location.origin + url.pathname + url.search; request.headers['X-CSRF'] = '1'; if (!window.coworkeeSession) { request.credentials = 'omit'; } return request; }";

    // inline styles pass the web host's content security policy, inline scripts do not: the script is served from Script
    private const string Style = """
        <style>
          html.dark { filter: invert(88%) hue-rotate(180deg); background: #fff; }
          html.dark img { filter: invert(100%) hue-rotate(180deg); }
          #theme-toggle { position: fixed; top: 14px; right: 16px; z-index: 10; width: 32px; height: 32px; border: 0; border-radius: 50%; font-size: 18px; cursor: pointer; background: #fff; }
          #api-version { position: fixed; top: 16px; right: 60px; z-index: 10; height: 28px; }
        </style>
        """;

    // window.coworkeeSession is prepended per request; data-theme adds the dark mode toggle, data-versions the version switch of Redoc
    private const string DocsScript = """
        (() => {
          const script = document.currentScript, root = document.documentElement;
          if (script.dataset.theme !== undefined) {
            const key = 'swagger-dark';
            const apply = dark => root.classList.toggle('dark', dark);
            const stored = localStorage.getItem(key);
            apply(stored ? stored === '1' : matchMedia('(prefers-color-scheme: dark)').matches);
            addEventListener('DOMContentLoaded', () => {
              const button = Object.assign(document.createElement('button'), { id: 'theme-toggle', title: 'Dark mode', textContent: '◐' });
              button.onclick = () => localStorage.setItem(key, apply(!root.classList.contains('dark')) ? '1' : '0');
              document.body.append(button);
            });
          }

          const versions = (script.dataset.versions ?? '').split(',').filter(v => v.length > 0);
          if (versions.length > 1) {
            addEventListener('DOMContentLoaded', () => {
              const select = Object.assign(document.createElement('select'), { id: 'api-version', title: 'API version' });
              select.append(...versions.map(v => new Option('v' + v, '/redoc/v' + v + '/', false, location.pathname.startsWith('/redoc/v' + v + '/'))));
              select.onchange = () => location.assign(select.value);
              document.body.append(select);
            });
          }
        })();
        """;

    // Scalar's fetch: the session's CSRF header for every request, cookies only for a signed-in visitor (as RequestInterceptor)
    private const string ScalarScript = """
        export default {
          async customFetch(input, init) {
            const request = new Request(input, init);
            const headers = new Headers(request.headers);
            headers.set('X-CSRF', '1');
            const body = request.method === 'GET' || request.method === 'HEAD' ? undefined : await request.arrayBuffer();
            return fetch(request.url, { method: request.method, headers, body, signal: request.signal, credentials: window.coworkeeSession ? 'same-origin' : 'omit' });
          },
        };
        """;

    // Scalar's page starts with an inline module: the API answers with an own policy carrying its nonce (the web host keeps an answer's policy)
    private const string ScalarPolicy =
        "default-src 'self'; script-src 'self' 'nonce-{0}'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob: https:; font-src 'self' data:; "
        + "connect-src 'self'; worker-src 'self' blob:; base-uri 'self'; form-action 'self'; frame-ancestors 'self'";

    // Swashbuckle's page without the web fonts it loads from Google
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
            <script src="index.js"></script>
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

    public static void AddBearerScheme(OpenApiOptions options) => options.AddDocumentTransformer((document, _, _) =>
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[Scheme] = new OpenApiSecurityScheme { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT" };
        document.Security = [new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(Scheme, document)] = [] }];
        return Task.CompletedTask;
    });

    public static void Map(WebApplication app, ApiDocsOptions docs)
    {
        var versions = app.Services.GetServices<Http.CoworkeeApiVersion>().Select(v => v.Version).Order().ToList();
        string[] guarded = [Entry, .. docs.Uis.Select(ui => "/" + ui)];
        app.UseWhen(context => guarded.Any(path => context.Request.Path.StartsWithSegments(path)), branch => branch.Use(RequireAccessAsync));
        app.MapGet(Entry, () => Results.Redirect(docs.DefaultPath)).AllowAnonymous().ExcludeFromDescription();
        app.MapGet(Script, (HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var session = context.User.Identity?.IsAuthenticated == true ? "true" : "false";
            return Results.Text($"window.coworkeeSession = {session};\n{DocsScript}", "text/javascript");
        }).AllowAnonymous().ExcludeFromDescription();
        app.MapGet(ScalarModule, () => Results.Text(ScalarScript, "text/javascript")).AllowAnonymous().ExcludeFromDescription();
        // the client asks before it shows its navigation entry: 404 while the docs are off, 401/403 while this visitor may not read them
        app.MapGet("/api/v1/api-docs", async (HttpContext context) => await RefusedAsync(context) is { } status
            ? Results.StatusCode(status)
            : Results.Ok(new ApiDocsDto(docs.DefaultPath))).AllowAnonymous().ExcludeFromDescription();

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

    private static void UseSwaggerUi(WebApplication app, IReadOnlyList<int> versions) => app.UseSwaggerUI(options =>
    {
        foreach (var version in versions)
        {
            options.SwaggerEndpoint($"/openapi/v{version}.json", $"v{version}");
        }

        options.DocumentTitle = app.Environment.ApplicationName;
        options.HeadContent = $"{Style}<script src=\"{Script}\" data-theme></script>";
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
                .AddHeadContent($"<script src=\"{Script}\"></script>")
                .WithJavaScriptConfiguration(ScalarModule)
                .WithNonce();
            // the page's origin, not the API host the document names behind the BFF
            options.Servers = [new ScalarServer("/")];
            options.DynamicBaseServerUrl = true;
            // nothing leaves for Scalar's services: no telemetry, no AI agent, no toolbar with its hosted offers
            options.Telemetry = false;
            options.DisableAgent();
            options.DisableMcp();
            options.HideDeveloperTools();
        }).AllowAnonymous();
    }

    private static void UseRedoc(WebApplication app, IReadOnlyList<int> versions)
    {
        var list = string.Join(',', versions);
        // Redoc shows one document: /redoc the first version, /redoc/v{n} each of them when there are more
        var pages = versions.Count > 1 ? versions.Select(v => ($"redoc/v{v}", v)).Prepend(("redoc", versions[0])) : [("redoc", versions[0])];
        foreach (var (prefix, version) in pages)
        {
            app.UseReDoc(options =>
            {
                options.RoutePrefix = prefix;
                options.SpecUrl = $"/openapi/v{version}.json";
                options.DocumentTitle = app.Environment.ApplicationName;
                options.HeadContent = $"{Style}<script src=\"{Script}\" data-theme data-versions=\"{list}\"></script>";
                options.IndexStream = () => new MemoryStream(Encoding.UTF8.GetBytes(RedocIndex));
                options.HideHostname();
            });
        }
    }

    private static async Task RequireAccessAsync(HttpContext context, RequestDelegate next)
    {
        if (await RefusedAsync(context) is { } status)
        {
            context.Response.StatusCode = status;
            return;
        }

        await next(context);
    }

    /// <summary>Null when the visitor may read the docs, else 401 (not signed in) or 403 (without <see cref="ApiDocsPermissions.View"/>).</summary>
    private static async Task<int?> RefusedAsync(HttpContext context)
    {
        if (context.RequestServices.GetService<IApiDocsAccess>() is { } access && await access.IsPublicAsync(context.RequestAborted))
        {
            return null;
        }

        if (context.User.Identity?.IsAuthenticated != true)
        {
            return StatusCodes.Status401Unauthorized;
        }

        return await context.RequestServices.GetRequiredService<IPermissionChecker>().IsGrantedAsync(ApiDocsPermissions.View, context.RequestAborted)
            ? null
            : StatusCodes.Status403Forbidden;
    }
}
