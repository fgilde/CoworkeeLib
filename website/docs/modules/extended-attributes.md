# Extended attributes

With `Coworkee.ExtendedAttributes`, users can add key/value pairs of their own to any entity without a schema change. A value is text, a decimal, a date or JSON. An attribute can have a group, a description and an external id, and it can be switched off.

![Attributes of a document](../assets/screenshots/extended-attributes.png){ .shot }

## Setup

```csharp
[DependsOn(typeof(CoworkeeExtendedAttributesModule))]
public sealed class MyAppDocumentsModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context) =>
        context.Services.AddExtendedAttributes<Document>("Documents", DocumentPermissions.Documents.View, DocumentPermissions.Documents.Edit);
}
```

`AddExtendedAttributes<T>(entityType, viewPermission, editPermission)` registers the entity under a name (`"Documents"`), with one permission for reading its attributes and one for changing them. Attributes belong to a row through its `Guid Id`; an entity with another kind of key is refused at registration. The attributes are stored in the table `cw.ExtendedAttributes`, one row per key, unique per tenant, entity type, entity and key. Add a migration when you turn the module on.

## In the client

```razor
<ExtendedAttributesEditor EntityType="Documents" EntityId="document.Id" />
```

Or open it as a dialog from a table row:

```csharp
await ExtendedAttributesDialog.ShowAsync(Dialogs, L["Attributes"], "Documents", document.Id);
```

Both have a `ReadOnly` parameter. The editor reports the saved list through `Saved`.

![The attribute dialog of a document: text, JSON, date and decimal values with group and description, one switched off (Sunset)](../assets/screenshots/extended-attributes-dialog-light.webp){ .shot loading=lazy }

## In backend code

`IExtendedAttributes` (scoped) reads and writes single attributes from the app's own code, for example in a handler, a background job or an import.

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

Instead of the entity you can also pass its type and id: `GetAsync<int>(typeof(Document), id, "Pages")`. `GetAllAsync` returns all attributes of an entity by key, with group, description and `IsActive`; `GetValue<T>()` converts one of them:

```csharp
var all = await attributes.GetAllAsync(document, cancellationToken);
if (all.TryGetValue("Pages", out var pages) && pages.IsActive)
{
    var count = pages.GetValue<int>();
}
```

For a list, `GetManyAsync` reads one key of many entities in one query; entities without the key are missing from the result:

```csharp
var colors = await attributes.GetManyAsync<string>(typeof(Document), documents.Select(d => d.Id), "Color", cancellationToken);
var rows = documents.Select(d => new DocumentRow(d.Id, d.Title, colors.GetValueOrDefault(d.Id)));
```

Outside the pipeline (in a background job or a hosted service) you need your own scope and tenant, and you have to save yourself:

```csharp
using var actor = CurrentUserScope.BeginSystem(tenantId);
await using var scope = services.CreateAsyncScope();
var attributes = scope.ServiceProvider.GetRequiredService<IExtendedAttributes>();
await attributes.SetAsync(typeof(Document), documentId, "Checked", true, cancellationToken);
await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(cancellationToken);
```

Or send a command through `ISystemDispatcher`; its pipeline saves for you.

The type of a value at runtime decides how it is stored:

| Value | Column (`Type`) | Read back as |
|---|---|---|
| `string` | `Text` | `string`; numbers and other `IConvertible` types through `Convert.ChangeType` |
| `int`, `long`, `double`, `decimal` and the other number types | `Decimal` (38 digits, 18 of them after the point) | any number type, `string` |
| `DateTimeOffset`, `DateTime`, `DateOnly` | `DateTime` (in UTC; a `DateTime` without a kind counts as UTC) | `DateTimeOffset`, `DateTime` (UTC), `DateOnly` |
| `bool`, `Guid`, enums, records, lists, everything else | `Json` (System.Text.Json, web defaults: camelCase) | the type through `JsonSerializer.Deserialize<T>` |

- `IExtendedAttributes` checks no permissions and does not look up the row, because it is called by the app's code and not by a user's request. Rows of other tenants are not visible (the tenant filter applies), and new attributes get the current tenant when they are saved.
- Keys are trimmed, can have at most 100 characters and are not case-sensitive. For an existing key, `SetAsync` keeps the stored spelling, group, description and `IsActive`. `null` removes the key.
- Writes go through the change tracker of the scope's `DbContext`. They are audited like any other row, and nothing is written until the unit of work saves. `GetAsync` and `GetAllAsync` see changes of the same unit of work before the save; `GetManyAsync` reads saved values only.
- For an entity type that was not registered with `AddExtendedAttributes<T>`, the methods throw `InvalidOperationException`. They also throw when a stored value cannot be converted to `T`.

## Rules

- If the entity has an OData set, it is looked up through that set, with the set's permission and row filters (`IODataEntityFilter<T>`); otherwise through its `DbContext`. Tenant filters and soft delete apply. For a row the user cannot see, including a row of another tenant, the answer is `404`.
- Reading requires the view permission, saving the edit permission; without it the answer is `403`. An unknown entity type answers `404`.
- Saving replaces the whole list: keys that are missing from it are deleted. Each key may appear only once (upper and lower case count as the same), and JSON values must be valid JSON. Only the value of the chosen `Type` (`Text`, `Decimal`, `DateTime`, `Json`) is kept.

| Field | Limit |
|---|---|
| `Key` | required, 100 characters |
| `Group` | 100 characters |
| `Description` | 500 characters |
| `ExternalId` | 200 characters |

## Endpoints

| Endpoint | |
|---|---|
| `GET /api/v1/attributes/{entityType}/{entityId}` | the attributes, ordered by group and key |
| `PUT /api/v1/attributes/{entityType}/{entityId}` | replace with `{ "attributes": [...] }` |
