# Aufbau der Solution

Im Template ist jeder Dienst ein kleiner Host, der Module zusammensetzt. Der fachliche Code selbst liegt in Modulprojekten.

```mermaid
flowchart LR
    Browser -->|Cookie| Web[MyApp.Web<br/>BFF + Blazor WASM]
    Web -->|Bearer-Token| Api[MyApp.Api]
    Web -->|OpenID Connect| Auth[MyApp.Auth]
    Auth -->|externer Login| Keycloak
    Api --> Db[(Postgres)]
    Auth --> Db
    Migrations[MyApp.Migrations] --> Db
```

| Projekt | Aufgabe |
|---|---|
| `MyApp.AppHost` | Aspire-AppHost, siehe [Aspire-AppHost](../hosting/aspire.md) |
| `MyApp.Migrations` | Spielt die EF-Core-Migrationen ein, legt Benutzer, Rollen und Beispieldaten an und beendet sich |
| `MyApp.Auth` | OpenID-Connect-Server mit den Anmeldeseiten (`Coworkee.AuthServer`) |
| `MyApp.Api` | Die HTTP-API: Modul-Endpunkte, OData, SignalR-Hub, Hangfire-Dashboard |
| `MyApp.Web` | Liefert den WebAssembly-Client aus und ist Backend for Frontend (`Coworkee.Bff`) |
| `MyApp.Web.Client` | Blazor WebAssembly: Seiten, Dialoge, Navigation |
| `MyApp.Contracts` | DTOs, Requests und Berechtigungsnamen, die Server und Client gemeinsam nutzen |
| `MyApp.Catalog`, `MyApp.Documents` | Feature-Module: Domäne, Persistenz, Features, Endpunkte |
| `MyApp.Application` | Interfaces, die mehrere Module nutzen, etwa die Dashboard-Zähler |
| `MyApp.Infrastructure` | `MyAppDbContext`, Migrationen, die Design-Time-Factory für `dotnet ef` und das Modul, das die Datenbank zusammenführt (`MyAppDatabaseModule`) |
| `MyApp.ServiceDefaults` | OpenTelemetry, Health Checks, Service Discovery und Resilienz für jeden Dienst |
| `MyApp.AirWorks`, `MyApp.ElsaStudio` | Nur mit `--airworks` (der [AirWorks-Client](../web/airworks.md)) oder `--elsa-studio` (der [Workflow-Designer](../modules/workflows-elsa.md#elsa-studio)) |
| `tests/` | `MyApp.Api.Tests` gegen eine echte Datenbank, `MyApp.Migrations.Tests`, `MyApp.Web.Client.Tests` (bUnit) und `MyApp.AppHost.Tests`, siehe [Tests](../testing.md) |

Im Wurzelordner: `README.md`, `LOGIN.md` (die Entwicklungsbenutzer), `quickrun.yml` und `AGENTS.md` mit den Regeln für Coding-Agenten (`CLAUDE.md` bindet sie ein), siehe [Mit KI bauen](../features/building-with-ai.md).

## In einem Feature-Modul

```text
MyApp.Catalog/
  CatalogModule.cs
  Domain/                Brand.cs, Product.cs
  Persistence/           CatalogModelContributor.cs
  Permissions/           CatalogPermissionDefinitions.cs
  Features/
    Brands/
      Commands/AddEdit/  AddEditBrandCommand.cs, ...Handler.cs, ...Validator.cs
      Commands/Delete/
      Queries/GetById/
      BrandErrors.cs, BrandMapping.cs
  Endpoints/             BrandEndpoints.cs
```

Jede Datei enthält einen Typ, und der Ordner heißt wie der Anwendungsfall. Für Listen schreibst du keine Query: Die Tabellen lesen aus dem OData-Set der Entity.

## Wie die Hosts starten

Jeder Server-Host besteht aus denselben wenigen Zeilen. Was er enthält, bestimmt sein Root-Modul.

```csharp title="MyApp.Api/Program.cs"
var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.Configuration.AddCoworkeeDatabaseConfiguration(MyAppInfrastructureModule.ConnectionStringName); // in der App geänderte Werte
builder.AddCoworkee<MyAppApiModule>();

var app = builder.Build();
app.MapDefaultEndpoints();
app.UseCoworkee();
app.Run();
```

```csharp title="MyApp.Auth/Program.cs"
[DependsOn(typeof(MyAppInfrastructureModule), typeof(CoworkeeAuthServerModule))]
internal sealed class MyAppAuthModule : CoworkeeModule;
```
