# SDKs

Andere Systeme rufen eine Coworkee-App über ihre HTTP-API auf, die sich selbst mit OpenAPI beschreibt. Aus dieser Beschreibung kann die App selbst SDKs erzeugen. Du kannst auch einen typisierten .NET-Client auf Basis von `Coworkee.Client` schreiben oder einen TypeScript-Client generieren. Das Template enthält weder einen Client noch eine Kopie der Beschreibung; leg sie an, wenn ein anderes System sie braucht.

## SDK-Downloads mit Kiota

Mit dem [Entwicklerportal](developer-portal.md) (`coworkee add developerPortal`, Modul `Coworkee.Developer`) erzeugt die App SDKs für TypeScript, C#, Python und Go aus ihrem eigenen OpenAPI-Dokument. Sie nutzt dafür [Kiota](https://learn.microsoft.com/openapi/kiota/) im eigenen Prozess und braucht weder Java noch Node.js.

Das Portal zeigt eine Karte pro Sprache; `GET /api/v1/developer/sdks/{language}?version=n` liefert das Zip direkt. Jedes Zip enthält den generierten Client, eine Projektdatei (`package.json`, eine `.csproj` auf `Microsoft.Kiota.Bundle`, `requirements.txt`, `go.mod`) und eine README mit den Installationsbefehlen und einem ersten Aufruf, der die Adresse der App und einen API-Schlüssel verwendet:

![Ein heruntergeladenes TypeScript-SDK: die Dateien des Zips neben seiner README mit Installation, Authentifizierung und erstem Aufruf](../assets/screenshots/sdk-readme-light.webp){ .shot loading=lazy }

