# HTTP APIs

Endpoints are minimal APIs that hand a request to the dispatcher. `MapCoworkeeApi` creates the route group, so that conventions of the packages (for example [response filters](response-filters.md)) apply in every module.

```csharp
var products = app.MapCoworkeeApi("/api/v1/products").WithTags("Products").RequireAuthorization();
products.MapGet("/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetProductByIdQuery(id), ct).ToHttpResult());
products.MapPost("/", (AddEditProductRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new AddEditProductCommand(null, body), ct).ToHttpResult());
```

Services with many endpoints don't need this mapping: [application services](application-services.md) are exposed by convention and get a generated Blazor client.

## Routes on the request

A request can also name its route itself. `UseCoworkee` maps every request of the module assemblies that has `[Get]`, `[Post]`, `[Put]`, `[Patch]`, `[Delete]` (or `[Endpoint("METHOD", route)]`). You need neither `MapGet` nor an endpoint class:

```csharp
[Get("/api/v1/brands/{brandId:guid}/products")]
[RequiresPermission(CatalogPermissions.Products.View)]
public sealed record GetBrandProductsQuery(Guid BrandId) : IQuery<Result<IReadOnlyList<ProductDto>>>;

[Post("/api/v1/brands/{id:guid}/rename")]
public sealed record RenameBrandCommand(Guid Id, RenameBody Body) : ICommand<Result>;
```

| Request | Binding |
|---|---|
| `POST`, `PUT`, `PATCH` without route values | the whole request is the JSON body |
| everything else | like `[AsParameters]`: properties named like a route value from the route, simple ones from the query, complex ones from the body |

