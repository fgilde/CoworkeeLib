# PDF-Vorlagen

`Coworkee.Pdf` macht aus HTML ein PDF, mit [Gotenberg](https://gotenberg.dev/) (MIT): ein Container mit Chromium hinter einer HTTP-API, der neben der App läuft, lokal wie in einem Deployment. Darauf bauen auf:

- **Vorlagen** in HTML und [Scriban](https://github.com/scriban/scriban), wie die [Mail-Vorlagen](mailing.md): Apps definieren sie im Code, Administratoren ändern sie pro Mandant oder legen eigene an, auf einer Admin-Seite mit Live-Vorschau.
- **PDF-Exporte**: Der Tabellenexport, [geplante Exporte und die Export-Mail](../web/import-export.md#gemailte-und-geplante-exporte) bekommen das Format `pdf`, gerendert aus einer Listenvorlage. Die Bibliothek bringt eine Listenvorlage mit; Administratoren ändern sie oder legen weitere an.

Ohne Gotenberg geht nichts kaputt: Die Export-Menüs bieten kein PDF an und die Admin-Seite sagt, dass Vorschau und Exporte aus sind. Ein konfiguriertes Gotenberg, das nicht antwortet, erscheint auf der Seite *Dienste* als eingeschränkt.

## Einrichtung

```csharp
// API: Tabelle cw.PdfTemplates, Endpunkte unter /api/v1/pdf, die Berechtigung Pdf.Templates.Manage, Live-Updates
[DependsOn(typeof(CoworkeePdfModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

Für die Tabelle `cw.PdfTemplates` braucht es eine Migration. Das Template erledigt beides mit der Option `--pdf` (standardmäßig aus); in einer bestehenden App fügt `coworkee add pdf` das Paket, das Modul und die Migration `AddPdf` hinzu. Der Blazor-Client braucht nichts weiter: Admin-Seite, Navigationseintrag und die PDF-Einträge der Export-Menüs gehören zu `Coworkee.Client.Blazor` und erscheinen, sobald der Server das Modul hat.

Der [Aspire-App-Host](../hosting/aspire.md#infrastruktur-aus-den-paketen) fügt mit dem ersten Dienst, der `Coworkee.Pdf` verwendet, den Gotenberg-Container `gotenberg` hinzu und gibt diesen Diensten (nicht den Migrationen) seine Adresse als `ConnectionStrings:gotenberg`. Siehe [Gotenberg im App-Host](#gotenberg-im-app-host).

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

`PdfTemplateContext.AddEmbedded(assembly, key, ...)` liest den Inhalt stattdessen aus der eingebetteten Ressource `Templates/<key>.scriban` der Assembly (`<EmbeddedResource Include="Templates\*.scriban" />`), so wie die Bibliothek ihre eigene Listenvorlage. Eine spätere Definition mit demselben Schlüssel ersetzt eine frühere; so kann eine App eine Vorlage der Bibliothek ersetzen.

| Teil | |
|---|---|
| `Key` | Buchstaben, Ziffern, Punkte, Bindestriche und Unterstriche (`Sales.Invoice`); Code und Exporte verwenden ihn |
| `Kind` | `Document`: ein eigenes Modell (eine Rechnung, ein Lieferschein). `List`: die Zeilen eines PDF-Exports (siehe [Listenvorlagen](#listenvorlagen)) |
| `Body` | die Seite: ein ganzes HTML-Dokument oder ein Fragment |
| `Header`, `Footer` | HTML-Schnipsel, die auf jeder Seite im oberen und unteren Rand stehen; Elemente mit der Klasse `pageNumber`, `totalPages`, `date` oder `title` zeigen diese Werte. Sie bekommen eine kleine Schrift und die Seitenränder links und rechts, außer sie sind ein ganzes Dokument (`<html>`) |
| `Page` | `PdfPageSettings`: `Paper` (`A4`, `A3`, `A5`, `Letter`, `Legal`), `Landscape`, Ränder in Millimetern (standardmäßig `MarginTop` 20, `MarginBottom` 20, `MarginLeft` 15, `MarginRight` 15, höchstens 100) |
| `SampleModel` | füllt die Vorschau und die Platzhalterliste des Editors; Administratoren können die Testdaten ändern |

Das Modell funktioniert wie das Modell einer Mail-Vorlage: ein Objekt, ein Dictionary oder ein JSON-Objekt, Membernamen klein mit Unterstrichen (`CustomerName` wird zu `customer_name`), Textwerte HTML-escaped. Bilder, Schriften und Stylesheets werden eingebettet (`data:`-URLs, `<style>`) oder mit `IPdfRenderer` als Dateien mitgegeben (unten): Das Chromium von Gotenberg lädt keine entfernte Adresse, eine Vorlage erreicht also keine internen Dienste.

## Rendern

```csharp
public sealed class InvoicePdf(IPdfTemplateService pdf)
{
    public Task<byte[]> RenderAsync(Invoice invoice, CancellationToken ct) =>
        pdf.RenderAsync("Sales.Invoice", new InvoiceModel(invoice.Number, new(invoice.CustomerName), [.. invoice.Lines.Select(l => new InvoiceLine(l.Text, l.Amount.ToString("C")))]), ct);
}
```

`IPdfTemplateService` rendert die Vorlage, die der Mandant der Anfrage verwendet: seine gespeicherte Fassung, wenn ein Administrator eine geändert oder angelegt hat, sonst die aus dem Code. `RenderAsync` wirft eine `ArgumentException` für einen unbekannten Schlüssel und eine `PdfRenderException`, wenn kein Renderer konfiguriert ist oder Gotenberg scheitert; `Available` sagt vorher, ob ein Renderer konfiguriert ist. `ResolveAsync` liefert die wirksame Vorlage, `RenderContentAsync` rendert einen nicht gespeicherten `PdfTemplateContent`, `RenderHtmlAsync` liefert das HTML, bevor es ein PDF wird (für Tests oder einen Mailtext).

Unterhalb der Vorlagen rendert `IPdfRenderer` beliebiges HTML:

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

*Administration → Kommunikation → PDF-Vorlagen* (`Pdf.Templates.Manage`, Schlüssel `pdf-templates`, `/cw/admin/pdf/templates`) listet die Vorlagen des Mandanten mit Name, Schlüssel, Art und Status: **Standard** (aus dem Code, unverändert), **angepasst** (aus dem Code, von einem Administrator dieses Mandanten geändert) und **eigene** (von einem Administrator angelegt). *Neue Vorlage* legt eine Liste (eine Kopie der Standard-Listenvorlage) oder ein Dokument an (ein kleiner Lieferschein als Ausgangspunkt); *Duplizieren* kopiert eine beliebige Vorlage unter einem neuen Schlüssel; eine eigene Vorlage lässt sich löschen, eine angepasste auf den Standard zurücksetzen.

![Die PDF-Vorlagen eines Mandanten: die geänderte Standardliste, eine eigene Preisliste und ein eigener Lieferschein](../assets/screenshots/pdf-templates-light.webp){ .shot loading=lazy }

Der Editor (Schlüssel `pdf-template`) hat Name, Papier, Querformat und die vier Ränder sowie Reiter für Inhalt, Kopfzeile, Fußzeile und Testdaten im Code-Editor; `{{` bietet die Platzhalter der Testdaten an. Jede Änderung rendert die Vorschau nach einer kurzen Pause neu, auf dem Server mit dem echten Gotenberg, angezeigt mit `MudExFileDisplay`; Vorlagenfehler (Scriban-Syntax, eine fehlende Schleifenvariable, Testdaten, die kein JSON-Objekt sind) stehen mit Zeile und Spalte unter dem Editor. *Speichern* legt die Vorlage für diesen Mandanten ab; wer mit ungespeicherten Änderungen geht, wird vorher gefragt.

![Der Lieferschein im Editor mit der PDF-Vorschau daneben, dunkel](../assets/screenshots/pdf-template-editor-dark.webp){ .shot loading=lazy }

![Die Standard-Listenvorlage mit ihren Testdaten](../assets/screenshots/pdf-template-list-editor-light.webp){ .shot loading=lazy }

Vorlagen werden pro Mandant gespeichert: Eine Änderung in einem Mandanten berührt keinen anderen, und eine gespeicherte Vorlage mit dem Schlüssel einer Code-Vorlage überschreibt diese nur in diesem Mandanten. Speichern, Zurücksetzen und Löschen aktualisieren die Liste und einen offenen Editor bei allen Administratoren sofort; ein Editor mit ungespeicherten Änderungen behält sie und sagt, dass jemand anderes gespeichert hat. Die Export-Menüs aller Benutzer des Mandanten übernehmen neue oder gelöschte Listenvorlagen beim nächsten Öffnen.

## Listenvorlagen

Eine Listenvorlage rendert die Zeilen eines PDF-Exports. Ihr Modell:

| Name | |
|---|---|
| `title` | der Dateiname des Exports ohne Endung (der Name des Sets, außer `fileName` sagt etwas anderes) |
| `columns` | die Spaltenüberschriften, in Reihenfolge |
| `rows` | die Zeilen, jede mit `cells`: die Texte in der Reihenfolge der Spalten, in der Kultur des Benutzers formatiert; `true` ist `✓` |
| `total` | die Zeilen, auf die die Abfrage passt |
| `shown`, `truncated` | die aufgeführten Zeilen und ob es mehr gab (`Coworkee:Pdf:MaxListRows`, standardmäßig 5.000) |
| `generated` | wann, als Text (`2026-12-08 09:30 UTC`) |

Die Listenvorlage `Data.List` der Bibliothek (Querformat, eine Kopfzeile mit Titel, Zeit und Anzahl, eine Fußzeile mit Titel und Seitenzahlen, eine Tabelle, deren Kopf sich auf jeder Seite wiederholt) ist der Standard jedes PDF-Exports. Sie ist sprachneutral und passt so zu jedem Mandanten; Administratoren ändern sie auf der Admin-Seite wie jede Vorlage. Jede Listenvorlage des Mandanten (`Kind = List`) steht im Export-Menü der Tabellen als *PDF: Name* (nur *PDF*, solange es eine gibt), im Dialog der geplanten Exporte als *PDF-Vorlage* und über den Query-Parameter `template` des Export-Endpunkts zur Wahl.

![Das Export-Menü einer Tabelle mit den PDF-Listenvorlagen](../assets/screenshots/pdf-export-menu-light.webp){ .shot loading=lazy }

![Seite eins eines PDF-Exports der Produkte](../assets/screenshots/pdf-list-export.webp){ .shot loading=lazy }

![Ein geplanter Export als PDF mit der Wahl der Listenvorlage, dunkel](../assets/screenshots/pdf-export-schedule-dark.webp){ .shot loading=lazy }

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
    options.ConfigureGotenberg(gotenberg => gotenberg.WithEnvironment("API_TIMEOUT", "120s"));   // der Container des App-Hosts
    // oder ein eigenes Gotenberg statt des Containers:
    // options.UseGotenberg(builder.AddConnectionString("gotenberg"));                           // http://host:3000
    // oder gar kein PDF-Rendering für die Dienste mit dem Modul:
    // options.Without(CoworkeeModules.Pdf);
});
```

Außerhalb von Aspire zeigt `ConnectionStrings:gotenberg` oder `Coworkee:Pdf:GotenbergUrl` auf ein Gotenberg; gestartet mit derselben Deny-Liste (`docker run -p 3000:3000 gotenberg/gotenberg:8.40.0 gotenberg "--chromium-deny-list=^(?!file:///tmp/).*"`).

| Option (`Coworkee:Pdf`) | Standard | |
|---|---|---|
| `GotenbergUrl` | der Connection String `gotenberg` | die Adresse von Gotenberg; fehlt beides, wird nichts gerendert und kein PDF angeboten |
| `Timeout` | 2 Minuten | wie lange ein PDF dauern darf |
| `MaxListRows` | 5000 | höchstens so viele Zeilen listet ein PDF-Export; die Listenvorlage sagt, wenn es mehr gab |

## Berechtigungen

| Berechtigung | |
|---|---|
| `Pdf.Templates.Manage` | die Admin-Seite: Vorlagen auflisten, ändern, anlegen, löschen und in der Vorschau ansehen. Die Systemrolle *Admin* hat sie |

Eine Liste als PDF zu exportieren braucht nicht mehr als der Export selbst (die Berechtigung des Sets). `GET /api/v1/pdf/status`, das Clients sagt, ob PDF gerendert wird und welche Listenvorlagen es gibt, steht jedem angemeldeten Benutzer offen.

## Endpunkte

| Endpunkt | |
|---|---|
| `GET /api/v1/pdf/status` | `PdfStatusDto`: `available` und die Listenvorlagen (`key`, `displayName`) |
| `GET /api/v1/pdf/templates` | die Vorlagen des Mandanten (`PdfTemplateSummaryDto`: Schlüssel, Name, Art, `isCode`, `isOverridden`, letzte Änderung) |
| `GET /api/v1/pdf/templates/{key}` | eine Vorlage mit Inhalt, Kopf- und Fußzeile, Seite, Testdaten und den Platzhaltern der Testdaten |
| `PUT /api/v1/pdf/templates/{key}` | sie für den Mandanten anlegen oder ändern (`SavePdfTemplateRequest`); eine Code-Vorlage behält ihre Art |
| `DELETE /api/v1/pdf/templates/{key}` | eine eigene Vorlage löschen oder eine angepasste zurücksetzen (eine unveränderte Vorlage aus dem Code bleibt, wie sie ist); `404` für einen unbekannten Schlüssel |
| `POST /api/v1/pdf/templates/preview` | das PDF eines `SavePdfTemplateRequest` mit seinen Testdaten; `409` (`pdf.unavailable`) ohne Gotenberg, `400` bei Vorlagenfehlern |

## Weitere Einsatzmöglichkeiten

Die Bausteine taugen für mehr als Exporte: ein Datensatz als PDF (eine Aktion *PDF herunterladen*, die eine Dokumentvorlage mit dem Datensatz rendert), Rechnungen oder Lieferscheine als Anhang an den Mails eines Workflows, ein PDF eines Dashboards oder Berichts oder ein monatlicher Kontoauszug, den ein Hintergrundjob verschickt. Jedes davon ist eine Dokumentvorlage im Code plus ein Aufruf von `IPdfTemplateService.RenderAsync`.
