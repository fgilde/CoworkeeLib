# Document extraction

`Coworkee.Extraction` reads documents and fills fields from them. Apache Tika extracts the text of PDFs, Office files, mails, scans and pictures, using OCR for the last two. The app's [AI model](ai.md) then extracts the values of a schema with structured output. For every value it records the evidence: how sure the model is, the page and the quote. The result is stored next to the document, where people can correct it. The import wizard can read PDFs and pictures the same way.

![Extracted invoice data with confidence, evidence and line items](../assets/screenshots/extraction-panel-light.webp)

With the CLI, use `coworkee new Shop --extraction true --ocr true`, or `coworkee add extraction` and `coworkee add ocr` in an existing app. Both are off by default; extraction needs the AI option, and OCR needs extraction. By hand:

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

And in the app host:

```csharp
builder.AddCoworkeeApp("myapp", options => options.UseTextExtraction("eng+deu"));
```

The module depends on the identity, background jobs, realtime and OData modules, which every generated app has. It adds the table `cw.Extractions`, so create a migration afterwards (`coworkee migrations add AddExtraction`).

## Schemas

A schema says what to extract. It is a list of fields with name, label, type and hints, stored as JSON. There are three ways to build one:

| Builder | Fields |
|---|---|
| `ExtractionSchema.For<T>("key")` | the public properties of `T`: `[Display]`/`[DisplayName]` for the label, `[Description]`, `[Required]` (or `required`), `[AllowedValues]`, enums with their member names, collections of classes as line items, `[ExtractionHint]` for aliases, examples and format |
| `ExtractionSchema.Of(import, registry)` | the fields of an [import target](../web/import-export.md); `ExtractionSchema.OfAsync(import, services)` adds the names of the referenced rows as allowed values |
| `ExtractionSchema.Auto("hint")` | none: the AI proposes the fields and fills them, and the result contains them as its schema. The key is `auto`, which is always registered |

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

Field types are `Text`, `Number`, `Money`, `Date`, `DateTime`, `Boolean`, `Enum` and `Items` (line items with fields of their own).

`ToJsonSchema()` renders the fields as the JSON schema of the answer. As strict structured output requires, every field is listed and nullable, and no other properties are allowed. Some providers refuse such a schema as output format: Anthropic, for example, allows at most 16 nullable properties, and a schema of 30 fields has more. The schema then goes into the instructions instead, and the JSON is read from the model's answer.

You can also write the fields by hand (`new ExtractionSchema { Key = "...", Fields = [...] }`). `Problem()` returns the first mistake (an empty schema, a name given twice, a list without fields), and `AddSchema` refuses such a schema when the app starts.

The panel and the API refer to a schema by its key. In code you can pass any schema; without a key it is stored under `schema-` and a hash of its fields.

### Reference pictures and known values

A field can have up to three **reference pictures** (`ExtractionField.References`, `ExtractionField.MaxReferences`). A reference picture shows an earlier document with the place of the value marked. It is an `ExtractionReference(SourceKind, SourceId, Region, Hint)`:

