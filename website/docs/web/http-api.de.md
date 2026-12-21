# HTTP-APIs

Endpunkte sind Minimal-APIs, die einen Request an den Dispatcher geben. `MapCoworkeeApi` legt die Routengruppe an, damit Konventionen der Pakete (etwa [Response-Filter](response-filters.md)) jedes Modul erreichen.

```csharp
var products = app.MapCoworkeeApi("/api/v1/products").WithTags("Products").RequireAuthorization();
products.MapGet("/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetProductByIdQuery(id), ct).ToHttpResult());
products.MapPost("/", (AddEditProductRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new AddEditProductCommand(null, body), ct).ToHttpResult());
```

Dienste mit vielen Endpunkten können sich das Mapping sparen: [Anwendungsdienste](application-services.md) werden per Konvention bereitgestellt und bekommen einen generierten Blazor-Client.

## Routen am Request

Ein Request kann seine Route selbst nennen; `UseCoworkee` hängt jeden Request der Modul-Assemblies ein, der `[Get]`, `[Post]`, `[Put]`, `[Patch]`, `[Delete]` (oder `[Endpoint("METHODE", route)]`) trägt, ohne `MapGet` und ohne Endpunkt-Klasse:

```csharp
[Get("/api/v1/brands/{brandId:guid}/products")]
[RequiresPermission(CatalogPermissions.Products.View)]
public sealed record GetBrandProductsQuery(Guid BrandId) : IQuery<Result<IReadOnlyList<ProductDto>>>;

[Post("/api/v1/brands/{id:guid}/rename")]
public sealed record RenameBrandCommand(Guid Id, RenameBody Body) : ICommand<Result>;
```

| Request | Bindung |
|---|---|
| `POST`, `PUT`, `PATCH` ohne Routenwerte | der ganze Request ist der JSON-Body |
| alles andere | wie `[AsParameters]`: Eigenschaften mit dem Namen eines Routenwerts aus der Route, einfache aus der Query, komplexe aus dem Body |