Wie Erzeugung, Cache, Grenzen und Zugriff funktionieren, steht auf der Seite [Entwicklerportal](developer-portal.md#sdk-downloads). Lade das SDK nach einer Änderung der API neu herunter. Liegt der Client in deinem Repository und prüft ihn die CI gegen die API, behalte die Beschreibung wie unten gezeigt im Repository.

## Die API-Beschreibung

Die API liefert ihre OpenAPI-Beschreibung unter `/openapi/v1.json` (in Development oder mit `Coworkee:OpenApi:Enabled`). Die API-Tests des Templates lesen sie (`OpenApi_documents_system_info` in `tests/MyApp.Api.Tests/ApiTests.cs`). Sobald andere Systeme von der API abhängen, legst du eine Kopie ins Repository, etwa `sdk/openapi.json`, und dazu einen Test, der fehlschlägt, wenn sich die API ändert, die Kopie aber nicht:

```csharp
[Fact]
public async Task OpenApi_matches_the_snapshot()
{
    var live = Pretty(await api.Factory.CreateClient().GetStringAsync("/openapi/v1.json"));
    if (Environment.GetEnvironmentVariable("UPDATE_OPENAPI") == "1")
    {
        await File.WriteAllTextAsync("../../../../../sdk/openapi.json", live);
    }

    (await File.ReadAllTextAsync("../../../../../sdk/openapi.json")).ShouldBe(live, "run with UPDATE_OPENAPI=1 and regenerate the SDKs");
}
```

`Pretty` formatiert das JSON jedes Mal gleich (etwa `JsonNode.Parse(json)!.ToJsonString(new() { WriteIndented = true })`). Der Diff der Kopie zeigt dann jede Änderung des Vertrags.

## .NET mit `Coworkee.Client`

`CoworkeeApiClient` übernimmt die Grundlagen: JSON-Aufrufe, OData-Abfragen und Problem Details als `CoworkeeApiException` mit Status, Code und Validierungsmeldungen. Seine `Json`-Optionen sind eine Kopie von `CoworkeeJson.Web` (aus `Coworkee.Contracts`, das das Paket referenziert). Sie schreiben Enums mit Namen, wie die API, und lesen Namen oder Zahlen. Du ergänzt die typisierten Methoden für deine Endpunkte:

```csharp
public sealed class MyAppClient(HttpClient http) : CoworkeeApiClient(http)
{
    public Task<BrandDto> GetBrandAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<BrandDto>($"api/v1/brands/{id}", cancellationToken);

    public Task<BrandDto> SaveBrandAsync(Guid? id, AddEditBrandRequest brand, CancellationToken cancellationToken = default) =>
        id is null ? SendAsync<BrandDto>(HttpMethod.Post, "api/v1/brands", brand, cancellationToken)
            : SendAsync<BrandDto>(HttpMethod.Put, $"api/v1/brands/{id}", brand, cancellationToken);

    public Task<ODataResult<ProductDto>> GetProductsAsync(string? filter = null, CancellationToken cancellationToken = default) =>
        QueryAsync<ProductDto>("Products", filter, "Name", expand: "Brand", cancellationToken: cancellationToken);
}
```

```csharp
var http = new HttpClient(new BearerTokenHandler(ct => tokens.GetAsync(ct))) { BaseAddress = new Uri("https://myapp.example/") };
var client = new MyAppClient(http);
try
{
    await client.SaveBrandAsync(null, new AddEditBrandRequest());
}
catch (CoworkeeApiException e) when (e.Status == HttpStatusCode.BadRequest)
{
    Console.WriteLine(string.Join(", ", e.Errors["Brand.Name"]));
}
```

Der Client hängt nur von den Contracts der App und `Coworkee.Client` ab, nicht von Blazor oder den Server-Paketen.

## TypeScript

Für deine eigenen Endpunkte generierst du mit `openapi-typescript` Typen aus der Beschreibung und machst die Aufrufe mit `openapi-fetch`. Dann prüft der Compiler Pfade, Parameter und Bodies. Leg dafür einen eigenen Ordner an, etwa `sdk/typescript`:

```bash
npm install openapi-fetch && npm install -D openapi-typescript typescript
npx openapi-typescript ../openapi.json -o src/schema.ts
```

```ts
import createClient from 'openapi-fetch';
import type { paths } from './schema';

const api = createClient<paths>({ baseUrl: 'https://myapp.example', headers: { Authorization: `Bearer ${apiKey}` } });
const { data: brand } = await api.GET('/api/v1/brands/{id}', { params: { path: { id } } });
```

## `@coworkee/client`

Die Bibliothek hat einen TypeScript-Client für ihre eigene API. Er enthält:

- Typen, die aus der OpenAPI-Beschreibung der Bibliotheks-Endpunkte erzeugt sind, und ein typisiertes `createCoworkeeClient()`
- `apiRequest` für jeden anderen Endpunkt und `ApiError` mit den Problem Details
- Helfer für die BFF-Sitzung, das Theme, die Texte und OData

In einer Seite, die der BFF der App ausliefert, nutzt er das Sitzungs-Cookie und den CSRF-Header. Anderswo gibst du ihm ein Token (einen [API-Schlüssel](../security/api-keys.md)):

```ts
import { createCoworkeeClient, unwrap, odataPage } from '@coworkee/client';

const api = createCoworkeeClient({ baseUrl: 'https://myapp.example', token: () => apiKey });
const folder = unwrap(await api.GET('/api/v1/files/folders/content', { params: { query: {} } }));
const products = await odataPage('Products', { top: 20, orderBy: 'Name', count: true }, { baseUrl: 'https://myapp.example', token: () => apiKey });
```

`createRealtime()` folgt Topics des Realtime-Hubs (SignalR über den BFF), z. B. `createRealtime().subscribe(realtimeTopics.type('Order'), handler)`, das die Funktion zum Abmelden zurückgibt. `postNdjson()` liest gestreamte Antworten wie die des Assistenten.

Installiere es mit `npm install @coworkee/client`. Jedes Release veröffentlicht es in der Version des Releases (`a.b.c.d` wird zu `a.b.(c*1000+d)`, siehe [AirWorks-Client](airworks.md#die-pakete)). Der [AirWorks-Client](airworks.md) baut darauf auf. Die Quellen liegen in `typescript/client`: `npm run openapi -- <Adresse von /openapi/v1.json>` aktualisiert die Beschreibung aus einer laufenden App, und `npm run generate` erzeugt die Typen neu.
