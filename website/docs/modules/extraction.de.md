# Dokumentextraktion

`Coworkee.Extraction` liest Dokumente und füllt Felder daraus. Apache Tika holt den Text aus PDFs, Office-Dateien, Mails, Scans und Bildern (Scans und Bilder per OCR), das [KI-Modell](ai.md) der App extrahiert die Werte eines Schemas mit Structured Output, und jeder Wert trägt seinen Beleg: wie sicher das Modell ist, auf welcher Seite und mit welchem Zitat. Das Ergebnis wird neben dem Dokument gespeichert, Menschen korrigieren es, und der Import-Assistent nimmt PDFs und Bilder auf dieselbe Weise an.

![Extrahierte Rechnungsdaten mit Sicherheit, Beleg und Positionen](../assets/screenshots/extraction-panel-light.webp)

Mit der CLI: `coworkee new Shop --extraction true --ocr true` oder `coworkee add extraction` und `coworkee add ocr` (beide standardmäßig aus; die Extraktion braucht die Option KI, OCR braucht die Extraktion). Von Hand:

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

und im AppHost:

```csharp
builder.AddCoworkeeApp("myapp", options => options.UseTextExtraction("eng+deu"));
```

Das Modul hängt von den Modulen Identity, Background Jobs, Realtime und OData ab, die jede generierte App hat. Es legt die Tabelle `cw.Extractions` an: Lege danach eine Migration an (`coworkee migrations add AddExtraction`).

## Schemas

Ein Schema sagt, was extrahiert wird: eine Liste von Feldern mit Name, Beschriftung, Typ und Hinweisen, gespeichert als JSON. Drei Builder erzeugen eines:

| Builder | Felder |
|---|---|
| `ExtractionSchema.For<T>("key")` | die öffentlichen Properties von `T`: `[Display]`/`[DisplayName]` für die Beschriftung, `[Description]`, `[Required]` (oder `required`), `[AllowedValues]`, Enums mit ihren Membernamen, Listen von Klassen als Positionen, `[ExtractionHint]` für Aliasse, Beispiele und Format |
| `ExtractionSchema.Of(import, registry)` | die Felder eines [Importziels](../web/import-export.md); `ExtractionSchema.OfAsync(import, services)` ergänzt die Namen der verwiesenen Zeilen als erlaubte Werte |
| `ExtractionSchema.Auto("Hinweis")` | keine: Die KI schlägt die Felder vor und füllt sie; das Ergebnis trägt sie als sein Schema. Schlüssel `auto`, immer registriert |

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

Feldtypen sind `Text`, `Number`, `Money`, `Date`, `DateTime`, `Boolean`, `Enum` und `Items` (Positionen mit eigenen Feldern). `ToJsonSchema()` gibt die Felder als JSON-Schema der Antwort aus: jedes Feld aufgeführt und nullable, keine weiteren Properties, wie striktes Structured Output es verlangt. Lehnt ein Anbieter so ein Schema als Ausgabeformat ab (Anthropic erlaubt höchstens 16 nullable Properties, ein Schema mit 30 Feldern hat mehr), bekommt er es stattdessen in den Anweisungen, und das JSON wird aus seiner Antwort gelesen. Felder lassen sich auch von Hand schreiben (`new ExtractionSchema { Key = "...", Fields = [...] }`); `Problem()` nennt den ersten Fehler (ein leeres Schema, ein doppelter Name, eine Liste ohne Felder), und `AddSchema` lehnt so ein Schema schon beim Start ab.

Panel und API nennen ein Schema über seinen Schlüssel. Im Code kannst du jedes Schema übergeben; ohne Schlüssel wird es unter `schema-` und einem Hash seiner Felder gespeichert.

### Referenzbilder und bekannte Werte

