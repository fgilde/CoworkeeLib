# Coworkee.Client.Blazor.ExternalApis

The client of `Coworkee.ExternalApis`: the page /admin/external-apis (jobs for who may send; connections, operations with OpenAPI import and
bindings for who manages them), and the send menu in the toolbar of OData lists (on the selected rows) and of record pages.

```csharp
builder.Services.AddCoworkeeExternalApis(apiBase);
```

Record pages of the app show the menu where they place `<RecordToolbarItems EntitySet="Orders" Id="@Id" />`; the dynamic entities' record page
has it.
