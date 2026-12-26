# Persistenz

Die App hat genau einen `DbContext`, abgeleitet von `CoworkeeDbContext`. Die Module steuern ihre Entities bei; Coworkee bringt die Tabellen für Identity, Einstellungen, Audit und Outbox mit.

```csharp title="MyApp.Infrastructure/MyAppDbContext.cs"
public sealed class MyAppDbContext(DbContextOptions<MyAppDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);
```

```csharp title="MyApp.Infrastructure/MyAppInfrastructureModule.cs"
context.Services.AddCoworkeeDbContext<MyAppDbContext>((provider, options) =>
    options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "myapp"));
```

`UseCoworkeeDatabase` wählt den EF-Core-Provider nach `Coworkee:Database:Provider` (siehe [Datenbank-Provider](#datenbank-provider)) und speichert die Migrationshistorie in `cw.__EFMigrationsHistory`.

Handler lassen sich `CoworkeeDbContext` injizieren und arbeiten mit `db.Set<T>()`. Repositories gibt es nicht, denn EF Core ist bereits eines.

## Datenbank-Provider

| `Coworkee:Database:Provider` | EF-Core-Provider | Aspire-AppHost | Geeignet für |
|---|---|---|---|
| `Postgres` (Standard) | Npgsql | `AddCoworkeeApp` startet einen Postgres-Container | alles, Produktion |
| `SqlServer` | Microsoft.EntityFrameworkCore.SqlServer | `options.UseSqlServer()`, ein SQL-Server-Container | Firmen mit SQL Server oder Azure SQL |
| `Sqlite` | Microsoft.EntityFrameworkCore.Sqlite | `options.UseSqlite()`, die Datei `.data/<name>.db` | Demos, Prototypen, ein Rechner |

Der AppHost setzt diesen Wert bei jedem Dienst, zusammen mit dem Connection-String. Anderswo (Tests, eigenes Hosting) setzt du sie wie jeden anderen Konfigurationswert. `coworkee new --database sqlServer` schreibt den Aufruf im AppHost und legt die erste Migration für diesen Provider an.

Was sich je nach Provider unterscheidet, steckt hinter kleinen Schnittstellen in `Coworkee.Infrastructure`. In der App musst du dafür nichts tun:

| Teil | Postgres | SQL Server | SQLite |
|---|---|---|---|
| `IHasConcurrencyToken.Version` | `xmin` | Spalte, bei jedem Update hochgezählt | Spalte, bei jedem Update hochgezählt |
| `HasColumnType("jsonb")` | `jsonb` | `nvarchar(max)` | `TEXT` |
| Outbox-Stapel | `FOR UPDATE SKIP LOCKED` | `UPDLOCK, READPAST` | einfache Abfrage, keine Zeilensperren |
| `IDistributedLock` | Advisory Lock | `sp_getapplock` | Dateisperre im Temp-Ordner (ein Rechner) |
| Hintergrundjobs | Hangfire.PostgreSql | Hangfire.SqlServer | Hangfire.InMemory, jeder Prozess hat seinen eigenen Job-Server |
| Textvergleich | Groß-/Kleinschreibung zählt | Groß-/Kleinschreibung zählt (`Latin1_General_100_CS_AS` auf jeder Textspalte) | Groß-/Kleinschreibung zählt (`=`) |
| Pflicht-Listen (`List<string>`, `List<Guid>`) | Array-Spalte (`text[]`, `uuid[]`) mit dem Standard `'{}'` | JSON-Text, eine neue Spalte füllt vorhandene Zeilen mit `[]` | JSON-Text, wie SQL Server |

Diese Grenzen solltest du kennen:

- **Migrationen gehören zu einem Provider.** Eine App behält die Migrationen des Providers, mit dem sie angelegt wurde. Zum Wechseln löschst du `Migrations` und führst `coworkee migrations add Initial` erneut aus. Soll eine App mehrere Provider bedienen, folge der EF-Core-Anleitung [Migrations with multiple providers](https://learn.microsoft.com/ef/core/managing-schemas/migrations/providers) mit einer Migrations-Assembly pro Provider.
- **[Datenbank-Backups](../modules/backups.md) brauchen Postgres oder SQL Server.** Das Template lässt das Modul bei SQLite weg.
- **SQLite** erlaubt nur einen Schreiber zur selben Zeit. Hintergrundjobs liegen im Speicher, eingereihte und verzögerte Jobs gehen beim Neustart also verloren. SQLite speichert `DateTimeOffset` als Zahl und `decimal` als `double`, prüft `HasMaxLength` nicht und kennt keine Schemas (Tabellen verlieren ihr Präfix `cw.`). Es ist für die Entwicklung und kleine Installationen auf einem einzelnen Rechner gedacht.
- MySQL und MariaDB werden nicht angeboten: Pomelo, der übliche Provider, hat noch kein Release für EF Core 10.

## Basisklassen und Marker

| Typ | Liefert |
|---|---|
| `Entity` | `Id`, eine GUID Version 7, beim Erzeugen gesetzt |
| `AuditedEntity` / `AuditedAggregateRoot` | `CreatedAt`, `CreatedBy`, `ModifiedAt`, `ModifiedBy`, beim Speichern gefüllt |
| `AggregateRoot` | `Raise(IDomainEvent)` für die Outbox |
| `IMultiTenant` | Abfragefilter auf den aktuellen Mandanten, `TenantId` beim Anlegen gesetzt |
| `ISoftDelete` | `Remove` markiert die Zeile als gelöscht; Abfragen blenden sie aus |
| `IHasConcurrencyToken` | optimistische Nebenläufigkeit über eine `Version`-Spalte |
| `IVersioned` | speichert pro Revision einen Snapshot für die Ansicht der Versionshistorie |
| `[Realtime(permission)]` | meldet Anlegen, Ändern und Löschen an SignalR-Clients mit der Berechtigung |
| `[NotAudited]`, `[Sensitive]` | nimmt einen Typ oder ein Feld aus dem Audit-Log heraus oder protokolliert ein Feld maskiert |

## Audit

Jede Änderung an einer auditierten Entity wird Feld für Feld mit Benutzer, Zeitpunkt sowie altem und neuem Wert gespeichert. Die Admin-Oberfläche zeigt die Änderungen pro Entity (`AuditTimeline`) und insgesamt (Seite Audit-Log).

Ergänzt dein Interceptor beim Speichern Zeilen, registriere ihn als `IPreparingInterceptor` (`services.AddScoped<IPreparingInterceptor, MyDefaults>()`) statt als `IInterceptor`. Er läuft dann vor den eingebauten, und seine Zeilen bekommen ebenfalls Mandanten- und Auditfelder, Audit-Einträge, Historie sowie Outbox-, Realtime- und Webhook-Nachrichten. Das Identity-Modul ergänzt so die Standardrollen und die Standardgruppe eines neuen Benutzers.

## Mandanten und aktueller Benutzer

`ICurrentUser` enthält Benutzer-ID, Mandanten-ID und Berechtigungen des Requests. Hintergrundjobs und die Outbox laufen als der Benutzer, der sie ausgelöst hat. Um als jemand anderes zu handeln, etwa in einem Seed, öffnest du einen Scope:

```csharp
using (CurrentUserScope.Begin(new ImpersonatedUser(adminId, tenantId)))
{
    // Abfragen und Anlegen laufen als dieser Benutzer und Mandant
}
```

## Externe Datenbanken

Eine App kann auch eine Datenbank lesen und schreiben, die ihr nicht gehört, etwa die Datenbank eines anderen Teams mit eigenem Schema. Bilde sie in einem einfachen `DbContext` ab, nicht in einem `CoworkeeDbContext`, denn der brächte die Tabellen und Konventionen der Bibliothek mit. Registriere ihn wie üblich und mach ihn Coworkee bekannt:

```csharp title="MyApp.Shipping/ShippingModule.cs"
services.AddDbContextPool<ShippingDbContext>(options => options.UseSqlServer(configuration.GetConnectionString("Shipping")));
services.AddCoworkeeExternalDbContext<ShippingDbContext>();
services.AddODataEntity<Shipment>("Shipments", ShippingPermissions.Shipments.View);
services.AddScoped<IODataEntityFilter<Shipment>, ShipmentsOfMyCustomers>();
```

- OData-Sets, Zeilenfilter, globale Suche, Export, Berichte und Client-Entities lesen jede Entity aus dem Context, der sie abbildet.
- Handler lassen sich den externen Context injizieren und ändern ihn. Die Unit of Work speichert zuerst die externen Contexts, die Änderungen haben, dann den Context der App. Eine Transaktion über beide Datenbanken gibt es nicht: Scheitert das Speichern im Context der App, bleiben die externen Änderungen gespeichert.
- Migrationen, Audit-Log, Verlauf, Soft Delete, Mandantenfilter, `[Realtime]`, Webhooks, Workflows und die Outbox funktionieren nur mit dem Context der App.
- Zeilen eines externen Contexts haben keinen Mandanten, also entscheidet ein Zeilenfilter, wer was sieht. Eine externe Entity braucht ihr OData-Set, bevor Anhänge oder Kommentare ihre Zeilen öffnen dürfen.
- Eine Abfrage kann nicht zwei Datenbanken lesen. Hängt ein Zeilenfilter auf einem externen Set von Daten der App ab (Gruppen, Kunden), lade diese IDs zuerst und übergib sie als Liste: `var codes = await db.Set<OrgCode>().Where(...).Select(c => c.Code).ToListAsync(); return query.Where(s => EF.Parameter(codes).Contains(s.OrgCode));`.
- Kind-Filter (`AddODataChildFilter`) brauchen Kind und Elternteil in derselben Datenbank. Berechnete OData-Eigenschaften mit `ComputedQueryRoot` funktionieren nur mit dem Context der App, [berechnete Eigenschaften](../web/odata.md#berechnete-eigenschaften) über die eigenen Spalten der Zeile dagegen auch auf externen Sets.
- Tags an externen Datensätzen vergleichen deren IDs als eine Liste, und Anhänge externer Datensätze werden nicht aufgeräumt, wenn der Datensatz verschwindet.
- Jedes Speichern erzeugt die registrierten externen Contexts, um nach Änderungen zu suchen. Registriere also nur Contexts, die die App über Coworkee schreibt oder liest.
- Client-Entities brauchen die Datumsspalten der externen Tabelle (`ChangedAt` in den [Einstellungen](../ui/client-entities.md#schritt-2-einstellungen-optional)). Ohne sie wird ein Set bei jeder Aktualisierung komplett heruntergeladen. Erhöhe `Overlap`, wenn ein anderes System die Datumswerte mit eigener Uhr schreibt oder erst lange nach dem Setzen committet.

Die Anleitung [Auf einer bestehenden Datenbank aufbauen](../guides/existing-database.md) geht das ganze Muster Schritt für Schritt durch, vom Context über lokale Kopien und Watches bis zu Alarmen und Webhooks.

## Migrationen und Seed

Migrationen liegen im Infrastruktur-Projekt und werden für dessen Datenbank-Provider erstellt:

```bash
dotnet ef migrations add AddOrders --project src/MyApp.Infrastructure
```

Ein kleiner Host wendet sie an. Im Template legt dieser Migrationsdienst auch die Seed-Daten an:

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

`AddCoworkeeMigrations` (`Coworkee.Identity.Setup`) plant den Lauf und `RunCoworkeeMigrationsAsync` führt ihn aus, mit Exit-Code 0 oder 1:

1. Er migriert die Datenbank. Solange der Server noch keine Verbindungen annimmt, versucht er es alle 3 Sekunden erneut (`Migrations:Attempts`, Standard 20, oder `options.Attempts`). Gruppen ohne `Code`-Pfad bekommen ihren.
2. Er legt die Seed-Daten an, je nach Konfiguration:
    - Mit einem ersten Administrator aus den Deploy-Parametern (`Coworkee:InitialAdmin`, siehe [Setup-Assistent oder Seed](../security/authentication.md#setup-assistent-oder-seed)) läuft `DeploymentSeed` mit diesem Administrator.
    - Sonst läuft in der Development-Umgebung `DevelopmentSeed`, danach `SyncDevelopmentUsersAsync`. Für andere Umgebungen entscheidet das `options.DevelopmentUsers`.
    - Sonst wird nichts angelegt, und du richtest das System auf der Setup-Seite mit ihrem Token ein.
3. Er führt die [Seed-Contributors](#seed-contributors) der App und ihrer Module aus, auch wenn Schritt 2 nichts getan hat.
4. Er führt `options.AfterSeed` aus, falls gesetzt. Seed-Contributors sind die bessere Wahl.
5. Er gleicht ein deploytes Keycloak ab (`ReconcileKeycloakRealmAsync`).
6. Er verwirft die zwischengespeicherten Berechtigungen, Einstellungen und Features laufender Dienste (mit Redis auf jeder Instanz), damit ein erneuter Lauf gegen eine laufende App oder ein Rolling Deployment sofort wirkt.

Außerdem baut es den Container mit den Produktions-Standards. Ein lokaler Lauf ist Development, und dort würde die Prüfung der Scopes an den MVC-Diensten von OData scheitern, weil dieser Host keine Web-Umgebung hat.

`AddCoworkeeIdentitySeed` ersetzt den Setup-Assistenten. Es legt einmalig den Standard-Mandanten, den Administrator, Rollen mit ihren Berechtigungen, weitere Benutzer und systemweite Einstellungen an (`seed.Settings["Theme.Mode"] = "dark"`). `ISetupStep`-Implementierungen laufen im selben Setup (hier oder im Setup-Assistenten) als Administrator; für Daten der App nimmst du besser Seed-Contributors.

`SyncDevelopmentUsersAsync` hält eine bestehende Datenbank auf dem Stand des Seeds. Es läuft nur in der Development-Umgebung oder mit `Coworkee:Identity:SyncDevelopmentUsers`, das der Aspire-AppHost für die Migrationen eines lokalen Laufs setzt:

- Fehlende Benutzer und Rollen kommen dazu.
- Seed-Benutzer bekommen die Rollen, die seitdem im Seed ergänzt wurden, und Seed-Rollen die ergänzten Berechtigungen.
- Seed-Benutzer mit einem anderen Passwort bekommen wieder das aus dem Seed.
- Andere Benutzer, Rollen und Berechtigungen bleiben, wie sie sind. Entfernt wird nichts.

Siehe [Anmeldung](../security/authentication.md#setup-assistent-oder-seed).

`options.SyncRolesInDeployments = true` macht dasselbe für die Rollen in Deployments. Bei jedem Lauf kommen die Rollen von `DeploymentSeed` und ihre Berechtigungen in den Standard-Mandanten, auch wenn die Datenbank früher oder im Browser eingerichtet wurde. `DeploymentSeed` wird dann mit einem Platzhalter-Administrator aufgerufen, nur um seine Rollen zu lesen. Fehlende Rollen und Berechtigungen kommen dazu, entfernt wird nichts, Benutzer und Passwörter bleiben unberührt. Die Option ist standardmäßig aus und läuft vor den anderen Seed-Contributors.

### Seed-Contributors

Für Daten, die jede Datenbank braucht (Stammdaten, Tags, Einstellungen eines Moduls), und für Änderungen an den Konten aus dem Seed schreibst du einen `ISeedContributor` (`Coworkee.Application.Setup`). Das ist eine Klasse mit injizierten Diensten wie jede andere:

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

`coworkee seed add StandardTags --module Sales` erzeugt so eine Klasse (siehe [CLI](../getting-started/cli.md)). `[RegisterAs]` wirkt in den Modulen und im Migrationsprojekt (`AddCoworkeeMigrations` durchsucht es mit); `services.AddTransient<ISeedContributor, StandardTagsSeed>()` funktioniert überall.

| Member | Standard | |
|---|---|---|
| `SeedAsync(SeedContext, CancellationToken)` | | `context.TenantId` (null bei `Host`), `context.IsDevelopment`, `context.IsNew` |
| `Order` | 0 | Der kleinste Wert läuft zuerst, gleiche Werte nach Typname. Jeder Contributor läuft für alle Mandanten, bevor der nächste beginnt |
| `Environments` | `Always` | `Development` (ein Lauf, der die Demo-Benutzer anlegt; auch ohne Development-Seed, wenn die Development-Umgebung oder `options.DevelopmentUsers` es vorgibt) oder `Deployment` |
| `Target` | `EachTenant` | einmal für jeden Mandanten, auch inaktive, wobei dieser Mandant gesetzt ist; oder `Host`: einmal pro Lauf ohne Mandant |
| `Required` | true | bei `false` wird ein Fehler als Warnung protokolliert und der Lauf geht weiter |

Jeder Aufruf läuft in einem eigenen DI-Scope und einer eigenen Datenbank-Transaktion, im Mandanten des Aufrufs und als das System mit allen Berechtigungen (`SystemActor`). Das bedeutet:

- Requests mit `[RequiresPermission]` gehen durch, und `IMultiTenant`-Zeilen bekommen den Mandanten.
- Das Audit-Log zeigt "system", und `CreatedBy` bleibt leer.
- `UserManager`, die Commands des Dispatchers und alles, was der Contributor ungespeichert lässt, werden in der Transaktion geschrieben. Der Runner speichert am Ende.
- Braucht ein Seed eine Person als Besitzer, öffne um diesen Teil `CurrentUserScope.Begin(new ImpersonatedUser(userId, tenantId))`.
- Das System ist in keiner Gruppe Mitglied. Übergib Gruppen-IDs ausdrücklich oder lies mit `IgnoreQueryFilters()`.
- Andere Datenbanken (externe DbContexts) und der Blob-Speicher gehören nicht zur Transaktion. Schreibvorgänge dort müssen für sich idempotent sein.

**Jeder Lauf, also idempotent.** Ein Contributor läuft bei jedem Migrationslauf. Lies deshalb, was es schon gibt, und ergänze oder ändere nur, was fehlt. Eine Änderung an einem Seed (ein neuer Tag, eine neue Berechtigung) erreicht jede Datenbank mit dem nächsten Lauf. Datensätze, die den Benutzern gehören (Beispieldatensätze), stellst du unter `if (!context.IsNew) return;`, damit sie nach dem Löschen nicht zurückkommen. `IsNew` ist true in dem Lauf, dessen Identity-Seed das System eingerichtet hat, und für einen gerade eingerichteten Mandanten. Coworkee hält nicht fest, welche Seeds gelaufen sind. Wie ein Schritt nur einmal läuft, steht im nächsten Absatz.

**Nur einmal.** Manche Schritte dürfen sich nicht wiederholen, etwa eine einmalig vergebene Berechtigung oder eine Datenmigration, die Benutzer rückgängig machen dürfen. Sichere sie mit `ClaimOnceAsync` (`Coworkee.Settings`) ab. Es liefert beim ersten Mal je Mandant true (`null`: Host) und legt eine Marker-Einstellung an, die der Runner mit dem Rest speichert. Jeder spätere Lauf und ein zweiter Aufruf vor dem Speichern bekommen false. Ein vorhandener Marker gilt als erledigt, egal welchen Wert er hat.

```csharp
public async Task SeedAsync(SeedContext context, CancellationToken cancellationToken)
{
    if (!await db.ClaimOnceAsync(context.TenantId, "MyApp.Seed.Step", cancellationToken)) return;
    // läuft einmal je Mandant
}
```

**Fehler.** Schlägt ein Pflicht-Contributor fehl, wird seine Transaktion zurückgerollt, das Log nennt Contributor und Mandant, und der Lauf endet mit Exit-Code 1. Die Dienste eines Deployments starten deshalb nicht gegen eine halb befüllte Datenbank. Spätere Contributors laufen nicht, weil sie auf ihm aufbauen könnten.

**Wo sie laufen.**

| Contributor | Migrationslauf (jeder Lauf) | Setup-Assistent, neuer Mandant (`POST /api/v1/tenants`) |
|---|---|---|
| in einem Modul, `EachTenant` | für jeden Mandanten | in der API, für den neuen Mandanten, im Hintergrund nach dem Commit (`IsNew` true) |
| in einem Modul, `Host` | einmal | nein |
| im Migrationsprojekt | ja | nein, die API lädt dieses Projekt nicht |
| `SyncRolesInDeployments` | Deployments | nein |

Für einen zur Laufzeit eingerichteten Mandanten führt die API die Contributors über die Outbox aus (`TenantSeedRequested`, auch über `tenant.RequestSeed()`). Der Outbox-Prozessor der API startet sie, sobald das Setup oder der neue Mandant committet ist. `IsDevelopment` richtet sich dann nach der Development-Umgebung der API.

Schlägt dort etwas fehl, wird es als Fehler protokolliert und nicht wiederholt, denn eine Wiederholung würde auch das noch einmal ausführen, was `IsNew` schützt. Der nächste Migrationslauf (ein Deployment, *Re-run migrations* im Aspire-Dashboard, `coworkee db seed`) holt alles nach, außer den Teilen unter `IsNew`. Contributors im Migrationsprojekt erreichen solche Mandanten erst mit diesem nächsten Lauf.

Schreibvorgänge eines Seeds senden Realtime-Nachrichten und Outbox-Events wie jedes andere Speichern. Der Outbox-Prozessor der API stellt sie zu, sobald er läuft. Überschneiden sich zwei Migrationsläufe (eine Wiederholung des Jobs), läuft jeder Seed zweimal. Mit idempotenten Seeds und eindeutigen Indizes ändert der zweite Lauf dann nichts, oder er schlägt fehl und wird zurückgerollt.

**Testen.** `services.RunSeedContributorAsync<T>(new SeedContext(tenantId, IsDevelopment: true, IsNew: true))` führt einen Contributor so aus wie die Migrationen, auch einen, den der Host nicht registriert (siehe [Testen](../testing.md)).
