# Document templates

`Coworkee.Pdf` renders documents from templates as **PDF**, **Word** (`.docx`) and **HTML**. PDFs are rendered by [Gotenberg](https://gotenberg.dev/) (MIT), a container with Chromium behind an HTTP API that runs next to the app, locally and in a deployment. Word ([HtmlToOpenXml](https://github.com/onizet/html2openxml), MIT) and HTML are rendered in the API itself. The module offers:

- **Templates** in HTML and [Scriban](https://github.com/scriban/scriban), like the [mail templates](mailing.md). Apps define them in code; administrators change them per tenant or add their own on an admin page with a live preview.
- **List exports**: the table export, [scheduled exports and the export mail](../web/import-export.md#mailed-and-scheduled-exports) get the formats `pdf`, `docx` and `html`, rendered from a list template. The library brings a list template; administrators change it or add more.
- **Documents of records**: a template bound to a data set renders one of its records, as the user may see it. Tables offer *Download as…* per row and for the selected rows, detail pages a [`DocumentDownloadButton`](#download-buttons). The library brings a *Record sheet* for every set.

Everything else works without Gotenberg: Word and HTML still render, the menus offer no PDF and the editor shows the preview as HTML. If Gotenberg is configured but does not answer, the Services page shows it as degraded.

## Setup

```csharp
// API: table cw.PdfTemplates, endpoints under /api/v1/pdf, the permission Pdf.Templates.Manage, live updates
[DependsOn(typeof(CoworkeePdfModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

Create a migration for the table `cw.PdfTemplates`. The template does both with the option `--pdf` (off by default); in an existing app, `coworkee add pdf` adds the package, the module and the migration `AddPdf`. The module depends on `CoworkeeODataModule`, because documents of records read the [OData sets](../web/odata.md).

The Blazor client needs nothing more. The admin page, the navigation entry, the items of the export menus and the *Download as…* actions are part of `Coworkee.Client.Blazor` and appear when the server has the module.

The [Aspire app host](../hosting/aspire.md#infrastructure-from-the-packages) adds the Gotenberg container `gotenberg` with the first service that uses `Coworkee.Pdf`. It passes the container's address to those services (not to the migrations) as `ConnectionStrings:gotenberg`. See [Gotenberg in the app host](#gotenberg-in-the-app-host).

## Templates in code

```csharp
[RegisterAs(typeof(IPdfTemplateContributor), ServiceLifetime = ServiceLifetime.Singleton)]
internal sealed class SalesPdfTemplates : IPdfTemplateContributor
{
    public void Define(PdfTemplateContext context) =>
        context.Add(new PdfTemplateDefinition("Sales.Invoice", "Invoice", PdfTemplateKind.Document,
            new PdfTemplateContent(
                Body: "<h1>Invoice {{ number }}</h1><p>{{ customer.name }}</p>{{ for line in lines }}<p>{{ line.text }}: {{ line.amount }}</p>{{ end }}",
                Footer: "<div style=\"text-align:right\"><span class=\"pageNumber\"></span> / <span class=\"totalPages\"></span></div>",
                Page: new PdfPageSettings(PdfPaperSize.A4, MarginTop: 25)),
            SampleModel: new InvoiceModel("R-1001", new("Ada & Co"), [new("Consulting", "1,200.00 €")])));
}
```

`PdfTemplateContext.AddEmbedded(assembly, key, ...)` reads the body from the embedded resource `Templates/<key>.scriban` of the assembly instead (`<EmbeddedResource Include="Templates\*.scriban" />`). The library defines its own list template this way. A later definition with the same key replaces an earlier one, so an app can replace a library template.

| Part | |
|---|---|
| `Key` | letters, digits, dots, hyphens and underscores (`Sales.Invoice`); code and exports use it |
| `Kind` | `Document`: a model of its own (an invoice, a delivery note) or one record of a data set (see [Templates of a data set](#templates-of-a-data-set)). `List`: the rows of an export (see [List templates](#list-templates)) |
| `Body` | the page: a whole HTML document or a fragment |
| `Header`, `Footer` | HTML snippets repeated on every page inside the top and bottom margin; elements with the class `pageNumber`, `totalPages`, `date` or `title` show those values. They get a small font and the side margins of the page unless they are a whole document (`<html>`) |
| `Page` | `PdfPageSettings`: `Paper` (`A4`, `A3`, `A5`, `Letter`, `Legal`), `Landscape`, margins in millimetres (`MarginTop` 20, `MarginBottom` 20, `MarginLeft` 15, `MarginRight` 15 by default, at most 100) |
| `SampleModel` | fills the preview and the placeholder list of the editor; administrators can change the test data |

The model works like the model of a mail template: it is an object, a dictionary or a JSON object, member names are lower case with underscores (`CustomerName` is `customer_name`), and text values are HTML-escaped. Embed images, fonts and style sheets (`data:` URLs, `<style>`) or pass them as files with `IPdfRenderer` (below). Gotenberg's Chromium loads no remote address, so a template cannot reach internal services.

## Rendering

```csharp
public sealed class InvoicePdf(IPdfTemplateService pdf)
{
    public Task<byte[]> RenderAsync(Invoice invoice, CancellationToken ct) =>
        pdf.RenderAsync("Sales.Invoice", new InvoiceModel(invoice.Number, new(invoice.CustomerName), [.. invoice.Lines.Select(l => new InvoiceLine(l.Text, l.Amount.ToString("C")))]), ct);
}
```

`IPdfTemplateService` renders the template that applies to the tenant of the request: its stored version if an administrator changed or created one, otherwise the one from code.

- `RenderAsync` throws an `ArgumentException` for an unknown key and a `PdfRenderException` when no renderer is configured or Gotenberg fails. `Available` tells you beforehand whether a renderer is configured.
- `RenderAsync(key, model, format, ct)` and `RenderContentAsync(content, model, format, ct)` render Word (`ExportFileFormat.Docx`) or HTML (`ExportFileFormat.Html`) instead, without Gotenberg.
- `RenderContentAsync` renders a `PdfTemplateContent` that is not stored.
- `ResolveAsync` returns the template that applies.
- `RenderHtmlAsync` returns the HTML before it becomes a PDF (for tests, or for a mail body).

To render any HTML without a template, use `IPdfRenderer`:

```csharp
var file = await renderer.RenderAsync(new PdfDocument(html)
{
    Footer = "<span class=\"pageNumber\"></span>",
    Page = new PdfPageSettings(PdfPaperSize.A5, Landscape: true),
    Assets = [new PdfAsset("logo.png", logoBytes)],   // <img src="logo.png">
}, ct);
```

![A delivery note rendered from a document template by Gotenberg](../assets/screenshots/pdf-delivery-note.webp){ .shot loading=lazy }

A PDF as a mail attachment:

```csharp
var invoice = await pdf.RenderAsync("Sales.Invoice", model, ct);
await mails.QueueWithAttachmentsAsync(customer.Email, "Orders.Invoice", model, culture: null,
    [new MailAttachment($"invoice-{model.Number}.pdf", "application/pdf", invoice)], ct);
```

## The admin page

*Administration → Communication → Document templates* (`Pdf.Templates.Manage`, key `pdf-templates`, `/cw/admin/pdf/templates`) lists the templates of the tenant with name, key, kind, data set and state:

- **default**: from code, unchanged
- **customized**: from code, changed by an administrator of this tenant
- **custom**: created by an administrator

*New template* creates a list (a copy of the default list template) or a document (a small delivery note to start from). *Duplicate* copies any template under a new key. You can delete a custom template and reset a customized one to the default.

![The PDF templates of a tenant: the default list changed, an own price list and an own delivery note](../assets/screenshots/pdf-templates-light.webp){ .shot loading=lazy }

The editor (key `pdf-template`) has fields for name, paper, landscape and the four margins, and for a document also the data set. Body, header, footer and test data have a tab each in the code editor; `{{` offers the placeholders of the test data.

After every change and a short pause, the preview is rendered again on the server with the real Gotenberg (as HTML without it) and shown with `MudExFileDisplay`. Template errors (Scriban syntax, a missing loop variable, test data that is not a JSON object) are listed under the editor with line and column. *Save* stores the template for this tenant. If you leave with unsaved changes, you are asked first; the back button at the top left returns to the list.

![The delivery note in the editor with the PDF preview next to it, dark](../assets/screenshots/pdf-template-editor-dark.webp){ .shot loading=lazy }

![The default list template with its test data](../assets/screenshots/pdf-template-list-editor-light.webp){ .shot loading=lazy }

Templates are stored per tenant. A change in one tenant does not affect another, and a stored template with the key of a code template overrides it in that tenant only. When someone saves, resets or deletes a template, the list and any open editor are updated at once for every administrator. An editor with unsaved changes keeps them and says that someone else saved. The export and *Download as…* menus of the tenant's users show new or deleted templates the next time they are opened.

## List templates

A list template renders the rows of an export as PDF, Word or HTML. Its model:

| Name | |
|---|---|
| `title` | the set's title in the reader's language (see [Values and names](#values-and-names)); the file keeps its own name (`fileName`) |
| `columns` | the column headers, in order: the titles the table shows, else the fields' labels |
| `fields` | the fields of the columns as the OData route names them (`HouseBill`) |
| `rows` | the rows, each with `cells`, the values for people in the order of the columns, and `values`, the same values as they are stored |
| `total` | the rows the query matched |
| `shown`, `truncated` | the rows listed and whether there were more (`Coworkee:Pdf:MaxListRows`, default 5,000) |
| `generated` | when, in UTC, as text (`2026-12-08 09:30 UTC`) |

The library's list template `Data.List` is the default of every export from a template. It is landscape, with title, time and count in the header, title and page numbers in the footer, and a table whose header repeats on every page. It is language neutral, so it fits every tenant; administrators change it on the admin page like any template.

You can choose from all list templates of the tenant (`Kind = List`):

- in the export menu of tables, as *PDF: name*, *Word: name* and *HTML: name* (just *PDF*, *Word*, *HTML* while there is only one)
- in the dialog of scheduled exports, as *Template*
- with the query parameter `template` of the export endpoint (`format=pdf`, `docx` or `html`)

![The export menu of a table with the PDF list templates](../assets/screenshots/pdf-export-menu-light.webp){ .shot loading=lazy }

![Page one of a PDF export of the products](../assets/screenshots/pdf-list-export.webp){ .shot loading=lazy }

![A scheduled export as PDF with the choice of the list template, dark](../assets/screenshots/pdf-export-schedule-dark.webp){ .shot loading=lazy }

## Templates of a data set

A document template with a data set (`EntitySet`) renders one record of that [OData set](../web/odata.md). Use `"Shipments"` for one set, `"*"` (`DocumentSets.Any`) for every set, and none for a model of its own.

The record is read the way the export reads it. The set's permission, its [row filters](../features/data-filters.md), the tenant, hidden fields and fields behind a permission (`Hide`, `HideUnless`) apply, and computed properties marked for export are included. The group selection does not restrict it: users may download every record they may open.

| Name | |
|---|---|
| `title` | the record's display property (`Name`, `Title`, `DisplayName`, `Code`, `Key`, else its first text field) when the user may read it, else its key |
| `set`, `key` | the set's title in the reader's language and the record's key |
| `generated` | when, in UTC, as text |
| `fields` | each with `name`, `label` (the field's label in the reader's language), `value` (for people) and `raw` (as stored), in the order of the export columns |
| `record` | the values for people by field: `{{ record.house_bill }}` for `HouseBill` |
| `raw` | the values as they are stored by field: `{{ raw.weight > 10 }}`, `{{ raw.created_at \| date.to_string '%d.%m.%Y' }}` |

`record` and `fields[].value` are texts to print. `raw` and `fields[].raw` are the numbers, dates, flags and texts themselves, for conditions, sums and your own formats. Navigation properties are not expanded: a template shows the fields of the record itself.

### Values and names

Documents and PDF, Word and HTML exports show values and names in readable form, in the language chosen in the app. This is the request's `Accept-Language`, which the Blazor client sets. It applies to numbers and dates too; the API itself keeps parsing in English.

To translate a text in a template, write `{{ t "Shipper" }}`. It uses the app's translations (`Localization/<culture>.json`), HTML-escaped, or the text itself if there is none. A time of exactly midnight UTC is shown as a date without time (an ETA stored as `DateTimeOffset`).



| | |
|---|---|
| Numbers | without trailing zeros (`89.9000` reads `89.9`, `1234.5` reads `1,234.5`); money keeps two places (`89.90`): a `decimal` with `[DataType(DataType.Currency)]` or a column of scale 2, which is what `money` fields of the CLI are mapped to |
| Times | `DateTimeOffset` and UTC `DateTime` values in UTC with the label `UTC` (`08.12.2026 09:30 UTC`); the library knows no time zone of a user or tenant. A `DateTime` without a zone and `DateOnly` show as they are stored |
| Flags | *Yes* and *No*, translated |
| Enum members | their label (`[Display]`, `[Description]`, else the name in words), translated |
| Field labels | `[Display]`, `[DisplayName]` or `[Description]` of the property, else its name in words (`HouseBill`: *House bill*, `BrandId`: *Brand*), translated; the same labels the import wizard uses |
| Set titles | the set's display name, else its name in words (`DocumentTypes`: *Document types*), translated |

CSV, Excel and JSON exports keep the stored values. `ReadableValues.Text(value, culture, translate, money)` formats a value the same way for a model of your own.

A set's title comes from its registration. It is shown on the import and export tiles, in the webhook event picker, in the selects of the document templates, in documents and in list exports. If a set's name in words does not read well, give the set a display name. This is an English text that is translated through the app's texts:

```csharp
services.AddODataEntity<CmsPage>("CmsPages", CmsPermissions.Manage, o => o.DisplayName("CMS pages"));
```

### File names

A document downloads as `<name> - <record title>.<format>`. The name is the template's; for a template of every set, such as the record sheet, it is the set's title (`Parcel label - Blue box.pdf`, `Products - Espresso machine.pdf`). Characters that file systems do not allow are left out. Several records download as `<name>.zip` with one file per record, named the same way (`Products - Twin.html`, `Products - Twin (2).html`), or merged as `<name>.pdf`.

```csharp
[RegisterAs(typeof(IPdfTemplateContributor), ServiceLifetime = ServiceLifetime.Singleton)]
internal sealed class ShipmentPdfTemplates : IPdfTemplateContributor
{
    public void Define(PdfTemplateContext context) =>
        context.Add(new PdfTemplateDefinition("Shipments.Advice", "Shipping advice", PdfTemplateKind.Document,
            new PdfTemplateContent("<h1>Shipment {{ record.number }}</h1><p>{{ record.origin }} → {{ record.destination }}</p>"),
            RecordModel.Sample()) { EntitySet = "Shipments" });
}
```

`context.AddRecordTemplate(assembly, key, name, entitySet, header, footer, page)` does the same with the body from `Templates/<key>.scriban`. The library's *Record sheet* is defined that way (`Data.Record`, every set: title, set and key, a table of all fields, page numbers in the footer).

In the editor, a template of one set gets the set's fields as test data and placeholders. With *Preview with a record* you search for a real record to preview; for a template of every set, you choose the set first. A code template keeps its set. Administrators can bind their own document templates to any set that offers documents.

![An own document template bound to the set Products, previewed with the record Rain jacket (Solar)](../assets/screenshots/pdf-template-set-preview-light.webp){ .shot loading=lazy }

![The templates with their data set: the product data sheet for Products, the record sheet for every data set, dark (Vampire)](../assets/screenshots/pdf-templates-set-dark.webp){ .shot loading=lazy }

![Page one of the record sheet of a product as PDF: title, set and key, every field in a table](../assets/screenshots/pdf-record-sheet.webp){ .shot loading=lazy }

A set offers documents unless its registration says otherwise:

```csharp
services.AddODataEntity<AuditEntry>("AuditEntries", AuditPermissions.View, o => o.WithoutDocuments());
```

## Download buttons

`CoworkeeDataTable` shows *Download as…* in the row actions and, with `MultiSelection`, for the selected rows. It appears if the set has templates and the user may view the set. The menu lists each template with its formats. Several rows download as one ZIP (a file per record) or, for PDF, as *PDF, one file*, merged by Gotenberg. `Documents="false"` switches it off for one table.

![*Download as…* of a product row: the product data sheet and the record sheet, each as PDF, Word and HTML (Mint)](../assets/screenshots/pdf-download-menu-light.webp){ .shot loading=lazy }

Detail pages use the same menu:

```razor
<DocumentDownloadButton EntitySet="Shipments" Key="@Id.ToString()" />
<DocumentDownloadButton EntitySet="Shipments" Keys="@selectedIds" Text="Download all" />
```

The component is in `@using Coworkee.Client.Blazor.Components.Documents`. The button renders nothing if there is no template, the user may not view the set or the app has no Pdf module. Style it with `IconOnly`, `Variant`, `Color`, `Size` and `Class`.

## Gotenberg in the app host

| | |
|---|---|
| Image | `gotenberg/gotenberg:8.40.0` (`GotenbergResourceExtensions.Image`, `.Tag`) |
| Endpoint | `http`, port 3000, internal; in a deployment ingress inside the environment only |
| Arguments | `gotenberg --chromium-deny-list=^(?!file:///tmp/).*`: Chromium loads only the files of the request |
| Health | `/health`; the Services page shows the tile *Gotenberg* |
| Azure | 1 CPU and 2 GiB (`coworkee deploy azure`) |

```csharp
var app = builder.AddCoworkeeApp("myapp", options =>
{
    options.ConfigureGotenberg(gotenberg => gotenberg.WithEnvironment("API_TIMEOUT", "120s"));   // the container of the app host
    // or a Gotenberg of your own instead of the container:
    // options.UseGotenberg(builder.AddConnectionString("gotenberg"));                           // http://host:3000
    // or no PDF rendering at all for the services with the module:
    // options.Without(CoworkeeModules.Pdf);
});
```

Outside Aspire, set `ConnectionStrings:gotenberg` or `Coworkee:Pdf:GotenbergUrl` to the address of a Gotenberg. Start it with the same deny list (`docker run -p 3000:3000 gotenberg/gotenberg:8.40.0 gotenberg "--chromium-deny-list=^(?!file:///tmp/).*"`).

| Option (`Coworkee:Pdf`) | Default | |
|---|---|---|
| `GotenbergUrl` | the connection string `gotenberg` | Gotenberg's address; if neither is set, nothing is rendered and PDF is not offered |
| `Timeout` | 2 minutes | how long one PDF may take |
| `MaxListRows` | 5000 | the most rows an export from a template lists; the list template says when there were more |
| `ListRowsPerPart` | 1000 | a longer PDF list renders in parts of this many rows, merged into one file: Chromium fails to print one document of a few thousand table rows. The model's `part` (`number`, `count`, `first`, `last`, `of`) names the rows of each part; the default list template shows them in its head and footer, page numbers count within the part. Word and HTML stay one document |
| `MaxBulkDocuments` | 200 | the most records one download can contain |
| `DocumentFormats` | all | the formats offered, e.g. `["Pdf", "Docx"]`; PDF only while Gotenberg is configured |

## Permissions

| Permission | |
|---|---|
| `Pdf.Templates.Manage` | the admin page: list, change, create, delete and preview templates. The system role *Admin* has it |

To export a list from a template, users need nothing more than for the export itself (the set's permission). For a document of a record they need the set's view permission. `GET /api/v1/pdf/status` tells clients whether PDF is rendered and which list templates exist; it is open to every signed-in user.

## Endpoints

| Endpoint | |
|---|---|
| `GET /api/v1/pdf/status` | `PdfStatusDto`: `available`, the list templates (`key`, `displayName`) and the `formats` offered |
| `GET /api/v1/pdf/templates` | the templates of the tenant (`PdfTemplateSummaryDto`: key, name, kind, `isCode`, `isOverridden`, last change) |
| `GET /api/v1/pdf/templates/{key}` | one template with body, header, footer, page, test data and the placeholders of the test data |
| `PUT /api/v1/pdf/templates/{key}` | create or change it for the tenant (`SavePdfTemplateRequest`); a code template keeps its kind |
| `DELETE /api/v1/pdf/templates/{key}` | delete a custom template or reset a customized one (an unchanged template from code stays as it is); `404` for an unknown key |
| `POST /api/v1/pdf/templates/preview?format=&set=&record=` | a `SavePdfTemplateRequest` rendered with its test data, or with the record `record` of `set`; `format` `pdf` (default; `409` `pdf.unavailable` without Gotenberg), `docx` or `html`; `400` for template errors |
| `GET /api/v1/pdf/sets` | the sets document templates can be bound to |
| `GET /api/v1/pdf/sets/{set}/sample` | test data and placeholders of a set's record |
| `GET /api/v1/pdf/sets/{set}/records?search=` | records of a set for the preview |
| `GET /api/v1/documents/{set}` | `DocumentOptionsDto`: the set's templates, the formats and `maxBulk` (view permission of the set) |
| `GET /api/v1/documents/{set}/{key}?template=&format=` | the document of one record; without `template` the set's first, without `format` PDF; `404` for a record the user cannot see, `403` without the view permission |
| `POST /api/v1/documents/{set}` | `DocumentsRequest` (`keys`, `template`, `format`, `merge`): a ZIP, or one PDF with `merge`; `400` above `MaxBulkDocuments` |

```bash
curl -H "Authorization: Bearer $KEY" "https://app.example.com/api/v1/documents/Shipments/0193d4f2-…?template=Data.Record&format=docx" -o shipment.docx
curl -H "Authorization: Bearer $KEY" -H "Content-Type: application/json" -d '{"keys":["1","2"],"format":"pdf","merge":true}' \
     https://app.example.com/api/v1/documents/Shipments -o shipments.pdf
```

## Formats and their limits

| Format | Needs | Header, footer, page | Limits |
|---|---|---|---|
| PDF | Gotenberg | yes, with page numbers | none beyond Chromium's HTML and CSS |
| Word | nothing | yes: header, footer (with `PAGE` and `NUMPAGES` fields), paper, orientation, margins | style sheets (`<style>`), flex and grid layouts are lost; inline styles, tables, lists, headings and `data:` images are kept; remote images are skipped |
| HTML | nothing | the body only | the page as the browser shows it; printing uses the browser's page settings |

## Further uses

You can use the same services for more than exports and record documents: invoices or delivery notes attached to the mails of a workflow, a PDF of a dashboard or report, or a monthly statement sent by a background job. Each needs a document template in code and a call of `IPdfTemplateService.RenderAsync`.
