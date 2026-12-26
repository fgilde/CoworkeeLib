# HTTP-APIs

Endpunkte sind Minimal-APIs, die einen Request an den Dispatcher geben. `MapCoworkeeApi` legt die Routengruppe an, damit Konventionen der Pakete (etwa [Response-Filter](response-filters.md)) in jedem Modul gelten.

```csharp
var products = app.MapCoworkeeApi("/api/v1/products").WithTags("Products").RequireAuthorization();
products.MapGet("/{id:guid}", (Guid id, IDispatcher d, CancellationToken ct) => d.SendAsync(new GetProductByIdQuery(id), ct).ToHttpResult());
products.MapPost("/", (AddEditProductRequest body, IDispatcher d, CancellationToken ct) => d.SendAsync(new AddEditProductCommand(null, body), ct).ToHttpResult());
```

Dienste mit vielen Endpunkten brauchen dieses Mapping nicht: [Anwendungsdienste](application-services.md) werden per Konvention bereitgestellt und bekommen einen generierten Blazor-Client.

## Routen am Request

Ein Request kann seine Route auch selbst nennen. `UseCoworkee` hängt jeden Request der Modul-Assemblies ein, der `[Get]`, `[Post]`, `[Put]`, `[Patch]`, `[Delete]` (oder `[Endpoint("METHODE", route)]`) hat. Du brauchst weder `MapGet` noch eine Endpunkt-Klasse:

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

