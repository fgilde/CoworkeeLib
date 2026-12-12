# Document templates

`Coworkee.Pdf` renders documents from templates as **PDF**, **Word** (`.docx`) and **HTML**. PDF comes from [Gotenberg](https://gotenberg.dev/) (MIT), a container with Chromium behind an HTTP API that runs next to the app, locally and in a deployment; Word ([HtmlToOpenXml](https://github.com/onizet/html2openxml), MIT) and HTML are rendered in the API itself. On top of it:

- **Templates** in HTML and [Scriban](https://github.com/scriban/scriban), like the [mail templates](mailing.md): apps define them in code, administrators change them per tenant or add their own on an admin page with a live preview.
- **List exports**: the table export, [scheduled exports and the export mail](../web/import-export.md#mailed-and-scheduled-exports) gain the formats `pdf`, `docx` and `html`, rendered from a list template. The library brings a list template; administrators change it or add more.
- **Documents of records**: a template bound to a data set renders one record of it, as the user may see it. Tables offer *Download as…* per row and for the selected rows, detail pages a [`DocumentDownloadButton`](#download-buttons). The library brings a *Record sheet* for every set.

Without Gotenberg nothing breaks: Word and HTML still work, the menus offer no PDF and the editor previews HTML. A configured Gotenberg that does not answer shows as degraded on the Services page.

## Setup

```csharp
// API: table cw.PdfTemplates, endpoints under /api/v1/pdf, the permission Pdf.Templates.Manage, live updates
[DependsOn(typeof(CoworkeePdfModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

Create a migration for the table `cw.PdfTemplates`. The template does both with the option `--pdf` (off by default); in an existing app `coworkee add pdf` adds the package, the module and the migration `AddPdf`. The module depends on `CoworkeeODataModule`: documents of records read the [OData sets](../web/odata.md). The Blazor client needs nothing more: the admin page, the navigation entry, the items of the export menus and the *Download as…* actions are part of `Coworkee.Client.Blazor` and appear when the server has the module.

The [Aspire app host](../hosting/aspire.md#infrastructure-from-the-packages) adds the Gotenberg container `gotenberg` with the first service that uses `Coworkee.Pdf` and gives those services (not the migrations) its address as `ConnectionStrings:gotenberg`. See [Gotenberg in the app host](#gotenberg-in-the-app-host).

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

`PdfTemplateContext.AddEmbedded(assembly, key, ...)` reads the body from the embedded resource `Templates/<key>.scriban` of the assembly instead (`<EmbeddedResource Include="Templates\*.scriban" />`), as the library does for its own list template. A later definition with the same key replaces an earlier one, so an app can replace a library template.

| Part | |
|---|---|
| `Key` | letters, digits, dots, hyphens and underscores (`Sales.Invoice`); code and exports use it |
| `Kind` | `Document`: a model of its own (an invoice, a delivery note) or one record of a data set (see [Templates of a data set](#templates-of-a-data-set)). `List`: the rows of an export (see [List templates](#list-templates)) |
| `Body` | the page: a whole HTML document or a fragment |
| `Header`, `Footer` | HTML snippets repeated on every page inside the top and bottom margin; elements with the class `pageNumber`, `totalPages`, `date` or `title` show those values. They get a small font and the side margins of the page unless they are a whole document (`<html>`) |
| `Page` | `PdfPageSettings`: `Paper` (`A4`, `A3`, `A5`, `Letter`, `Legal`), `Landscape`, margins in millimetres (`MarginTop` 20, `MarginBottom` 20, `MarginLeft` 15, `MarginRight` 15 by default, at most 100) |
| `SampleModel` | fills the preview and the placeholder list of the editor; administrators can change the test data |

The model works like the model of a mail template: an object, a dictionary or a JSON object, member names in lower case with underscores (`CustomerName` is `customer_name`), text values HTML-escaped. Images, fonts and style sheets are embedded (`data:` URLs, `<style>`), or passed as files with `IPdfRenderer` (below): Gotenberg's Chromium loads no remote address, so a template cannot reach internal services.

## Rendering

```csharp
public sealed class InvoicePdf(IPdfTemplateService pdf)
{
    public Task<byte[]> RenderAsync(Invoice invoice, CancellationToken ct) =>
        pdf.RenderAsync("Sales.Invoice", new InvoiceModel(invoice.Number, new(invoice.CustomerName), [.. invoice.Lines.Select(l => new InvoiceLine(l.Text, l.Amount.ToString("C")))]), ct);
}
```

`IPdfTemplateService` renders the template the tenant of the request uses: its stored version when an administrator changed or created one, otherwise the one from code. `RenderAsync(key, model, format, ct)` and `RenderContentAsync(content, model, format, ct)` render Word (`ExportFileFormat.Docx`) or HTML (`ExportFileFormat.Html`) instead, without Gotenberg. `RenderAsync` throws an `ArgumentException` for an unknown key and a `PdfRenderException` when no renderer is configured or Gotenberg fails; `Available` says beforehand whether a renderer is configured. `ResolveAsync` returns the effective template, `RenderContentAsync` renders a `PdfTemplateContent` that is not stored, `RenderHtmlAsync` returns the HTML before it becomes a PDF (for tests, or for a mail body).

Below the templates, `IPdfRenderer` renders any HTML:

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

*Administration → Communication → Document templates* (`Pdf.Templates.Manage`, key `pdf-templates`, `/cw/admin/pdf/templates`) lists the templates of the tenant with name, key, kind, data set and state: **default** (from code, unchanged), **customized** (from code, changed by an administrator of this tenant) and **custom** (created by an administrator). *New template* creates a list (a copy of the default list template) or a document (a small delivery note to start from); *Duplicate* copies any template under a new key; a custom template can be deleted, a customized one reset to the default.

![The PDF templates of a tenant: the default list changed, an own price list and an own delivery note](../assets/screenshots/pdf-templates-light.webp){ .shot loading=lazy }

The editor (key `pdf-template`) has name, paper, landscape and the four margins, for a document the data set, and tabs for body, header, footer and test data in the code editor; `{{` offers the placeholders of the test data. Every change renders the preview again after a short pause, on the server with the real Gotenberg (HTML without it), shown with `MudExFileDisplay`; template errors (Scriban syntax, a missing loop variable, test data that is not a JSON object) are listed under the editor with line and column. *Save* stores the template for this tenant; leaving with unsaved changes asks first, and the back button at the top left returns to the list.

![The delivery note in the editor with the PDF preview next to it, dark](../assets/screenshots/pdf-template-editor-dark.webp){ .shot loading=lazy }

![The default list template with its test data](../assets/screenshots/pdf-template-list-editor-light.webp){ .shot loading=lazy }

Templates are stored per tenant: a change in one tenant does not touch another, and a stored template with the key of a code template overrides it in that tenant only. A save, a reset or a delete updates the list and an open editor of every administrator at once; an editor with unsaved changes keeps them and says that someone else saved. The export and *Download as…* menus of all users of the tenant pick up new or deleted templates at their next opening.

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

The library's list template `Data.List` (landscape, a header with title, time and count, a footer with title and page numbers, a table whose header repeats on every page) is the default of every export from a template. It is language neutral, so it fits every tenant; administrators change it on the admin page like any template. Every list template of the tenant (`Kind = List`) is offered in the export menu of tables as *PDF: name*, *Word: name* and *HTML: name* (just *PDF*, *Word*, *HTML* while there is one), in the dialog of scheduled exports as *Template*, and through the query parameter `template` of the export endpoint (`format=pdf`, `docx` or `html`).

![The export menu of a table with the PDF list templates](../assets/screenshots/pdf-export-menu-light.webp){ .shot loading=lazy }

![Page one of a PDF export of the products](../assets/screenshots/pdf-list-export.webp){ .shot loading=lazy }

![A scheduled export as PDF with the choice of the list template, dark](../assets/screenshots/pdf-export-schedule-dark.webp){ .shot loading=lazy }

## Templates of a data set

A document template with a data set (`EntitySet`) renders one record of that [OData set](../web/odata.md): `"Shipments"` for one set, `"*"` (`DocumentSets.Any`) for every set, none for a model of its own. The record is read as the export reads it: the set's permission, its [row filters](../features/data-filters.md), the tenant, hidden fields and fields behind a permission (`Hide`, `HideUnless`) apply, computed properties marked for export are in it. The group selection does not narrow it: a record someone may open, they may download.

| Name | |
|---|---|
| `title` | the record's display property (`Name`, `Title`, `DisplayName`, `Code`, `Key`, else its first text field) when the user may read it, else its key |
| `set`, `key` | the set's title in the reader's language and the record's key |
| `generated` | when, in UTC, as text |
| `fields` | each with `name`, `label` (the field's label in the reader's language), `value` (for people) and `raw` (as stored), in the order of the export columns |
| `record` | the values for people by field: `{{ record.house_bill }}` for `HouseBill` |
| `raw` | the values as they are stored by field: `{{ raw.weight > 10 }}`, `{{ raw.created_at \| date.to_string '%d.%m.%Y' }}` |

`record` and `fields[].value` are texts to print; `raw` and `fields[].raw` are the numbers, dates, flags and texts themselves, for conditions, sums and own formats. Navigation properties are not expanded: a template shows the fields of the record itself.

### Values and names

Documents and PDF, Word and HTML exports show values and names the way people read them, in the language chosen in the app (the request's `Accept-Language`, which the Blazor client sets; numbers and dates included, while the API itself keeps parsing in English). Texts of a template translate with `{{ t "Shipper" }}`: the app's translations (`Localization/<culture>.json`), HTML-escaped, the text itself where none exists. A time of exactly midnight UTC reads as a date without time (an ETA stored as `DateTimeOffset`).



| | |
|---|---|
| Numbers | without trailing zeros (`89.9000` reads `89.9`, `1234.5` reads `1,234.5`); money keeps two places (`89.90`): a `decimal` with `[DataType(DataType.Currency)]` or a column of scale 2, what `money` fields of the CLI map to |
| Times | `DateTimeOffset` and UTC `DateTime` values in UTC with the label `UTC` (`08.12.2026 09:30 UTC`); the library knows no time zone of a user or tenant. A `DateTime` without a zone and `DateOnly` show as they are stored |
| Flags | *Yes* and *No*, translated |
| Enum members | their label (`[Display]`, `[Description]`, else the name in words), translated |
| Field labels | `[Display]`, `[DisplayName]` or `[Description]` of the property, else its name in words (`HouseBill`: *House bill*, `BrandId`: *Brand*), translated; the same labels the import wizard uses |
| Set titles | the set's display name, else its name in words (`DocumentTypes`: *Document types*), translated |

CSV, Excel and JSON exports keep the stored values. `ReadableValues.Text(value, culture, translate, money)` formats a value the same way for an own model.

A set's title comes from its registration. The import and export tiles, the webhook event picker, the document template selects, documents and list exports all show it. Give a set whose name in words does not read well a display name; it is an English text translated through the app's texts:

```csharp
services.AddODataEntity<CmsPage>("CmsPages", CmsPermissions.Manage, o => o.DisplayName("CMS pages"));
```

### File names

A document downloads as `<name> - <record title>.<format>`: the name is the template's, or for a template of every set such as the record sheet the set's title (`Parcel label - Blue box.pdf`, `Products - Espresso machine.pdf`). Characters file systems refuse are left out. Several records come as `<name>.zip` with one file per record named the same way (`Products - Twin.html`, `Products - Twin (2).html`), or merged as `<name>.pdf`.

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

`context.AddRecordTemplate(assembly, key, name, entitySet, header, footer, page)` does the same with the body from `Templates/<key>.scriban`. The library's *Record sheet* (`Data.Record`, every set: title, set and key, a table of all fields, page numbers in the footer) is defined that way. In the editor a template of one set gets the set's fields as test data and placeholders, and *Preview with a record* searches a real record to preview with; a template of every set chooses the set for the preview first. A code template keeps its set; administrators bind their own document templates to any set that offers documents.

![An own document template bound to the set Products, previewed with the record Rain jacket (Solar)](../assets/screenshots/pdf-template-set-preview-light.webp){ .shot loading=lazy }

![The templates with their data set: the product data sheet for Products, the record sheet for every data set, dark (Vampire)](../assets/screenshots/pdf-templates-set-dark.webp){ .shot loading=lazy }

![Page one of the record sheet of a product as PDF: title, set and key, every field in a table](../assets/screenshots/pdf-record-sheet.webp){ .shot loading=lazy }

A set offers documents unless its registration says otherwise:

```csharp
services.AddODataEntity<AuditEntry>("AuditEntries", AuditPermissions.View, o => o.WithoutDocuments());
```

## Download buttons

`CoworkeeDataTable` shows *Download as…* in the row actions and, with `MultiSelection`, for the selected rows, while the set has templates and the user may view it. The menu lists each template with its formats; for several rows one ZIP (a file per record) or, for PDF, *PDF, one file* merged by Gotenberg. `Documents="false"` switches it off for one table.

![*Download as…* of a product row: the product data sheet and the record sheet, each as PDF, Word and HTML (Mint)](../assets/screenshots/pdf-download-menu-light.webp){ .shot loading=lazy }

Detail pages use the same menu:

```razor
<DocumentDownloadButton EntitySet="Shipments" Key="@Id.ToString()" />
<DocumentDownloadButton EntitySet="Shipments" Keys="@selectedIds" Text="Download all" />
```

`@using Coworkee.Client.Blazor.Components.Documents`. The button renders nothing while there is no template, the user may not view the set or the app has no Pdf module. `IconOnly`, `Variant`, `Color`, `Size` and `Class` style it.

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

Outside Aspire, set `ConnectionStrings:gotenberg` or `Coworkee:Pdf:GotenbergUrl` to the address of a Gotenberg; start it with the same deny list (`docker run -p 3000:3000 gotenberg/gotenberg:8.40.0 gotenberg "--chromium-deny-list=^(?!file:///tmp/).*"`).

| Option (`Coworkee:Pdf`) | Default | |
|---|---|---|
| `GotenbergUrl` | the connection string `gotenberg` | Gotenberg's address; neither: nothing is rendered, PDF is not offered |
| `Timeout` | 2 minutes | how long one PDF may take |
| `MaxListRows` | 5000 | the most rows an export from a template lists; the list template says when there were more |
| `ListRowsPerPart` | 1000 | a longer PDF list renders in parts of this many rows, merged into one file: Chromium fails to print one document of a few thousand table rows. The model's `part` (`number`, `count`, `first`, `last`, `of`) names the rows of each part; the default list template shows them in its head and footer, page numbers count within the part. Word and HTML stay one document |
| `MaxBulkDocuments` | 200 | the most records one download of several renders |
| `DocumentFormats` | all | the formats offered, e.g. `["Pdf", "Docx"]`; PDF only while Gotenberg is configured |

## Permissions

| Permission | |
|---|---|
| `Pdf.Templates.Manage` | the admin page: list, change, create, delete and preview templates. The system role *Admin* has it |

Exporting a list from a template needs nothing more than the export itself (the set's permission). A document of a record needs the set's view permission. `GET /api/v1/pdf/status`, which tells clients whether PDF is rendered and which list templates exist, is open to every signed-in user.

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
| Word | nothing | yes: header, footer (with `PAGE` and `NUMPAGES` fields), paper, orientation, margins | style sheets (`<style>`), flex and grid layouts do not carry over; inline styles, tables, lists, headings and `data:` images do; remote images are skipped |
| HTML | nothing | the body only | the page as the browser shows it; printing uses the browser's page settings |

## Further uses

The building blocks fit more than exports and record documents: invoices or delivery notes attached to the mails of a workflow, a PDF of a dashboard or report, or a monthly statement sent by a background job. Each is a document template in code plus a call of `IPdfTemplateService.RenderAsync`.