The route is absolute; `/api/v{n}` at the start maps it to that [version](#versions). The response follows the [result](#results-become-responses) (`Result<T>` → 200 with the value, `Result` → 204, any other type → 200).

Endpoints require a signed-in user unless you set `AllowAnonymous = true`. The pipeline checks `[RequiresPermission]` and validates as for every request. `Tag` sets the OpenAPI group; by default it is the first route segment after the version (`brands` → *Brands*). The request's type name is the endpoint name.

## Which way to choose

| Way | Use it for |
|---|---|
| `[Get]`/`[Post]`/... on the request | one use case, one endpoint: the request, its handler and its route in one folder |
| `MapCoworkeeApi(...).MapGet(...)` | an HTTP shape the request does not have (uploads, files, streams, a body and a request that differ) |
| [application service](application-services.md) | several operations of one thing behind an interface, with a generated .NET client |
| MVC controller | code that needs MVC (filters, model binding of forms); controllers of module assemblies are found and mapped by `UseCoworkee` |

## Results become responses

| Result | Response |
|---|---|
| `Result.Success()` | `204 No Content` |
| `Result<T>` success | `200 OK` with the value |
| `Error.Validation` | `400` problem details with an `errors` dictionary per field |
| `Error.Unauthorized` / `Forbidden` / `NotFound` / `Conflict` | `401` / `403` / `404` / `409` problem details |
| `Error.Unexpected` | `500` problem details |

Every problem details body has the error's message as `title` and its `code`, so clients can react to `catalog.brand_name_taken` instead of parsing text.

If the endpoint cannot read a request, the answer is a `400` with problem details, with the reason as `title` and the code `request.invalid`. This happens for a query value of the wrong type (`?ruleId=abc` for a `Guid?`) or a body that is not JSON; a wrong content type gets `415`. It works the same in every environment, because Coworkee sets `RouteHandlerOptions.ThrowOnBadRequest`. ASP.NET Core's `BadHttpRequestException` then reaches the exception handler, which used to turn it into a `500` in Development.

## Conventions for all API groups

A package or the app can add something to every group created with `MapCoworkeeApi`:

```csharp
services.Configure<CoworkeeApiOptions>(options => options.AddConvention(group => group.AddEndpointFilter<MyFilter>()));
```

## Securing the API

The API validates the bearer tokens of the Coworkee auth server:

```csharp title="MyApp.Api/MyAppApiModule.cs"
context.Services.AddCoworkeeApiAuthentication(context.Configuration, audience: "myapp_api");
```

Authority and audience come from `Coworkee:ApiAuth`; the [app host](../hosting/aspire.md) sets them. Browsers never hold these tokens. The BFF does, see [Authentication](../security/authentication.md).

A single-page app on another origin calls the API with its own token. The API only answers the exact origins in `Coworkee:Cors:Origins`, and without credentials. An endpoint that needs credentials opts in with `.RequireCors(CoworkeeCors.WithCredentials)`, see [cross-origin calls](../security/clients.md#cross-origin-calls-cors).

## OpenAPI

In Development, `UseCoworkee` serves the OpenAPI document (`/openapi/v1.json`) and the [API docs](#api-docs). In other environments it only does so with `Coworkee:OpenApi:Enabled=true`. Tags and names come from the endpoint definitions (`WithTags`, `WithName`).

The document can be read anonymously, even when the reference UIs require a sign-in. SDK generators, the OpenAPI snapshot test of the template's `Api.Tests` and the entity import of the CLI, Studio and MCP (`coworkee entity import --from openapi https://…/openapi/v1.json`) read it without credentials. It is only served where the docs are on (Development, or `Coworkee:OpenApi:Enabled=true`), so a production host without docs has none.

The document declares two schemes, a bearer token and an API key (`X-Api-Key`), so *Authorize* works with either.

Its `servers` contain only a path (`/`, or the path base), never the API host. Read through the web host, the reference UIs therefore call the page's own origin. A web host under its own path base (`app.UsePathBase("/app")`) forwards that path as `X-Forwarded-Prefix`, and the document uses it: Swagger UI's *Try it out* calls `/app/api/...` and not the API's path.

Generated clients take their base URL from their own configuration. If a generator or an import needs an absolute URL in the document, set it in a document transformer of your own:

```csharp
// after AddCoworkee: an absolute base URL for generators that need one
builder.Services.Configure<OpenApiOptions>("v1", o => o.AddDocumentTransformer((document, _, _) =>
{
    document.Servers = [new() { Url = "https://api.example.com" }];
    return Task.CompletedTask;
}));
```

## API docs

You can enable up to three reference UIs. They read the same documents, and each shows every API version:

| UI | Address | |
|---|---|---|
| [Swagger UI](https://swagger.io/tools/swagger-ui/) | `/swagger` | every endpoint with its schemas, tried out in the page |
| [Scalar](https://scalar.com/) | `/scalar` | search, code samples for many languages, a request client of its own |
| [Redoc](https://redocly.com/redoc) | `/redoc` | a three-column view for reading; it sends no requests |

![Swagger UI in the light mode: GET /api/v1/system/info tried out with the session, its curl with the X-CSRF header and the answer](../assets/screenshots/api-swagger-light.webp){ .shot loading=lazy }

![Scalar with the Products operations, the request sample and the example answer](../assets/screenshots/api-scalar-light.webp){ .shot loading=lazy }

![Redoc in its dark theme with GET /api/v1/products/{id}](../assets/screenshots/api-redoc-dark.webp){ .shot loading=lazy }

They are configured in the API (`Coworkee:OpenApi`):

```json title="MyApp.Api/appsettings.json"
"Coworkee": {
  "OpenApi": { "Enabled": true, "Uis": "swagger,scalar,redoc", "DefaultUi": "scalar", "Portal": false }
}
```

| Key | Default | |
|---|---|---|
| `Enabled` | on in Development | Master switch. When it is off, `/openapi`, every reference UI, `/api-docs` and the SDK endpoints answer `404` and the navigation entry is gone |
| `Uis` | `swagger` | The reference UIs, a list or comma separated; an unknown name stops the API at start |
| `DefaultUi` | the first of `Uis` | The one that `/api-docs` and the navigation entry open; it must be one of `Uis` |
| `Portal` | `false` | The [developer portal](developer-portal.md) at `/developer`, with SDK downloads when the API has `Coworkee.Developer` |

An app without this section keeps Swagger UI exactly as before. The CLI writes the section: `coworkee new MyApp --api-docs swagger,scalar --api-docs-default scalar`, later `coworkee add apiDocs redoc` or `coworkee add apiDocsDefault redoc`. In Coworkee Studio, use the cards *API reference UIs* and *Default API reference*.

Swagger UI and Redoc follow the colour mode of the system and have a switch of their own; Scalar has its own switch, too. `?theme=dark` or `?theme=light` keeps any of the three in that mode, whatever the system prefers. The developer portal embeds them this way, in the app's mode. The dark mode that Swagger UI 5 itself has stays off, because the switch decides.

### Who may read them

| Setting `Developer.PortalAccess` | Who reads the UIs, the portal and the SDKs |
|---|---|
| `SignedIn` (default, shown as *Signed in*) | signed-in users with the permission `ApiDocs.View`; visitors who are not signed in are sent to the sign-in and back, a user without the permission gets `403` |
| `Public` | everyone, also without signing in |

The setting is global (*Administration → Settings → System*, group *API documentation*) and only exists on hosts whose docs are on.

Open the UIs on the web app's address: the web host forwards `/api-docs`, `/swagger`, `/scalar`, `/redoc` and `/openapi` to the API. When you are signed in, every request you try out runs as you. The UIs send the session's cookie and the `X-CSRF: 1` header, and the web host adds the token.

In public mode, visitors who are not signed in can try requests out with an [API key](../security/api-keys.md#in-the-api-docs) they enter. Requests without a session are sent without cookies, and a request with its own key acts as that key, never as anyone's session. Public mode shows nothing more than the anonymous OpenAPI document already does.

### The navigation group API

The navigation group **API** collects the entries for developers:

| Entry | Address | Shown |
|---|---|---|
| *Overview* | `/developer`, the developer portal | while the visitor may read the docs, and with `Portal` |
| *Reference* | `/api-docs?reference`, loaded from the server, which redirects to its default reference UI | while the visitor may read the docs |
| *SDKs* | `/developer#sdks` | while the visitor may read the docs, and with `Portal` |
| *API keys* | `/profile/api-keys` | with `ApiKeys.Create` |
| *Webhooks* | `/cw/admin/webhooks` (formerly under *Administration → System*) | with `Webhooks.Manage` |
| *MCP* | `/profile/api-keys#mcp` | with `ApiKeys.Create` and `Ai.Chat` |
| *Web components* | `/developer/web-components` | while the API serves widgets |

Whether the visitor may read the docs is decided by `GET /api/v1/api-docs`: it answers `404` while the docs are off, and `401`/`403` while the visitor has no access.

**Redirects.** A bookmark or a hard load of `/api-docs` goes through the web host to the API, which redirects to the portal or the default reference UI. `/api-docs?reference` always leads to the default reference UI. A link to a section (`/developer#sdks`, `/profile/api-keys#mcp`) scrolls there once the page has loaded; other fragments leave the page where it is.

**Saved layouts.** Saved navigation layouts, `Hide` and placements of the former single entry keep working: `/api-docs` applies to *Overview*, and `/swagger`, `/scalar` and `/redoc` apply to *Reference* (`CoworkeeNavItem.FormerHrefs`). The page key `developer` covers Overview, Reference and SDKs: `options.Pages.Disable("developer")` removes them.

**How the entries load.** Overview, Reference and SDKs share one read of `GET /api/v1/api-docs` through the scoped `ApiDocsStore`. It reads again after the client settings were reloaded and after the user's permissions changed, so a role granted live shows the entries at once. *Web components* uses the scoped `WidgetsInfoStore` (namespace `Coworkee.Client.Blazor.Api`). It reads `GET /api/v1/widgets` once for the menu, the command palette, the assistant and the widget pages, and again after the client settings were reloaded or a read failed:

```razor
@inject WidgetsInfoStore Widgets

@if (_info is not null)
{
    <MudText>@_info.Manifest.Widgets.Count widgets from @_info.BaseUrl</MudText>
}

@code {
    private WidgetsInfoDto? _info;

    // null while the API serves no widgets
    protected override async Task OnInitializedAsync() => _info = await Widgets.GetAsync();
}
```

## Versions

The version is part of the path. A prefix `/api/v{n}/…` in `MapCoworkeeApi` maps the group to version `n` ([Asp.Versioning](https://github.com/dotnet/aspnet-api-versioning) metadata). `AddCoworkee` declares version 1; further versions are declared by the module that adds them:

```csharp
public override void ConfigureServices(ModuleServiceContext context) => context.Services.AddCoworkeeApiVersion(2);

public void ConfigureApplication(WebApplication app)
{
    app.MapCoworkeeApi("/api/v1/products").MapGet("/", ...);
    app.MapCoworkeeApi("/api/v2/products").MapGet("/", ...);
}
```

Each version gets its own document, such as `/openapi/v2.json`, and an entry in the version picker of every reference UI. `/openapi/v1.json` still contains every endpoint without a version (plain `MapGroup`, `MapGet`), so it does not change when you start using versions; v2 only lists v2 endpoints. The documents contain the actual paths, without a `{version}` parameter.

## Rate limiting

`AddCoworkee` and `UseCoworkee` limit requests after authentication:

- There are built-in rules for the named policies (`auth`, `ai`, `apiKeys`, `upload`, `tokens`, optional `global`).
- Administrators can add rules at runtime for a route, a policy or all routes, and allow more for chosen roles and groups.
- A request over the limit gets a `429` with `Retry-After` and the `RateLimit` headers.

An endpoint uses a policy with `.RequireCoworkeeRateLimit(CoworkeeRateLimitOptions.Upload)`. For everything else, including the configuration keys and the admin page, see [Rate limiting](../security/rate-limiting.md).
