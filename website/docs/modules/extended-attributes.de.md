# Erweiterte Attribute

`Coworkee.ExtendedAttributes` lässt Benutzer freie Schlüssel/Wert-Paare an jede Entität hängen, ohne Schemaänderung. Ein Wert ist Text, eine Zahl, ein Datum oder JSON; Attribute lassen sich gruppieren, beschreiben, mit externer Id versehen und abschalten.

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

`AddExtendedAttributes<T>(entityType, viewPermission, editPermission)` registriert die Entität unter einem Namen (`"Documents"`) mit der Berechtigung zum Lesen und der zum Ändern ihrer Attribute. Attribute gehören über die `Guid Id` zu einer Zeile; eine anders geschlüsselte Entität wird bei der Registrierung abgelehnt. Die Attribute liegen in der Tabelle `cw.ExtendedAttributes` (eine Zeile je Schlüssel, eindeutig je Mandant, Entitätstyp, Entität und Schlüssel); lege eine Migration an, wenn du das Modul einschaltest.

## Im Client

```razor
<ExtendedAttributesEditor EntityType="Documents" EntityId="document.Id" />
```

oder als Dialog aus einer Tabellenzeile:

```csharp
await ExtendedAttributesDialog.ShowAsync(Dialogs, L["Attributes"], "Documents", document.Id);
```

Beide nehmen `ReadOnly`; der Editor meldet die gespeicherte Liste über `Saved`.

![Der Attribut-Dialog eines Dokuments: Text-, JSON-, Datums- und Dezimalwerte mit Gruppe und Beschreibung, einer ausgeschaltet (Sunset)](../assets/screenshots/extended-attributes-dialog-light.webp){ .shot loading=lazy }

## Im Backend-Code

`IExtendedAttributes` (scoped) liest und schreibt einzelne Attribute aus dem eigenen Code der App: einem Handler, einem Hintergrundjob, einem Import.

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

Jede Methode nimmt statt der Entität auch Typ und Id: `GetAsync<int>(typeof(Document), id, "Pages")`. `GetAllAsync` liefert alle Attribute einer Entität nach Schlüssel, mit Gruppe, Beschreibung und `IsActive`; `GetValue<T>()` wandelt eines davon um:

```csharp
var all = await attributes.GetAllAsync(document, cancellationToken);
if (all.TryGetValue("Pages", out var pages) && pages.IsActive)
{
    var count = pages.GetValue<int>();
}
```

Für eine Liste liest `GetManyAsync` einen Schlüssel vieler Entitäten in einer Abfrage; Entitäten ohne den Schlüssel fehlen im Ergebnis:

```csharp
var colors = await attributes.GetManyAsync<string>(typeof(Document), documents.Select(d => d.Id), "Color", cancellationToken);
var rows = documents.Select(d => new DocumentRow(d.Id, d.Title, colors.GetValueOrDefault(d.Id)));
```

Außerhalb der Pipeline (ein Hintergrundjob, ein Hosted Service) braucht die Arbeit einen eigenen Scope, einen Mandanten und ein eigenes Speichern:

```csharp
using var actor = CurrentUserScope.BeginSystem(tenantId);
await using var scope = services.CreateAsyncScope();
var attributes = scope.ServiceProvider.GetRequiredService<IExtendedAttributes>();
await attributes.SetAsync(typeof(Document), documentId, "Checked", true, cancellationToken);
await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(cancellationToken);
```

oder schicke einen Command über `ISystemDispatcher`, dessen Pipeline speichert.

Wie ein Wert gespeichert wird, nach seinem Typ zur Laufzeit:

| Wert | Spalte (`Type`) | Zurückgelesen als |
|---|---|---|
| `string` | `Text` | `string`; Zahlen und andere `IConvertible`-Typen über `Convert.ChangeType` |
| `int`, `long`, `double`, `decimal` und die anderen Zahlentypen | `Decimal` (38 Stellen, 18 davon nach dem Komma) | jeder Zahlentyp, `string` |
| `DateTimeOffset`, `DateTime`, `DateOnly` | `DateTime` (in UTC; ein `DateTime` ohne Kind zählt als UTC) | `DateTimeOffset`, `DateTime` (UTC), `DateOnly` |
| `bool`, `Guid`, Enums, Records, Listen, alles andere | `Json` (System.Text.Json, Web-Standards: camelCase) | der Typ über `JsonSerializer.Deserialize<T>` |

- Keine Berechtigungsprüfung und keine Suche nach der Zeile: Es ist der Code der App, keine Anfrage eines Benutzers. Zeilen anderer Mandanten sind nicht sichtbar (der Mandantenfilter gilt), neue Attribute bekommen beim Speichern den aktuellen Mandanten.
- Schlüssel werden getrimmt, haben höchstens 100 Zeichen, Groß- und Kleinschreibung zählt nicht; `SetAsync` behält bei einem vorhandenen Schlüssel die gespeicherte Schreibweise, Gruppe, Beschreibung und `IsActive`. `null` entfernt den Schlüssel.
- Schreiben läuft über den Change Tracker des `DbContext` des Scopes: auditiert wie jede andere Zeile, geschrieben wird erst, wenn die Unit of Work speichert. `GetAsync` und `GetAllAsync` sehen die Änderungen derselben Unit of Work schon vor dem Speichern; `GetManyAsync` liest gespeicherte Werte.
- Ein Entitätstyp ohne `AddExtendedAttributes<T>` wirft `InvalidOperationException`; ein gespeicherter Wert, der sich nicht in `T` umwandeln lässt, wirft ebenfalls.

## Regeln

- Die Entität wird über ihre OData-Menge gesucht, wenn sie eine hat (deren Berechtigung und Zeilenfilter, `IODataEntityFilter<T>`), sonst über ihren `DbContext`; Mandantenfilter und Soft Delete gelten. Eine Zeile, die der Benutzer nicht sieht, hat für ihn keine Attribute (`404`), auch die eines anderen Mandanten.
- Lesen braucht die Lese-, Speichern die Bearbeitungsberechtigung (sonst `403`); ein unbekannter Entitätstyp antwortet mit `404`.
- Speichern ersetzt die ganze Liste: Schlüssel, die darin fehlen, werden gelöscht. Ein Schlüssel darf einmal vorkommen (ohne Rücksicht auf Groß- und Kleinschreibung), JSON-Werte müssen gültiges JSON sein; behalten wird nur der Wert des gewählten `Type` (`Text`, `Decimal`, `DateTime`, `Json`).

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
