# Module

Ein Modul ist eine Klasse, die Dienste registriert und in Web-Hosts Endpunkte einhängt. Mit `[DependsOn]` gibt ein Modul an, welche anderen Module es braucht. Coworkee lädt den ganzen Graphen einmal, in der Reihenfolge der Abhängigkeiten.

```csharp
[DependsOn(typeof(CoworkeeODataModule), typeof(CoworkeeStorageModule))]
public sealed class MyAppDocumentsModule : CoworkeeModule, IWebModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddMessagingFromAssembly(typeof(MyAppDocumentsModule).Assembly);
        context.Services.AddODataEntity<Document>("Documents", DocumentPermissions.Documents.View, d => d.BlobKey);
    }

    public void ConfigureApplication(WebApplication app) => app.MapDocumentEndpoints();
}
```

| Member | Wann es läuft |
|---|---|
| `ConfigureServices(ModuleServiceContext)` | Während der Host seine Service-Collection aufbaut. `context.Configuration` ist die Host-Konfiguration. |
| `IWebModule.ConfigureApplication(WebApplication)` | Nachdem die App gebaut ist, in Modulreihenfolge. Endpunkte einhängen, Middleware ergänzen. |

## Ein Root pro Host

Ein Host nennt genau ein Root-Modul. Der Rest ergibt sich aus den Abhängigkeiten:

```csharp
builder.AddCoworkee<MyAppApiModule>();   // registriert jedes Modul im Graphen
var app = builder.Build();
app.UseCoworkee();                       // Exception-Handler, CORS, Request-Sprachen, jedes IWebModule, dann Authentifizierung, Autorisierung, Ratenlimits
```

Hosts ohne HTTP, etwa der Migrationsdienst, rufen stattdessen `services.AddCoworkeeModules<TRoot>(configuration)` auf. Ein Worker-Host, der nur Hintergrundjobs ausführt, ruft `AddCoworkee<TRoot>()` und `app.UseCoworkeeWorker()` auf: Die Dienste der Module laufen, aber Endpunkte, Dashboards und OpenAPI werden nicht eingehängt.

Verschiedene Hosts setzen aus denselben Modulen verschiedene Graphen zusammen. Im Template sieht das so aus:

- Das Root-Modul der API hängt von `MyAppDatabaseModule` ab, das alle Module der App mitbringt (mit Beispielen auch das Katalog- und das Dokumentenmodul).
- Der Auth-Host hängt nur von der Infrastruktur und `CoworkeeAuthServerModule` ab. Mit Beispielen kommt das schlanke `MyAppRegistrationDocumentsModule` dazu, das Registrierungsdokumente ohne die Dokumenten-API ablegt.

Ein Modul, das nicht im Graphen eines Hosts liegt, kostet diesen Host nichts.

## Contributor statt zentraler Listen

Module ändern nie eine zentrale Liste. Sie fügen Contributor hinzu, die das zuständige Paket einsammelt:

| Contributor | Paket | Liefert |
|---|---|---|
| `IModelContributor` | Infrastructure | Entity-Mappings für den `DbContext` der App |
| `IPermissionDefinitionContributor` | Application | Berechtigungsgruppen und -namen |
| `ISettingDefinitionContributor` | Settings | Laufzeit-Einstellungen mit Gültigkeitsbereich und Typ |
| `IMailTemplateContributor` | Mailing | Mail-Vorlagen mit Standardtexten pro Sprache |
| `INavigationContributor` | Client.Blazor | Menüeinträge |
| `IAppBarContributor` | Client.Blazor | Komponenten in der App-Leiste |

Deshalb kannst du ein Modul hinzufügen oder entfernen, ohne anderswo etwas zu ändern.

## Registrieren per Attribut

Statt `services.AddScoped<...>()` in `ConfigureServices` aufzurufen, kannst du eine Klasse mit dem Attribut `[RegisterAs]` aus Nextended versehen. `AddCoworkeeModules` (und damit `AddCoworkee`) registriert die markierten Klassen jeder Modul-Assembly, nachdem die Module ihre Dienste konfiguriert haben:

```csharp
using Nextended.Core.Attributes;

[RegisterAs(typeof(IModelContributor), ServiceLifetime = ServiceLifetime.Singleton)]
internal sealed class CatalogModelContributor : IModelContributor { ... }

[RegisterAs(typeof(IPriceCalculator), ServiceLifetime = ServiceLifetime.Scoped)]
internal sealed class PriceCalculator : IPriceCalculator { ... }
```

| Eigenschaft | |
|---|---|
| `ServiceLifetime` | `Transient`, wenn nicht gesetzt |
| `ReplaceServices` | ersetzt, was ein Modul (oder die Bibliothek) für den Dienst registriert hat |
| `ServiceKey` | ein Keyed Service |
| `RegisterAsImplementation` | registriert die Klasse zusätzlich als sich selbst |

Durchsucht werden nur die Assemblies der Module. Eine Registrierung, die es schon gibt (gleicher Dienst, Key, Klasse und Lebensdauer), wird nicht doppelt angelegt. Eine App, die `RegisterAllWithRegisterAsAttribute` selbst aufruft, funktioniert also weiter.

Für andere Assemblies rufst du `services.AddRegisterAsServices(assembly)` auf (`Coworkee.Core.Modularity`, ebenfalls ohne doppelte Einträge). Der Blazor-Client hat keine Module und ruft `builder.Services.RegisterAllWithRegisterAsAttribute(typeof(Program).Assembly)` aus Nextended auf.

Beide Wege lassen sich mischen. Registrierungen mit Optionen oder Factories bleiben in `ConfigureServices`.

## Usings

Meistens reichen wenige Namespaces:

```csharp
using Coworkee.Core.Modularity;          // CoworkeeModule, DependsOn, ModuleServiceContext
using Coworkee.AspNetCore;               // IWebModule, AddCoworkee, UseCoworkee
using Coworkee.Application.Messaging;    // AddMessagingFromAssembly, IDispatcher, ICommand, IQuery, IHandler
using Coworkee.Core.Results;             // Result, Error
```

[Pakete und Namespaces](../reference/packages.md) enthält die vollständige Liste.