Die Route ist absolut; `/api/v{n}` davor ordnet sie dieser [Version](#versionen) zu. Die Antwort folgt dem [Result](#aus-results-werden-antworten) (`Result<T>` → 200 mit dem Wert, `Result` → 204, jeder andere Typ → 200). Endpunkte verlangen einen angemeldeten Benutzer, außer mit `AllowAnonymous = true`; die Pipeline prüft `[RequiresPermission]` und validiert wie bei jedem Request. `Tag` setzt die OpenAPI-Gruppe, standardmäßig das erste Routensegment nach der Version (`brands` → *Brands*), der Typname des Requests ist der Endpunktname.

## Welcher Weg

| Weg | Wofür |
|---|---|
| `[Get]`/`[Post]`/... am Request | ein Anwendungsfall, ein Endpunkt: Request, Handler und Route in einem Ordner |
| `MapCoworkeeApi(...).MapGet(...)` | eine HTTP-Form, die der Request nicht hat (Uploads, Dateien, Streams, Body und Request unterscheiden sich) |
| [Anwendungsdienst](application-services.md) | mehrere Operationen einer Sache hinter einem Interface, mit generiertem .NET-Client |
| MVC-Controller | Code, der MVC braucht (Filter, Model Binding von Formularen); Controller der Modul-Assemblies findet und hängt `UseCoworkee` ein |

## Aus Results werden Antworten

| Result | Antwort |
|---|---|
| `Result.Success()` | `204 No Content` |
| `Result<T>` erfolgreich | `200 OK` mit dem Wert |
| `Error.Validation` | `400` Problem Details mit einem `errors`-Wörterbuch pro Feld |
| `Error.Unauthorized` / `Forbidden` / `NotFound` / `Conflict` | `401` / `403` / `404` / `409` Problem Details |
| `Error.Unexpected` | `500` Problem Details |

Jede Problem-Details-Antwort enthält die Meldung des Fehlers als `title` und seinen `code`, damit Clients auf `catalog.brand_name_taken` reagieren können, statt Text auszuwerten.

Eine Anfrage, die der Endpunkt nicht lesen kann, ein Abfragewert vom falschen Typ (`?ruleId=abc` für ein `Guid?`), ein Body, der kein JSON ist, beantwortet `400` Problem Details mit dem Grund als `title` und dem Code `request.invalid` (ein falscher Content-Type `415`), in jeder Umgebung: Coworkee setzt `RouteHandlerOptions.ThrowOnBadRequest`, damit die `BadHttpRequestException` von ASP.NET Core den Exception-Handler erreicht, der daraus in Development bisher eine `500` machte.

## Konventionen für alle API-Gruppen

Ein Paket oder die App kann jeder mit `MapCoworkeeApi` angelegten Gruppe etwas hinzufügen:

```csharp
services.Configure<CoworkeeApiOptions>(options => options.AddConvention(group => group.AddEndpointFilter<MyFilter>()));
```

## Die API absichern

Die API prüft die Bearer-Tokens des Coworkee-Auth-Servers:

```csharp title="MyApp.Api/MyAppApiModule.cs"
context.Services.AddCoworkeeApiAuthentication(context.Configuration, audience: "myapp_api");
```

Authority und Audience kommen aus `Coworkee:ApiAuth`; der [AppHost](../hosting/aspire.md) setzt sie. Browser halten diese Tokens nie: Das übernimmt der BFF, siehe [Anmeldung](../security/authentication.md). Eine Single-Page-App auf einem anderen Origin ruft die API mit ihrem eigenen Token auf; die API antwortet ihr nur von den exakten Origins in `Coworkee:Cors:Origins`, ohne Credentials, und ein Endpunkt, der sie braucht, schaltet sie mit `.RequireCors(CoworkeeCors.WithCredentials)` ein, siehe [Aufrufe von anderen Origins](../security/clients.md#aufrufe-von-anderen-origins-cors).

## OpenAPI

`UseCoworkee` liefert in der Umgebung Development das OpenAPI-Dokument (`/openapi/v1.json`) und die [API-Dokumentation](#api-dokumentation) aus, sonst nur mit `Coworkee:OpenApi:Enabled=true`. Tags und Namen kommen aus den Endpunktdefinitionen (`WithTags`, `WithName`).

Das Dokument bleibt anonym lesbar, auch wenn die Referenz-Oberflächen eine Anmeldung verlangen: SDK-Generatoren, der OpenAPI-Snapshot-Test in `Api.Tests` des Templates und der Entity-Import von CLI, Studio und MCP (`coworkee entity import --from openapi https://…/openapi/v1.json`) lesen es ohne Zugangsdaten. Es wird nur ausgeliefert, wo die Doku eingeschaltet ist (Development oder `Coworkee:OpenApi:Enabled=true`), ein Produktions-Host ohne Doku hat also keins. Es deklariert zwei Schemata, ein Bearer-Token und einen API-Schlüssel (`X-Api-Key`), sodass *Authorize* mit beidem funktioniert. Seine `servers` nennen nur einen Pfad (`/` oder die Path Base), nie den API-Host: Über den Web-Host gelesen, rufen die Referenzen die Adresse der Seite selbst auf. Ein Web-Host unter einer eigenen Path Base (`app.UsePathBase("/app")`) gibt sie als `X-Forwarded-Prefix` weiter, und das Dokument nennt diesen Pfad, so ruft *Try it out* von Swagger UI `/app/api/...` auf und nicht den Pfad der API. Generierte Clients nehmen ihre Basisadresse aus ihrer eigenen Konfiguration; braucht ein Generator oder ein Import eine absolute im Dokument, setzt ein eigener Dokument-Transformer sie:

```csharp
// nach AddCoworkee: eine absolute Basisadresse für Generatoren, die eine brauchen
builder.Services.Configure<OpenApiOptions>("v1", o => o.AddDocumentTransformer((document, _, _) =>
{
    document.Servers = [new() { Url = "https://api.example.com" }];
    return Task.CompletedTask;
}));
```

## API-Dokumentation

Bis zu drei Referenz-Oberflächen lesen dieselben Dokumente, jede mit allen API-Versionen:

| Oberfläche | Adresse | |
|---|---|---|
| [Swagger UI](https://swagger.io/tools/swagger-ui/) | `/swagger` | jeder Endpunkt mit seinen Schemas, direkt in der Seite ausprobiert |
| [Scalar](https://scalar.com/) | `/scalar` | Suche, Codebeispiele für viele Sprachen, ein eigener Request-Client |
| [Redoc](https://redocly.com/redoc) | `/redoc` | eine ruhige dreispaltige Ansicht zum Lesen; sie sendet keine Anfragen |

![Swagger UI im hellen Modus: GET /api/v1/system/info mit der Sitzung ausprobiert, sein curl mit dem Header X-CSRF und die Antwort](../assets/screenshots/api-swagger-light.webp){ .shot loading=lazy }

![Scalar mit den Operationen von Products, dem Beispiel-Request und der Beispielantwort](../assets/screenshots/api-scalar-light.webp){ .shot loading=lazy }

![Redoc in seinem dunklen Theme mit GET /api/v1/products/{id}](../assets/screenshots/api-redoc-dark.webp){ .shot loading=lazy }

Sie werden in der API eingestellt (`Coworkee:OpenApi`):

```json title="MyApp.Api/appsettings.json"
"Coworkee": {
  "OpenApi": { "Enabled": true, "Uis": "swagger,scalar,redoc", "DefaultUi": "scalar", "Portal": false }
}
```

| Schlüssel | Standard | |
|---|---|---|
| `Enabled` | in Development an | Hauptschalter. Aus, antworten `/openapi`, jede Referenz, `/api-docs` und die SDK-Endpunkte mit `404`, und der Navigationseintrag ist weg |
| `Uis` | `swagger` | Die Referenz-Oberflächen, als Liste oder durch Kommas getrennt; ein unbekannter Name hält die API beim Start an |
| `DefaultUi` | die erste aus `Uis` | Die Referenz, die `/api-docs` und der Navigationseintrag öffnen; muss in `Uis` stehen |
| `Portal` | `false` | Das [Entwicklerportal](developer-portal.md) unter `/developer`, mit SDK-Downloads, wenn die API `Coworkee.Developer` hat |

Eine App ohne diesen Abschnitt behält Swagger UI genau wie bisher. Die CLI schreibt ihn: `coworkee new MyApp --api-docs swagger,scalar --api-docs-default scalar`, später `coworkee add apiDocs redoc` oder `coworkee add apiDocsDefault redoc`; in Coworkee Studio sind es die Karten *API-Referenzen* und *Standard-API-Referenz*. Swagger UI und Redoc folgen dem Farbmodus des Systems und haben einen eigenen Schalter; Scalar bringt seinen eigenen mit. `?theme=dark` oder `?theme=light` hält jede der drei in diesem Modus, gleich, was das System bevorzugt (so bettet das Entwicklerportal sie ein, im Modus der App). Der Dunkelmodus, den Swagger UI 5 selbst mitbringt, bleibt aus: Es entscheidet der Schalter.

### Wer sie lesen darf

| Einstellung `Developer.PortalAccess` | Wer die Referenzen, das Portal und die SDKs liest |
|---|---|
| `SignedIn` (Standard, angezeigt als *Angemeldet*) | angemeldete Benutzer mit der Berechtigung `ApiDocs.View`; ein nicht angemeldeter Besucher geht durch die Anmeldung und zurück, ein Benutzer ohne die Berechtigung bekommt `403` |
| `Public` | alle, auch ohne Anmeldung |

Die Einstellung ist global (*Administration → Einstellungen → System*, Gruppe *API-Dokumentation*) und gibt es nur auf Hosts mit eingeschalteter Doku. Öffne die Oberflächen unter der Adresse der Web-App: Der Web-Host leitet `/api-docs`, `/swagger`, `/scalar`, `/redoc` und `/openapi` an die API weiter. Angemeldet läuft jede ausprobierte Anfrage in deinem Namen: Die Oberflächen senden das Cookie der Sitzung und den Header `X-CSRF: 1`, der Web-Host ergänzt das Token. Im öffentlichen Modus probiert ein nicht angemeldeter Besucher Anfragen mit einem [API-Schlüssel](../security/api-keys.md#in-der-api-doku) aus, den er eingibt; Anfragen ohne Sitzung gehen ohne Cookies hinaus, und eine Anfrage mit eigenem Schlüssel handelt als dieser Schlüssel, nie mit der Sitzung von jemandem. Der öffentliche Modus zeigt nicht mehr, als das anonyme OpenAPI-Dokument ohnehin zeigt.

### Die Navigationsgruppe API

Die Navigationsgruppe **API** sammelt die Einträge für Entwickler: *Übersicht* (`/developer`, das Entwicklerportal), *Referenz* (`/api-docs?reference`, vom Server geladen, der zu seiner Standardreferenz weiterleitet), *SDKs* (`/developer#sdks`), *API-Schlüssel* (`/profile/api-keys`, mit `ApiKeys.Create`), *Webhooks* (`/admin/webhooks`, mit `Webhooks.Manage`; früher unter *Administration → System*), *MCP* (`/profile/api-keys#mcp`, mit `ApiKeys.Create` und `Ai.Chat`) und *Web-Komponenten* (`/developer/web-components`, solange die API Widgets ausliefert). Übersicht, Referenz und SDKs erscheinen nur, solange die API den Besucher die Doku lesen lässt (`GET /api/v1/api-docs` antwortet; `404`, solange die Doku aus ist, `401`/`403`, solange er nicht darf); Übersicht und SDKs brauchen außerdem `Portal`. Ein Lesezeichen oder ein harter Aufruf von `/api-docs` geht über den Web-Host an die API, die zum Portal oder zur Standardreferenz weiterleitet; `/api-docs?reference` führt immer zur Standardreferenz. Gespeicherte Navigations-Layouts, `Hide` und Platzierungen des früheren einzelnen Eintrags funktionieren weiter: `/api-docs` gilt für *Übersicht*, `/swagger`, `/scalar` und `/redoc` für *Referenz* (`CoworkeeNavItem.FormerHrefs`). Ein Link auf einen Abschnitt (`/developer#sdks`, `/profile/api-keys#mcp`) scrollt dorthin, sobald die Seite geladen ist; andere Fragmente lassen die Seite, wo sie ist. Der Seitenschlüssel `developer` gilt für Übersicht, Referenz und SDKs: `options.Pages.Disable("developer")` entfernt sie. Übersicht, Referenz und SDKs teilen sich ein Lesen von `GET /api/v1/api-docs` über den scoped `ApiDocsStore`, erneut gelesen, nachdem die Client-Einstellungen neu geladen wurden und nachdem sich die Berechtigungen des Benutzers geändert haben (eine live vergebene Rolle zeigt die Einträge sofort). *Web-Komponenten* fragt den scoped `WidgetsInfoStore` (Namespace `Coworkee.Client.Blazor.Api`), der `GET /api/v1/widgets` einmal für Menü, Befehlspalette, Assistent und Widget-Seiten liest und erneut, nachdem die Client-Einstellungen neu geladen wurden oder ein Lesen fehlschlug:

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

## Versionen

Routen tragen die Version im Pfad. Ein Präfix `/api/v{n}/…` in `MapCoworkeeApi` ordnet die Gruppe der Version `n` zu ([Asp.Versioning](https://github.com/dotnet/aspnet-api-versioning)-Metadaten); Version 1 deklariert `AddCoworkee`, weitere Versionen das Modul, das sie mitbringt:

```csharp
public override void ConfigureServices(ModuleServiceContext context) => context.Services.AddCoworkeeApiVersion(2);

public void ConfigureApplication(WebApplication app)
{
    app.MapCoworkeeApi("/api/v1/products").MapGet("/", ...);
    app.MapCoworkeeApi("/api/v2/products").MapGet("/", ...);
}
```

Jede Version bekommt ein eigenes Dokument, `/openapi/v2.json`, und einen Eintrag in der Versionsauswahl jeder Referenz-Oberfläche. `/openapi/v1.json` enthält weiterhin alle Endpunkte ohne Version (einfaches `MapGroup`, `MapGet`) und ändert sich durch die Versionierung nicht; v2 listet nur v2-Endpunkte. Die Pfade bleiben wörtlich, kein Dokument hat einen Parameter `{version}`.

## Rate Limiting

`AddCoworkee` und `UseCoworkee` begrenzen Anfragen nach der Authentifizierung: eingebaute Regeln für die benannten Policies (`auth`, `ai`, `apiKeys`, `upload`, `tokens`, optional `global`), Regeln, die Administratoren zur Laufzeit für eine Route, eine Policy oder alle Routen anlegen, mehr für ausgewählte Rollen und Gruppen, ein `429` mit `Retry-After` und den `RateLimit`-Headern. Ein Endpunkt bekommt eine Policy mit `.RequireCoworkeeRateLimit(CoworkeeRateLimitOptions.Upload)`. Alles Weitere, auch die Konfigurationsschlüssel und die Admin-Seite: [Rate Limiting](../security/rate-limiting.md).
