# HTTP APIs

Endpoints are minimal APIs that hand a request to the dispatcher. `MapCoworkeeApi` creates the route group, so conventions of the packages (for example [response filters](response-filters.md)) reach every module.

```csharp
var products = app.MapCoworkeeApi("/api/v1/products").WithTags("Products").RequireAuthorization();
products.MapGet("/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetProductByIdQuery(id), ct).ToHttpResult());
products.MapPost("/", (AddEditProductRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new AddEditProductCommand(null, body), ct).ToHttpResult());
```

Services with many endpoints can skip the mapping: [application services](application-services.md) are exposed by convention and get a generated Blazor client.

## Routes on the request

A request can name its route itself; `UseCoworkee` maps every request of the module assemblies that carries `[Get]`, `[Post]`, `[Put]`, `[Patch]`, `[Delete]` (or `[Endpoint("METHOD", route)]`), with no `MapGet` and no endpoint class:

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

The route is absolute; `/api/v{n}` in front maps it to that [version](#versions). The response follows the [result](#results-become-responses) (`Result<T>` → 200 with the value, `Result` → 204, any other type → 200). Endpoints require a signed-in user unless `AllowAnonymous = true`; the pipeline checks `[RequiresPermission]` and validates as for every request. `Tag` sets the OpenAPI group, by default the first route segment after the version (`brands` → *Brands*), and the request's type name is the endpoint name.

## Which way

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

Every problem details body carries the error's message as `title` and its `code`, so clients can react to `catalog.brand_name_taken` instead of parsing text.

A request the endpoint cannot read, a query value of the wrong type (`?ruleId=abc` for a `Guid?`), a body that is no JSON, answers `400` problem details with the reason as `title` and the code `request.invalid` (a wrong content type `415`), in every environment: Coworkee sets `RouteHandlerOptions.ThrowOnBadRequest`, so ASP.NET Core's `BadHttpRequestException` reaches the exception handler, which in Development used to turn it into a `500`.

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

Authority and audience come from `Coworkee:ApiAuth`; the [app host](../hosting/aspire.md) sets them. Browsers never hold these tokens: the BFF does, see [Authentication](../security/authentication.md). A single-page app on another origin calls the API with its own token; the API answers it only from the exact origins in `Coworkee:Cors:Origins`, without credentials, and an endpoint that needs them opts in with `.RequireCors(CoworkeeCors.WithCredentials)`, see [cross-origin calls](../security/clients.md#cross-origin-calls-cors).

## OpenAPI

`UseCoworkee` serves the OpenAPI document (`/openapi/v1.json`) and the [API docs](#api-docs) in Development; elsewhere only with `Coworkee:OpenApi:Enabled=true`. Tags and names come from the endpoint definitions (`WithTags`, `WithName`).

The document stays anonymous, also while the reference UIs require a sign-in: SDK generators, the OpenAPI snapshot test of the template's `Api.Tests` and the entity import of the CLI, Studio and MCP (`coworkee entity import --from openapi https://…/openapi/v1.json`) read it without credentials. It is served only where the docs are on (Development, or `Coworkee:OpenApi:Enabled=true`), so a production host without docs has none. It declares two schemes, a bearer token and an API key (`X-Api-Key`), so *Authorize* works with either. Its `servers` name only a path (`/`, or the path base), never the API host: read through the web host, the reference UIs call the page's own origin. A web host under a path base of its own (`app.UsePathBase("/app")`) forwards it as `X-Forwarded-Prefix`, and the document names that path, so Swagger UI's *Try it out* calls `/app/api/...` and not the API's path. Generated clients take their base URL from their own configuration; when a generator or an import needs an absolute one in the document, set it in an own document transformer:

```csharp
// after AddCoworkee: an absolute base URL for generators that need one
builder.Services.Configure<OpenApiOptions>("v1", o => o.AddDocumentTransformer((document, _, _) =>
{
    document.Servers = [new() { Url = "https://api.example.com" }];
    return Task.CompletedTask;
}));
```

## API docs

Up to three reference UIs read the same documents, each with every API version:

| UI | Address | |
|---|---|---|
| [Swagger UI](https://swagger.io/tools/swagger-ui/) | `/swagger` | every endpoint with its schemas, tried out in the page |
| [Scalar](https://scalar.com/) | `/scalar` | search, code samples for many languages, a request client of its own |
| [Redoc](https://redocly.com/redoc) | `/redoc` | a calm three-column view for reading; it sends no requests |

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
| `Enabled` | on in Development | Master switch. Off, `/openapi`, every reference UI, `/api-docs` and the SDK endpoints answer `404` and the navigation entry is gone |
| `Uis` | `swagger` | The reference UIs, a list or comma separated; an unknown name stops the API at start |
| `DefaultUi` | the first of `Uis` | The one `/api-docs` and the navigation entry open; it must be one of `Uis` |
| `Portal` | `false` | The [developer portal](developer-portal.md) at `/developer`, with SDK downloads when the API has `Coworkee.Developer` |

An app without this section keeps Swagger UI exactly as before. The CLI writes it: `coworkee new MyApp --api-docs swagger,scalar --api-docs-default scalar`, later `coworkee add apiDocs redoc` or `coworkee add apiDocsDefault redoc`; in Coworkee Studio they are the cards *API reference UIs* and *Default API reference*. Swagger UI and Redoc follow the colour mode of the system and have a switch of their own; Scalar brings its own. `?theme=dark` or `?theme=light` holds any of the three in that mode, whatever the system prefers (the developer portal frames them so, in the app's mode). The dark mode Swagger UI 5 brings itself stays off: the switch decides.

### Who may read them

| Setting `Developer.PortalAccess` | Who reads the UIs, the portal and the SDKs |
|---|---|
| `SignedIn` (default, shown as *Signed in*) | signed-in users with the permission `ApiDocs.View`; a visitor who is not signed in is sent through the sign-in and back, a user without the permission gets `403` |
| `Public` | everyone, also without signing in |

The setting is global (*Administration → Settings → System*, group *API documentation*) and exists only on hosts whose docs are on. Open the UIs on the web app's address: the web host forwards `/api-docs`, `/swagger`, `/scalar`, `/redoc` and `/openapi` to the API. Signed in, every request you try out runs as you: the UIs send the session's cookie and the `X-CSRF: 1` header, the web host adds the token. In public mode a visitor who is not signed in tries requests out with an [API key](../security/api-keys.md#in-the-api-docs) he enters; requests without a session go out without cookies, and a request that carries its own key acts as that key, never as anyone's session. Public mode shows nothing more than the anonymous OpenAPI document already does.

### The navigation group API

The navigation group **API** gathers the entries for developers: *Overview* (`/developer`, the developer portal), *Reference* (`/api-docs?reference`, loaded from the server, which redirects to its default reference UI), *SDKs* (`/developer#sdks`), *API keys* (`/profile/api-keys`, with `ApiKeys.Create`), *Webhooks* (`/admin/webhooks`, with `Webhooks.Manage`; formerly under *Administration → System*), *MCP* (`/profile/api-keys#mcp`, with `ApiKeys.Create` and `Ai.Chat`) and *Web components* (`/developer/web-components`, while the API serves widgets). Overview, Reference and SDKs show only while the API lets the visitor read the docs (`GET /api/v1/api-docs` answers; `404` while the docs are off, `401`/`403` while he may not); Overview and SDKs also need `Portal`. A bookmark or a hard load of `/api-docs` goes through the web host to the API, which redirects to the portal or the default reference UI; `/api-docs?reference` always leads to the default reference UI. Saved navigation layouts, `Hide` and placements of the former single entry keep working: `/api-docs` applies to *Overview*, `/swagger`, `/scalar` and `/redoc` to *Reference* (`CoworkeeNavItem.FormerHrefs`). A link to a section (`/developer#sdks`, `/profile/api-keys#mcp`) scrolls there once the page has loaded; other fragments leave the page where it is. The page key `developer` covers Overview, Reference and SDKs: `options.Pages.Disable("developer")` removes them. Overview, Reference and SDKs share one read of `GET /api/v1/api-docs` through the scoped `ApiDocsStore`, read again after the client settings reloaded and after the user's permissions changed (a role granted live shows the entries at once). *Web components* asks the scoped `WidgetsInfoStore` (namespace `Coworkee.Client.Blazor.Api`), which reads `GET /api/v1/widgets` once for the menu, the command palette, the assistant and the widget pages, and again after the client settings reloaded or a read failed:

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

Routes keep the version in the path. A prefix `/api/v{n}/…` in `MapCoworkeeApi` maps the group to version `n` ([Asp.Versioning](https://github.com/dotnet/aspnet-api-versioning) metadata); version 1 is declared by `AddCoworkee`, further versions by the module that brings them:

```csharp
public override void ConfigureServices(ModuleServiceContext context) => context.Services.AddCoworkeeApiVersion(2);

public void ConfigureApplication(WebApplication app)
{
    app.MapCoworkeeApi("/api/v1/products").MapGet("/", ...);
    app.MapCoworkeeApi("/api/v2/products").MapGet("/", ...);
}
```

Each version gets its own document, `/openapi/v2.json`, and an entry in the version picker of every reference UI. `/openapi/v1.json` also keeps every endpoint without a version (plain `MapGroup`, `MapGet`), so it does not change when versioning is in use; v2 lists only v2 endpoints. Paths stay literal, so neither document has a `{version}` parameter.

## Rate limiting

`AddCoworkee` and `UseCoworkee` limit requests after authentication: built-in rules for the named policies (`auth`, `ai`, `apiKeys`, `upload`, `tokens`, optional `global`), rules administrators add at runtime for a route, a policy or all routes, more for chosen roles and groups, a `429` with `Retry-After` and the `RateLimit` headers. An endpoint takes a policy with `.RequireCoworkeeRateLimit(CoworkeeRateLimitOptions.Upload)`. Everything else, the configuration keys and the admin page included: [Rate limiting](../security/rate-limiting.md).