Ein Feld kann bis zu drei **Referenzbilder** tragen (`ExtractionField.References`, `ExtractionField.MaxReferences`): ein Bild eines früheren Dokuments, auf dem die Stelle des Werts markiert ist. Jedes ist eine `ExtractionReference(SourceKind, SourceId, Region, Hint)`: Das Bild wird über die [Quelle](#quellen) seiner Art gelesen, `Region` ist der Bereich in Anteilen des Bildes (`new ExtractionRegion(0.6, 0.05, 0.3, 0.08)`: x, y, Breite, Höhe von oben links), `Hint` ein Satz für die KI. Vor dem Dokument sendet der Extraktor jedes Bild mit rot umrahmtem Bereich und einer Beschriftung: *Example for the field "Invoice number" (Number). The relevant area is marked red … Do NOT take the values from the example.* Das Dokument folgt mit der Beschriftung *The document to extract from:*. Höchstens acht Bilder bis 2 MB gehen in eine Anfrage; nur Modelle, die Dateien lesen, bekommen sie. `Problem()` lehnt mehr als drei pro Feld oder einen Bereich außerhalb des Bildes ab.

```csharp
new ExtractionField("Number", ExtractionFieldType.Text, "Invoice number")
{
    References = [new ExtractionReference("my-pictures", pictureId.ToString(), new ExtractionRegion(0.62, 0.04, 0.3, 0.07), "Below the logo")],
}
```

`OpenValues = true` macht aus `AllowedValues` **bekannte Werte** statt einer Auswahl: Der Prompt nennt sie „Known values“, und die Antwort darf einen anderen Text enthalten (kein `enum` im JSON-Schema). Der Import der [dynamischen Entitäten](dynamic-entities.md#import-aus-dokumenten) nutzt das für Wertelisten, damit ein Wert, den die Liste nicht hat, in der Prüfung landet, statt auf den nächstbesten gebogen zu werden. An die KI gesendete Dateien können eine eigene Beschriftung tragen: `AiChatFile(Name, ContentType, Content, Label)`; die Beschriftung geht als Text direkt vor der Datei.

## Quellen

Extraktionen gehören zu einem Dokument, benannt über eine Quellart und eine Id. Die Art `file` ist eingebaut: die gespeicherten Dateien von [Coworkee.Files](files.md), gelesen mit den Ordnerrechten des aktuellen Nutzers. Eigene Arten ergänzt eine App mit einem Resolver:

```csharp
internal sealed class HubDocumentSource(IHubClient hub, ICurrentUser user) : IDocumentSourceResolver
{
    public async Task<Result<DocumentContent>> OpenAsync(string id, CancellationToken cancellationToken)
    {
        // prüft, ob der aktuelle Nutzer das Dokument lesen darf; eines, das er nicht lesen darf, wird nicht gefunden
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

Eine Art hat 1 bis 64 Zeichen ohne Doppelpunkt. Der Resolver ist scoped und über die Art als Key registriert.

## Extrahieren im Code

`IDocumentExtractionService` ist der Einstieg. Jeder Aufruf läuft als Request des aktuellen Nutzers, es gelten also die Berechtigungen und sein Zugriff auf das Dokument:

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

| Methode | Macht |
|---|---|
| `ExtractAsync(source, schema, options)` | extrahiert sofort und gibt das Ergebnis zurück, ohne es zu speichern |
| `StartAsync(source, schema, options)` | stellt einen Hintergrundjob ein und gibt die gespeicherte Extraktion zurück (wartend oder die schon gespeicherte) |
| `GetAsync(source, schemaKey, includeText)` | die gespeicherte Extraktion; `extraction.none`, wenn es keine gibt |
| `SaveCorrectionsAsync(source, schemaKey, values)` | speichert korrigierte Werte und wer sie geprüft hat; die extrahierten Werte bleiben |
| `ReextractAsync(source, schemaKey, options)` | extrahiert mit dem gespeicherten Schema erneut; Korrekturen fallen weg |

Eine `DocumentExtraction` enthält den Status (`Queued`, `Running`, `Done`, `Failed`), die extrahierten `Values` und die korrigierten (`Corrected`; `Current` sind die korrigierten Werte, sofern es welche gibt), den Beleg je Feld (`Evidence`, `EvidenceOf("total")`, Positionen als `lines[0].amount`), Warnungen, den Fehler, die Text-Engine und das Modell. `ValuesAs<T>()` liest `Current` in eine Klasse; fehlende und leere Werte behalten ihren Standardwert.

`ExtractionOptions.File` entscheidet, ob das Dokument selbst neben seinem Text an das Modell geht: `Auto` (wenn das Modell Dateien dieser Art liest und das Dokument in eine Anfrage passt, oder wenn es gar keinen Text hat), `Always` oder `Never`.

Die Bausteine sind ebenfalls öffentlich: `IDocumentTextReader` (Text und Seiten eines Dokuments), `IDocumentDataExtractor` (die Werte eines Schemas aus einem Text) und `IAiStructuredGenerator` in `Coworkee.Application.Ai` (JSON passend zu einem Schema vom konfigurierten Modell, mit Dateien). Ersetze einen davon mit einer eigenen Registrierung.

### Lange Dokumente

Der Text geht in Teilen von höchstens `PagesPerChunk` Seiten (8) und `MaxChunkCharacters` Zeichen (60.000) an das Modell. Die Werte der Teile werden zu einem Datensatz zusammengeführt: Jeder Wert kommt aus dem Teil, der sich am sichersten ist, Positionen werden der Reihe nach aneinandergehängt, und eine Position, die im nächsten Teil weitergeht, wird zu einer. Ein gescheiterter Teil ist eine Warnung; die Extraktion scheitert erst, wenn alle Teile scheitern.

## API

Alles unter `/api/v1/extractions`, angemeldet:

| Request | Macht | Berechtigung |
|---|---|---|
| `GET /status` | was der Client anbieten kann: KI konfiguriert, Textserver, OCR und die Berechtigungen des Nutzers | alle |
| `GET /{kind}/{id}?schema=invoice&text=false` | die gespeicherte Extraktion | `Extraction.View` |
| `POST /{kind}/{id}?schema=invoice&again=false` | startet sie (`again=true` extrahiert erneut) | `Extraction.Run` |
| `PUT /{kind}/{id}/corrections?schema=invoice` | speichert Korrekturen, Body `{ "values": { ... } }` | `Extraction.Correct` |
| `GET /{kind}/{id}/text` | der Text des Dokuments, wie Tika ihn gelesen hat | `Extraction.View` |

```bash
curl -X POST "https://myapp.example/api/v1/extractions/file/3f2a...?schema=invoice" -H "Authorization: Bearer $TOKEN"
curl "https://myapp.example/api/v1/extractions/file/3f2a...?schema=invoice" -H "Authorization: Bearer $TOKEN"
```

`Extraction.Run` und `Extraction.Correct` schließen `Extraction.View` ein. Jeder Request braucht außerdem Lesezugriff auf das Dokument; ein Dokument, das der Nutzer nicht lesen darf, antwortet mit *404*.

## Das Panel

`ExtractedDataPanel` zeigt die gespeicherte Extraktion eines Dokuments, startet sie und nimmt Korrekturen an:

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

Jedes Feld bekommt ein Eingabefeld seines Typs mit einem Chip für die Sicherheit; sein Tooltip zeigt Zitat und Seite. Positionen sind eine Tabelle, in der du Zeilen ergänzt und entfernst. Solange der Job läuft, zeigt das Panel den Fortschritt, und es lädt sich selbst neu, wenn sich die Extraktion ändert, auf jeder Instanz und durch jeden (Topic `extractions:{kind}:{id}`, nur für Nutzer, die das Dokument lesen dürfen). *Erneut extrahieren* fragt vorher nach, wenn dabei Korrekturen verloren gingen.

![Das Panel im dunklen Theme beim Korrigieren von Werten](../assets/screenshots/extraction-panel-dark.webp){ .shot loading=lazy }

## Import aus PDFs und Bildern

Gehört das Modul zur App, ist ein KI-Modell konfiguriert und hat der Nutzer `Extraction.Run`, nimmt der [Import-Assistent](../web/import-export.md#der-assistent) auch PDFs und Bilder an (`.pdf`, `.png`, `.jpg`, `.gif`, `.webp`, `.tif`, `.bmp`). Das Dokument wird mit dem Schema des Importziels extrahiert (`ExtractionSchema.OfAsync`), seine Datensätze werden die Zeilen mit den Beschriftungen der Felder als Spaltennamen, und der Assistent geht weiter wie bei einer CSV-Datei: Spalten, Prüfen, Import. Ohne Textserver werden nur die Dateien angeboten, die das Modell selbst liest (Bilder; PDFs bei Anthropic, OpenAI und Azure OpenAI).

![Ein PDF im Import-Assistenten: die Datensätze des Lieferscheins als Zeilen](../assets/screenshots/extraction-import-light.webp){ .shot loading=lazy }

## OCR und Textextraktion (Apache Tika)

`options.UseTextExtraction()` im AppHost ergänzt einen [Apache-Tika](https://tika.apache.org/)-Server (`apache/tika:3.4.0.0-full`, Open Source, mit Tesseract-OCR) und gibt jedem Dienst, der `Coworkee.Extraction` nutzt, den Connection String `ConnectionStrings:tika` und die OCR-Sprachen:

```csharp
options.UseTextExtraction("eng+deu+fra");                              // der Container
options.UseTextExtraction(builder.AddConnectionString("tika"));        // ein eigener Tika-Server
```

Bei einem Deployment auf Azure Container Apps läuft Tika als interne App (1 CPU, 2 GiB, interner Ingress auf Port 9998); die Dienste erreichen sie unter `https://tika.internal.<Domain der Umgebung>`. Ohne Textserver funktioniert das Modul trotzdem: PDFs und Bilder gehen als Dateien an das Modell, sofern es sie liest, andere Dokumente scheitern mit einem klaren Fehler, und `/status` sagt es dem Client.

OCR-Sprachen sind Tesseract-Codes, verbunden mit `+` (`eng`, `deu`, `fra`, `spa`, `ita`, ...); das Image `full` bringt die gängigen mit.

## Optionen

Aus `Coworkee:Extraction`:

| Option | Standard | |
|---|---|---|
| `OcrLanguages` | `eng+deu` | setzt der AppHost |
| `Ocr` | `true` | `false` liest nur die Textebene |
| `PagesPerChunk` | `8` | Seiten je Anfrage an das Modell |
| `MaxChunkCharacters` | `60000` | ein Teil endet früher, wenn er länger wird |
| `MaxPages` | `200` | spätere Seiten fallen mit einer Warnung weg |
| `MaxFileBytes` | 50 MB | größere Dokumente werden abgelehnt |
| `TextTimeout` | 5 Minuten | so lange darf Tika für ein Dokument brauchen |
| `KeepDays` | `0` | Standard der Aufbewahrung; `0` behält Extraktionen |

## Speicherung, Aufbewahrung und Datenschutz

Gespeicherte Extraktionen sind Mandantendaten (eine je Dokument und Schema). Das [Aufbewahrungs](retention.md)-Ziel *Dokumentextraktionen* löscht abgeschlossene nach den Tagen, die ein Administrator festlegt (Standard `KeepDays`, sonst bleiben sie). Sie enthalten, was das Dokument enthält: Der [Export personenbezogener Daten](../security/privacy.md) listet die Extraktionen, die ein Nutzer geprüft hat; das Löschen behält sie (sie gehören zu den Dokumenten des Mandanten) und ersetzt ihn als Prüfer durch den Tombstone.

## Grenzen

- Die Werte sind so gut wie das Modell und der Scan. Prüfe Werte mit niedriger Sicherheit; das Panel markiert sie.
- Handschrift und schlechte Scans liest Tesseract schlecht.
- Der Text eines Dokuments geht an den konfigurierten KI-Anbieter. Nutze ein selbst gehostetes Modell (Ollama), wenn er deine Server nicht verlassen darf.
- Jede Extraktion eines langen Dokuments kostet eine Anfrage je Teil.
