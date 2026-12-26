# Testing

`Coworkee.Testing` contains what the tests of the Coworkee packages and of generated apps are built on: a database per test run, a web application factory and sign-in through a header. A new app comes with four test projects: `MyApp.Api.Tests` (the API against a real database), `MyApp.Web.Client.Tests` (bUnit), `MyApp.Migrations.Tests` and `MyApp.AppHost.Tests`.

## API tests against a real database

The template's fixture, shortened:

```csharp
[assembly: AssemblyFixture(typeof(ApiFixture))]

public sealed class ApiFixture : DatabaseFixture
{
    public ApiFactory Factory { get; private set; } = null!;

    public override string Provider => MyAppInfrastructureModule.DatabaseProvider;

    protected override string[] SchemasToExclude => ["hangfire"];

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        Factory = new ApiFactory(this);
        await using var scope = Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<MyAppDbContext>().Database.MigrateAsync();
    }

    public HttpClient As(Guid userId, Guid tenantId) => Factory.CreateClient().AsUser(userId, tenantId);
}

public sealed class ApiFactory(DatabaseFixture database) : DatabaseWebApplicationFactory<Program>(database, MyAppInfrastructureModule.ConnectionStringName)
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services => services.AddTestAuthentication());
    }
}
```

`DatabaseFixture` starts a Postgres or SQL Server container per test run, or creates a SQLite file. Unless you override it, `Provider` comes from the environment variable `COWORKEE_TEST_DATABASE` (`Postgres`, `SqlServer`, `Sqlite`; default Postgres). That is how the tests of the Coworkee packages run against every provider: `COWORKEE_TEST_DATABASE=SqlServer dotnet test`.

`ResetAsync()` empties every table between tests except the migration history, the schemas in `SchemasToExclude` and the tables in `TablesToKeep`. Background work of the app may still be writing at that moment, so a reset that gets in its way is repeated: on Postgres when it cannot get a lock within a second, on SQL Server when it is chosen as the deadlock victim (it runs with `DEADLOCK_PRIORITY LOW`, so the app's work goes on).

The template's `ResetAllAsync()` also clears what the app caches (system state, permissions, settings), and `SetupAsync()` runs the setup and returns the first administrator and tenant. `DatabaseWebApplicationFactory<TProgram>(fixture, connectionStringName)` hands the connection string and the provider to the app.

`AddTestAuthentication()` replaces the sign-in with a header, so a test can act as any user:

```csharp
var setup = await api.SetupAsync();
var admin = api.As(setup.AdminUserId, setup.TenantId);
(await admin.PostAsJsonAsync("/api/v1/brands", new AddEditBrandRequest { Name = "Acme" }, ct)).EnsureSuccessStatusCode();
```

The header is `Authorization: Test {user};{tenant};{exp}`; `client.AsUser(userId, tenantId)` sets the first two parts. Any further part is a claim (`Test {user};{tenant};;sid=abc;impersonator={id}`), for example a session id or an impersonation. For a new feature, write tests that show that a user without the permission gets `403` and that another tenant sees nothing.

There are two more helpers. `TestCurrentUser` is an `ICurrentUser` whose user, tenant and roles you can set, for tests without HTTP. `CapturedLogs` is a logger provider that keeps every record as one line with its values and scopes (`builder.Logging.AddProvider(logs)`), so you can check that nothing secret is logged.

### Brokers and search in API tests

An app with `--event-bus rabbitMq` needs no broker in its API tests: the template's `ApiFactory` sets `Coworkee:EventBus:RabbitMq:Enabled` (default `true`) to `false`, so integration events go from the outbox straight to the app's handlers, as they do without a broker. The Elasticsearch index only connects when it is used; tests that search start a container and pass its address as the `elasticsearch` connection string.

```csharp
builder.UseSetting("Coworkee:EventBus:RabbitMq:Enabled", "false");
```

## Blazor components

Pages and components are tested with bUnit. Fake the API clients and `IODataClient`; the table, dialogs and permission gates render as they do in the browser.

```csharp
_odata.With("Brands", new BrandDto(id, "Acme", "Tools", 19));
var page = Render<Brands>();
page.WaitForAssertion(() => page.Markup.ShouldContain("Acme"));
```

## The assistant

`FakeClaude` (in `Coworkee.Testing`) stands in for the Claude API: queue the answers of the model, pass the fake to the assistant's HTTP client, and read what your app sent. Tools, confirmations and links run as in production, without a key or network.

```csharp
public FakeClaude Claude { get; } = new();
// in the test host
builder.Services.AddHttpClient(AiChat.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Claude);

app.Claude.ToolUse(("create_order", new JsonObject { ["order"] = new JsonObject { ["customer"] = "Acme" } }));
app.Claude.Text("Done.");
// ... send the message, confirm ...
var result = FakeClaude.ToolResults(app.Claude.Requests.Last()).Single();
result["content"]!.GetValue<string>().ShouldContain("/orders/");
```

## Migrations

`MyApp.Migrations.Tests` fails as long as the model has changes without a migration (`HasPendingModelChanges()`, the auth tables included) and checks that the migrations host exits with an error code when the database cannot be reached.

A [seed contributor](fundamentals/persistence.md#seed-contributors) is tested in the API tests: `RunSeedContributorAsync<T>` (`Coworkee.Identity.Setup`) runs it the way the migrations do (own scope and transaction, as the system, in the tenant). It also runs a contributor from the migrations project, which the API does not register. Run it twice to show that it is idempotent:

```csharp
var setup = await api.SetupAsync();
var context = new SeedContext(setup.TenantId, IsDevelopment: true, IsNew: false);
await api.Services.RunSeedContributorAsync<StandardTagsSeed>(context, ct);
await api.Services.RunSeedContributorAsync<StandardTagsSeed>(context, ct);
(await CountTagsAsync()).ShouldBe(2);
```

## The whole system

`Aspire.Hosting.Testing` starts the real app host with ephemeral infrastructure (no data volumes). The template's tests run one at a time. They wait until the API is healthy after the migrations and answers `/api/v1/system/info`, and until the web app and the auth server respond (`/bff/user`, `/.well-known/openid-configuration`). Sharemee adds a browser test with Playwright that clicks through the app and keeps screenshots when `SHAREME_E2E_SCREENSHOTS` is set.

```csharp
var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.MyApp_AppHost>(
    [$"--{CoworkeeAppExtensions.EphemeralSetting}=true"], ct);
```
