---
title: "Modular monolith architecture for ASP.NET Core"
description: "Coworkee builds .NET business apps as a modular monolith on ASP.NET Core: modules with [DependsOn], one request pipeline, an outbox, and a CLI that scaffolds it."
---

# Modular architecture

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

```csharp
builder.AddCoworkee<MyAppApiModule>();   // the root module; the rest follows from [DependsOn]
var app = builder.Build();
app.UseCoworkee();
```

That is the documents module of the generated template, trimmed to its core (the demo app runs the full one), plus the lines that put it into the API host. A module registers its services, maps its endpoints and names the modules it needs. Coworkee loads every module of this graph once, in dependency order.

The result is a modular monolith on ASP.NET Core: one process per host, one database, code split along features. The API, the auth server and the migration service each name their own root module and get different graphs from the same packages. The auth host, for example, never loads the documents module.

There are no central lists to edit either. A module adds its entity mappings through `IModelContributor` and its menu entries through `INavigationContributor`. When you remove the module, they are gone too.

## One pipeline for every request

Each use case is a command or a query sent through `IDispatcher`. Endpoints, background jobs and the AI assistant send the same requests, so none of them can bypass validation or permission checks.

| Order | Step | |
|---|---|---|
| 100 | Logging | warns when a request takes longer than 500 ms |
| 200 | Authorization | `[RequiresPermission]` on the request type |
| 250 | Features | `[RequiresFeature]` while the tenant's edition has the feature off |
| 300 | Validation | FluentValidation, with field messages |
| 350 | Caching | an `ICachedQuery` is answered from HybridCache, `IInvalidatesCache` clears tags |
| 400 | Unit of work | saves the `DbContext` once after a successful command |

Handlers return a `Result` for expected failures, and `ToHttpResult` maps it to 400, 401, 403, 404 or 409. Your own cross-cutting code goes in as `IRequestMiddleware`, or as a typed `IRequestBehavior` when it concerns one request only.

Aggregates raise domain events; their handlers run after the commit, through the outbox, as the user who caused them. Integration events use the same outbox through `IEventBus`. Without a transport they stay inside the app. With `Coworkee.EventBus.RabbitMq` they are sent through RabbitMQ, and an inbox table keeps the handlers idempotent.

Everything ships as NuGet packages whose names start with `Coworkee.`, all on the version that `<CoworkeeVersion>` in `Directory.Packages.props` sets. `coworkee update` changes that number.

## The CLI, the Studio and the MCP server

```bash
dotnet tool install -g Coworkee.Cli
coworkee new Shop --no-samples --files --theme Forest
cd Shop
coworkee run
```

`coworkee new` creates the solution (Aspire app host, API, auth server, Blazor web app, migrations), restores it and adds the first migration if the chosen modules need one. You can also describe the whole app up front in a JSON spec, including your own modules and entities: `coworkee new --spec shop.json`. Later, `coworkee entity add` generates a feature from the entity down to a Blazor page with a data table.

If you would rather click, `coworkee ui` installs and opens Coworkee Studio, a desktop wizard for Windows, macOS and Linux. It explains each option with its trade-off (the Architecture page starts with presets from *Minimal* to *Everything*), shows what an entity will generate and can start the new app afterwards.

![Entity designer in Coworkee Studio with a property grid and a preview of the generated routes and files](../assets/screenshots/studio-entities-light.webp){ .shot loading=lazy }

For coding agents there is `coworkee mcp`, a Model Context Protocol server over stdio. In Claude Code you register it with `claude mcp add coworkee -- coworkee mcp`. The agent then reads the options, writes and validates a spec and calls the same commands you would type.

**Status:** Coworkee is at version 0.0.1.x. Entity specs do not support many-to-many relations yet. Of the deployment targets, only Docker Compose has been run end to end (see [Deployment](../hosting/deployment.md)).

Reference: [modules](../fundamentals/modules.md), [messaging and pipeline](../fundamentals/messaging.md), [events and locks](../fundamentals/events.md), [command line](../getting-started/cli.md), [Coworkee Studio](../getting-started/studio.md), [MCP server of the CLI](../getting-started/mcp.md).
