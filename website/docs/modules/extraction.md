# Document extraction

`Coworkee.Extraction` reads documents and fills fields from them. Apache Tika takes the text out of PDFs, Office files, mails, scans and pictures (scans and pictures with OCR), the app's [AI model](ai.md) extracts the values of a schema with structured output, and every value carries its evidence: how sure the model is, on which page and with which quote. The result is stored next to the document, people correct it, and the import wizard takes PDFs and pictures the same way.

![Extracted invoice data with confidence, evidence and line items](../assets/screenshots/extraction-panel-light.webp)

With the CLI: `coworkee new Shop --extraction true --ocr true` or `coworkee add extraction` and `coworkee add ocr` (both off by default; extraction needs the AI option, OCR needs extraction). By hand:

```csharp
[DependsOn(typeof(CoworkeeExtractionModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context)
    {
        context.Services.AddDocumentExtraction(e => e
            .AddSchema(ExtractionSchema.For<Invoice>("invoice"))
            .AddSchema(ExtractionSchema.For<DeliveryNote>("delivery-note")));
    }
}
```

and in the app host:

```csharp
builder.AddCoworkeeApp("myapp", options => options.UseTextExtraction("eng+deu"));
```

The module depends on the identity, background jobs, realtime and OData modules, all part of every generated app. It adds the table `cw.Extractions`: create a migration after adding it (`coworkee migrations add AddExtraction`).

## Schemas

A schema says what to extract: a list of fields with name, label, type and hints, stored as JSON. Three builders make one:

| Builder | Fields |
|---|---|
| `ExtractionSchema.For<T>("key")` | the public properties of `T`: `[Display]`/`[DisplayName]` for the label, `[Description]`, `[Required]` (or `required`), `[AllowedValues]`, enums with their member names, collections of classes as line items, `[ExtractionHint]` for aliases, examples and format |
| `ExtractionSchema.Of(import, registry)` | the fields of an [import target](../web/import-export.md); `ExtractionSchema.OfAsync(import, services)` adds the names of the referenced rows as allowed values |
| `ExtractionSchema.Auto("hint")` | none: the AI proposes the fields and fills them; the result carries them as its schema. Key `auto`, always registered |

```csharp
public sealed class Invoice
{
    [Display(Name = "Invoice number"), Required]
    [ExtractionHint(Aliases = ["Inv. no.", "Rechnungsnummer"], Examples = ["RE-2026-0042"])]
    public string? Number { get; set; }

    [Display(Name = "Invoice date")]
    public DateOnly? Date { get; set; }

    [Display(Name = "Total"), Description("Gross amount including tax")]
    public decimal? Total { get; set; }

    [AllowedValues("EUR", "USD", "CHF")]
    public string? Currency { get; set; }

    public List<InvoiceLine> Lines { get; set; } = [];
}
```

Field types are `Text`, `Number`, `Money`, `Date`, `DateTime`, `Boolean`, `Enum` and `Items` (line items with fields of their own). `ToJsonSchema()` renders the fields as the JSON schema of the answer: every field listed and nullable, no other properties, as strict structured output wants it. A provider that refuses such a schema as output format (Anthropic allows at most 16 nullable properties, a schema of 30 fields has more) gets it in the instructions instead, and the JSON is read from its answer. Fields can also be written by hand (`new ExtractionSchema { Key = "...", Fields = [...] }`); `Problem()` names the first mistake (an empty schema, a name given twice, a list without fields), and `AddSchema` refuses such a schema at the start.

The panel and the API name a schema by its key. In code you may pass any schema; without a key it is stored under `schema-` and a hash of its fields.

### Reference pictures and known values

