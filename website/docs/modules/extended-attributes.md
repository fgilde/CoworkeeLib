# Extended attributes

`Coworkee.ExtendedAttributes` lets users attach free key/value pairs to any entity without a schema change. A value is text, a decimal, a date or JSON; attributes can be grouped, described, carry an external id and be switched off.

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

`AddExtendedAttributes<T>(entityType, viewPermission, editPermission)` registers the entity under a name (`"Documents"`) with the permission to read and the one to change its attributes. Attributes belong to a row by its `Guid Id`; an entity keyed otherwise is refused at registration. Attributes live in the table `cw.ExtendedAttributes` (one row per key, unique per tenant, entity type, entity and key); add a migration when you turn the module on.

## In the client

```razor
<ExtendedAttributesEditor EntityType="Documents" EntityId="document.Id" />
```

or as a dialog from a table row:

```csharp
await ExtendedAttributesDialog.ShowAsync(Dialogs, L["Attributes"], "Documents", document.Id);
```

Both take `ReadOnly`; the editor reports the saved list through `Saved`.

![The attribute dialog of a document: text, JSON, date and decimal values with group and description, one switched off (Sunset)](../assets/screenshots/extended-attributes-dialog-light.webp){ .shot loading=lazy }

## In backend code

`IExtendedAttributes` (scoped) reads and writes single attributes from the app's own code: a handler, a background job, an import.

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

Every method also takes the type and id instead of the entity: `GetAsync<int>(typeof(Document), id, "Pages")`. `GetAllAsync` returns every attribute of an entity by key, with group, description and `IsActive`; `GetValue<T>()` converts one of them:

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

Outside the pipeline (a background job, a hosted service) the work needs a scope, a tenant and a save of its own:

```csharp
using var actor = CurrentUserScope.BeginSystem(tenantId);
await using var scope = services.CreateAsyncScope();
var attributes = scope.ServiceProvider.GetRequiredService<IExtendedAttributes>();
await attributes.SetAsync(typeof(Document), documentId, "Checked", true, cancellationToken);
await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(cancellationToken);
```

or send a command through `ISystemDispatcher`, whose pipeline saves.

How a value is stored, by its type at runtime:

| Value | Column (`Type`) | Read back as |
|---|---|---|
| `string` | `Text` | `string`; numbers and other `IConvertible` types through `Convert.ChangeType` |
| `int`, `long`, `double`, `decimal` and the other number types | `Decimal` (38 digits, 18 of them after the point) | any number type, `string` |
| `DateTimeOffset`, `DateTime`, `DateOnly` | `DateTime` (in UTC; a `DateTime` without a kind counts as UTC) | `DateTimeOffset`, `DateTime` (UTC), `DateOnly` |
| `bool`, `Guid`, enums, records, lists, everything else | `Json` (System.Text.Json, web defaults: camelCase) | the type through `JsonSerializer.Deserialize<T>` |

- No permission check and no lookup of the row: it is the app's code, not a user's request. Rows of other tenants are not visible (the tenant filter applies) and new attributes get the current tenant on save.
- Keys are trimmed, at most 100 characters, case does not count; `SetAsync` keeps the stored spelling, group, description and `IsActive` of an existing key. `null` removes the key.
- Writes go through the change tracker of the scope's `DbContext`: audited like any other row, nothing is written until the unit of work saves. `GetAsync` and `GetAllAsync` see the changes of the same unit of work before the save; `GetManyAsync` reads saved values.
- An entity type registered without `AddExtendedAttributes<T>` throws `InvalidOperationException`; a stored value that does not convert to `T` throws as well.

## Rules

- The entity is looked up through its OData set when it has one (its permission and row filters, `IODataEntityFilter<T>`), otherwise through its `DbContext`; tenant filters and soft delete apply. A row the user cannot see has no attributes for him (`404`), also another tenant's.
- Reading needs the view permission, saving the edit permission (`403` otherwise); an unknown entity type answers `404`.
- Saving replaces the whole list: keys missing from it are deleted. A key may appear once (case does not count), JSON values must be valid JSON; only the value of the chosen `Type` (`Text`, `Decimal`, `DateTime`, `Json`) is kept.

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
