# Dokumentextraktion

`Coworkee.Extraction` liest Dokumente und füllt Felder daraus. Apache Tika holt den Text aus PDFs, Office-Dateien, Mails, Scans und Bildern, bei Scans und Bildern per OCR. Das [KI-Modell](ai.md) der App extrahiert daraus mit Structured Output die Werte eines Schemas. Zu jedem Wert gibt es einen Beleg: wie sicher das Modell ist, die Seite und das Zitat. Das Ergebnis wird neben dem Dokument gespeichert und lässt sich dort korrigieren. Auf dieselbe Weise kann der Import-Assistent PDFs und Bilder lesen.

![Extrahierte Rechnungsdaten mit Sicherheit, Beleg und Positionen](../assets/screenshots/extraction-panel-light.webp)

Mit der CLI: `coworkee new Shop --extraction true --ocr true` oder in einer bestehenden App `coworkee add extraction` und `coworkee add ocr`. Beide sind standardmäßig aus; die Extraktion braucht die KI-Option, und OCR braucht die Extraktion. Von Hand:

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

Und im AppHost:

```csharp
builder.AddCoworkeeApp("myapp", options => options.UseTextExtraction("eng+deu"));
```

Das Modul hängt von den Modulen Identity, Hintergrundjobs, Realtime und OData ab, die jede generierte App hat. Es bringt die Tabelle `cw.Extractions` mit; lege deshalb danach eine Migration an (`coworkee migrations add AddExtraction`).

## Schemas

Ein Schema legt fest, was extrahiert wird. Es ist eine Liste von Feldern mit Name, Beschriftung, Typ und Hinweisen, gespeichert als JSON. Du kannst es auf drei Arten erzeugen:

| Builder | Felder |
|---|---|
| `ExtractionSchema.For<T>("key")` | die öffentlichen Properties von `T`: `[Display]`/`[DisplayName]` für die Beschriftung, `[Description]`, `[Required]` (oder `required`), `[AllowedValues]`, Enums mit ihren Membernamen, Listen von Klassen als Positionen, `[ExtractionHint]` für Aliasse, Beispiele und Format |
| `ExtractionSchema.Of(import, registry)` | die Felder eines [Importziels](../web/import-export.md); `ExtractionSchema.OfAsync(import, services)` ergänzt die Namen der verwiesenen Zeilen als erlaubte Werte |
| `ExtractionSchema.Auto("Hinweis")` | keine: Die KI schlägt die Felder vor und füllt sie, und das Ergebnis enthält sie als sein Schema. Der Schlüssel ist `auto` und immer registriert |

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

Feldtypen sind `Text`, `Number`, `Money`, `Date`, `DateTime`, `Boolean`, `Enum` und `Items` (Positionen mit eigenen Feldern).

`ToJsonSchema()` gibt die Felder als JSON-Schema der Antwort aus. Wie es striktes Structured Output verlangt, ist jedes Feld aufgeführt und nullable, und weitere Properties sind nicht erlaubt. Manche Anbieter lehnen ein solches Schema als Ausgabeformat ab: Anthropic erlaubt zum Beispiel höchstens 16 nullable Properties, und ein Schema mit 30 Feldern hat mehr. Das Schema steht dann stattdessen in den Anweisungen, und das JSON wird aus der Antwort des Modells gelesen.

Du kannst die Felder auch von Hand schreiben (`new ExtractionSchema { Key = "...", Fields = [...] }`). `Problem()` nennt den ersten Fehler (ein leeres Schema, ein doppelter Name, eine Liste ohne Felder), und `AddSchema` lehnt ein solches Schema schon beim Start ab.

Panel und API sprechen ein Schema über seinen Schlüssel an. Im Code kannst du jedes Schema übergeben; ohne Schlüssel wird es unter `schema-` und einem Hash seiner Felder gespeichert.

### Referenzbilder und bekannte Werte

