# Dynamische Entitäten

`Coworkee.DynamicEntities` (Server) und `Coworkee.Client.Blazor.DynamicEntities` (Client) lassen Administratoren neue Arten von Datensätzen anlegen, während die App läuft: Kunden, Umzüge, Fälle, Geräte. Ein **Schema** hat Gruppen und typisierte Eigenschaften; veröffentlicht ist es ein Entity Set wie eines in C#: eigene Tabelle, OData mit Filtern, Sortierung, Facetten und Export, Berechtigungen pro Schema, Mandanten, Änderungsprotokoll, Echtzeit, Import, eine Listenseite, ein Bearbeiten-Dialog und eine Seite pro Datensatz. Schemas haben Versionen, Datensätze behalten die Version, mit der sie gespeichert wurden, und ein Datensatz kann zu einem anderen **gehören** (ein Umzug zu seinem Kunden); die Seite des Besitzers zeigt, was zu ihm gehört.

Gedacht für Daten, die die Benutzer der App selbst gestalten und die sonst auf ein Release warten würden. Daten mit eigener Logik (Workflows, Berechnungen im Code, Anbindungen) bleiben kompilierte Entitäten; beide leben nebeneinander, und Code liest und schreibt dynamische Datensätze über [eine typisierte API](#entwickler-api).

![Die Schemas einer App: Titel, Schlüssel, Entity Set, Version, Datensätze, aus dem Code](../assets/screenshots/dynamic-entities-schemas-light.webp){ .shot loading=lazy }

## Einschalten

- **Neue App:** `coworkee new MyApp --dynamic-entities` (braucht die [Dateien](files.md), standardmäßig an; *Everything* enthält es). Mit Beispielen (Standard) bekommt die App auch die [Demo-Schemas](#der-demo-inhalt).
- **Bestehende App:** `coworkee add files dynamicEntities` (oder `coworkee add dynamicEntities`, wenn die Dateien an sind) fügt die Pakete, das Modul, die Client-Registrierung und die Router-Assembly hinzu, dazu die Migration `AddDynamicEntities`.
- **Von Hand:**

```csharp
// API und Migrationen: Tabellen, Endpunkte, Berechtigungen, die Laufzeit, die veröffentlichte Schemas zu Entity Sets macht
[DependsOn(typeof(CoworkeeDynamicEntitiesModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

```csharp
// WebAssembly-Client: Listen unter /data/{Set}, die Datensatzseiten, die Schema-Verwaltung, Navigationseinträge
builder.Services.AddCoworkeeDynamicEntities(baseAddress);
```

`typeof(Coworkee.Client.Blazor.DynamicEntities.DynamicEntitiesClientExtensions).Assembly` zu den Assemblies des Routers hinzufügen (in `Routes.razor` und in `AddAdditionalAssemblies` des Web-Hosts), dann eine Migration: Sie bringt die Kerntabellen `cw.DynamicSchemas`, `cw.DynamicSchemaVersions`, `cw.DynamicEntityStates` und `cw.DynamicSchemaJobs`. Die Tabellen der Datensätze gehören nicht zu den Migrationen: Das Veröffentlichen eines Schemas legt sie im Datenbankschema `dyn` an und ändert sie.

## Schemas, Eigenschaften und Gruppen

*Administration → System → Schemas* (`DynamicEntities.Schemas.Manage`, nur Host) listet die Schemas mit Titel, Schlüssel, Entity Set, Version, Anzahl der Datensätze und einem Chip für Entwurf, archiviert oder aus dem Code; dort werden Schemas angelegt, importiert, exportiert, archiviert und wiederhergestellt. Schemas gelten einmal pro Installation; ihre Datensätze gehören dem jeweiligen Mandanten.

Ein Schema hat einen **Schlüssel** (`Move`, auch der Name seines Datensatztyps und seiner Berechtigungen), ein **Entity Set** (`Moves`, das OData-Set und die Adresse `/data/Moves`), Titel pro Sprache, ein Icon, eine Anzeigevorlage (`{{Number}} - {{Customer.Name}}`, der Text, der in Verweisen, Suchen und Titeln für einen Datensatz steht), einen Gruppierungsstil (eine Linie, Tabs oder Dock-Panels für Bearbeiten-Dialog und Datensatzseite), einen Berechtigungsmodus, die Mandanten, auf die es beschränkt ist, und ob es in der Navigation erscheint.

![Der Editor eines Schemas aus dem Code: der Hinweis, die Statusleiste, Gruppen mit ihren Eigenschaften](../assets/screenshots/dynamic-entities-editor-light.webp){ .shot loading=lazy }

Eigenschaften liegen in Gruppen und werden innerhalb und zwischen ihnen gezogen. Pro Eigenschaft: Name (nach dem Veröffentlichen fest), Typ, Titel und Beschreibungen pro Sprache, Gruppe, Pflicht (blockiert oder warnt nur), Standardwert, eindeutig, indiziert, Minimum, Maximum, Länge, Muster, in der Liste und im Dialog sichtbar, Facette (aus, Werte, Bereich), durchsuchbar, sensibel (im Änderungsprotokoll maskiert) und optional eine Lese- und eine Schreibberechtigung.

![Der Eigenschaften-Dialog: Name, Typ, Titel, Regeln](../assets/screenshots/dynamic-entities-property-dark.webp){ .shot loading=lazy }

| Typ | Member des Datensatztyps | Spalte |
|---|---|---|
| Text | `string` | Text, 450 Zeichen (`MaxLength` begrenzt Werte, nicht die Spalte) |
| LongText | `string` | Text ohne Grenze |
| Email, Url, Phone | `string` | 320, 2.000 und 50 Zeichen, das Format wird geprüft |
| Choice | `string` | 100 Zeichen; die Auswahlwerte und ihre Titel pro Sprache stehen im Schema |
| Number | `decimal?` | decimal (28, 8) |
| Integer | `long?` | bigint |
| Money | `decimal?` Betrag und `string` `<Name>Currency` | decimal (28, 8) und 3 Zeichen |
| Date | `DateOnly?` | date |
| DateTime | `DateTimeOffset?` | timestamp mit Zeitzone |
| Boolean | `bool?` | boolean |
| Reference | `Guid?` `<Name>Id`, dazu die Navigation `<Name>`, wenn das Ziel ein Schema ist | uuid; keine bei „gehört zu" (der Schlüssel ist `OwnerId`) |
| Files | keins | keine |

Jede Spalte ist nullable: Pflicht, Bereiche und Muster sind Regeln der Version des Datensatzes, nicht der Datenbank. Eine umbenannte Eigenschaft behält ihre Spalte; ein neuer Typ fügt eine Spalte hinzu (`<Name>_2`), und das Veröffentlichen kann die Werte umwandeln.

## Versionen

Änderungen landen in einem **Entwurf**; die Statusleiste sagt, ob es keine gibt, ob nur kosmetische Änderungen live gingen oder ob der Entwurf veröffentlicht werden muss.

- **Kosmetische Änderungen** (Titel, Beschreibungen, Reihenfolge, Gruppen, Anzeigeoptionen) ändern sofort die aktuelle Version; kein neuer Typ, keine neuen Spalten.
- **Veröffentlichen** zeigt zuerst eine Vorschau: die Änderungen nach Art, neue Spalten, pro umtypisierter Eigenschaft wie viele Werte sich umwandeln und Beispiele der übrigen (mit dem Schalter *Werte umwandeln*), die Anzahl der Datensätze und Probleme, die es verhindern (etwa Duplikate bei neuem *eindeutig*). Veröffentlichen schreibt die nächste Version, ändert die Tabelle in einer Transaktion und gibt jedem Replikat das neue Entity Set ohne Neustart; offene Listen des Sets bekommen die neuen Spalten binnen Sekunden.
- **Datensätze behalten ihre Version.** Ein mit Version 1 gespeicherter Datensatz öffnet mit den Eigenschaften von Version 1, bis er **angehoben** wird: Die Datensatzseite hat *Version anheben* mit einer Vorschau der Änderungen; ein Datensatz, der zu einem anderen gehört, wird mit seinem Besitzer angehoben, ebenso alles unter einem Datensatz. Ein Datensatz, den die neue Version ablehnt (ihm fehlt ein neuer Pflichtwert), bleibt auf seiner Version und sagt warum.
- Tab **Versionen**: jede Version mit Autor, Zeit und Notiz, verglichen mit der davor.
- **Ungenutzte Spalten entfernen** (Menü): Spalten, die keine genutzte Version mehr braucht (eine entfernte Eigenschaft und kein Datensatz auf einer alten Version), werden nach einer Bestätigung als Job gelöscht.
- **Archivieren** blendet ein Schema und seine Datensätze für Benutzer aus; *Wiederherstellen* bringt beides zurück.

![Die Vorschau beim Veröffentlichen: Änderungen, neue Spalten, Datensätze](../assets/screenshots/dynamic-entities-publish-light.webp){ .shot loading=lazy }

![Versionen im Vergleich mit der vorherigen](../assets/screenshots/dynamic-entities-versions-dark.webp){ .shot loading=lazy }

Anheben, Umwandeln und Spalten entfernen laufen als Jobs (`cw.DynamicSchemaJobs`), aufgelistet im Tab *Jobs* des Schemas.

## Verweise und „gehört zu"

Eine Reference-Eigenschaft zeigt auf ein Schema oder auf ein kompiliertes, für OData registriertes Entity Set (etwa Benutzer). Der Bearbeiten-Dialog wählt das Ziel mit einer Suche nach seinem Titel; Listen zeigen den Titel. Bei einem Schema als Ziel hat der Datensatztyp eine Navigationseigenschaft, also funktionieren `$expand=Customer` und `{{Customer.Name}}` in einer Anzeigevorlage; ein kompiliertes Ziel ist ein Schlüssel mit einer Titelsuche (`GET /api/v1/dynamic/lookup/{target}`).

Ein Verweis eines Schemas kann als **gehört zu** markiert werden:

- Die Seite des Besitzers zeigt einen Tab pro Schema, das zu ihm gehört, mit der normalen Tabelle, gefiltert auf den Besitzer, und legt dort neue Datensätze mit gesetztem Besitzer an;
- Löschen des Besitzers löscht, was zu ihm gehört (weich), auf jeder Ebene;
- die Version eines Kindes folgt seinem Besitzer (Anheben des Besitzers hebt seine Kinder an);
- mit dem Berechtigungsmodus **Owner** hat das Kind-Schema keine eigenen Berechtigungen: Wer einen Besitzer sieht, sieht seine Kinder, Bearbeiten am Besitzer erlaubt, sie zu bearbeiten, und Datenfilter des Besitzers gelten.

Schemas, die mit einem einfachen Verweis auf den Datensatz zeigen, bekommen ebenfalls einen Tab, betitelt mit Set und Eigenschaft (*Moves (Helper)*).

![Ein Kunde mit seinen Umzügen in einem Tab, und Version anheben](../assets/screenshots/dynamic-entities-detail-light.webp){ .shot loading=lazy }

## Datensätze

Jedes veröffentlichte Schema bekommt eine Liste unter `/data/{Set}` (`CoworkeeDataTable`: Spalten der Eigenschaften, die in der Liste stehen, Suche über die durchsuchbaren Texte, Facetten, Sortierung, Export, Import), einen Dialog zum Anlegen und Bearbeiten und eine Seite pro Datensatz (`/data/{Set}/{id}`) mit den Gruppen als Tabs, Linie oder Dock-Panels und einem Tab pro Set, das zu ihm gehört oder auf ihn verweist; der offene Tab steht in der Adresse (`?tab=`). Listen und Seiten aktualisieren sich, wenn jemand anderes einen Datensatz ändert.

![Die Liste der Demo-Kunden](../assets/screenshots/dynamic-entities-list-light.webp){ .shot loading=lazy }

![Der Bearbeiten-Dialog eines Kunden mit den Gruppen als Tabs](../assets/screenshots/dynamic-entities-dialog-light.webp){ .shot loading=lazy }

Die Datensatzseite hat außerdem einen Tab pro Files-Eigenschaft mit den Anhängen dieses Slots (hochladen, ansehen, löschen mit Bearbeiten), einen Tab *Verlauf* mit jeder Änderung und dem Wiederherstellen eines früheren Stands (mit der Schema-Einstellung *Verlauf* und `Audit.View`) und *Herunterladen als…* mit den Dokumentvorlagen des Sets (mit der Schema-Einstellung *Dokumente* und dem Pdf-Modul).

![Der Tab Unterlagen eines Umzugs: ein Grundriss und eine Inventarliste angehängt](../assets/screenshots/dynamic-entities-files-light.webp){ .shot loading=lazy }

![Der Verlauf eines Umzugs: Status, Volumen und Notizen geändert, jeweils mit Autor und Zeit](../assets/screenshots/dynamic-entities-history-dark.webp){ .shot loading=lazy }

![Herunterladen als…: die Vorlagen Move sheet und Record sheet als PDF, Word oder HTML](../assets/screenshots/dynamic-entities-documents-light.webp){ .shot loading=lazy }

Die REST-Endpunkte sind `POST /api/v1/dynamic/{set}`, `GET|PUT|DELETE /api/v1/dynamic/{set}/{id}` (`PUT` mit `?concurrencyToken=`), `GET .../{id}/raise-preview`, `POST .../{id}/raise` und `GET .../{id}/related`; gelesen wird über OData (`/odata/{Set}`).

## Berechtigungen und Mandanten

Jedes Schema definiert `Dynamic.<Key>.View`, `.Create`, `.Edit`, `.Delete`, `.Import` und `.Export` (`DynamicEntitiesPermissions.View("Move")`), im Rollen-Editor unter *Dynamic entities* mit dem Titel des Schemas. Administratoren haben sie über die Systemrolle *Admin*. Eine Eigenschaft kann eine eigene Leseberechtigung (ohne sie ist der Wert in Listen, Dialogen und OData verborgen) und Schreibberechtigung nennen. Mit dem Berechtigungsmodus *Owner* nutzt ein Schema die des Schemas, das sein „gehört zu" nennt.

Datensätze gehören einem Mandanten (`TenantId`, der Abfragefilter des Mandanten); ein Schema kann auf ausgewählte Mandanten beschränkt werden. [Datenfilter](../features/data-filters.md) gelten für dynamische Sets wie für kompilierte.

## Was heute mit dynamischen Sets geht

| Funktion | Dynamische Sets |
|---|---|
| OData (`$filter`, `$orderby`, `$select`, `$expand` von Schema-Verweisen, `$count`) | ja |
| Facetten (Werte, Bereich; ein Verweis oder "gehört zu" zählt nach der Anzeige des Ziels) und Listensuche (`$search` über durchsuchbare Texte) | ja: die Einstellung *Facette* einer Eigenschaft gehört zum Datensatztyp, eine Änderung veröffentlicht einen neuen Typ |
| Export und Import von Datensätzen (Datentransfer) | ja, mit den Import- und Export-Berechtigungen des Sets |
| Echtzeit (Listen und Datensatzseiten aktualisieren sich) | ja |
| Änderungsprotokoll und [Verlauf](auditing.md) (Änderungen erfasst, sensible Werte maskiert, Wiederherstellen eines früheren Stands) | ja, mit der Einstellung *Verlauf* des Schemas: die Datensatzseite hat einen Tab *Verlauf* für Benutzer mit `Audit.View`; Wiederherstellen ist eine Bearbeitung (Bearbeiten-Berechtigung des Sets, Version und Regeln des Datensatzes) |
| [Berichte](reporting.md) | ja: der Berichtsdesigner bietet veröffentlichte Sets als Quellen an |
| [Webhooks](webhooks.md), [Alarme](alerts.md) | ja, mit `AddAllEntities()`: Ereignisse `<set>.created/updated/deleted` (die Einstellung *Webhooks* des Schemas schaltet sie ab) und Regeln über das Set |
| Export und Löschung personenbezogener Daten | die Versionen, die ein Benutzer veröffentlicht hat, und die Jobs, die er gestartet hat; Werte in Datensätzen sind Daten des Mandanten |
| [Globale Suche](search.md) | ja, mit der Einstellung *Suche* des Schemas: die Anzeige (oder der erste durchsuchbare Text) ist der Titel des Treffers, ein Treffer öffnet die Liste |
| Files-Eigenschaft | ja: ein [Anhang](attachments.md)-Platz pro Files-Eigenschaft und ein Tab auf der Datensatzseite; sichtbar für alle, die den Datensatz sehen, änderbar mit Bearbeiten |
| Dokumente aus Vorlagen | ja, mit der Einstellung *Dokumente* des Schemas: Datensatzseite und Liste bieten *Herunterladen als…*, wenn das Pdf-Modul an ist |
| Kommentare, Tags | nein |

## Entwickler-API

`IDynamicEntities` (scoped) liest und schreibt Datensätze aus dem Code der App, als der aktuelle Benutzer:

```csharp
var moves = dynamicEntities.Set("Moves");                       // das Entity Set oder der Schlüssel des Schemas
var move = await moves.FindAsync(id);                            // null, wenn der Benutzer ihn nicht sehen darf
var number = move!.GetValue<string>("Number");
await moves.UpdateAsync(id, r => r.SetValue("Status", "Done")); // sendet nur, was sich geändert hat
var created = await moves.CreateAsync(new { Number = "M-2", Customer = customerId, Price = 900m, PriceCurrency = "EUR" });
await moves.DeleteAsync(created);

var open = await moves.Query().Where("Status == @0", "Open").OrderBy("Number desc").Take(10).ToListAsync();

public sealed record Move(string Number, DateOnly? Date, decimal? Volume);
var big = await dynamicEntities.Set<Move>("Moves").Query().Where(m => m.Volume > 10).ToListAsync();   // läuft als SQL

dynamic d = move.AsDynamic();                                    // d.Number, d.Status = "Done"
var values = DynamicRecords.From(dynamicEntities.Schema("Moves")!, someObjectOrDictionaryOrJson);
```

- **Wer handelt:** in einem Request der angemeldete Benutzer; in einem Seed-Contributor das System mit allen Berechtigungen im Mandanten des Seeds; in einem Hintergrundjob Benutzer und Mandant des Jobs. Lesen braucht View und sieht, was dieser Benutzer sieht (Mandant, Datenfilter, „gehört zu"). Schreiben geht über die Datensatz-Commands: die Regeln der Version des Datensatzes, die Berechtigungen des Sets, Änderungsprotokoll, Echtzeit, Webhooks. Ein abgelehntes Schreiben wirft `DynamicRecordException` mit den Fehlern (`Errors[0].Code`, etwa `dynamic.required`, `auth.forbidden`, `dynamic.set_not_found`).
- **`Where(string)`** ist System.Linq.Dynamic.Core über die Member des Datensatztyps: ein Verweis ist sein Schlüssel (`CustomerId`), die Währung von Geld `PriceCurrency`.
- **Typisierte Sichten** (`Set<T>`) ordnen die Eigenschaften von `T` oder die Parameter seines Konstruktors nach Namen zu; die erste Nutzung wirft `InvalidOperationException` mit jedem Member, das dem Schema fehlt oder dessen Typ nicht passt.
- **`Schema(keyOrSet)`** liefert das Schema, wie dieser Host es bedient.

### Schemas im Code deklarieren

```csharp
public override void ConfigureServices(ModuleServiceContext context) => context.Services.AddDynamicEntities(o => o
    .Schema("Customer", s =>
    {
        s.EntitySet("Customers").Title("en", "Customer").Title("de", "Kunde").DisplayTemplate("{{Name}}").GroupingStyle(DynamicGroupingStyle.Tabs);
        s.Group("Contact", ("en", "Contact"), ("de", "Kontakt")).Group("Contract", ("en", "Contract"), ("de", "Vertrag"));
        s.Text("Name").Required().Unique().Searchable().InGroup("Contact");
        s.Choice("Status", "Active", "Paused").Default("Active").Facet(FacetMode.Values).InGroup("Contract");
    })
    .Schema("Move", s =>
    {
        s.EntitySet("Moves").DisplayTemplate("{{Number}} - {{Customer.Name}}").PermissionMode(DynamicPermissionMode.Owner);
        s.Text("Number").Required().Unique();
        s.Reference("Customer", "Customer").BelongsTo().Required();
        s.Number("Volume").Min(0).Facet(FacetMode.Range);
    }));
```

In einem Modul der App aufrufen (in seinem `ConfigureServices`), damit auch der Migrations-Host es sieht. Ein Schema verweist nur auf Schemas, die vor ihm deklariert oder schon veröffentlicht sind. Der Seed-Contributor `CodeSchemaSync` (Order -100, einmal pro Lauf) veröffentlicht sie, wenn die Migrationen laufen: ein fehlendes Schema wird Version 1 (`Source = Code`), eine geänderte Deklaration die nächste Version, Titel oder Reihenfolge allein ändern die aktuelle. Eine deklarierte Eigenschaft zu entfernen oder umzutypisieren stoppt den Seed mit einer Meldung, die Schema und Eigenschaft nennt; nichts wird geschrieben. Seed-Contributors mit höherer Order laufen danach und können schon Datensätze der neuen Sets schreiben (das `DemoRecords` der Demo tut es).

In der Verwaltung sagt ein Schema aus dem Code das; Administratoren können dort Eigenschaften und Gruppen hinzufügen, die Eigenschaften aus dem Code werden angezeigt, nicht entfernt oder geändert (`dynamic.declared_in_code`). In der Oberfläche hinzugefügte Eigenschaften bleiben, wenn sich der Code ändert.

### Namen, die andere Funktionen als Sets lesen

`IEntitySetNameReservation` (in `Coworkee.OData`) nennt Entity-Set-Namen, die eine Funktion als ihre eigenen liest, etwa die berechneten Quellen der [Berichte](reporting.md). Die Schema-Regeln fragen jede registrierte Reservierung und lehnen ein Schema ab, dessen Entity Set (oder Schlüssel) vergeben ist, damit ein dynamisches Set nie hinter dem Namen einer anderen Funktion verschwindet. Eine eigene registrieren, wenn eine Funktion der App Namen wie Entity Sets liest:

```csharp
internal sealed class MyNames : IEntitySetNameReservation
{
    public bool IsTaken(string name) => string.Equals(name, "Dashboards", StringComparison.OrdinalIgnoreCase);
}

services.AddSingleton<IEntitySetNameReservation, MyNames>();
```

## Export und Import von Schemas

*Exportieren* (Liste oder Menü des Editors) schreibt die gewählten Schemas mit allen Versionen als JSON (`GET /api/v1/dynamic-schemas/export?keys=...`); *Importieren* nimmt eine solche Datei (`POST /api/v1/dynamic-schemas/import`, die Datei als Body) und meldet pro Schema: angelegt, Versionen hinzugefügt, als Entwurf importiert, unverändert oder fehlgeschlagen mit Grund. Damit wandern Schemas von einer Test- in eine Produktionsinstallation; Datensätze wandern mit dem Datentransfer des jeweiligen Sets.

## Der Demo-Inhalt

Mit `--samples` (Standard) und der Option deklariert das Template zwei Schemas in `src/MyApp.Infrastructure/DemoSchemas.cs`:

- **Customer** (`Customers`): `Name` (Pflicht, eindeutig), `Email`, `Phone`, `Since`, `Status` (Active, Paused, Werte-Facette); Gruppen *Kontakt* und *Vertrag* als Tabs; Anzeige `{{Name}}`.
- **Move** (`Moves`): `Number` (Pflicht, eindeutig), `Customer` (gehört zu), `Date`, `Volume` (Minimum 0, Bereichs-Facette), `Price` (Geld), `Status` (Open, Planned, Done, Werte-Facette), `Notes`, `Papers` (Dateien); Anzeige `{{Number}} - {{Customer.Name}}`; Berechtigungsmodus Owner.

`src/MyApp.Migrations/DemoRecords.cs` legt in einer neuen Entwicklungsdatenbank drei Kunden mit acht Umzügen an; die gemeinsamen Demo-Rollen bekommen `Dynamic.Customer.View` (und über den Owner-Modus die Umzüge). `tests/MyApp.Api.Tests/DemoSchemaTests.cs` prüft, dass die Schemas veröffentlicht werden, ein Umzug zu seinem Kunden gehört und die View-Berechtigung beide liest, ohne zu schreiben. Die drei Dateien löschen, um ohne sie zu starten; die veröffentlichten Schemas bleiben in der Datenbank, bis sie archiviert werden.

## Betrieb

- **Mehrere Replikate:** Ein Veröffentlichen erhöht eine Generationsnummer in `cw.DynamicEntityStates`; jedes Replikat vergleicht sie einmal pro Request, der eine dynamische Route berührt, und baut seine Sets vor der Antwort neu, also sieht kein Request veraltete Spalten. Echtzeit informiert offene Browser.
- **Das Schema `dyn`** enthält eine Tabelle pro Schema (`dyn.Moves`), angelegt und geändert durch Veröffentlichen, nicht durch Migrationen. Datenbank-Backups enthalten es: [Backups](backups.md) und `coworkee db backup` kopieren die ganze Datenbank. Kerntabellen und `dyn` zusammen wiederherstellen.
- **Provider:** PostgreSQL und SQL Server. Unter SQLite heißen die Tabellen `dyn_<Set>` (keine Schemas); es besteht die Tests, ist aber für die Entwicklung gedacht.
- **Keine wiederholende Ausführungsstrategie:** Veröffentlichen, Anheben und Speichern zusammengehöriger Datensätze öffnen eine eigene Transaktion; eine Verbindung mit `EnableRetryOnFailure` endet dort in der Exception von EF. `UseCoworkeeDatabase` und das Template schalten keine Wiederholungen ein.
- **Geladene Typen bleiben:** Jede Form eines Schemas ist ein im Speicher erzeugter Typ; ein alter bleibt geladen, bis der Prozess neu startet (wenige Kilobyte pro Veröffentlichung).

## Grenzen

- „Gehört zu" zielt nur auf Schemas; ein dynamischer Datensatz kann noch nicht zu einem kompilierten Datensatz (einer Sendung) gehören.
- Der Anzeigetext eines Datensatzes wird beim Speichern abgelegt: Einen Kunden umzubenennen ändert die Anzeige seiner Umzüge erst, wenn sie erneut gespeichert werden.
- Schemas gelten pro Installation, nicht pro Mandant.
- Noch nicht: Formeln, Wertelisten, Zeitreihen, der KI-Import aus Dokumenten, Mappings und Sendungen an externe APIs (spätere Teile), Kommentare und Tags an Datensätzen.
- Das Anheben einer Version schreibt einen Protokolleintrag am Datensatz, bei dem es begann, nicht einen pro geändertem Datensatz.
