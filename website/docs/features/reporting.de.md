---
title: "Dashboards und Berichte für Blazor-Apps"
description: "Dashboards zum Selbstbauen für Blazor und ASP.NET Core: Designer mit Drag and Drop, Kennzahlen, Diagramme und Pivots über deine OData-Sets, Kreuzfilter, SQL-Aggregation."
---

# Berichte und Dashboards

```csharp
[DependsOn(typeof(CoworkeeReportingModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;

builder.Services.AddCoworkeeReporting(baseAddress, reports => reports
    .DrillDown("SalesOrders", "sales/orders"));
```

Das ist die ganze Einrichtung, dazu kommt eine Migration für die Tabellen des Moduls, `cw.Reports`, `cw.ReportFavorites`, `cw.ReportSubscriptions` und `cw.DashboardReports`. Das Modul hängt vom Mailing-Modul ab, das die Abos verschickt. Neue Apps aus dem Template haben es schon, weil `--reports` standardmäßig an ist.

Benutzer bekommen Seiten unter `/reports` und bauen dort Dashboards aus den Entity-Sets, die du für OData registriert hast:

```csharp
services.AddODataEntity<SalesOrder>("SalesOrders", SalesPermissions.Orders.View);
```

Du brauchst kein zweites Datenmodell und keinen Export-Job. Die Felder kommen aus dem EDM. Eine Eigenschaft, die du in OData ausblendest, taucht also auch im Bericht nicht auf. Ein Bericht liest dieselben Zeilen wie die OData-Liste, mit Mandantenfilter und allen Zeilenfiltern. Fehlt jemandem die Berechtigung für ein Set, zeigen dessen Widgets einen Fehler, der Rest des Dashboards funktioniert.

![Die Vertriebsübersicht der Demo-App: vier Kennzahlen mit Trend, Umsatz pro Monat und Aufträge nach Status](../assets/screenshots/reporting-overview-light.webp){ .shot loading=lazy }

## Aggregiert in SQL

Ein Widget schickt ein kleines Abfragemodell an `POST /api/v1/reports/query`, nie einen Ausdruck:

```json
{
  "entitySet": "SalesOrders",
  "filter": "Region eq 'Nord' and Total gt 100",
  "groupBy": { "field": "OrderDate", "bucket": "Month" },
  "aggregates": [ { "function": "Sum", "field": "Total" }, { "function": "Count" } ],
  "top": 10
}
```

Der Server prüft jedes Feld gegen die Quelle, baut `GroupBy` und `Select` als Expression Trees und überlässt das SQL EF Core, auf PostgreSQL, SQL Server und SQLite. Eine Abfrage kann bis zu zwei Gruppierungsfelder (Datumswerte nach Tag, Woche, Monat, Quartal oder Jahr), bis zu 8 Werte aus `Count`, `Sum`, `Average`, `Min`, `Max` und `DistinctCount` und höchstens 5.000 Gruppen haben.

Gemessen an den 100.000 Aufträgen der Demo (Postgres, warm): Anzahl nach Status 9 ms, Summe nach Monat 29 ms, Anzahl nach Woche 55 ms, Region nach Kanal 23 ms, Top 10 Kunden mit Join 30 ms, vier KPI-Werte 58 ms.