Ein Feld kann bis zu drei **Referenzbilder** haben (`ExtractionField.References`, `ExtractionField.MaxReferences`). Ein Referenzbild zeigt ein früheres Dokument, auf dem die Stelle des Werts markiert ist. Es ist eine `ExtractionReference(SourceKind, SourceId, Region, Hint)`:

- Das Bild wird über die [Quelle](#quellen) seiner Art gelesen.
- `Region` ist der markierte Bereich in Anteilen des Bildes (`new ExtractionRegion(0.6, 0.05, 0.3, 0.08)`: x, y, Breite, Höhe von oben links).
- `Hint` ist ein Satz für die KI.

Der Extraktor sendet jedes Bild vor dem Dokument, mit rot umrahmtem Bereich und einer Beschriftung: *Example for the field "Invoice number" (Number). The relevant area is marked red … Do NOT take the values from the example.* Danach folgt das Dokument mit der Beschriftung *The document to extract from:*. Eine Anfrage enthält höchstens acht Bilder von bis zu 2 MB, und nur Modelle, die Dateien lesen, bekommen sie. `Problem()` meldet mehr als drei Bilder pro Feld und einen Bereich außerhalb des Bildes.

```csharp
new ExtractionField("Number", ExtractionFieldType.Text, "Invoice number")
{
    References = [new ExtractionReference("my-pictures", pictureId.ToString(), new ExtractionRegion(0.62, 0.04, 0.3, 0.07), "Below the logo")],
}
```

`OpenValues = true` macht aus `AllowedValues` statt einer festen Auswahl **bekannte Werte**: Der Prompt führt sie als „Known values“ auf, und die Antwort darf auch einen anderen Text enthalten (im JSON-Schema steht kein `enum`). Der Import der [dynamischen Entitäten](dynamic-entities.md#import-aus-dokumenten) nutzt das für Wertelisten. Ein Wert, der in der Liste fehlt, landet dann in der Prüfung und wird nicht dem ähnlichsten Eintrag zugeschlagen.

Dateien, die an die KI gehen, können eine eigene Beschriftung haben: `AiChatFile(Name, ContentType, Content, Label)`. Sie wird als Text direkt vor der Datei gesendet.

## Quellen

Eine Extraktion gehört zu einem Dokument, das durch eine Quellart und eine Id bestimmt ist. Die Art `file` ist eingebaut: Das sind die gespeicherten Dateien von [Coworkee.Files](files.md), gelesen mit den Ordnerberechtigungen des aktuellen Benutzers. Eigene Arten ergänzt eine App mit einem Resolver:

```csharp
internal sealed class HubDocumentSource(IHubClient hub, ICurrentUser user) : IDocumentSourceResolver
{
    public async Task<Result<DocumentContent>> OpenAsync(string id, CancellationToken cancellationToken)
    {
        // prüft, ob der aktuelle Benutzer das Dokument lesen darf; eines, das er nicht lesen darf, wird nicht gefunden
        var document = await hub.GetDocumentAsync(id, user.Id, cancellationToken);
        return document is null
            ? Error.NotFound("hub.document_not_found", "The document was not found.")
            : new DocumentContent(document.FileName, document.ContentType, document.Bytes);
    }

    // optional: eine günstigere Prüfung als das Öffnen, gefragt bei jedem Lesen und für das Realtime-Topic
    public Task<bool> CanReadAsync(string id, CancellationToken cancellationToken) => hub.CanReadAsync(id, user.Id, cancellationToken);
}

context.Services.AddDocumentSource<HubDocumentSource>("hub-document");
```

Eine Art hat 1 bis 64 Zeichen und keinen Doppelpunkt. Der Resolver ist scoped und mit der Art als Key registriert.

## Extrahieren im Code

`IDocumentExtractionService` ist der Einstieg. Jeder Aufruf läuft als Request des aktuellen Benutzers; es gelten also seine Berechtigungen und sein Zugriff auf das Dokument:

```csharp
public sealed class InvoiceInbox(IDocumentExtractionService extraction)
{
    // sofort, ohne das Ergebnis zu speichern (wartet auf die KI)
    public async Task<Invoice?> ReadAsync(Guid fileId, CancellationToken ct)
    {
        var result = await extraction.ExtractAsync(DocumentSource.File(fileId), ExtractionSchema.For<Invoice>("invoice"), cancellationToken: ct);
        return result.IsSuccess ? result.Value.ValuesAs<Invoice>() : null;
    }

    // im Hintergrund, gespeichert neben dem Dokument; Panel und Realtime-Topic zeigen den Fortschritt
    public Task StartAsync(string hubId, CancellationToken ct) =>
        extraction.StartAsync(new DocumentSource("hub-document", hubId), ExtractionSchema.For<Invoice>("invoice"),
            new ExtractionOptions { Instructions = "The customer is the addressee, not the sender." }, ct);
}
```

| Methode | Wirkung |
|---|---|
| `ExtractAsync(source, schema, options)` | extrahiert sofort und gibt das Ergebnis zurück, ohne es zu speichern |
| `StartAsync(source, schema, options)` | startet einen Hintergrundjob und gibt die gespeicherte Extraktion zurück (in der Warteschlange oder die schon gespeicherte) |
| `GetAsync(source, schemaKey, includeText)` | die gespeicherte Extraktion; `extraction.none`, wenn es keine gibt |
| `SaveCorrectionsAsync(source, schemaKey, values)` | speichert korrigierte Werte und wer sie geprüft hat; die extrahierten Werte bleiben |
| `ReextractAsync(source, schemaKey, options)` | extrahiert mit dem gespeicherten Schema erneut; Korrekturen fallen weg |

Eine `DocumentExtraction` enthält:

- den Status (`Queued`, `Running`, `Done`, `Failed`)
- die extrahierten Werte (`Values`) und die korrigierten (`Corrected`); `Current` sind die korrigierten Werte, sofern es welche gibt
- den Beleg je Feld (`Evidence`, `EvidenceOf("total")`, Positionen als `lines[0].amount`)
- Warnungen, den Fehler, die Text-Engine und das Modell

`ValuesAs<T>()` liest `Current` in eine Klasse; fehlende und leere Werte behalten ihren Standardwert.

`ExtractionOptions.File` entscheidet, ob neben dem Text auch das Dokument selbst an das Modell geht: `Always`, `Never` oder `Auto`. Bei `Auto` geht es mit, wenn das Modell Dateien dieser Art liest und das Dokument in eine Anfrage passt, oder wenn das Dokument gar keinen Text hat.

Du kannst die Bausteine auch einzeln nutzen: `IDocumentTextReader` (Text und Seiten eines Dokuments), `IDocumentDataExtractor` (die Werte eines Schemas aus einem Text) und `IAiStructuredGenerator` in `Coworkee.Application.Ai` (JSON passend zu einem Schema vom konfigurierten Modell, mit Dateien). Um einen zu ersetzen, registrierst du deine eigene Implementierung.

### Lange Dokumente

Der Text geht in Teilen von höchstens `PagesPerChunk` Seiten (8) und `MaxChunkCharacters` Zeichen (60.000) an das Modell. Die Werte der Teile werden danach zu einem Datensatz zusammengeführt. Jeder Wert kommt aus dem Teil mit der höchsten Sicherheit. Positionen werden der Reihe nach aneinandergehängt, und eine Position, die im nächsten Teil weitergeht, wird zu einer. Scheitert ein Teil, enthält das Ergebnis eine Warnung; die Extraktion scheitert nur, wenn alle Teile scheitern.

## API

Alles unter `/api/v1/extractions`, angemeldet:

| Request | Wirkung | Berechtigung |
|---|---|---|
| `GET /status` | was der Client anbieten kann: ob KI, Textserver und OCR konfiguriert sind, und die Berechtigungen des Benutzers | alle |
| `GET /{kind}/{id}?schema=invoice&text=false` | die gespeicherte Extraktion | `Extraction.View` |
| `POST /{kind}/{id}?schema=invoice&again=false` | startet sie (`again=true` extrahiert erneut) | `Extraction.Run` |
| `PUT /{kind}/{id}/corrections?schema=invoice` | speichert Korrekturen, Body `{ "values": { ... } }` | `Extraction.Correct` |
| `GET /{kind}/{id}/text` | der Text des Dokuments, wie Tika ihn gelesen hat | `Extraction.View` |

```bash
curl -X POST "https://myapp.example/api/v1/extractions/file/3f2a...?schema=invoice" -H "Authorization: Bearer $TOKEN"
curl "https://myapp.example/api/v1/extractions/file/3f2a...?schema=invoice" -H "Authorization: Bearer $TOKEN"
```

`Extraction.Run` und `Extraction.Correct` schließen `Extraction.View` ein. Jeder Request braucht außerdem Lesezugriff auf das Dokument; bei einem Dokument, das der Benutzer nicht lesen darf, ist die Antwort *404*.

## Das Panel

`ExtractedDataPanel` zeigt die gespeicherte Extraktion eines Dokuments. Benutzer können die Extraktion dort starten und die Werte korrigieren:

```razor
<ExtractedDataPanel SourceKind="hub-document" SourceId="@Document.Id" SchemaKey="invoice" />

<ExtractedDataPanel SourceKind="file" SourceId="@FileId.ToString()" SchemaKey="auto" ReadOnly="true" />
```

| Parameter | |
|---|---|
| `SourceKind`, `SourceId` | das Dokument |
| `SchemaKey` | ein registriertes Schema oder `auto` |
| `Title` | über den Feldern; ohne Angabe der Titel des Schemas |
| `ReadOnly` | zeigt die Werte ohne Eingabefelder und ohne *Daten extrahieren* |
| `AllowCorrections` | Eingabefelder und *Korrekturen speichern* (braucht zusätzlich `Extraction.Correct`); standardmäßig an |
| `LowConfidence` | Werte unter dieser Sicherheit werden markiert (0,7) |
| `FieldLabel` | die Beschriftung eines Felds in der Sprache des Benutzers (`field => ...`); `null` behält die Beschriftung des Schemas, die für die KI geschrieben ist |
| `Changed` | wird nach jeder Änderung mit der Extraktion aufgerufen |

Jedes Feld hat ein Eingabefeld seines Typs und einen Chip mit der Sicherheit; der Tooltip des Chips zeigt Zitat und Seite. Positionen erscheinen als Tabelle, in der du Zeilen ergänzen und entfernen kannst. Solange der Job läuft, zeigt das Panel den Fortschritt. Ändert sich die Extraktion, lädt es sich selbst neu, egal wer sie auf welcher Instanz geändert hat (Topic `extractions:{kind}:{id}`, nur für Benutzer, die das Dokument lesen dürfen). *Erneut extrahieren* fragt vorher nach, wenn dabei Korrekturen verloren gingen.

![Das Panel im dunklen Theme beim Korrigieren von Werten](../assets/screenshots/extraction-panel-dark.webp){ .shot loading=lazy }

## Import aus PDFs und Bildern

Der [Import-Assistent](../web/import-export.md#der-assistent) nimmt auch PDFs und Bilder an (`.pdf`, `.png`, `.jpg`, `.gif`, `.webp`, `.tif`, `.bmp`), wenn die App dieses Modul hat, ein KI-Modell konfiguriert ist und der Benutzer `Extraction.Run` hat. Das Dokument wird mit dem Schema des Importziels extrahiert (`ExtractionSchema.OfAsync`). Seine Datensätze werden die Zeilen, mit den Beschriftungen der Felder als Spaltennamen. Danach geht es im Assistenten weiter wie bei einer CSV-Datei: Spalten, Prüfen, Import. Ohne Textserver nimmt er nur Dateien an, die das Modell selbst liest (Bilder; PDFs bei Anthropic, OpenAI und Azure OpenAI).

![Ein PDF im Import-Assistenten: die Datensätze des Lieferscheins als Zeilen](../assets/screenshots/extraction-import-light.webp){ .shot loading=lazy }

## OCR und Textextraktion (Apache Tika)

`options.UseTextExtraction()` im AppHost ergänzt einen [Apache-Tika](https://tika.apache.org/)-Server (`apache/tika:3.4.0.0-full`, Open Source, mit Tesseract-OCR). Jeder Dienst, der `Coworkee.Extraction` nutzt, bekommt den Connection-String `ConnectionStrings:tika` und die OCR-Sprachen:

```csharp
options.UseTextExtraction("eng+deu+fra");                              // der Container
options.UseTextExtraction(builder.AddConnectionString("tika"));        // ein eigener Tika-Server
```

Bei einem Deployment auf Azure Container Apps läuft Tika als interne App (1 CPU, 2 GiB, interner Ingress auf Port 9998). Die Dienste erreichen sie unter `https://tika.internal.<Domain der Umgebung>`.

Das Modul funktioniert auch ohne Textserver. PDFs und Bilder gehen dann als Dateien an das Modell, sofern es sie lesen kann. Andere Dokumente scheitern mit einem klaren Fehler, und `/status` sagt dem Client, dass es keinen Textserver gibt.

OCR-Sprachen sind Tesseract-Codes, verbunden mit `+` (`eng`, `deu`, `fra`, `spa`, `ita`, ...). Das Image `full` enthält die gängigen.

## Optionen

Diese Optionen setzt du unter `Coworkee:Extraction`:

| Option | Standard | |
|---|---|---|
| `OcrLanguages` | `eng+deu` | setzt der AppHost |
| `Ocr` | `true` | `false` liest nur die Textebene |
| `PagesPerChunk` | `8` | Seiten je Anfrage an das Modell |
| `MaxChunkCharacters` | `60000` | ein Teil endet früher, wenn er sonst länger würde |
| `MaxPages` | `200` | spätere Seiten fallen mit einer Warnung weg |
| `MaxFileBytes` | 50 MB | größere Dokumente werden abgelehnt |
| `TextTimeout` | 5 Minuten | so lange darf Tika für ein Dokument brauchen |
| `KeepDays` | `0` | Standardwert der Aufbewahrung; `0` behält Extraktionen |

## Speicherung, Aufbewahrung und Datenschutz

Gespeicherte Extraktionen sind Mandantendaten, eine je Dokument und Schema. Das [Aufbewahrungsziel](retention.md) *Dokumentextraktionen* löscht abgeschlossene nach der Anzahl Tage, die ein Administrator einstellt. Der Standard ist `KeepDays`; ohne Wert bleiben sie erhalten.

Extraktionen enthalten, was das Dokument enthält. Der [Export personenbezogener Daten](../security/privacy.md) führt die Extraktionen auf, die ein Benutzer geprüft hat. Wird der Benutzer gelöscht, bleiben sie erhalten, weil sie zu den Dokumenten des Mandanten gehören. Als prüfende Person steht dann der Platzhalter für gelöschte Benutzer darin.

## Grenzen

- Die Werte sind nur so gut wie das Modell und der Scan. Prüfe Werte mit niedriger Sicherheit; das Panel markiert sie.
- Mit Handschrift und schlechten Scans kommt Tesseract schlecht zurecht.
- Der Text eines Dokuments geht an den konfigurierten KI-Anbieter. Nutze ein selbst gehostetes Modell (Ollama), wenn er deine Server nicht verlassen darf.
- Ein langes Dokument zu extrahieren kostet eine Anfrage je Teil.
