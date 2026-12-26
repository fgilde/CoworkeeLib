# Erweiterte Attribute

Mit `Coworkee.ExtendedAttributes` können Benutzer eigene Schlüssel/Wert-Paare an jede Entity hängen, ohne dass sich das Schema ändert. Ein Wert ist Text, eine Dezimalzahl, ein Datum oder JSON. Ein Attribut kann eine Gruppe, eine Beschreibung und eine externe Id haben und lässt sich abschalten.

![Attribute eines Dokuments](../assets/screenshots/extended-attributes.png){ .shot }

## Einrichtung

```csharp
[DependsOn(typeof(CoworkeeExtendedAttributesModule))]
public sealed class MyAppDocumentsModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context) =>
        context.Services.AddExtendedAttributes<Document>("Documents", DocumentPermissions.Documents.View, DocumentPermissions.Documents.Edit);
}
```

`AddExtendedAttributes<T>(entityType, viewPermission, editPermission)` registriert die Entity unter einem Namen (`"Documents"`), mit je einer Berechtigung zum Lesen und zum Ändern ihrer Attribute. Attribute gehören über die `Guid Id` zu einer Zeile; eine Entity mit einem anderen Schlüssel wird bei der Registrierung abgelehnt. Die Attribute liegen in der Tabelle `cw.ExtendedAttributes`, eine Zeile je Schlüssel, eindeutig je Mandant, Entity-Typ, Entity und Schlüssel. Lege eine Migration an, wenn du das Modul einschaltest.

## Im Client

```razor
<ExtendedAttributesEditor EntityType="Documents" EntityId="document.Id" />
```

Oder als Dialog aus einer Tabellenzeile heraus:

```csharp
await ExtendedAttributesDialog.ShowAsync(Dialogs, L["Attributes"], "Documents", document.Id);
```

Beide haben einen Parameter `ReadOnly`. Der Editor meldet die gespeicherte Liste über `Saved`.

![Der Attribut-Dialog eines Dokuments: Text-, JSON-, Datums- und Dezimalwerte mit Gruppe und Beschreibung, einer ausgeschaltet (Sunset)](../assets/screenshots/extended-attributes-dialog-light.webp){ .shot loading=lazy }

## Im Backend-Code

`IExtendedAttributes` (scoped) liest und schreibt einzelne Attribute aus dem eigenen Code der App, zum Beispiel in einem Handler, einem Hintergrundjob oder einem Import.

```csharp
internal sealed class ShipDocumentHandler(CoworkeeDbContext db, IExtendedAttributes attributes)
    : IHandler<ShipDocumentCommand, Result<Guid>>
{
    public async Task<Result<Guid>> HandleAsync(ShipDocumentCommand command, CancellationToken cancellationToken)
    {
        if (await db.Set<Document>().FindAsync([command.DocumentId], cancellationToken) is not { } document)
        {
            return Error.NotFound("documents.not_found", "There is no such document.");
        }

        var pages = await attributes.GetAsync<int>(document, "Pages", cancellationToken);          // 0 when there is none
        await attributes.SetAsync(document, "ShippedAt", DateTimeOffset.UtcNow, cancellationToken); // the other keys stay
        await attributes.SetAsync(document, "Copies", pages * 2, cancellationToken);
        await attributes.RemoveAsync(document, "Draft", cancellationToken);
        return document.Id; // no SaveChangesAsync: the pipeline saves the command
    }
}
```

Statt der Entity kannst du auch ihren Typ und ihre Id übergeben: `GetAsync<int>(typeof(Document), id, "Pages")`. `GetAllAsync` liefert alle Attribute einer Entity nach Schlüssel, mit Gruppe, Beschreibung und `IsActive`; `GetValue<T>()` wandelt eines davon um:

```csharp
var all = await attributes.GetAllAsync(document, cancellationToken);
if (all.TryGetValue("Pages", out var pages) && pages.IsActive)
{
    var count = pages.GetValue<int>();
}
```

Für eine Liste liest `GetManyAsync` einen Schlüssel für viele Entities in einer einzigen Abfrage; Entities ohne den Schlüssel fehlen im Ergebnis:

```csharp
var colors = await attributes.GetManyAsync<string>(typeof(Document), documents.Select(d => d.Id), "Color", cancellationToken);
var rows = documents.Select(d => new DocumentRow(d.Id, d.Title, colors.GetValueOrDefault(d.Id)));
```

