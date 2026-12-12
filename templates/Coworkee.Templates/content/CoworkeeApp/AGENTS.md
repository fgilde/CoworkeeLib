# AGENTS.md

Rules for coding agents in this app. It is built on Coworkee (.NET 10, Aspire, Blazor WebAssembly, EF Core); docs: https://framework.coworkee.de/

## Layout

| Path | What goes there |
|---|---|
| `src/MyApp.Contracts` | DTOs, requests, permission names (`<Module>Permissions`), texts (`Localization/<culture>.json`) |
| `src/MyApp.<Module>` | a feature module: `Domain/` entities, `Features/<Plural>/Commands/<UseCase>/` and `Queries/<UseCase>/` request, handler, validator, `Permissions/` definitions, `Persistence/` table mapping, `Endpoints/`, `<Module>Module.cs` wiring |
| `src/MyApp.Application` | requests that belong to no module |
| `src/MyApp.Infrastructure` | DbContext, migrations, module composition (`MyAppDatabaseModule` depends on every module) |
| `src/MyApp.Migrations` | applies migrations and the seed (`DemoSeed.cs`: roles and their permissions) |
| `src/MyApp.Web.Client` | Blazor pages (`Pages/<Module>/`), API clients (`Api/`), navigation (`Navigation/MyAppNavigation.cs`), the app's theme (`Theming/MyAppTheme.cs`), form configurations (`ObjectEdit/`), registrations in `Program.cs` |
| `src/MyApp.Api`, `src/MyApp.Web`, `src/MyApp.Auth` | hosts: API, web app with backend for frontend, auth server; rarely touched |
| `src/MyApp.AppHost` | Aspire topology |
<!--#if (airworks) -->
| `src/MyApp.AirWorks` | AirWorks web desktop (TypeScript in `ClientApp`) |
<!--#endif -->
<!--#if (widgets) -->
| `src/MyApp.Widgets.Components` | web components for other sites: widgets derive from `CoworkeeWidget`, registered in `WidgetCatalog.Register` (the widgets app and the api both use it); no MudBlazor.Extensions |
| `src/MyApp.Widgets` | the widgets app the api serves under `/widgets`; rarely touched |
<!--#endif -->
<!--#if (tests) -->
| `tests/` | API tests against a real database (`MyApp.Api.Tests`), migration tests, app host tests |
<!--#if (samples) -->
| `tests/MyApp.Web.Client.Tests` | page tests (bUnit) |
<!--#endif -->
<!--#endif -->

<!--#if (samples) -->
`src/MyApp.Catalog` (brands, products) is the reference module: copy its patterns.

<!--#endif -->
Prefer the CLI for new code; it writes all of the above consistently:

```bash
coworkee module add Sales --entity Order --property Number:string:required:50:unique --property Total:money
coworkee entity add Sales Invoice -p Number:required:30 -p Order:ref=Order:required
coworkee migrations add AddSales
```

## Required patterns

