# Persistence

The app has one `DbContext` derived from `CoworkeeDbContext`. Modules contribute their entities; Coworkee contributes identity, settings, audit and outbox tables.

```csharp title="MyApp.Infrastructure/MyAppDbContext.cs"
public sealed class MyAppDbContext(DbContextOptions<MyAppDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);
```

```csharp title="MyApp.Infrastructure/MyAppInfrastructureModule.cs"
context.Services.AddCoworkeeDbContext<MyAppDbContext>((provider, options) =>
    options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "myapp"));
```

`UseCoworkeeDatabase` picks the EF Core provider from `Coworkee:Database:Provider` (see [Database providers](#database-providers)) and keeps the migration history in `cw.__EFMigrationsHistory`.

Handlers inject `CoworkeeDbContext` and use `db.Set<T>()`. There are no repositories, because EF Core already is one.

## Database providers

| `Coworkee:Database:Provider` | EF Core provider | Aspire app host | Good for |
|---|---|---|---|
| `Postgres` (default) | Npgsql | `AddCoworkeeApp` starts a Postgres container | everything, production |
| `SqlServer` | Microsoft.EntityFrameworkCore.SqlServer | `options.UseSqlServer()`, a SQL Server container | companies that run SQL Server or Azure SQL |
| `Sqlite` | Microsoft.EntityFrameworkCore.Sqlite | `options.UseSqlite()`, the file `.data/<name>.db` | demos, prototypes, one machine |

The app host sets this value on every service, next to the connection string. Elsewhere (tests, your own hosting) set it like any other configuration value. `coworkee new --database sqlServer` writes the app host call and creates the initial migration for that provider.

The provider-specific parts are hidden behind small interfaces in `Coworkee.Infrastructure`. You don't have to do anything in the app:

| Part | Postgres | SQL Server | SQLite |
|---|---|---|---|
| `IHasConcurrencyToken.Version` | `xmin` | column, counted up on every update | column, counted up on every update |
| `HasColumnType("jsonb")` | `jsonb` | `nvarchar(max)` | `TEXT` |
| Outbox batch | `FOR UPDATE SKIP LOCKED` | `UPDLOCK, READPAST` | plain query, no row locks |
| `IDistributedLock` | advisory lock | `sp_getapplock` | file lock in the temp folder (one machine) |
| Background jobs | Hangfire.PostgreSql | Hangfire.SqlServer | Hangfire.InMemory, every process runs its own job server |
| Text comparison | case-sensitive | case-sensitive (`Latin1_General_100_CS_AS` on every text column) | case-sensitive (`=`) |
| Required lists (`List<string>`, `List<Guid>`) | array column (`text[]`, `uuid[]`) with the default `'{}'` | JSON text, a new column fills existing rows with `[]` | JSON text, as SQL Server |

Know these limits:

- **Migrations belong to one provider.** An app keeps the migrations of the provider it was created with. To switch, delete `Migrations` and run `coworkee migrations add Initial` again. To ship one app for several providers, follow the EF Core guide [Migrations with multiple providers](https://learn.microsoft.com/ef/core/managing-schemas/migrations/providers) with one migrations assembly per provider.
- **[Database backups](../modules/backups.md) need Postgres or SQL Server.** The template leaves the module out for SQLite.
- **SQLite** allows only one writer at a time. It keeps background jobs in memory, so queued and delayed jobs are lost on restart. It stores `DateTimeOffset` as a number and `decimal` as `double`, does not enforce `HasMaxLength` and has no schemas (tables lose their `cw.` prefix). It is meant for development and small installations on a single machine.
- MySQL and MariaDB are not offered: Pomelo, the usual provider, has no release for EF Core 10 yet.

## Base classes and markers

| Type | Gives |
|---|---|
| `Entity` | `Id`, a version 7 GUID set on construction |
| `AuditedEntity` / `AuditedAggregateRoot` | `CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy`, filled on save |
| `AggregateRoot` | `Raise(IDomainEvent)` for the outbox |
| `IMultiTenant` | query filter on the current tenant, `TenantId` set on insert |
| `ISoftDelete` | `Remove` marks the row deleted; queries hide it |
| `IHasConcurrencyToken` | optimistic concurrency with a `Version` column |
| `IVersioned` | keeps a snapshot per revision for the version history view |
| `[Realtime(permission)]` | publishes inserts, updates and deletes to SignalR clients with the permission |
| `[NotAudited]`, `[Sensitive]` | leave a type or property out of the audit trail, or record a property masked |

## Audit trail

Every change to an audited entity is written field by field with user, time and old and new value. The admin UI shows it per entity (`AuditTimeline`) and globally (Audit log page).

If your interceptor adds rows while saving, register it as `IPreparingInterceptor` (`services.AddScoped<IPreparingInterceptor, MyDefaults>()`) instead of `IInterceptor`. It then runs before the built-in ones, so its rows also get tenant and audit fields, audit entries, history, outbox, realtime and webhook messages. The identity module adds a new user's default roles and default group this way.

## Tenants and the current user

`ICurrentUser` holds the user id, tenant id and permissions of the request. Background jobs and the outbox run as the user who started them. To act as someone else, for example in a seed, open a scope:

```csharp
using (CurrentUserScope.Begin(new ImpersonatedUser(adminId, tenantId)))
{
    // queries and inserts run as this user and tenant
}
```

## External databases

An app can also read and write a database it does not own, for example another team's database with its own schema. Map it in a plain `DbContext`, not in a `CoworkeeDbContext`, which would add the library's tables and conventions. Register it as usual and tell Coworkee about it:

```csharp title="MyApp.Shipping/ShippingModule.cs"
services.AddDbContextPool<ShippingDbContext>(options => options.UseSqlServer(configuration.GetConnectionString("Shipping")));
services.AddCoworkeeExternalDbContext<ShippingDbContext>();
services.AddODataEntity<Shipment>("Shipments", ShippingPermissions.Shipments.View);
services.AddScoped<IODataEntityFilter<Shipment>, ShipmentsOfMyCustomers>();
```

- OData sets, row filters, global search, export, reports and client entities read each entity from the context that maps it.
- Handlers inject the external context and change it. The unit of work first saves the external contexts that have changes, then the app's context. There is no transaction across the two databases: if saving the app's context fails, the external changes stay saved.
- Migrations, audit trail, history, soft delete, tenant filters, `[Realtime]`, webhooks, workflows and the outbox only work on the app's context.
- Rows of an external context have no tenant, so a row filter decides who sees what. An external entity needs its OData set before attachments or comments may open its rows.
- One query cannot read two databases. If a row filter on an external set depends on the app's data (groups, customers), load those ids first and pass them as a list: `var codes = await db.Set<OrgCode>().Where(...).Select(c => c.Code).ToListAsync(); return query.Where(s => EF.Parameter(codes).Contains(s.OrgCode));`.
- Child filters (`AddODataChildFilter`) need child and parent in the same database. Computed OData properties with `ComputedQueryRoot` work only on the app's context, but [computed properties](../web/odata.md#computed-properties) over the row's own columns work on external sets too.
- Tags on external records compare their ids as one list, and attachments of external records are not cleaned up when the record disappears.
- Every save creates the registered external contexts to look for changes. Only register contexts that the app writes or reads through Coworkee.
- Client entities need the date columns of the external table (`ChangedAt` in the [settings](../ui/client-entities.md#step-2-settings-optional)). Without them, a set is downloaded completely on every refresh. Raise `Overlap` if another system writes the dates with its own clock or commits long after it sets them.

The guide [Building on an existing database](../guides/existing-database.md) walks through the whole pattern, from the context to local copies, watches, alerts and webhooks.

## Migrations and seeding

Migrations live in the infrastructure project and are created for its database provider:

```bash
dotnet ef migrations add AddOrders --project src/MyApp.Infrastructure
```

A small host applies them. In the template, this migrations service also seeds:

```csharp title="MyApp.Migrations/Program.cs"
var builder = Host.CreateApplicationBuilder(args);
builder.AddServiceDefaults();
builder.Services.AddCoworkeeModules<MyAppDatabaseModule>(builder.Configuration);
builder.AddCoworkeeMigrations<MyAppDbContext>(options =>
{
    options.DevelopmentSeed = DemoSeed.Configure;
    options.DeploymentSeed = DemoSeed.ConfigureDeployment;
});
using var host = builder.Build();
return await host.RunCoworkeeMigrationsAsync();
```

`AddCoworkeeMigrations` (`Coworkee.Identity.Setup`) plans the run and `RunCoworkeeMigrationsAsync` carries it out, with exit code 0 or 1:

1. It migrates the database. While the server does not accept connections yet, it tries again every 3 seconds (`Migrations:Attempts`, default 20, or `options.Attempts`). Groups without a `Code` path get theirs.
2. It seeds the database, depending on the configuration:
    - With a first administrator from the deploy parameters (`Coworkee:InitialAdmin`, see [Setup wizard or seed](../security/authentication.md#setup-wizard-or-seed)), `DeploymentSeed` runs with that administrator.
    - Otherwise, in the Development environment, `DevelopmentSeed` runs, followed by `SyncDevelopmentUsersAsync`. `options.DevelopmentUsers` decides this for other environments.
    - Otherwise nothing is seeded, and you set the system up on the setup page with its token.
3. It runs the [seed contributors](#seed-contributors) of the app and its modules, even if step 2 did nothing.
4. It runs `options.AfterSeed`, if set. Seed contributors are the better choice.
5. It brings a deployed Keycloak in line (`ReconcileKeycloakRealmAsync`).
6. It drops the cached permissions, settings and features of running services (with Redis on every instance), so that a second run against a running app or a rolling deployment takes effect at once.

It also builds the container with the production defaults. A local run is Development, and there the scope checks would fail on the MVC services of OData, because this host has no web environment.

`AddCoworkeeIdentitySeed` replaces the setup wizard. It creates, once, the default tenant, the administrator, roles with their permission grants, further users and system-wide settings (`seed.Settings["Theme.Mode"] = "dark"`). `ISetupStep` implementations run as the administrator inside the same setup (here or in the setup wizard); for app data, use seed contributors instead.

`SyncDevelopmentUsersAsync` keeps an existing database in step with the seed. It only runs in the Development environment, or with `Coworkee:Identity:SyncDevelopmentUsers`, which the Aspire app host sets for the migrations of a local run:

- Missing users and roles are added.
- Seed users get the roles that were added to the seed since, and seeded roles get the added permissions.
- Seed users with a different password get the seeded one again.
- Other users, roles and grants stay as they are. Nothing is removed.

See [Authentication](../security/authentication.md#setup-wizard-or-seed).

`options.SyncRolesInDeployments = true` does the same for roles in deployments. On every run, the roles of `DeploymentSeed` and their grants are added to the default tenant, even if the database was set up earlier or in the browser. `DeploymentSeed` is then called with a placeholder administrator, only to read its roles. Missing roles and grants are added, nothing is removed, and users and passwords stay untouched. The option is off by default and runs before the other seed contributors.

### Seed contributors

Use an `ISeedContributor` (`Coworkee.Application.Setup`) for data that every database needs (reference data, tags, settings of a module) and for changes to the seeded accounts. It is a class with injected services like any other:

```csharp title="MyApp.Sales/Seeds/StandardTagsSeed.cs"
[RegisterAs(typeof(ISeedContributor))]
internal sealed class StandardTagsSeed(SalesDbContext db, IDispatcher dispatcher) : ISeedContributor
{
    private static readonly string[] Tags = ["Urgent", "Customs hold"];

    public async Task SeedAsync(SeedContext context, CancellationToken cancellationToken)
    {
        var existing = await db.Tags.Select(t => t.Name).ToListAsync(cancellationToken);
        foreach (var name in Tags.Except(existing))
        {
            await dispatcher.SendAsync(new CreateTag(name), cancellationToken).OrThrow();
        }
    }
}
```

`coworkee seed add StandardTags --module Sales` writes such a class (see [CLI](../getting-started/cli.md)). `[RegisterAs]` works in the modules and in the migrations project (`AddCoworkeeMigrations` scans it too); `services.AddTransient<ISeedContributor, StandardTagsSeed>()` works anywhere.

| Member | Default | |
|---|---|---|
| `SeedAsync(SeedContext, CancellationToken)` | | `context.TenantId` (null for `Host`), `context.IsDevelopment`, `context.IsNew` |
| `Order` | 0 | The lowest runs first, equal values by type name. Each contributor runs for every tenant before the next one starts |
| `Environments` | `Always` | `Development` (a run that seeds the demo users; also without a development seed, if the Development environment or `options.DevelopmentUsers` calls for it) or `Deployment` |
| `Target` | `EachTenant` | once for every tenant, also inactive ones, with that tenant set; or `Host`: once per run without a tenant |
| `Required` | true | with `false`, a failure is logged as a warning and the run goes on |

Each call runs in its own DI scope and database transaction, in the tenant of the call, as the system with every permission (`SystemActor`). This means:

- Requests with `[RequiresPermission]` pass, and `IMultiTenant` rows get the tenant.
- The audit trail shows "system", and `CreatedBy` stays empty.
- `UserManager`, the dispatcher's commands and anything the contributor leaves unsaved are written in the transaction. The runner saves at the end.
- If a seed needs a person as owner, open `CurrentUserScope.Begin(new ImpersonatedUser(userId, tenantId))` around that part.
- The system is not a member of any group. Pass group ids explicitly or read with `IgnoreQueryFilters()`.
- Other databases (external DbContexts) and blob storage are not part of the transaction. Writes there must be idempotent on their own.

**Every run, so idempotent.** A contributor runs on every migrations run, so read what exists and add or change only what is missing. A change to a seed (a new tag, a new grant) reaches every database with the next run. Put records that belong to users (sample records) under `if (!context.IsNew) return;`, so that they do not come back after someone deletes them. `IsNew` is true in the run whose identity seed set the system up, and for a tenant that was just set up. Coworkee does not record which seeds ran; if a step must run only once, see the next paragraph.

**Once only.** Some steps must not repeat, such as a one-time grant or a data migration that users may undo. Guard them with `ClaimOnceAsync` (`Coworkee.Settings`). It returns true the first time per tenant (`null`: host) and stores a marker setting, which the runner saves with the rest. Every later run, and a second call before the save, gets false. An existing marker counts as done, whatever its value is.

```csharp
public async Task SeedAsync(SeedContext context, CancellationToken cancellationToken)
{
    if (!await db.ClaimOnceAsync(context.TenantId, "MyApp.Seed.Step", cancellationToken)) return;
    // runs once per tenant
}
```

**Errors.** If a required contributor fails, its transaction is rolled back, the log names the contributor and the tenant, and the run stops with exit code 1. The services of a deployment therefore do not start against a half-seeded database. Contributors after it do not run, since they may build on it.

**Where they run.**

| Contributor | Migrations run (every run) | Setup wizard, new tenant (`POST /api/v1/tenants`) |
|---|---|---|
| in a module, `EachTenant` | for every tenant | in the api, for the new tenant, in the background after the commit (`IsNew` true) |
| in a module, `Host` | once | no |
| in the migrations project | yes | no, the api does not load that project |
| `SyncRolesInDeployments` | deployments | no |

For a tenant set up at run time, the api runs the contributors through the outbox (`TenantSeedRequested`, also raised by `tenant.RequestSeed()`). The outbox processor of the api starts them once the setup or the new tenant is committed. `IsDevelopment` then comes from the Development environment of the api.

A failure there is logged as an error and not retried, because a retry would repeat what `IsNew` guards. The next migrations run (a deployment, *Re-run migrations* in the Aspire dashboard, `coworkee db seed`) makes up for everything except the parts under `IsNew`. Contributors in the migrations project only reach such tenants with that next run.

Writes of a seed send realtime messages and outbox events like any other save. The outbox processor of the api delivers them once it runs. If two migrations runs overlap (a job retry), every seed runs twice. With idempotent seeds and unique indexes, the second run then changes nothing or fails and is rolled back.

**Testing.** `services.RunSeedContributorAsync<T>(new SeedContext(tenantId, IsDevelopment: true, IsNew: true))` runs one contributor the way the migrations do, even one that the host does not register (see [Testing](../testing.md)).