Außerhalb der Pipeline (in einem Hintergrundjob oder Hosted Service) brauchst du einen eigenen Scope und Mandanten und musst selbst speichern:

```csharp
using var actor = CurrentUserScope.BeginSystem(tenantId);
await using var scope = services.CreateAsyncScope();
var attributes = scope.ServiceProvider.GetRequiredService<IExtendedAttributes>();
await attributes.SetAsync(typeof(Document), documentId, "Checked", true, cancellationToken);
await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(cancellationToken);
```

Oder du schickst einen Command über `ISystemDispatcher`; dessen Pipeline speichert für dich.

Der Typ eines Werts zur Laufzeit entscheidet, wie er gespeichert wird:

| Wert | Spalte (`Type`) | Zurückgelesen als |
|---|---|---|
| `string` | `Text` | `string`; Zahlen und andere `IConvertible`-Typen über `Convert.ChangeType` |
| `int`, `long`, `double`, `decimal` und die anderen Zahlentypen | `Decimal` (38 Stellen, 18 davon nach dem Komma) | jeder Zahlentyp, `string` |
| `DateTimeOffset`, `DateTime`, `DateOnly` | `DateTime` (in UTC; ein `DateTime` ohne Kind zählt als UTC) | `DateTimeOffset`, `DateTime` (UTC), `DateOnly` |
| `bool`, `Guid`, Enums, Records, Listen, alles andere | `Json` (System.Text.Json, Web-Standards: camelCase) | der Typ über `JsonSerializer.Deserialize<T>` |

- `IExtendedAttributes` prüft keine Berechtigungen und sucht die Zeile nicht, denn hier ruft der Code der App auf und nicht die Anfrage eines Benutzers. Zeilen anderer Mandanten sind nicht sichtbar (der Mandantenfilter gilt), und neue Attribute bekommen beim Speichern den aktuellen Mandanten.
- Schlüssel werden getrimmt und haben höchstens 100 Zeichen; Groß- und Kleinschreibung spielt keine Rolle. Bei einem vorhandenen Schlüssel behält `SetAsync` die gespeicherte Schreibweise, Gruppe, Beschreibung und `IsActive`. `null` entfernt den Schlüssel.
- Geschrieben wird über den Change Tracker des `DbContext` im Scope. Die Änderungen landen wie bei jeder anderen Zeile im Audit-Log, und nichts wird geschrieben, bevor die Unit of Work speichert. `GetAsync` und `GetAllAsync` sehen Änderungen derselben Unit of Work schon vor dem Speichern; `GetManyAsync` liest nur gespeicherte Werte.
- Bei einem Entity-Typ, der nicht mit `AddExtendedAttributes<T>` registriert wurde, werfen die Methoden `InvalidOperationException`. Sie werfen auch, wenn sich ein gespeicherter Wert nicht in `T` umwandeln lässt.

## Regeln

- Hat die Entity ein OData-Set, wird sie darüber gesucht, mit dessen Berechtigung und Zeilenfiltern (`IODataEntityFilter<T>`), sonst über ihren `DbContext`. Mandantenfilter und Soft Delete gelten. Für eine Zeile, die der Benutzer nicht sieht, auch die eines anderen Mandanten, lautet die Antwort `404`.
- Lesen erfordert die Leseberechtigung, Speichern die Bearbeitungsberechtigung; fehlt sie, lautet die Antwort `403`. Bei einem unbekannten Entity-Typ ist es `404`.
- Speichern ersetzt die ganze Liste: Schlüssel, die darin fehlen, werden gelöscht. Jeder Schlüssel darf nur einmal vorkommen (Groß- und Kleinschreibung wird nicht unterschieden), und JSON-Werte müssen gültiges JSON sein. Behalten wird nur der Wert des gewählten `Type` (`Text`, `Decimal`, `DateTime`, `Json`).

| Feld | Grenze |
|---|---|
| `Key` | Pflicht, 100 Zeichen |
| `Group` | 100 Zeichen |
| `Description` | 500 Zeichen |
| `ExternalId` | 200 Zeichen |

## Endpunkte

| Endpunkt | |
|---|---|
| `GET /api/v1/attributes/{entityType}/{entityId}` | die Attribute, nach Gruppe und Schlüssel sortiert |
| `PUT /api/v1/attributes/{entityType}/{entityId}` | ersetzen mit `{ "attributes": [...] }` |
