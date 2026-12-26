# Tests

`Coworkee.Testing` enthält, worauf die Tests der Coworkee-Pakete und der erzeugten Apps aufbauen: eine Datenbank pro Testlauf, eine Web-Application-Factory und die Anmeldung über einen Header. Eine neue App bringt vier Testprojekte mit: `MyApp.Api.Tests` (die API gegen eine echte Datenbank), `MyApp.Web.Client.Tests` (bUnit), `MyApp.Migrations.Tests` und `MyApp.AppHost.Tests`.

## API-Tests gegen eine echte Datenbank

Die Fixture der Template-Tests, gekürzt:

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

`DatabaseFixture` startet pro Testlauf einen Postgres- oder SQL-Server-Container oder legt eine SQLite-Datei an. Wenn du `Provider` nicht überschreibst, kommt der Wert aus der Umgebungsvariable `COWORKEE_TEST_DATABASE` (`Postgres`, `SqlServer`, `Sqlite`; Standard Postgres). So laufen die Tests der Coworkee-Pakete gegen jeden Provider: `COWORKEE_TEST_DATABASE=SqlServer dotnet test`.

`ResetAsync()` leert zwischen den Tests alle Tabellen außer der Migrationshistorie, den Schemas aus `SchemasToExclude` und den Tabellen aus `TablesToKeep`. Es kann sein, dass die App in diesem Moment im Hintergrund noch schreibt. Kommt ihr das Zurücksetzen dabei in die Quere, wird es wiederholt: unter Postgres, wenn es binnen einer Sekunde keine Sperre bekommt, unter SQL Server, wenn es als Deadlock-Opfer ausgewählt wird (es läuft mit `DEADLOCK_PRIORITY LOW`, die Arbeit der App geht also weiter).

`ResetAllAsync()` aus dem Template leert zusätzlich, was die App zwischenspeichert (Systemzustand, Berechtigungen, Einstellungen). `SetupAsync()` führt die Einrichtung aus und gibt den ersten Administrator und den Mandanten zurück. `DatabaseWebApplicationFactory<TProgram>(fixture, connectionStringName)` reicht Connection-String und Provider an die App weiter.

`AddTestAuthentication()` ersetzt die Anmeldung durch einen Header, damit ein Test als beliebiger Benutzer auftreten kann:

```csharp
var setup = await api.SetupAsync();
var admin = api.As(setup.AdminUserId, setup.TenantId);
(await admin.PostAsJsonAsync("/api/v1/brands", new AddEditBrandRequest { Name = "Acme" }, ct)).EnsureSuccessStatusCode();
```

Der Header lautet `Authorization: Test {user};{tenant};{exp}`; `client.AsUser(userId, tenantId)` setzt die ersten beiden Teile. Jeder weitere Teil ist ein Claim (`Test {user};{tenant};;sid=abc;impersonator={id}`), etwa eine Sitzungs-ID oder die Anmeldung als anderer Benutzer. Schreib für eine neue Funktion Tests, die zeigen, dass ein Benutzer ohne die Berechtigung `403` bekommt und ein anderer Mandant nichts sieht.

Dazu kommen zwei Helfer. `TestCurrentUser` ist ein `ICurrentUser`, bei dem du Benutzer, Mandant und Rollen selbst setzt, für Tests ohne HTTP. `CapturedLogs` ist ein Logger-Provider, der jeden Eintrag als eine Zeile mit seinen Werten und Scopes aufhebt (`builder.Logging.AddProvider(logs)`). Damit prüfst du zum Beispiel, dass nichts Geheimes im Log landet.

### Broker und Suche in API-Tests

Eine App mit `--event-bus rabbitMq` braucht in ihren API-Tests keinen Broker: Die `ApiFactory` aus dem Template setzt `Coworkee:EventBus:RabbitMq:Enabled` (Standard `true`) auf `false`, damit Integration-Events wie ohne Broker direkt aus der Outbox an die Handler der App gehen. Der Elasticsearch-Index verbindet sich erst, wenn er gebraucht wird; Tests, die suchen, starten einen Container und übergeben seine Adresse als Connection-String `elasticsearch`.

```csharp
builder.UseSetting("Coworkee:EventBus:RabbitMq:Enabled", "false");
```

## Blazor-Komponenten

Seiten und Komponenten werden mit bUnit getestet. Ersetze die API-Clients und `IODataClient` durch Fakes; Tabelle, Dialoge und Berechtigungsprüfungen verhalten sich beim Rendern wie im Browser.

```csharp
_odata.With("Brands", new BrandDto(id, "Acme", "Tools", 19));
var page = Render<Brands>();
page.WaitForAssertion(() => page.Markup.ShouldContain("Acme"));
```

## Der Assistent

`FakeClaude` (in `Coworkee.Testing`) vertritt die Claude-API: Du reihst die Antworten des Modells ein, gibst den Fake an den HTTP-Client des Assistenten und liest nach, was deine App gesendet hat. Tools, Bestätigungen und Links laufen wie im Betrieb, ohne Schlüssel und ohne Netz.

```csharp
public FakeClaude Claude { get; } = new();
// im Test-Host
builder.Services.AddHttpClient(AiChat.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Claude);

app.Claude.ToolUse(("create_order", new JsonObject { ["order"] = new JsonObject { ["customer"] = "Acme" } }));
app.Claude.Text("Done.");
// ... Nachricht senden, bestätigen ...
var result = FakeClaude.ToolResults(app.Claude.Requests.Last()).Single();
result["content"]!.GetValue<string>().ShouldContain("/orders/");
```

## Migrationen

`MyApp.Migrations.Tests` schlägt fehl, solange das Modell Änderungen ohne Migration hat (`HasPendingModelChanges()`, einschließlich der Auth-Tabellen), und prüft, dass der Migrations-Host mit einem Fehlercode endet, wenn die Datenbank nicht erreichbar ist.

Ein [Seed-Contributor](fundamentals/persistence.md#seed-contributors) wird in den API-Tests geprüft: `RunSeedContributorAsync<T>` (`Coworkee.Identity.Setup`) führt ihn so aus wie die Migrationen (eigener Scope und eigene Transaktion, als System, im Mandanten). Das geht auch mit einem aus dem Migrationsprojekt, den die API nicht registriert. Führe ihn zweimal aus, um zu zeigen, dass er idempotent ist:

```csharp
var setup = await api.SetupAsync();
var context = new SeedContext(setup.TenantId, IsDevelopment: true, IsNew: false);
await api.Services.RunSeedContributorAsync<StandardTagsSeed>(context, ct);
await api.Services.RunSeedContributorAsync<StandardTagsSeed>(context, ct);
(await CountTagsAsync()).ShouldBe(2);
```

## Das ganze System

`Aspire.Hosting.Testing` startet den echten AppHost mit flüchtiger Infrastruktur (ohne Daten-Volumes). Die Tests des Templates laufen nacheinander. Sie warten, bis die API nach den Migrationen gesund ist und `/api/v1/system/info` beantwortet und bis Web-App und Auth-Server antworten (`/bff/user`, `/.well-known/openid-configuration`). Sharemee hat zusätzlich einen Browsertest mit Playwright, der sich durch die App klickt und Screenshots aufhebt, wenn `SHAREME_E2E_SCREENSHOTS` gesetzt ist.

```csharp
var appHost = await DistributedApplicationTestingBuilder.CreateAsync<Projects.MyApp_AppHost>(
    [$"--{CoworkeeAppExtensions.EphemeralSetting}=true"], ct);
```