**Stand:** Berichte haben noch keinen Versionsverlauf, keinen öffentlichen Link und kein Karten-Widget. Unter SQLite funktionieren Zeiträume auf `DateTimeOffset`-Feldern im eigenen DbContext der App (in UTC aus der gespeicherten Zahl berechnet); in einem [externen DbContext](../fundamentals/persistence.md#externe-datenbanken) werden sie abgelehnt.

## Designer, Kreuzfilter und Drill-down

![Berichtsdesigner im Bearbeitungsmodus mit den Einstellungen eines Balkendiagramms](../assets/screenshots/reporting-designer-dark.webp){ .shot loading=lazy }

Das Raster basiert auf GridStack und hat 12 Spalten, auf dem Smartphone eine. Im Bearbeitungsmodus ziehst du Widgets am Titel, änderst ihre Größe an den Rändern und stellst jedes im Seitenbereich ein; es wird neu gezeichnet, während du tippst. Bis zum Speichern kannst du alles rückgängig machen.

Die Widget-Typen sind Kennzahl mit Trend und Ziel, Diagramme (Balken, Linie, Fläche, Torte, Ring, Streuung, Netz, Treemap, Heatmap, Chips und ein paar Varianten), eine scrollende Tabelle, die vollständige `CoworkeeDataTable`, ein Pivot, dazu Markdown, Bild oder eingebettete Seite für den Text rund um die Zahlen. Die Farben folgen dem MudBlazor-Theme, auch im Dunkelmodus.

Jede Gruppe kommt vom Server mit einem OData-Filter für genau ihre Zeilen zurück. Klickst du auf einen Balken oder ein Tortenstück, gilt dieser Filter auch für die anderen Widgets desselben Sets. *Daten öffnen* öffnet die Seite, die du mit `DrillDown` registriert hast, schon gefiltert auf die Zeilen hinter der Zahl.

Ein Bericht ist privat oder für Rollen, für Gruppen (deren Mitglieder und die der Gruppen darüber; eine Gruppenauswahl grenzt die Liste ein) oder für den ganzen Mandanten freigegeben (`Reports.Share`). Andere können ihn duplizieren, ändern darf ihn nur der Besitzer, und eine gespeicherte Änderung erreicht alle, die ihn gerade offen haben. Exportieren kannst du ihn als PNG oder über den Druckdialog als PDF, einzelne Widgets auch als CSV oder Excel.

## Filter über Datenbestände hinweg

Mischt ein Bericht Datenbestände (ein Auftrags-Set und zwei berechnete Quellen mit denselben Sendungsfeldern), werden sie gemeinsam gefiltert. Eine in der Filterleiste gewählte Facette gilt für jedes Widget, dessen Datenbestand ein Feld mit **gleichem Pfad und gleicher Art** (`ReportFieldKind`) hat. Die OData-Bedingung wird unverändert übernommen, das Feld muss also in allen Datenbeständen gleich heißen.

Eine Facette, die zwei Datenbestände gemeinsam haben, erscheint einmal, beim ersten. Ein Feld, dessen Art sich unterscheidet, gilt nicht als gemeinsam und wird je Datenbestand angezeigt (das wird einmal auf Information-Ebene protokolliert). Ein Klick auf einen Balken oder ein Tortenstück wirkt genauso: Er schränkt die Widgets anderer Datenbestände ein, die das gruppierte Feld haben. Abo-Mails nutzen dieselbe Regel (`ReportFilters.For(query, definition, fields, today, fieldsOf)`, `ReportFilters.Applying(values, entitySet, fieldsOf)`).

```csharp
// "TransportMode eq 'Air'" bei Orders gewählt schränkt auch ein Costs-Widget ein, dessen Menge TransportMode hat
var values = definition.Filters; // ReportFilterValue(..., Field: "TransportMode")
var applying = ReportFilters.Applying(values, "Costs", set => fieldsOfSet(set));
```

Gespeicherte Definitionen ohne `Field` funktionieren weiter. Als Pfad dient dann der Gruppenschlüssel.

Auch die Facettenzahlen hängen voneinander ab, sogar über Datenbestände hinweg. Die Zahlen einer Gruppe in der Filterleiste berücksichtigen jede andere gewählte Facette ihres Datenbestands, die Facetten anderer Datenbestände, die für sie gelten (gleiche Regel wie bei den Widgets), und die Kreuzfilter aus Klicks, nie aber die eigene Auswahl der Gruppe. Wählst du in einer Gruppe „Nord“, bleiben nur die Reedereien übrig, die es im Norden gibt, und eine beim ersten Datenbestand gewählte Facette schränkt die Zahlen des zweiten ein. Eine Gruppe ohne Feld wird über ihren Schlüssel zugeordnet, in der Leiste und im Filter (derselbe Ersatz wie bei gespeicherten Werten ohne `Field`).

## Datumsfeld

Hat ein Bericht mehrere Datumsfelder (ETA und ETD), können Benutzer in der Filterleiste links vom Zeitraum eines auswählen. `DateFields` listet die Pfade auf. Der erste ist der Standard, mit dem die Widgets entworfen sind; bei weniger als zwei gibt es keine Auswahl.

Das gewählte Feld gilt für Zeitraum und Datumsgruppierung jedes Widgets, das den Standard nutzt (`ReportViews.WithDateField(widget, defaultField, chosen)`: `DateField` und ein `GroupBy`/`SplitBy` auf diesem Feld, die Zeiträume der Gruppierung bleiben). Es wird je Benutzer und Bericht unter `ReportViews.DateKey(reportId)` gemerkt. Widgets mit einem anderen Datum bleiben unverändert.

`RequireDate` an einer Widget-Abfrage lässt Zeilen ohne Wert im Datumsfeld weg (`{DateField} ne null`), damit ein nach Monat gruppiertes Widget keine leere Gruppe zeigt. Es folgt dem gewählten Feld.

```json
{
  "dateFields": ["Eta", "Etd"],
  "widgets": [
    { "id": "perMonth", "type": "Chart",
      "query": { "entitySet": "Shipments", "dateField": "Eta", "requireDate": true,
                 "groupBy": { "field": "Eta", "bucket": "Month" } } }
  ]
}
```

Im Designer findest du das unter „Berichtseinstellungen“ als „Datumsfelder zur Auswahl“. Dort stehen die Datumsfelder der Datenbestände, die die Widgets nutzen. Die Reihenfolge, in der du sie auswählst, ist die Reihenfolge in der Filterleiste, und das erste ist der Standard. Ein Widget mit Datumsfeld hat den Schalter „Nur Zeilen mit Datum“.

Eine Definition, die ein Datumsfeld nennt, das kein Datenbestand hat (oder das kein Datum ist), wird beim Speichern abgelehnt.

## Felder der Filterleiste

Mit `FacetFields` wählst du die Gruppen der Filterleiste und ihre Reihenfolge. Jeder Eintrag ist ein Feldpfad. Hat der Datenbestand eine Facette zu diesem Feld, erscheint sie wie gewohnt. Ein Feld ohne Facette bekommt seine Werte aus einer Berichtsabfrage (nach dem Feld gruppiert, Anzahl, die ersten 1000), und seine Zahlen hängen wie bei jeder Gruppe von der übrigen Auswahl ab.

Ein solcher Wert wird zu einem gewöhnlichen Berichtsfilter mit dem Pfad des Felds und gilt damit auch für andere Datenbestände mit diesem Feld. Hat ein Datenbestand ein Feld nicht, wird es für ihn übersprungen. Eine leere Liste zeigt jede Facette. Unbekannte Felder werden beim Speichern abgelehnt.

Im Designer wählst und ordnest du die Felder in den „Berichtseinstellungen“ unter „Felder der Filterleiste“. Ein Feld, dessen Werte sich nicht laden lassen, bleibt mit dem Hinweis „Werte nicht verfügbar“ in der Leiste (und wird als Warnung protokolliert), statt zu verschwinden.

```json
{ "facetFields": ["Region", "Carrier", "Status"] }
```

## Weitere Berichtsfunktionen

- **[Abos per Mail](../modules/reporting.md#abos-per-mail):** *Per Mail abonnieren* schickt einen Bericht täglich, wöchentlich oder monatlich zu einer Uhrzeit einer Zeitzone, mit Kennzahlen, den ersten Zeilen jedes Widgets und einer Excel-Mappe. Er wird im Namen des Abonnenten ausgeführt, es gelten also dieselben Berechtigungen und Zeilenfilter.
- **[Schwellenwerte](../modules/reporting.md#schwellenwerte)** färben Kennzahlen, Tachos, Pivot-Zellen, eine Tabellenspalte und Balken nach Wertebereichen, mit Symbol und Beschriftung.
- **[Umschalter für Betrachter](../modules/reporting.md#umschalter-fur-betrachter):** andere Werte und Gruppierungen, die Betrachter im Kopf des Widgets wählen, je Benutzer gemerkt, ohne den Bericht zu ändern.
- **[Mit KI erstellen](../modules/reporting.md#einen-bericht-mit-ki-erstellen):** *Mit KI erstellen* und *KI bitten, diesen Bericht zu ändern* machen aus einem Prompt eine Berichtsdefinition. Sie wird wie beim Speichern geprüft und öffnet sich ungespeichert im Designer. Der Assistent kann dasselbe mit dem Tool `generate_report`.
- **[Eigene Datenquellen](../modules/reporting.md#eigene-datenquellen):** `AddReportSource<T>` stellt Zeilen eines einfachen Typs (eine Datenbankabfrage oder eine Liste) neben die Entity-Sets.
- **[Ein Bericht als Dashboard](../modules/reporting.md#ein-bericht-als-dashboard):** jeder Benutzer kann einen Bericht zu seinem Dashboard machen, und Benutzer mit `Reports.Dashboard` können einen als Standard des Mandanten festlegen.
- Ein Widget kann `AppData` haben: JSON, das eine App oder ein zweiter Client mit ihm speichert. Die Berichte lesen und ändern es nicht.

## Der Vertriebsbericht der Demo, Schritt für Schritt

Die Demo-App bringt drei Berichte mit. Die Bilder unten stammen alle aus *Sales overview*, dem Bericht über die 100.000 Aufträge. Die Screenshots sind auf Englisch.

![Die Berichtsliste mit drei Berichten und den Filtern All, Favorites, Mine und Shared with me](../assets/screenshots/reporting-list-dark.webp){ .shot loading=lazy }

`/reports` listet jeden Bericht auf, den der Benutzer öffnen darf. Jede Karte zeigt, wer ihn gebaut hat, mit wem er geteilt ist, wie viele Widgets er hat und welche Entity-Sets er liest. Mit *Importieren* übernimmst du einen Bericht, der in einer anderen Installation als JSON exportiert wurde.

![Bearbeitungsmodus: das Balkendiagramm ist ausgewählt, rechts sind seine Einstellungen offen](../assets/screenshots/reporting-designer-light.webp){ .shot loading=lazy }

Im Bearbeitungsmodus hat jedes Widget einen Griff zum Verschieben und eine Schaltfläche für die Einstellungen. Der Bereich rechts enthält die ganze Definition von *Revenue by region and channel*: Quelle *Sales orders*, gruppiert nach Region, eine Reihe pro Kanal, die Summe von `Total` und das Datumsfeld, auf das der Zeitraum *Letzte 12 Monate* des Berichts wirkt. Wählst du ein anderes Gruppierungsfeld, wird das Diagramm sofort neu gezeichnet; gespeichert wird erst mit *Speichern*.

![Nach einem Klick auf den Balken Nord zeigt das Pivot nur noch Nord, die Top-Kunden wechseln](../assets/screenshots/reporting-cross-filter-dark.webp){ .shot loading=lazy }

Hier wurde der Balken *Nord* angeklickt. Das Pivot darunter hat nur noch eine Zeile, die Top 10 sind jetzt Kunden aus Nord, und die Aufträge pro Woche fallen auf etwa 130. Ein zweiter Klick auf den Balken entfernt den Filter wieder.

![Die Auftragsseite, aus dem Widget geöffnet, mit einem Report-Chip über der Tabelle](../assets/screenshots/reporting-drill-down-dark.webp){ .shot loading=lazy }

*Daten öffnen* im Widget-Menü führt zur Auftragsseite. Der Chip *Report: Revenue by region and channel* steht für den Filter des Widgets, Tabelle und Facetten links zeigen also die 33.050 Aufträge der letzten zwölf Monate statt aller 100.000. Entfernst du den Chip, siehst du wieder alles.

![Das Widget Latest orders, von Tabelle auf Karten umgeschaltet](../assets/screenshots/reporting-table-light.webp){ .shot loading=lazy }

*Latest orders* ist dieselbe Datentabelle wie auf den Listenseiten. Die Schaltflächen im Kopf schalten die Ansicht um, hier von Zeilen auf Karten; Sortierung und Spalten funktionieren wie in jeder anderen Tabelle.

![Pivot der Aufträge nach Region und Status mit Summen](../assets/screenshots/reporting-pivot-light.webp){ .shot loading=lazy }

Das Pivot stellt Regionen in die Zeilen und Status in die Spalten, mit Summen am Ende jeder Zeile und Spalte. Die größten Werte bekommen eine dunklere Zelle, deshalb sticht *Delivered* heraus.

![Der Bericht auf dem Smartphone: ein Widget pro Zeile](../assets/screenshots/reporting-phone-light.webp){ .shot loading=lazy width=300 }

Auf dem Smartphone hat das Raster eine Spalte, und die Widgets kommen in der Reihenfolge des Desktop-Layouts.

Referenz: [Berichte](../modules/reporting.md), [OData](../web/odata.md), [Query-Builder](../ui/query-builder.md).
