# Modules

A module is a class that registers services and, in web hosts, maps endpoints. Modules declare what they need with `[DependsOn]`; Coworkee loads the whole graph once, in dependency order.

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

| Member | When it runs |
|---|---|
| `ConfigureServices(ModuleServiceContext)` | While the host builds its service collection. `context.Configuration` is the host configuration. |
| `IWebModule.ConfigureApplication(WebApplication)` | After the app is built, in module order. Map endpoints, add middleware. |

## One root per host

A host names one root module. The rest follows from the dependencies:

```csharp
builder.AddCoworkee<MyAppApiModule>();   // registers every module in the graph
var app = builder.Build();
app.UseCoworkee();                       // exception handler, CORS, request languages, each IWebModule, then authentication, authorization, rate limits
```

Hosts without HTTP, such as the migrations service, call `services.AddCoworkeeModules<TRoot>(configuration)` instead. A worker host that only runs background jobs calls `AddCoworkee<TRoot>()` and `app.UseCoworkeeWorker()`: the modules' services run, but no endpoints, dashboards or OpenAPI are mapped.

Different hosts compose different graphs from the same modules. In the template:

- The API root depends on `MyAppDatabaseModule`, which brings every module of the app (with samples also the catalog and documents modules).
- The auth host depends only on infrastructure and `CoworkeeAuthServerModule`. With samples it also gets the slim `MyAppRegistrationDocumentsModule`, which stores registration documents without the documents API.

A module that is not in a host's graph costs that host nothing.

## Contributors instead of central lists

Modules never edit a central list. They add contributors that the owning package collects:

| Contributor | Package | Adds |
|---|---|---|
| `IModelContributor` | Infrastructure | entity mappings to the app's `DbContext` |
| `IPermissionDefinitionContributor` | Application | permission groups and names |
| `ISettingDefinitionContributor` | Settings | runtime settings with scope and type |
| `IMailTemplateContributor` | Mailing | mail templates with defaults per culture |
| `INavigationContributor` | Client.Blazor | menu entries |
| `IAppBarContributor` | Client.Blazor | components in the app bar |

That is why a module can be added or removed without touching anything else.

## Registering with an attribute

Instead of `services.AddScoped<...>()` in `ConfigureServices`, a class can carry Nextended's `[RegisterAs]`. `AddCoworkeeModules` (and so `AddCoworkee`) registers the marked classes of every module assembly after the modules configured their services:

```csharp
using Nextended.Core.Attributes;

[RegisterAs(typeof(IModelContributor), ServiceLifetime = ServiceLifetime.Singleton)]
internal sealed class CatalogModelContributor : IModelContributor { ... }

[RegisterAs(typeof(IPriceCalculator), ServiceLifetime = ServiceLifetime.Scoped)]
internal sealed class PriceCalculator : IPriceCalculator { ... }
```

| Property | |
|---|---|
| `ServiceLifetime` | `Transient` unless set |
| `ReplaceServices` | replaces what a module (or the library) registered for the service |
| `ServiceKey` | a keyed service |
| `RegisterAsImplementation` | also registers the class as itself |

Only the assemblies of modules are scanned. A registration that already exists (same service, key, class and lifetime) is not added twice, so an app that calls `RegisterAllWithRegisterAsAttribute` itself keeps working.

For other assemblies call `services.AddRegisterAsServices(assembly)` (`Coworkee.Core.Modularity`, with the same duplicate check). The Blazor client has no modules and calls Nextended's `builder.Services.RegisterAllWithRegisterAsAttribute(typeof(Program).Assembly)`.

You can mix both ways. Registrations that need options or factories stay in `ConfigureServices`.

## Usings

Most code needs only a few namespaces:

```csharp
using Coworkee.Core.Modularity;          // CoworkeeModule, DependsOn, ModuleServiceContext
using Coworkee.AspNetCore;               // IWebModule, AddCoworkee, UseCoworkee
using Coworkee.Application.Messaging;    // AddMessagingFromAssembly, IDispatcher, ICommand, IQuery, IHandler
using Coworkee.Core.Results;             // Result, Error
```

[Packages and namespaces](../reference/packages.md) has the full list.