Die Route ist absolut; `/api/v{n}` am Anfang ordnet sie dieser [Version](#versionen) zu. Die Antwort richtet sich nach dem [Result](#aus-results-werden-antworten) (`Result<T>` → 200 mit dem Wert, `Result` → 204, jeder andere Typ → 200).

Endpunkte verlangen einen angemeldeten Benutzer, außer du setzt `AllowAnonymous = true`. Die Pipeline prüft `[RequiresPermission]` und validiert wie bei jedem Request. `Tag` setzt die OpenAPI-Gruppe; standardmäßig ist es das erste Routensegment nach der Version (`brands` → *Brands*). Der Typname des Requests ist der Name des Endpunkts.

## Welchen Weg du wählst

| Weg | Wofür |
|---|---|
| `[Get]`/`[Post]`/... am Request | ein Anwendungsfall, ein Endpunkt: Request, Handler und Route in einem Ordner |
| `MapCoworkeeApi(...).MapGet(...)` | eine HTTP-Form, die der Request nicht hat (Uploads, Dateien, Streams, oder wenn sich Body und Request unterscheiden) |
| [Anwendungsdienst](application-services.md) | mehrere Operationen zu einem Thema hinter einem Interface, mit generiertem .NET-Client |
| MVC-Controller | Code, der MVC braucht (Filter, Model Binding von Formularen); `UseCoworkee` findet die Controller der Modul-Assemblies und hängt sie ein |

## Aus Results werden Antworten

| Result | Antwort |
|---|---|
| `Result.Success()` | `204 No Content` |
| `Result<T>` erfolgreich | `200 OK` mit dem Wert |
| `Error.Validation` | `400` Problem Details mit einem `errors`-Wörterbuch pro Feld |
| `Error.Unauthorized` / `Forbidden` / `NotFound` / `Conflict` | `401` / `403` / `404` / `409` Problem Details |
| `Error.Unexpected` | `500` Problem Details |

Jede Problem-Details-Antwort enthält die Meldung des Fehlers als `title` und seinen `code`, damit Clients auf `catalog.brand_name_taken` reagieren können, statt Text auszuwerten.

Kann der Endpunkt eine Anfrage nicht lesen, kommt `400` mit Problem Details zurück, mit dem Grund als `title` und dem Code `request.invalid`. Das passiert bei einem Abfragewert vom falschen Typ (`?ruleId=abc` für ein `Guid?`) oder einem Body, der kein JSON ist; ein falscher Content-Type bekommt `415`. Das gilt in jeder Umgebung, weil Coworkee `RouteHandlerOptions.ThrowOnBadRequest` setzt. Die `BadHttpRequestException` von ASP.NET Core erreicht dann den Exception-Handler, der daraus in Development früher eine `500` machte.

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

Authority und Audience kommen aus `Coworkee:ApiAuth`; der [AppHost](../hosting/aspire.md) setzt sie. Der Browser bekommt diese Tokens nie. Sie liegen beim BFF, siehe [Anmeldung](../security/authentication.md).

Eine Single-Page-App auf einem anderen Origin ruft die API mit ihrem eigenen Token auf. Die API antwortet nur den exakten Origins in `Coworkee:Cors:Origins`, und zwar ohne Credentials. Ein Endpunkt, der Credentials braucht, schaltet sie mit `.RequireCors(CoworkeeCors.WithCredentials)` ein, siehe [Aufrufe von anderen Origins](../security/clients.md#aufrufe-von-anderen-origins-cors).

## OpenAPI

In Development liefert `UseCoworkee` das OpenAPI-Dokument (`/openapi/v1.json`) und die [API-Dokumentation](#api-dokumentation) aus, in anderen Umgebungen nur mit `Coworkee:OpenApi:Enabled=true`. Tags und Namen kommen aus den Endpunktdefinitionen (`WithTags`, `WithName`).

Das Dokument lässt sich anonym lesen, auch wenn die Referenz-Oberflächen eine Anmeldung verlangen. SDK-Generatoren, der OpenAPI-Snapshot-Test in `Api.Tests` des Templates und der Entity-Import von CLI, Studio und MCP (`coworkee entity import --from openapi https://…/openapi/v1.json`) lesen es ohne Zugangsdaten. Es wird nur ausgeliefert, wo die Doku eingeschaltet ist (Development oder `Coworkee:OpenApi:Enabled=true`), ein Produktions-Host ohne Doku hat also keins.

Das Dokument deklariert zwei Schemata, ein Bearer-Token und einen API-Schlüssel (`X-Api-Key`), sodass *Authorize* mit beidem funktioniert.

Seine `servers` enthalten nur einen Pfad (`/` oder die Path Base), nie den API-Host. Über den Web-Host gelesen, rufen die Referenzen deshalb die Adresse der Seite selbst auf. Ein Web-Host unter einer eigenen Path Base (`app.UsePathBase("/app")`) gibt diesen Pfad als `X-Forwarded-Prefix` weiter, und das Dokument verwendet ihn: *Try it out* von Swagger UI ruft `/app/api/...` auf und nicht den Pfad der API.

Generierte Clients nehmen ihre Basisadresse aus ihrer eigenen Konfiguration. Braucht ein Generator oder ein Import eine absolute Adresse im Dokument, setzt du sie in einem eigenen Dokument-Transformer:

```csharp
// nach AddCoworkee: eine absolute Basisadresse für Generatoren, die eine brauchen
builder.Services.Configure<OpenApiOptions>("v1", o => o.AddDocumentTransformer((document, _, _) =>
{
    document.Servers = [new() { Url = "https://api.example.com" }];
    return Task.CompletedTask;
}));
```

## API-Dokumentation

Du kannst bis zu drei Referenz-Oberflächen einschalten. Sie lesen dieselben Dokumente, und jede zeigt alle API-Versionen:

| Oberfläche | Adresse | |
|---|---|---|
| [Swagger UI](https://swagger.io/tools/swagger-ui/) | `/swagger` | jeder Endpunkt mit seinen Schemas, direkt in der Seite zum Ausprobieren |
| [Scalar](https://scalar.com/) | `/scalar` | Suche, Codebeispiele für viele Sprachen, ein eigener Request-Client |
| [Redoc](https://redocly.com/redoc) | `/redoc` | eine dreispaltige Ansicht zum Lesen; sie sendet keine Anfragen |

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
| `Enabled` | in Development an | Hauptschalter. Ist er aus, antworten `/openapi`, jede Referenz, `/api-docs` und die SDK-Endpunkte mit `404`, und der Navigationseintrag ist weg |
| `Uis` | `swagger` | Die Referenz-Oberflächen, als Liste oder durch Kommas getrennt; ein unbekannter Name verhindert den Start der API |
| `DefaultUi` | die erste aus `Uis` | Die Referenz, die `/api-docs` und der Navigationseintrag öffnen; muss in `Uis` stehen |
| `Portal` | `false` | Das [Entwicklerportal](developer-portal.md) unter `/developer`, mit SDK-Downloads, wenn die API `Coworkee.Developer` hat |

Eine App ohne diesen Abschnitt behält Swagger UI genau wie bisher. Die CLI schreibt den Abschnitt: `coworkee new MyApp --api-docs swagger,scalar --api-docs-default scalar`, später `coworkee add apiDocs redoc` oder `coworkee add apiDocsDefault redoc`. In Coworkee Studio nimmst du die Karten *API-Referenzen* und *Standard-API-Referenz*.

Swagger UI und Redoc folgen dem Farbmodus des Systems und haben einen eigenen Schalter; auch Scalar hat einen eigenen. `?theme=dark` oder `?theme=light` hält jede der drei in diesem Modus, egal was das System bevorzugt. So bettet das Entwicklerportal sie ein, im Modus der App. Der Dunkelmodus, den Swagger UI 5 selbst mitbringt, bleibt aus, weil der Schalter entscheidet.

### Wer sie lesen darf

| Einstellung `Developer.PortalAccess` | Wer die Referenzen, das Portal und die SDKs liest |
|---|---|
| `SignedIn` (Standard, angezeigt als *Angemeldet*) | angemeldete Benutzer mit der Berechtigung `ApiDocs.View`; nicht angemeldete Besucher werden zur Anmeldung und wieder zurück geleitet, ein Benutzer ohne die Berechtigung bekommt `403` |
| `Public` | alle, auch ohne Anmeldung |

Die Einstellung ist global (*Administration → Einstellungen → System*, Gruppe *API-Dokumentation*). Es gibt sie nur auf Hosts mit eingeschalteter Doku.

Öffne die Oberflächen unter der Adresse der Web-App: Der Web-Host leitet `/api-docs`, `/swagger`, `/scalar`, `/redoc` und `/openapi` an die API weiter. Bist du angemeldet, läuft jede ausprobierte Anfrage in deinem Namen. Die Oberflächen senden das Cookie der Sitzung und den Header `X-CSRF: 1`, und der Web-Host ergänzt das Token.

Im öffentlichen Modus können nicht angemeldete Besucher Anfragen mit einem [API-Schlüssel](../security/api-keys.md#in-der-api-doku) ausprobieren, den sie eingeben. Anfragen ohne Sitzung werden ohne Cookies gesendet, und eine Anfrage mit eigenem Schlüssel läuft als dieser Schlüssel, nie mit der Sitzung von jemandem. Der öffentliche Modus zeigt nicht mehr, als das anonyme OpenAPI-Dokument ohnehin zeigt.

### Die Navigationsgruppe API

Die Navigationsgruppe **API** sammelt die Einträge für Entwickler:

| Eintrag | Adresse | Sichtbar |
|---|---|---|
| *Übersicht* | `/developer`, das Entwicklerportal | solange der Besucher die Doku lesen darf, und mit `Portal` |
| *Referenz* | `/api-docs?reference`, vom Server geladen, der zu seiner Standardreferenz weiterleitet | solange der Besucher die Doku lesen darf |
| *SDKs* | `/developer#sdks` | solange der Besucher die Doku lesen darf, und mit `Portal` |
| *API-Schlüssel* | `/profile/api-keys` | mit `ApiKeys.Create` |
| *Webhooks* | `/cw/admin/webhooks` (früher unter *Administration → System*) | mit `Webhooks.Manage` |
| *MCP* | `/profile/api-keys#mcp` | mit `ApiKeys.Create` und `Ai.Chat` |
| *Web-Komponenten* | `/developer/web-components` | solange die API Widgets ausliefert |

Ob der Besucher die Doku lesen darf, entscheidet `GET /api/v1/api-docs`: Es antwortet mit `404`, solange die Doku aus ist, und mit `401`/`403`, solange der Besucher keinen Zugriff hat.

**Weiterleitungen.** Ein Lesezeichen oder ein direkter Aufruf von `/api-docs` geht über den Web-Host an die API, die zum Portal oder zur Standardreferenz weiterleitet. `/api-docs?reference` führt immer zur Standardreferenz. Ein Link auf einen Abschnitt (`/developer#sdks`, `/profile/api-keys#mcp`) scrollt dorthin, sobald die Seite geladen ist; andere Fragmente lassen die Seite, wo sie ist.

**Gespeicherte Layouts.** Gespeicherte Navigations-Layouts, `Hide` und Platzierungen des früheren einzelnen Eintrags funktionieren weiter: `/api-docs` gilt für *Übersicht*, `/swagger`, `/scalar` und `/redoc` gelten für *Referenz* (`CoworkeeNavItem.FormerHrefs`). Der Seitenschlüssel `developer` gilt für Übersicht, Referenz und SDKs: `options.Pages.Disable("developer")` entfernt sie.

**Wie die Einträge geladen werden.** Übersicht, Referenz und SDKs lesen `GET /api/v1/api-docs` nur einmal gemeinsam, über den scoped `ApiDocsStore`. Er liest neu, nachdem die Client-Einstellungen neu geladen wurden oder sich die Berechtigungen des Benutzers geändert haben. Eine live vergebene Rolle zeigt die Einträge also sofort. *Web-Komponenten* nutzt den scoped `WidgetsInfoStore` (Namespace `Coworkee.Client.Blazor.Api`). Er liest `GET /api/v1/widgets` einmal für Menü, Befehlspalette, Assistent und Widget-Seiten, und noch einmal, nachdem die Client-Einstellungen neu geladen wurden oder ein Lesen fehlschlug:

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

Die Version ist Teil des Pfads. Ein Präfix `/api/v{n}/…` in `MapCoworkeeApi` ordnet die Gruppe der Version `n` zu ([Asp.Versioning](https://github.com/dotnet/aspnet-api-versioning)-Metadaten). Version 1 deklariert `AddCoworkee`, weitere Versionen deklariert das Modul, das sie hinzufügt:

```csharp
public override void ConfigureServices(ModuleServiceContext context) => context.Services.AddCoworkeeApiVersion(2);

public void ConfigureApplication(WebApplication app)
{
    app.MapCoworkeeApi("/api/v1/products").MapGet("/", ...);
    app.MapCoworkeeApi("/api/v2/products").MapGet("/", ...);
}
```

Jede Version bekommt ein eigenes Dokument, etwa `/openapi/v2.json`, und einen Eintrag in der Versionsauswahl jeder Referenz-Oberfläche. `/openapi/v1.json` enthält weiterhin alle Endpunkte ohne Version (einfaches `MapGroup`, `MapGet`) und ändert sich nicht, wenn du anfängst, Versionen zu nutzen; v2 führt nur v2-Endpunkte auf. In den Dokumenten stehen die tatsächlichen Pfade, ohne einen Parameter `{version}`.

## Rate Limiting

`AddCoworkee` und `UseCoworkee` begrenzen Anfragen nach der Authentifizierung:

- Es gibt eingebaute Regeln für die benannten Richtlinien (`auth`, `ai`, `apiKeys`, `upload`, `tokens`, optional `global`).
- Administratoren können zur Laufzeit Regeln für eine Route, eine Richtlinie oder alle Routen anlegen und ausgewählten Rollen und Gruppen mehr erlauben.
- Eine Anfrage über dem Limit bekommt ein `429` mit `Retry-After` und den `RateLimit`-Headern.

Ein Endpunkt verwendet eine Richtlinie mit `.RequireCoworkeeRateLimit(CoworkeeRateLimitOptions.Upload)`. Alles Weitere, auch die Konfigurationsschlüssel und die Admin-Seite, steht unter [Rate Limiting](../security/rate-limiting.md).