- Entities derive from `AuditedEntity` and implement `IMultiTenant` (`Guid TenantId`); add `ISoftDelete` where rows are deleted softly.
- `[Realtime(<Module>Permissions.<Plural>.View)]` on an entity: open tables and detail pages reload when someone else changes it.
- Every use case is a request (`ICommand<Result<T>>` / `IQuery<Result<T>>`), a handler (`IHandler<,>`) and a FluentValidation validator (`AbstractValidator<TRequest>`), sent through `IDispatcher`. Handlers return `Result`/`Error`, never throw for expected failures, and never call `SaveChangesAsync`: the pipeline validates, saves and commits.
- `[RequiresPermission(<Module>Permissions.X)]` on every request that is not meant for everyone. When the permission depends on the input (create vs. edit), check `IPermissionChecker.IsGrantedAsync` in the handler.
- Permission names are constants in `MyApp.Contracts/<Module>/<Module>Permissions.cs`; define each in the module's `IPermissionDefinitionContributor` (group, display name, parent) and register it in the module. Give the demo roles in `DemoSeed.cs` what they need.
- Tables: `IModelContributor` in `Persistence/` with schema `app`, maximum lengths and precisions; register it in the module.
- Endpoints: `app.MapCoworkeeApi("/api/v1/<plural>").RequireAuthorization()`, each one dispatches a request and returns `.ToHttpResult()`. OData sets: `AddODataEntity<T>("<Plural>", <View permission>)`.
- A request can carry its route instead (`[Get("/api/v1/<plural>/{id:guid}")]`, `[Post]`, `[Put]`, `[Delete]`): `UseCoworkee` maps it, no endpoint class. Services can carry Nextended's `[RegisterAs(typeof(IService), ServiceLifetime = ...)]` instead of `services.Add...` in the module.
- Pages: `@attribute [Authorize(Policy = PermissionPolicy.Prefix + <View permission>)]`, `CoworkeeDataTable` for lists, code in a `.razor.cs` partial next to the `.razor` file. Texts through `L["English text"]`, translations in `MyApp.Contracts/Localization/<culture>.json`.
- Detail pages: `[EntityPage("/<plural>/{Id}")]` on the result DTO (or on the create request, `{Result}` for a returned id) so the assistant can open created records; `[AssistantPage(Description = ...)]` on a page tells it what the page is for.
- Theme: own look settings are properties of `MyAppTheme` (theme editor, saved with the theme, `ThemeService.Theme`), their editors go into `ObjectEdit/MyAppThemeEditMeta.cs`.
- Forms: a form configuration used in several places is a class implementing `IObjectMetaConfiguration<T>` in `ObjectEdit/` (applies to every object form of `T`); one used by a single page stays in its `Configure` method.
- Show files with MudBlazor.Extensions' `MudExFileDisplay` (absolute URL); do not build own previews or viewers.
- Data every database needs (reference data, tags, settings): an `ISeedContributor` with `[RegisterAs(typeof(ISeedContributor))]` in the module or `src/MyApp.Migrations/Seeds/` (`coworkee seed add <Name>`). It runs on every migrations run, so it checks before it writes; sample records only when `context.IsNew`. Not code in `Program.cs` of the migrations project or `AfterSeed`.

## Pitfalls

- A request without `[RequiresPermission]` (and without a check in its handler) is not checked: any signed-in user may send it, also through MCP and the assistant.
- An entity without `IMultiTenant` is shared by all tenants: no query filter, no tenant on insert.
- `ExecuteUpdate` and `ExecuteDelete` skip the change tracker: no audit entry, no realtime message, no history. Use them only for bulk work and publish yourself (`IRealtimePublisher`).
- Records only some users may see need realtime topics of their own; `[Realtime]` sends to everyone with the permission.

## Migrations

After every model change (entity, property, table mapping, new module):

```bash
coworkee migrations add <Name>
# without the CLI:
dotnet ef migrations add <Name> --project src/MyApp.Infrastructure --startup-project src/MyApp.Infrastructure
```

Never edit an applied migration or the model snapshot by hand. The migrations project applies them at the next `coworkee run`.
<!--#if (tests) -->
`tests/MyApp.Migrations.Tests` fails while the model has changes without a migration.
<!--#endif -->

## OpenAPI and SDKs

The API serves its OpenAPI document at `/openapi/v1.json` in Development. The template ships no snapshot of it and no generated client. If the app keeps them (the SDKs page of the docs shows a snapshot test and a generated TypeScript client), refresh the snapshot and regenerate the clients in the same change as the endpoints or DTOs they describe.

<!--#if (tests) -->
## Tests

```bash
dotnet test --solution MyApp.slnx                     # all; needs Docker for the database
dotnet test --project tests/MyApp.Api.Tests           # one project
```

API tests use `ApiFixture` (a real database per run, `ResetAllAsync()` between tests, `As(userId, tenantId)` to act as a user). Prove permission checks (403 without the permission) and tenant separation for new features. Run focused projects; the app host tests start the whole topology.

<!--#endif -->
## CLI and MCP

| Command | |
|---|---|
| `coworkee run` | the app host |
| `coworkee module add`, `coworkee entity add`, `coworkee entity import` | modules and entities |
| `coworkee migrations add <Name>` | a migration |
| `coworkee seed add <Name> [--module <Module>]` | a seed contributor (the migrator runs it) |
| `coworkee add <option>`, `coworkee remove <option>` | turn template options on or off (`coworkee options` lists them) |
| `coworkee texts export --lang <code>` | library texts to translate |
| `coworkee db reset`, `seed`, `backup`, `restore` | the local database |
| `coworkee update [--dry-run]` | newer Coworkee packages, with the upgrade rules and manual steps |
| `coworkee doctor` | checks the tools |

`coworkee mcp` serves the same commands as MCP tools (`add_module`, `add_entity`, `add_migration`, `add_seed`, `add_option`, `update_packages`, `search_docs`, ...): `claude mcp add coworkee -- coworkee mcp`. The running app is an MCP server itself under `/mcp`, authenticated with a personal API key.
