# Dokumentvorlagen

`Coworkee.Pdf` rendert Dokumente aus Vorlagen als **PDF**, **Word** (`.docx`) und **HTML**. PDFs rendert [Gotenberg](https://gotenberg.dev/) (MIT), ein Container mit Chromium hinter einer HTTP-API, der neben der App läuft, lokal wie in einem Deployment. Word ([HtmlToOpenXml](https://github.com/onizet/html2openxml), MIT) und HTML rendert die API selbst. Das Modul bietet:

- **Vorlagen** in HTML und [Scriban](https://github.com/scriban/scriban), wie die [Mail-Vorlagen](mailing.md). Apps definieren sie im Code; Administratoren ändern sie pro Mandant oder legen eigene an, auf einer Admin-Seite mit Live-Vorschau.
- **Listenexporte**: Der Tabellenexport, [geplante Exporte und die Export-Mail](../web/import-export.md#gemailte-und-geplante-exporte) bekommen die Formate `pdf`, `docx` und `html`, gerendert aus einer Listenvorlage. Die Bibliothek bringt eine Listenvorlage mit; Administratoren ändern sie oder legen weitere an.
- **Dokumente zu Datensätzen**: Eine an einen Datenbestand gebundene Vorlage rendert einen seiner Datensätze, so wie der Benutzer ihn sehen darf. Tabellen bieten *Herunterladen als…* pro Zeile und für die ausgewählten Zeilen an, Detailseiten einen [`DocumentDownloadButton`](#download-schaltflachen). Die Bibliothek bringt ein *Datenblatt* für jeden Datenbestand mit.

Ohne Gotenberg funktioniert alles andere weiter: Word und HTML werden gerendert, die Menüs bieten kein PDF an und der Editor zeigt die Vorschau als HTML. Ist Gotenberg konfiguriert, antwortet aber nicht, zeigt die Seite *Dienste* es als eingeschränkt an.

## Einrichtung

```csharp
// API: Tabelle cw.PdfTemplates, Endpunkte unter /api/v1/pdf, die Berechtigung Pdf.Templates.Manage, Live-Updates
[DependsOn(typeof(CoworkeePdfModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

Lege für die Tabelle `cw.PdfTemplates` eine Migration an. Das Template erledigt beides mit der Option `--pdf` (standardmäßig aus); in einer bestehenden App fügt `coworkee add pdf` das Paket, das Modul und die Migration `AddPdf` hinzu. Das Modul hängt von `CoworkeeODataModule` ab, weil Dokumente zu Datensätzen die [OData-Sets](../web/odata.md) lesen.

Der Blazor-Client braucht nichts weiter. Admin-Seite, Navigationseintrag, die Einträge der Export-Menüs und die Aktionen *Herunterladen als…* gehören zu `Coworkee.Client.Blazor` und erscheinen, sobald der Server das Modul hat.

Der [Aspire-AppHost](../hosting/aspire.md#infrastruktur-aus-den-paketen) fügt mit dem ersten Dienst, der `Coworkee.Pdf` verwendet, den Gotenberg-Container `gotenberg` hinzu. Dessen Adresse übergibt er diesen Diensten (nicht den Migrationen) als `ConnectionStrings:gotenberg`. Siehe [Gotenberg im AppHost](#gotenberg-im-app-host).

## Vorlagen im Code

```csharp
[RegisterAs(typeof(IPdfTemplateContributor), ServiceLifetime = ServiceLifetime.Singleton)]
internal sealed class SalesPdfTemplates : IPdfTemplateContributor
{
    public void Define(PdfTemplateContext context) =>
        context.Add(new PdfTemplateDefinition("Sales.Invoice", "Invoice", PdfTemplateKind.Document,
            new PdfTemplateContent(
                Body: "<h1>Rechnung {{ number }}</h1><p>{{ customer.name }}</p>{{ for line in lines }}<p>{{ line.text }}: {{ line.amount }}</p>{{ end }}",
                Footer: "<div style=\"text-align:right\"><span class=\"pageNumber\"></span> / <span class=\"totalPages\"></span></div>",
                Page: new PdfPageSettings(PdfPaperSize.A4, MarginTop: 25)),
            SampleModel: new InvoiceModel("R-1001", new("Ada & Co"), [new("Beratung", "1.200,00 €")])));
}
```

`PdfTemplateContext.AddEmbedded(assembly, key, ...)` liest den Inhalt stattdessen aus der eingebetteten Ressource `Templates/<key>.scriban` der Assembly (`<EmbeddedResource Include="Templates\*.scriban" />`). So definiert die Bibliothek ihre eigene Listenvorlage. Eine spätere Definition mit demselben Schlüssel ersetzt eine frühere; so kann eine App eine Vorlage der Bibliothek ersetzen.

| Teil | |
|---|---|
| `Key` | Buchstaben, Ziffern, Punkte, Bindestriche und Unterstriche (`Sales.Invoice`); Code und Exporte verwenden ihn |
| `Kind` | `Document`: ein eigenes Modell (eine Rechnung, ein Lieferschein) oder ein Datensatz eines Datenbestands (siehe [Vorlagen eines Datenbestands](#vorlagen-eines-datenbestands)). `List`: die Zeilen eines Exports (siehe [Listenvorlagen](#listenvorlagen)) |
| `Body` | die Seite: ein ganzes HTML-Dokument oder ein Fragment |
| `Header`, `Footer` | HTML-Schnipsel, die auf jeder Seite im oberen und unteren Rand stehen; Elemente mit der Klasse `pageNumber`, `totalPages`, `date` oder `title` zeigen diese Werte. Sie bekommen eine kleine Schrift und die Seitenränder links und rechts, außer sie sind ein ganzes Dokument (`<html>`) |
| `Page` | `PdfPageSettings`: `Paper` (`A4`, `A3`, `A5`, `Letter`, `Legal`), `Landscape`, Ränder in Millimetern (standardmäßig `MarginTop` 20, `MarginBottom` 20, `MarginLeft` 15, `MarginRight` 15, höchstens 100) |
| `SampleModel` | füllt die Vorschau und die Platzhalterliste des Editors; Administratoren können die Testdaten ändern |

Das Modell funktioniert wie das Modell einer Mail-Vorlage: Es ist ein Objekt, ein Dictionary oder ein JSON-Objekt, die Namen seiner Eigenschaften werden klein mit Unterstrichen geschrieben (`CustomerName` wird zu `customer_name`), und Textwerte werden HTML-maskiert. Bilder, Schriften und Stylesheets bettest du ein (`data:`-URLs, `<style>`) oder gibst sie mit `IPdfRenderer` als Dateien mit (unten). Das Chromium von Gotenberg lädt keine entfernten Adressen, eine Vorlage erreicht also keine internen Dienste.

## Rendern

```csharp
public sealed class InvoicePdf(IPdfTemplateService pdf)
{
    public Task<byte[]> RenderAsync(Invoice invoice, CancellationToken ct) =>
        pdf.RenderAsync("Sales.Invoice", new InvoiceModel(invoice.Number, new(invoice.CustomerName), [.. invoice.Lines.Select(l => new InvoiceLine(l.Text, l.Amount.ToString("C")))]), ct);
}
```

`IPdfTemplateService` rendert die Vorlage, die für den Mandanten der Anfrage gilt: seine gespeicherte Fassung, wenn ein Administrator eine geändert oder angelegt hat, sonst die aus dem Code.

- `RenderAsync` wirft eine `ArgumentException` für einen unbekannten Schlüssel und eine `PdfRenderException`, wenn kein Renderer konfiguriert ist oder Gotenberg fehlschlägt. `Available` sagt dir vorher, ob ein Renderer konfiguriert ist.
- `RenderAsync(key, model, format, ct)` und `RenderContentAsync(content, model, format, ct)` rendern stattdessen Word (`ExportFileFormat.Docx`) oder HTML (`ExportFileFormat.Html`), ohne Gotenberg.
- `RenderContentAsync` rendert einen nicht gespeicherten `PdfTemplateContent`.
- `ResolveAsync` liefert die Vorlage, die gilt.
- `RenderHtmlAsync` liefert das HTML, bevor es ein PDF wird (für Tests oder einen Mailtext).

Um beliebiges HTML ohne Vorlage zu rendern, nutze `IPdfRenderer`:

```csharp
var file = await renderer.RenderAsync(new PdfDocument(html)
{
    Footer = "<span class=\"pageNumber\"></span>",
    Page = new PdfPageSettings(PdfPaperSize.A5, Landscape: true),
    Assets = [new PdfAsset("logo.png", logoBytes)],   // <img src="logo.png">
}, ct);
```

![Ein Lieferschein, von Gotenberg aus einer Dokumentvorlage gerendert](../assets/screenshots/pdf-delivery-note.webp){ .shot loading=lazy }

Ein PDF als Mail-Anhang:

```csharp
var invoice = await pdf.RenderAsync("Sales.Invoice", model, ct);
await mails.QueueWithAttachmentsAsync(customer.Email, "Orders.Invoice", model, culture: null,
    [new MailAttachment($"rechnung-{model.Number}.pdf", "application/pdf", invoice)], ct);
```

## Die Admin-Seite

*Administration → Kommunikation → Dokumentvorlagen* (`Pdf.Templates.Manage`, Schlüssel `pdf-templates`, `/cw/admin/pdf/templates`) listet die Vorlagen des Mandanten mit Name, Schlüssel, Art, Datenbestand und Status auf:

- **Standard**: aus dem Code, unverändert
- **angepasst**: aus dem Code, von einem Administrator dieses Mandanten geändert
- **eigene**: von einem Administrator angelegt

*Neue Vorlage* legt eine Liste (eine Kopie der Standard-Listenvorlage) oder ein Dokument an (ein kleiner Lieferschein als Ausgangspunkt). *Duplizieren* kopiert eine beliebige Vorlage unter einem neuen Schlüssel. Eine eigene Vorlage kannst du löschen, eine angepasste auf den Standard zurücksetzen.

![Die PDF-Vorlagen eines Mandanten: die geänderte Standardliste, eine eigene Preisliste und ein eigener Lieferschein](../assets/screenshots/pdf-templates-light.webp){ .shot loading=lazy }

Der Editor (Schlüssel `pdf-template`) hat Felder für Name, Papier, Querformat und die vier Ränder, bei einem Dokument auch für den Datenbestand. Inhalt, Kopfzeile, Fußzeile und Testdaten haben je einen Reiter im Code-Editor; `{{` bietet die Platzhalter der Testdaten an.

Nach jeder Änderung und einer kurzen Pause wird die Vorschau auf dem Server mit dem echten Gotenberg neu gerendert (ohne es als HTML) und mit `MudExFileDisplay` angezeigt. Vorlagenfehler (Scriban-Syntax, eine fehlende Schleifenvariable, Testdaten, die kein JSON-Objekt sind) stehen mit Zeile und Spalte unter dem Editor. *Speichern* legt die Vorlage für diesen Mandanten ab. Verlässt du die Seite mit ungespeicherten Änderungen, wirst du vorher gefragt; die Zurück-Schaltfläche oben links führt zur Liste.

![Der Lieferschein im Editor mit der PDF-Vorschau daneben, dunkel](../assets/screenshots/pdf-template-editor-dark.webp){ .shot loading=lazy }

![Die Standard-Listenvorlage mit ihren Testdaten](../assets/screenshots/pdf-template-list-editor-light.webp){ .shot loading=lazy }

Vorlagen werden pro Mandant gespeichert. Eine Änderung in einem Mandanten wirkt sich auf keinen anderen aus, und eine gespeicherte Vorlage mit dem Schlüssel einer Code-Vorlage überschreibt diese nur in diesem Mandanten. Wenn jemand eine Vorlage speichert, zurücksetzt oder löscht, werden die Liste und offene Editoren bei allen Administratoren sofort aktualisiert. Ein Editor mit ungespeicherten Änderungen behält sie und sagt, dass jemand anderes gespeichert hat. Die Menüs *Exportieren* und *Herunterladen als…* zeigen den Benutzern des Mandanten neue oder gelöschte Vorlagen beim nächsten Öffnen.

## Listenvorlagen

Eine Listenvorlage rendert die Zeilen eines Exports als PDF, Word oder HTML. Ihr Modell:

| Name | |
|---|---|
| `title` | der Titel des Datenbestands in der Sprache des Lesers (siehe [Werte und Namen](#werte-und-namen)); die Datei behält ihren eigenen Namen (`fileName`) |
| `columns` | die Spaltenüberschriften, in Reihenfolge: die Titel, die die Tabelle zeigt, sonst die Bezeichnungen der Felder |
| `fields` | die Felder der Spalten, wie die OData-Route sie nennt (`HouseBill`) |
| `rows` | die Zeilen, jede mit `cells`, den lesbaren Werten in der Reihenfolge der Spalten, und `values`, denselben Werten, wie sie gespeichert sind |
| `total` | die Zeilen, auf die die Abfrage passt |
| `shown`, `truncated` | die aufgeführten Zeilen und ob es mehr gab (`Coworkee:Pdf:MaxListRows`, standardmäßig 5.000) |
| `generated` | wann, in UTC, als Text (`2026-12-08 09:30 UTC`) |

Die Listenvorlage `Data.List` der Bibliothek ist der Standard jedes Exports aus einer Vorlage. Sie ist im Querformat, mit Titel, Zeit und Anzahl in der Kopfzeile, Titel und Seitenzahlen in der Fußzeile und einer Tabelle, deren Kopf sich auf jeder Seite wiederholt. Sie ist sprachneutral und passt so zu jedem Mandanten; Administratoren ändern sie auf der Admin-Seite wie jede Vorlage.

Du kannst aus allen Listenvorlagen des Mandanten (`Kind = List`) wählen:

- im Export-Menü der Tabellen, als *PDF: Name*, *Word: Name* und *HTML: Name* (nur *PDF*, *Word*, *HTML*, solange es nur eine gibt)
- im Dialog der geplanten Exporte, als *Vorlage*
- mit dem Query-Parameter `template` des Export-Endpunkts (`format=pdf`, `docx` oder `html`)

![Das Export-Menü einer Tabelle mit den PDF-Listenvorlagen](../assets/screenshots/pdf-export-menu-light.webp){ .shot loading=lazy }

![Seite eins eines PDF-Exports der Produkte](../assets/screenshots/pdf-list-export.webp){ .shot loading=lazy }

![Ein geplanter Export als PDF mit der Wahl der Listenvorlage, dunkel](../assets/screenshots/pdf-export-schedule-dark.webp){ .shot loading=lazy }

## Vorlagen eines Datenbestands

Eine Dokumentvorlage mit Datenbestand (`EntitySet`) rendert einen Datensatz dieses [OData-Sets](../web/odata.md). Gib `"Shipments"` für einen Datenbestand an, `"*"` (`DocumentSets.Any`) für jeden und keinen für ein eigenes Modell.

Der Datensatz wird gelesen wie beim Export. Die Berechtigung des Sets, seine [Zeilenfilter](../features/data-filters.md), der Mandant, verborgene Felder und Felder hinter einer Berechtigung (`Hide`, `HideUnless`) gelten, und für den Export markierte berechnete Eigenschaften sind dabei. Die Gruppenauswahl schränkt ihn nicht ein: Wer einen Datensatz öffnen darf, darf ihn auch herunterladen.

| Name | |
|---|---|
| `title` | die Anzeigeeigenschaft des Datensatzes (`Name`, `Title`, `DisplayName`, `Code`, `Key`, sonst sein erstes Textfeld), wenn der Benutzer sie lesen darf, sonst sein Schlüssel |
| `set`, `key` | der Titel des Datenbestands in der Sprache des Lesers und der Schlüssel des Datensatzes |
| `generated` | wann, in UTC, als Text |
| `fields` | jedes mit `name`, `label` (die Bezeichnung des Felds in der Sprache des Lesers), `value` (lesbar) und `raw` (wie gespeichert), in der Reihenfolge der Exportspalten |
| `record` | die lesbaren Werte nach Feld: `{{ record.house_bill }}` für `HouseBill` |
| `raw` | die Werte, wie sie gespeichert sind, nach Feld: `{{ raw.weight > 10 }}`, `{{ raw.created_at \| date.to_string '%d.%m.%Y' }}` |

`record` und `fields[].value` sind Texte zum Drucken. `raw` und `fields[].raw` sind die Zahlen, Datumsangaben, Wahrheitswerte und Texte selbst, für Bedingungen, Summen und eigene Formate. Navigationseigenschaften werden nicht aufgelöst: Eine Vorlage zeigt die Felder des Datensatzes selbst.

### Werte und Namen

Dokumente und PDF-, Word- und HTML-Exporte zeigen Werte und Namen in lesbarer Form, in der Sprache, die in der App gewählt ist. Das ist das `Accept-Language` der Anfrage, das der Blazor-Client setzt. Es gilt auch für Zahlen und Datumsangaben; die API selbst parst weiter englisch.

Einen Text in einer Vorlage übersetzt du mit `{{ t "Shipper" }}`. Verwendet werden die Übersetzungen der App (`Localization/<culture>.json`), HTML-maskiert, oder der Text selbst, wenn es keine gibt. Eine Uhrzeit von genau Mitternacht UTC erscheint als Datum ohne Uhrzeit (eine als `DateTimeOffset` gespeicherte ETA).



| | |
|---|---|
| Zahlen | ohne Nullen am Ende (`89.9000` wird `89,9`, `1234.5` wird `1.234,5`); Geldbeträge behalten zwei Stellen (`89,90`): ein `decimal` mit `[DataType(DataType.Currency)]` oder eine Spalte mit zwei Nachkommastellen (Scale 2), wie sie `money`-Felder der CLI bekommen |
| Zeiten | `DateTimeOffset`- und UTC-`DateTime`-Werte in UTC mit dem Zusatz `UTC` (`08.12.2026 09:30 UTC`); die Bibliothek kennt keine Zeitzone eines Benutzers oder Mandanten. Ein `DateTime` ohne Zone und `DateOnly` erscheinen, wie sie gespeichert sind |
| Wahrheitswerte | *Ja* und *Nein*, übersetzt |
| Enum-Werte | ihre Bezeichnung (`[Display]`, `[Description]`, sonst der Name in Worten), übersetzt |
| Feldbezeichnungen | `[Display]`, `[DisplayName]` oder `[Description]` der Eigenschaft, sonst ihr Name in Worten (`HouseBill`: *House bill*, `BrandId`: *Brand*), übersetzt; dieselben Bezeichnungen wie im Import-Assistenten |
| Titel der Datenbestände | der Anzeigename des Datenbestands, sonst sein Name in Worten (`DocumentTypes`: *Document types*), übersetzt |

CSV-, Excel- und JSON-Exporte behalten die gespeicherten Werte. `ReadableValues.Text(value, culture, translate, money)` formatiert einen Wert für ein eigenes Modell genauso.

Der Titel eines Datenbestands kommt aus seiner Registrierung. Er steht auf den Kacheln von Import und Export, in der Ereignisauswahl der Webhooks, in den Auswahlfeldern der Dokumentvorlagen, in Dokumenten und in Listenexporten. Ist der Name eines Datenbestands in Worten nicht gut lesbar, gib ihm einen Anzeigenamen. Das ist ein englischer Text, der über die Texte der App übersetzt wird:

```csharp
services.AddODataEntity<CmsPage>("CmsPages", CmsPermissions.Manage, o => o.DisplayName("CMS pages"));
```

### Dateinamen

Ein Dokument wird als `<Name> - <Titel des Datensatzes>.<Format>` heruntergeladen. Der Name ist der der Vorlage; bei einer Vorlage für jeden Datenbestand, wie dem Datenblatt, ist es der Titel des Datenbestands (`Parcel label - Blue box.pdf`, `Produkte - Espressomaschine.pdf`). Zeichen, die Dateisysteme nicht erlauben, fallen weg. Mehrere Datensätze werden als `<Name>.zip` mit einer gleich benannten Datei je Datensatz heruntergeladen (`Produkte - Twin.html`, `Produkte - Twin (2).html`) oder zusammengefügt als `<Name>.pdf`.

```csharp
[RegisterAs(typeof(IPdfTemplateContributor), ServiceLifetime = ServiceLifetime.Singleton)]
internal sealed class ShipmentPdfTemplates : IPdfTemplateContributor
{
    public void Define(PdfTemplateContext context) =>
        context.Add(new PdfTemplateDefinition("Shipments.Advice", "Shipping advice", PdfTemplateKind.Document,
            new PdfTemplateContent("<h1>Sendung {{ record.number }}</h1><p>{{ record.origin }} → {{ record.destination }}</p>"),
            RecordModel.Sample()) { EntitySet = "Shipments" });
}
```

`context.AddRecordTemplate(assembly, key, name, entitySet, header, footer, page)` macht dasselbe mit dem Inhalt aus `Templates/<key>.scriban`. So ist das *Datenblatt* der Bibliothek definiert (`Data.Record`, jeder Datenbestand: Titel, Datenbestand und Schlüssel, eine Tabelle aller Felder, Seitenzahlen in der Fußzeile).

Im Editor bekommt eine Vorlage eines Datenbestands dessen Felder als Testdaten und Platzhalter. Mit *Vorschau mit einem Datensatz* suchst du einen echten Datensatz für die Vorschau; bei einer Vorlage für jeden Datenbestand wählst du zuerst den Datenbestand. Eine Code-Vorlage behält ihren Datenbestand. Administratoren können ihre eigenen Dokumentvorlagen an jeden Datenbestand binden, der Dokumente anbietet.

![Eine eigene Dokumentvorlage, an den Datenbestand Products gebunden, in der Vorschau mit dem Datensatz Rain jacket (Solar) (englische Oberfläche)](../assets/screenshots/pdf-template-set-preview-light.webp){ .shot loading=lazy }

![Die Vorlagen mit ihrem Datenbestand: das Produktdatenblatt für Products, das Datenblatt für jeden Datenbestand, dunkel (Vampire) (englische Oberfläche)](../assets/screenshots/pdf-templates-set-dark.webp){ .shot loading=lazy }

![Seite eins des Datenblatts eines Produkts als PDF: Titel, Datenbestand und Schlüssel, alle Felder in einer Tabelle (englische Oberfläche)](../assets/screenshots/pdf-record-sheet.webp){ .shot loading=lazy }

Ein Datenbestand bietet Dokumente an, solange seine Registrierung nichts anderes festlegt:

```csharp
services.AddODataEntity<AuditEntry>("AuditEntries", AuditPermissions.View, o => o.WithoutDocuments());
```

## Download-Schaltflächen

`CoworkeeDataTable` zeigt *Herunterladen als…* in den Zeilenaktionen und, mit `MultiSelection`, für die ausgewählten Zeilen. Es erscheint, wenn der Datenbestand Vorlagen hat und der Benutzer ihn sehen darf. Das Menü listet jede Vorlage mit ihren Formaten auf. Mehrere Zeilen werden als ein ZIP heruntergeladen (eine Datei pro Datensatz) oder, bei PDF, als *PDF, eine Datei*, von Gotenberg zusammengefügt. `Documents="false"` schaltet es für eine Tabelle aus.

![*Herunterladen als…* einer Produktzeile: das Produktdatenblatt und das Datenblatt, je als PDF, Word und HTML (Mint) (englische Oberfläche)](../assets/screenshots/pdf-download-menu-light.webp){ .shot loading=lazy }

Detailseiten verwenden dasselbe Menü:

```razor
<DocumentDownloadButton EntitySet="Shipments" Key="@Id.ToString()" />
<DocumentDownloadButton EntitySet="Shipments" Keys="@selectedIds" Text="Alle herunterladen" />
```

Die Komponente liegt in `@using Coworkee.Client.Blazor.Components.Documents`. Die Schaltfläche zeigt nichts an, wenn es keine Vorlage gibt, der Benutzer den Datenbestand nicht sehen darf oder die App kein Pdf-Modul hat. Mit `IconOnly`, `Variant`, `Color`, `Size` und `Class` gestaltest du sie.

## Gotenberg im App-Host

| | |
|---|---|
| Image | `gotenberg/gotenberg:8.40.0` (`GotenbergResourceExtensions.Image`, `.Tag`) |
| Endpunkt | `http`, Port 3000, intern; in einem Deployment Ingress nur innerhalb der Umgebung |
| Argumente | `gotenberg --chromium-deny-list=^(?!file:///tmp/).*`: Chromium lädt nur die Dateien der Anfrage |
| Health | `/health`; die Seite *Dienste* zeigt die Kachel *Gotenberg* |
| Azure | 1 CPU und 2 GiB (`coworkee deploy azure`) |

```csharp
var app = builder.AddCoworkeeApp("myapp", options =>
{
    options.ConfigureGotenberg(gotenberg => gotenberg.WithEnvironment("API_TIMEOUT", "120s"));   // der Container des AppHosts
    // oder ein eigenes Gotenberg statt des Containers:
    // options.UseGotenberg(builder.AddConnectionString("gotenberg"));                           // http://host:3000
    // oder gar kein PDF-Rendering für die Dienste mit dem Modul:
    // options.Without(CoworkeeModules.Pdf);
});
```

Außerhalb von Aspire setzt du `ConnectionStrings:gotenberg` oder `Coworkee:Pdf:GotenbergUrl` auf die Adresse eines Gotenberg. Starte es mit derselben Deny-Liste (`docker run -p 3000:3000 gotenberg/gotenberg:8.40.0 gotenberg "--chromium-deny-list=^(?!file:///tmp/).*"`).

| Option (`Coworkee:Pdf`) | Standard | |
|---|---|---|
| `GotenbergUrl` | der Connection-String `gotenberg` | die Adresse von Gotenberg; fehlt beides, wird nichts gerendert und kein PDF angeboten |
| `Timeout` | 2 Minuten | wie lange ein PDF dauern darf |
| `MaxListRows` | 5000 | höchstens so viele Zeilen stehen in einem Export aus einer Vorlage; die Listenvorlage sagt, wenn es mehr gab |
| `ListRowsPerPart` | 1000 | eine längere PDF-Liste wird in Teilen mit so vielen Zeilen gerendert und zu einer Datei zusammengefügt: Chromium scheitert daran, ein Dokument mit einigen tausend Tabellenzeilen zu drucken. `part` im Modell (`number`, `count`, `first`, `last`, `of`) nennt die Zeilen jedes Teils; die Standard-Listenvorlage zeigt sie im Kopf und in der Fußzeile, die Seitenzahlen zählen innerhalb des Teils. Word und HTML bleiben ein Dokument |
| `MaxBulkDocuments` | 200 | höchstens so viele Datensätze enthält ein Download |
| `DocumentFormats` | alle | die angebotenen Formate, z. B. `["Pdf", "Docx"]`; PDF nur, solange Gotenberg konfiguriert ist |

## Berechtigungen

| Berechtigung | |
|---|---|
| `Pdf.Templates.Manage` | die Admin-Seite: Vorlagen auflisten, ändern, anlegen, löschen und in der Vorschau ansehen. Die Systemrolle *Admin* hat sie |

Um eine Liste aus einer Vorlage zu exportieren, brauchen Benutzer nicht mehr als für den Export selbst (die Berechtigung des Sets). Für ein Dokument zu einem Datensatz brauchen sie die Ansichtsberechtigung des Sets. `GET /api/v1/pdf/status` sagt Clients, ob PDF gerendert wird und welche Listenvorlagen es gibt; jeder angemeldete Benutzer darf es aufrufen.

## Endpunkte

| Endpunkt | |
|---|---|
| `GET /api/v1/pdf/status` | `PdfStatusDto`: `available`, die Listenvorlagen (`key`, `displayName`) und die angebotenen `formats` |
| `GET /api/v1/pdf/templates` | die Vorlagen des Mandanten (`PdfTemplateSummaryDto`: Schlüssel, Name, Art, `isCode`, `isOverridden`, letzte Änderung) |
| `GET /api/v1/pdf/templates/{key}` | eine Vorlage mit Inhalt, Kopf- und Fußzeile, Seite, Testdaten und den Platzhaltern der Testdaten |
| `PUT /api/v1/pdf/templates/{key}` | sie für den Mandanten anlegen oder ändern (`SavePdfTemplateRequest`); eine Code-Vorlage behält ihre Art |
| `DELETE /api/v1/pdf/templates/{key}` | eine eigene Vorlage löschen oder eine angepasste zurücksetzen (eine unveränderte Vorlage aus dem Code bleibt, wie sie ist); `404` für einen unbekannten Schlüssel |
| `POST /api/v1/pdf/templates/preview?format=&set=&record=` | ein `SavePdfTemplateRequest`, gerendert mit seinen Testdaten oder mit dem Datensatz `record` aus `set`; `format` `pdf` (Standard; `409` `pdf.unavailable` ohne Gotenberg), `docx` oder `html`; `400` bei Vorlagenfehlern |
| `GET /api/v1/pdf/sets` | die Datenbestände, an die sich Dokumentvorlagen binden lassen |
| `GET /api/v1/pdf/sets/{set}/sample` | Testdaten und Platzhalter eines Datensatzes des Datenbestands |
| `GET /api/v1/pdf/sets/{set}/records?search=` | Datensätze eines Datenbestands für die Vorschau |
| `GET /api/v1/documents/{set}` | `DocumentOptionsDto`: die Vorlagen des Datenbestands, die Formate und `maxBulk` (Ansichtsberechtigung des Sets) |
| `GET /api/v1/documents/{set}/{key}?template=&format=` | das Dokument eines Datensatzes; ohne `template` die erste Vorlage des Datenbestands, ohne `format` PDF; `404` für einen Datensatz, den der Benutzer nicht sehen kann, `403` ohne Ansichtsberechtigung |
| `POST /api/v1/documents/{set}` | `DocumentsRequest` (`keys`, `template`, `format`, `merge`): ein ZIP oder mit `merge` ein PDF; `400` über `MaxBulkDocuments` |

```bash
curl -H "Authorization: Bearer $KEY" "https://app.example.com/api/v1/documents/Shipments/0193d4f2-…?template=Data.Record&format=docx" -o sendung.docx
curl -H "Authorization: Bearer $KEY" -H "Content-Type: application/json" -d '{"keys":["1","2"],"format":"pdf","merge":true}' \
     https://app.example.com/api/v1/documents/Shipments -o sendungen.pdf
```

## Formate und ihre Grenzen

| Format | Braucht | Kopf, Fuß, Seite | Grenzen |
|---|---|---|---|
| PDF | Gotenberg | ja, mit Seitenzahlen | keine über HTML und CSS von Chromium hinaus |
| Word | nichts | ja: Kopf- und Fußzeile (mit den Feldern `PAGE` und `NUMPAGES`), Papier, Ausrichtung, Ränder | Stylesheets (`<style>`), Flex- und Grid-Layouts gehen verloren; Inline-Styles, Tabellen, Listen, Überschriften und `data:`-Bilder bleiben erhalten; entfernte Bilder werden übersprungen |
| HTML | nichts | nur der Inhalt | die Seite, wie der Browser sie zeigt; beim Drucken gelten die Seiteneinstellungen des Browsers |

## Weitere Einsatzmöglichkeiten

Du kannst dieselben Dienste für mehr als Exporte und Dokumente zu Datensätzen nutzen: Rechnungen oder Lieferscheine als Anhang an den Mails eines Workflows, ein PDF eines Dashboards oder Berichts oder ein monatlicher Kontoauszug, den ein Hintergrundjob verschickt. Du brauchst dafür jeweils eine Dokumentvorlage im Code und einen Aufruf von `IPdfTemplateService.RenderAsync`.
