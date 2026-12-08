# PDF templates

`Coworkee.Pdf` turns HTML into PDF with [Gotenberg](https://gotenberg.dev/) (MIT), a container with Chromium behind an HTTP API that runs next to the app, locally and in a deployment. On top of it:

- **Templates** in HTML and [Scriban](https://github.com/scriban/scriban), like the [mail templates](mailing.md): apps define them in code, administrators change them per tenant or add their own on an admin page with a live preview.
- **PDF exports**: the table export, [scheduled exports and the export mail](../web/import-export.md#mailed-and-scheduled-exports) gain the format `pdf`, rendered from a list template. The library brings a list template; administrators change it or add more.

Without Gotenberg nothing breaks: the export menus offer no PDF and the admin page says that previews and exports are off. A configured Gotenberg that does not answer shows as degraded on the Services page.

## Setup

```csharp
// API: table cw.PdfTemplates, endpoints under /api/v1/pdf, the permission Pdf.Templates.Manage, live updates
[DependsOn(typeof(CoworkeePdfModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

Create a migration for the table `cw.PdfTemplates`. The template does both with the option `--pdf` (off by default); in an existing app `coworkee add pdf` adds the package, the module and the migration `AddPdf`. The Blazor client needs nothing more: the admin page, the navigation entry and the PDF items of the export menus are part of `Coworkee.Client.Blazor` and appear when the server has the module.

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
| `Kind` | `Document`: a model of its own (an invoice, a delivery note). `List`: the rows of a PDF export (see [List templates](#list-templates)) |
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

`IPdfTemplateService` renders the template the tenant of the request uses: its stored version when an administrator changed or created one, otherwise the one from code. `RenderAsync` throws an `ArgumentException` for an unknown key and a `PdfRenderException` when no renderer is configured or Gotenberg fails; `Available` says beforehand whether a renderer is configured. `ResolveAsync` returns the effective template, `RenderContentAsync` renders a `PdfTemplateContent` that is not stored, `RenderHtmlAsync` returns the HTML before it becomes a PDF (for tests, or for a mail body).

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

*Administration → Communication → PDF templates* (`Pdf.Templates.Manage`, key `pdf-templates`, `/cw/admin/pdf/templates`) lists the templates of the tenant with name, key, kind and state: **default** (from code, unchanged), **customized** (from code, changed by an administrator of this tenant) and **custom** (created by an administrator). *New template* creates a list (a copy of the default list template) or a document (a small delivery note to start from); *Duplicate* copies any template under a new key; a custom template can be deleted, a customized one reset to the default.

![The PDF templates of a tenant: the default list changed, an own price list and an own delivery note](../assets/screenshots/pdf-templates-light.webp){ .shot loading=lazy }

The editor (key `pdf-template`) has name, paper, landscape and the four margins, and tabs for body, header, footer and test data in the code editor; `{{` offers the placeholders of the test data. Every change renders the preview again after a short pause, on the server with the real Gotenberg, shown with `MudExFileDisplay`; template errors (Scriban syntax, a missing loop variable, test data that is not a JSON object) are listed under the editor with line and column. *Save* stores the template for this tenant; leaving with unsaved changes asks first.

![The delivery note in the editor with the PDF preview next to it, dark](../assets/screenshots/pdf-template-editor-dark.webp){ .shot loading=lazy }

![The default list template with its test data](../assets/screenshots/pdf-template-list-editor-light.webp){ .shot loading=lazy }

Templates are stored per tenant: a change in one tenant does not touch another, and a stored template with the key of a code template overrides it in that tenant only. A save, a reset or a delete updates the list and an open editor of every administrator at once; an editor with unsaved changes keeps them and says that someone else saved. The export menus of all users of the tenant pick up new or deleted list templates at their next opening.

## List templates

A list template renders the rows of a PDF export. Its model:

| Name | |
|---|---|
| `title` | the file name of the export without extension (the set's name unless `fileName` says otherwise) |
| `columns` | the column headers, in order |
| `rows` | the rows, each with `cells`: the texts in the order of the columns, formatted in the user's culture; `true` is `✓` |
| `total` | the rows the query matched |
| `shown`, `truncated` | the rows listed and whether there were more (`Coworkee:Pdf:MaxListRows`, default 5,000) |
| `generated` | when, as text (`2026-12-08 09:30 UTC`) |

The library's list template `Data.List` (landscape, a header with title, time and count, a footer with title and page numbers, a table whose header repeats on every page) is the default of every PDF export. It is language neutral, so it fits every tenant; administrators change it on the admin page like any template. Every list template of the tenant (`Kind = List`) is offered in the export menu of tables as *PDF: name* (just *PDF* while there is one), in the dialog of scheduled exports as *PDF template*, and through the query parameter `template` of the export endpoint.

![The export menu of a table with the PDF list templates](../assets/screenshots/pdf-export-menu-light.webp){ .shot loading=lazy }

![Page one of a PDF export of the products](../assets/screenshots/pdf-list-export.webp){ .shot loading=lazy }

![A scheduled export as PDF with the choice of the list template, dark](../assets/screenshots/pdf-export-schedule-dark.webp){ .shot loading=lazy }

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
| `MaxListRows` | 5000 | the most rows a PDF export lists; the list template says when there were more |

## Permissions

| Permission | |
|---|---|
| `Pdf.Templates.Manage` | the admin page: list, change, create, delete and preview templates. The system role *Admin* has it |

Exporting a list as PDF needs nothing more than the export itself (the set's permission). `GET /api/v1/pdf/status`, which tells clients whether PDF is rendered and which list templates exist, is open to every signed-in user.

## Endpoints

| Endpoint | |
|---|---|
| `GET /api/v1/pdf/status` | `PdfStatusDto`: `available` and the list templates (`key`, `displayName`) |
| `GET /api/v1/pdf/templates` | the templates of the tenant (`PdfTemplateSummaryDto`: key, name, kind, `isCode`, `isOverridden`, last change) |
| `GET /api/v1/pdf/templates/{key}` | one template with body, header, footer, page, test data and the placeholders of the test data |
| `PUT /api/v1/pdf/templates/{key}` | create or change it for the tenant (`SavePdfTemplateRequest`); a code template keeps its kind |
| `DELETE /api/v1/pdf/templates/{key}` | delete a custom template or reset a customized one (an unchanged template from code stays as it is); `404` for an unknown key |
| `POST /api/v1/pdf/templates/preview` | the PDF of a `SavePdfTemplateRequest` with its test data; `409` (`pdf.unavailable`) without Gotenberg, `400` for template errors |

## Further uses

The building blocks fit more than exports: a record detail as PDF (a *Download PDF* action that renders a document template with the record), invoices or delivery notes attached to the mails of a workflow, a PDF of a dashboard or report, or a monthly statement sent by a background job. Each is a document template in code plus a call of `IPdfTemplateService.RenderAsync`.