A field can carry up to three **reference pictures** (`ExtractionField.References`, `ExtractionField.MaxReferences`): a picture of an earlier document with the place of the value marked. Each is an `ExtractionReference(SourceKind, SourceId, Region, Hint)`: the picture is read through the [source](#sources) of its kind, `Region` is the area in fractions of the picture (`new ExtractionRegion(0.6, 0.05, 0.3, 0.08)`: x, y, width, height from the top left), `Hint` a sentence for the AI. Before the document, the extractor sends each picture with the area framed in red and a label: *Example for the field "Invoice number" (Number). The relevant area is marked red … Do NOT take the values from the example.* The document itself follows with the label *The document to extract from:*. At most eight pictures of up to 2 MB go into a request; only models that read files get them. `Problem()` refuses more than three per field or a region outside the picture.

```csharp
new ExtractionField("Number", ExtractionFieldType.Text, "Invoice number")
{
    References = [new ExtractionReference("my-pictures", pictureId.ToString(), new ExtractionRegion(0.62, 0.04, 0.3, 0.07), "Below the logo")],
}
```

`OpenValues = true` makes `AllowedValues` **known values** instead of a choice: the prompt lists them as "Known values" and the answer may hold another text (no `enum` in the JSON schema). The import of [dynamic entities](dynamic-entities.md#import-from-documents) uses it for value lists, so a value the list lacks reaches the review instead of being bent to the closest one. Files sent to the AI can carry a label of their own: `AiChatFile(Name, ContentType, Content, Label)`; the label goes as a text right before the file.

## Sources

Extractions belong to a document, named by a source kind and an id. The kind `file` is built in: the stored files of [Coworkee.Files](files.md), read with the folder permissions of the current user. An app adds its own kinds with a resolver:

```csharp
internal sealed class HubDocumentSource(IHubClient hub, ICurrentUser user) : IDocumentSourceResolver
{
    public async Task<Result<DocumentContent>> OpenAsync(string id, CancellationToken cancellationToken)
    {
        // check that the current user may read the document; one he may not read is not found
        var document = await hub.GetDocumentAsync(id, user.Id, cancellationToken);
        return document is null
            ? Error.NotFound("hub.document_not_found", "The document was not found.")
            : new DocumentContent(document.FileName, document.ContentType, document.Bytes);
    }

    // optional: a cheaper check than opening the document, asked for every read and for the realtime topic
    public Task<bool> CanReadAsync(string id, CancellationToken cancellationToken) => hub.CanReadAsync(id, user.Id, cancellationToken);
}

context.Services.AddDocumentSource<HubDocumentSource>("hub-document");
```

A kind has 1 to 64 characters without a colon. The resolver is scoped and keyed by the kind.

## Extracting in code

`IDocumentExtractionService` is the entry point. Every call runs as a request of the current user, so the permissions and his access to the document apply:

```csharp
public sealed class InvoiceInbox(IDocumentExtractionService extraction)
{
    // now, without storing the result (waits for the AI)
    public async Task<Invoice?> ReadAsync(Guid fileId, CancellationToken ct)
    {
        var result = await extraction.ExtractAsync(DocumentSource.File(fileId), ExtractionSchema.For<Invoice>("invoice"), cancellationToken: ct);
        return result.IsSuccess ? result.Value.ValuesAs<Invoice>() : null;
    }

    // in the background, stored next to the document; the panel and the realtime topic show the progress
    public Task StartAsync(string hubId, CancellationToken ct) =>
        extraction.StartAsync(new DocumentSource("hub-document", hubId), ExtractionSchema.For<Invoice>("invoice"),
            new ExtractionOptions { Instructions = "The customer is the addressee, not the sender." }, ct);
}
```

| Method | Does |
|---|---|
| `ExtractAsync(source, schema, options)` | extracts now and returns the result without storing it |
| `StartAsync(source, schema, options)` | queues a background job and returns the stored extraction (queued, or the one stored already) |
| `GetAsync(source, schemaKey, includeText)` | the stored extraction; `extraction.none` when there is none |
| `SaveCorrectionsAsync(source, schemaKey, values)` | stores corrected values and who reviewed them; the extracted values stay |
| `ReextractAsync(source, schemaKey, options)` | extracts again with the stored schema; corrections are dropped |

A `DocumentExtraction` holds the status (`Queued`, `Running`, `Done`, `Failed`), the extracted `Values` and the `Corrected` ones (`Current` is the corrected values when there are any), the `Evidence` per field (`EvidenceOf("total")`, line items as `lines[0].amount`), warnings, the error, the text engine and the model. `ValuesAs<T>()` reads `Current` into a class; missing and empty values stay at their defaults.

`ExtractionOptions.File` decides whether the document itself goes to the model next to its text: `Auto` (when the model reads files of its kind and the document fits one request, or when it has no text at all), `Always` or `Never`.

The building blocks are public as well: `IDocumentTextReader` (text and pages of a document), `IDocumentDataExtractor` (the values of a schema from a text) and `IAiStructuredGenerator` in `Coworkee.Application.Ai` (JSON matching a schema from the configured model, with files). Replace one with your own registration.

### Long documents

The text goes to the model in parts of at most `PagesPerChunk` pages (8) and `MaxChunkCharacters` characters (60,000). The values of the parts are merged into one record: each value comes from the part that is surest of it, line items are joined in order, and an entry that continues on the next part becomes one entry. A failed part is a warning; the extraction fails only when every part fails.

## API

All under `/api/v1/extractions`, signed in:

| Request | Does | Permission |
|---|---|---|
| `GET /status` | what the client may offer: AI configured, text server, OCR, and the user's permissions | everyone |
| `GET /{kind}/{id}?schema=invoice&text=false` | the stored extraction | `Extraction.View` |
| `POST /{kind}/{id}?schema=invoice&again=false` | starts it (`again=true` extracts again) | `Extraction.Run` |
| `PUT /{kind}/{id}/corrections?schema=invoice` | saves corrections, body `{ "values": { ... } }` | `Extraction.Correct` |
| `GET /{kind}/{id}/text` | the text of the document as Tika read it | `Extraction.View` |

```bash
curl -X POST "https://myapp.example/api/v1/extractions/file/3f2a.../?schema=invoice" -H "Authorization: Bearer $TOKEN"
curl "https://myapp.example/api/v1/extractions/file/3f2a...?schema=invoice" -H "Authorization: Bearer $TOKEN"
```

`Extraction.Run` and `Extraction.Correct` imply `Extraction.View`. Every request also needs read access to the document; a document the user may not read answers *404*.

## The panel

`ExtractedDataPanel` shows the stored extraction of a document, starts it and takes corrections:

```razor
<ExtractedDataPanel SourceKind="hub-document" SourceId="@Document.Id" SchemaKey="invoice" />

<ExtractedDataPanel SourceKind="file" SourceId="@FileId.ToString()" SchemaKey="auto" ReadOnly="true" />
```

| Parameter | |
|---|---|
| `SourceKind`, `SourceId` | the document |
| `SchemaKey` | a registered schema or `auto` |
| `Title` | above the fields; the schema's title when not set |
| `ReadOnly` | shows the values without inputs and without *Extract data* |
| `AllowCorrections` | inputs and *Save corrections* (also needs `Extraction.Correct`); default on |
| `LowConfidence` | values below this confidence are marked (0.7) |
| `FieldLabel` | the label of a field in the user's language (`field => ...`); `null` keeps the schema's label, which is written for the AI |
| `Changed` | called with the extraction after every change |

Each field gets an input of its type with a chip for the confidence; its tooltip shows the quote and the page. Line items are a table with rows to add and remove. While the job runs the panel shows its progress, and it reloads by itself when the extraction changes, on any instance and by anybody (topic `extractions:{kind}:{id}`, only for users who may read the document). *Extract again* asks first when corrections would be lost.

![The panel in the dark theme while values are corrected](../assets/screenshots/extraction-panel-dark.webp){ .shot loading=lazy }

## Importing from PDFs and pictures

When the module is part of the app, an AI model is configured and the user has `Extraction.Run`, the [import wizard](../web/import-export.md#the-wizard) also takes PDFs and pictures (`.pdf`, `.png`, `.jpg`, `.gif`, `.webp`, `.tif`, `.bmp`). The document is extracted with the schema of the import target (`ExtractionSchema.OfAsync`), its records become the rows with the fields' labels as column names, and the wizard goes on as for a CSV file: columns, check, import. Without the text server only the files the model reads itself are offered (pictures; PDFs with Anthropic, OpenAI and Azure OpenAI).

![A PDF in the import wizard: the records of the delivery note as rows](../assets/screenshots/extraction-import-light.webp){ .shot loading=lazy }

## OCR and text extraction (Apache Tika)

`options.UseTextExtraction()` in the app host adds an [Apache Tika](https://tika.apache.org/) server (`apache/tika:3.4.0.0-full`, open source, with Tesseract OCR) and gives every service that uses `Coworkee.Extraction` the connection string `ConnectionStrings:tika` and the OCR languages:

```csharp
options.UseTextExtraction("eng+deu+fra");                              // the container
options.UseTextExtraction(builder.AddConnectionString("tika"));        // a Tika server of your own
```

In a deployment to Azure Container Apps Tika runs as an internal app (1 CPU, 2 GiB, internal ingress on port 9998); the services reach it at `https://tika.internal.<environment domain>`. Without a text server the module still works: PDFs and pictures go to the model as files where it reads them, other documents fail with a clear error, and `/status` tells the client.

OCR languages are Tesseract codes joined with `+` (`eng`, `deu`, `fra`, `spa`, `ita`, ...); the `full` image brings the common ones.

## Options

From `Coworkee:Extraction`:

| Option | Default | |
|---|---|---|
| `OcrLanguages` | `eng+deu` | set by the app host |
| `Ocr` | `true` | `false` reads only the text layer |
| `PagesPerChunk` | `8` | pages per request to the model |
| `MaxChunkCharacters` | `60000` | a part ends earlier beyond this |
| `MaxPages` | `200` | later pages are left out with a warning |
| `MaxFileBytes` | 50 MB | larger documents are refused |
| `TextTimeout` | 5 minutes | how long Tika may take for one document |
| `KeepDays` | `0` | default of the retention; `0` keeps extractions |

## Storage, retention and privacy

Stored extractions are tenant data (one per document and schema). The [retention](retention.md) target *Document extractions* deletes finished ones after the days an administrator sets (default `KeepDays`, otherwise kept). They contain what the document contains: the [personal data export](../security/privacy.md) lists the extractions a user reviewed; erasure keeps them (they belong to the tenant's documents) and replaces him as reviewer with the tombstone.

## Limits

- The values are as good as the model and the scan. Check low-confidence values; the panel marks them.
- Handwriting and poor scans read badly with Tesseract.
- A document's text goes to the configured AI provider. Use a self-hosted model (Ollama) when it must not leave your servers.
- Each extraction of a long document costs one request per part.