- The picture is read through the [source](#sources) of its kind.
- `Region` is the marked area in fractions of the picture (`new ExtractionRegion(0.6, 0.05, 0.3, 0.08)`: x, y, width, height from the top left).
- `Hint` is a sentence for the AI.

The extractor sends each picture before the document, with the area framed in red and a label: *Example for the field "Invoice number" (Number). The relevant area is marked red … Do NOT take the values from the example.* The document itself follows with the label *The document to extract from:*. A request contains at most eight pictures of up to 2 MB, and only models that read files get them. `Problem()` reports more than three pictures per field and a region outside the picture.

```csharp
new ExtractionField("Number", ExtractionFieldType.Text, "Invoice number")
{
    References = [new ExtractionReference("my-pictures", pictureId.ToString(), new ExtractionRegion(0.62, 0.04, 0.3, 0.07), "Below the logo")],
}
```

`OpenValues = true` turns `AllowedValues` from a fixed choice into **known values**: the prompt lists them as "Known values", and the answer may contain another text (there is no `enum` in the JSON schema). The import of [dynamic entities](dynamic-entities.md#import-from-documents) uses this for value lists. A value that is missing from the list then shows up in the review instead of being forced into the closest match.

Files sent to the AI can have a label of their own: `AiChatFile(Name, ContentType, Content, Label)`. The label is sent as text right before the file.

## Sources

An extraction belongs to a document, which is identified by a source kind and an id. The kind `file` is built in: these are the stored files of [Coworkee.Files](files.md), read with the folder permissions of the current user. An app adds its own kinds with a resolver:

```csharp
internal sealed class HubDocumentSource(IHubClient hub, ICurrentUser user) : IDocumentSourceResolver
{
    public async Task<Result<DocumentContent>> OpenAsync(string id, CancellationToken cancellationToken)
    {
        // check that the current user may read the document; one they may not read is not found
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

A kind has 1 to 64 characters and no colon. The resolver is scoped and registered with the kind as its key.

## Extracting in code

`IDocumentExtractionService` is the entry point. Every call runs as a request of the current user, so the user's permissions and access to the document apply:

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

A `DocumentExtraction` contains:

- the status (`Queued`, `Running`, `Done`, `Failed`)
- the extracted `Values` and the `Corrected` ones; `Current` is the corrected values if there are any
- the `Evidence` per field (`EvidenceOf("total")`, line items as `lines[0].amount`)
- warnings, the error, the text engine and the model

`ValuesAs<T>()` reads `Current` into a class; missing and empty values keep their defaults.

`ExtractionOptions.File` decides whether the document itself is sent to the model along with its text: `Always`, `Never` or `Auto`. With `Auto` it is sent when the model reads files of this kind and the document fits into one request, or when the document has no text at all.

You can also use the building blocks on their own: `IDocumentTextReader` (text and pages of a document), `IDocumentDataExtractor` (the values of a schema from a text) and `IAiStructuredGenerator` in `Coworkee.Application.Ai` (JSON matching a schema from the configured model, with files). To replace one, register your own implementation.

### Long documents

The text goes to the model in parts of at most `PagesPerChunk` pages (8) and `MaxChunkCharacters` characters (60,000). The values of the parts are then merged into one record. Each value comes from the part with the highest confidence. Line items are joined in order, and an item that continues in the next part becomes one item. If a part fails, the result has a warning; the extraction only fails if every part fails.

## API

All under `/api/v1/extractions`, signed in:

| Request | Does | Permission |
|---|---|---|
| `GET /status` | what the client can offer: whether AI, a text server and OCR are configured, and the user's permissions | everyone |
| `GET /{kind}/{id}?schema=invoice&text=false` | the stored extraction | `Extraction.View` |
| `POST /{kind}/{id}?schema=invoice&again=false` | starts it (`again=true` extracts again) | `Extraction.Run` |
| `PUT /{kind}/{id}/corrections?schema=invoice` | saves corrections, body `{ "values": { ... } }` | `Extraction.Correct` |
| `GET /{kind}/{id}/text` | the text of the document as Tika read it | `Extraction.View` |

```bash
curl -X POST "https://myapp.example/api/v1/extractions/file/3f2a...?schema=invoice" -H "Authorization: Bearer $TOKEN"
curl "https://myapp.example/api/v1/extractions/file/3f2a...?schema=invoice" -H "Authorization: Bearer $TOKEN"
```

`Extraction.Run` and `Extraction.Correct` include `Extraction.View`. Every request also needs read access to the document; for a document the user may not read, the answer is *404*.

## The panel

`ExtractedDataPanel` shows the stored extraction of a document. Users can start the extraction there and correct the values:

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

Each field has an input of its type and a chip with the confidence; the chip's tooltip shows the quote and the page. Line items are shown as a table in which you can add and remove rows. While the job runs, the panel shows its progress. It reloads by itself whenever the extraction changes, no matter who changed it and on which instance (topic `extractions:{kind}:{id}`, only for users who may read the document). *Extract again* asks first if corrections would be lost.

![The panel in the dark theme while values are corrected](../assets/screenshots/extraction-panel-dark.webp){ .shot loading=lazy }

## Importing from PDFs and pictures

The [import wizard](../web/import-export.md#the-wizard) also accepts PDFs and pictures (`.pdf`, `.png`, `.jpg`, `.gif`, `.webp`, `.tif`, `.bmp`) if the app has this module and an AI model is configured, and the user has `Extraction.Run`. The document is extracted with the schema of the import target (`ExtractionSchema.OfAsync`). Its records become the rows, with the labels of the fields as column names. From there the wizard continues as for a CSV file: columns, check, import. Without the text server, only files that the model reads itself are accepted (pictures; PDFs with Anthropic, OpenAI and Azure OpenAI).

![A PDF in the import wizard: the records of the delivery note as rows](../assets/screenshots/extraction-import-light.webp){ .shot loading=lazy }

## OCR and text extraction (Apache Tika)

`options.UseTextExtraction()` in the app host adds an [Apache Tika](https://tika.apache.org/) server (`apache/tika:3.4.0.0-full`, open source, with Tesseract OCR). Every service that uses `Coworkee.Extraction` gets the connection string `ConnectionStrings:tika` and the OCR languages:

```csharp
options.UseTextExtraction("eng+deu+fra");                              // the container
options.UseTextExtraction(builder.AddConnectionString("tika"));        // a Tika server of your own
```

In a deployment to Azure Container Apps, Tika runs as an internal app (1 CPU, 2 GiB, internal ingress on port 9998). The services reach it at `https://tika.internal.<environment domain>`.

The module also works without a text server. PDFs and pictures then go to the model as files, provided it can read them. Other documents fail with a clear error, and `/status` tells the client that there is no text server.

OCR languages are Tesseract codes joined with `+` (`eng`, `deu`, `fra`, `spa`, `ita`, ...). The `full` image contains the common ones.

## Options

Set these under `Coworkee:Extraction`:

| Option | Default | |
|---|---|---|
| `OcrLanguages` | `eng+deu` | set by the app host |
| `Ocr` | `true` | `false` reads only the text layer |
| `PagesPerChunk` | `8` | pages per request to the model |
| `MaxChunkCharacters` | `60000` | a part ends earlier when it would exceed this |
| `MaxPages` | `200` | later pages are left out with a warning |
| `MaxFileBytes` | 50 MB | larger documents are refused |
| `TextTimeout` | 5 minutes | how long Tika may take for one document |
| `KeepDays` | `0` | default for the retention; `0` keeps extractions |

## Storage, retention and privacy

Stored extractions are tenant data, one per document and schema. The [retention](retention.md) target *Document extractions* deletes finished ones after the number of days an administrator sets. The default is `KeepDays`; without a value they are kept.

Extractions contain what the document contains. The [personal data export](../security/privacy.md) lists the extractions a user reviewed. Erasing the user keeps them, because they belong to the tenant's documents, and replaces the reviewer with the erased-user placeholder.

## Limits

- The values are only as good as the model and the scan. Check values with low confidence; the panel marks them.
- Tesseract has trouble with handwriting and poor scans.
- The text of a document goes to the configured AI provider. Use a self-hosted model (Ollama) if it must not leave your servers.
- Extracting a long document costs one request per part.
