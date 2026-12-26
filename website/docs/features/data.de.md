---
title: "EF-Core-Datenschicht und OData für .NET-Anwendungen"
description: "Die EF-Core-Datenschicht von Coworkee: PostgreSQL, SQL Server oder SQLite, Audit pro Feld, Outbox, OData-Sets mit Facetten, Abfragen im Browser, Excel-Import."
---

# Daten und Abfragen

![Auftragstabelle mit 100.000 Zeilen und den gemessenen Medianzeiten von Server und Browser](../assets/screenshots/orders-compare-light.webp){ .shot loading=lazy }

Das ist die Auftragsliste der Demo mit 100.000 Zeilen. Unter den Facetten steht, wie lange die Abfrage der Tabelle auf beiden Seiten gedauert hat, hier 141 ms auf dem Server und 58 ms im Browser. Der Browser ist schneller, weil die Zeilen schon bei ihm liegen. (Der Screenshot stammt aus einem älteren, leichteren Lauf. Alle Messungen, 39-56 ms im Browser gegen 216-236 ms auf dem Server, stehen bei den [Client-Entities](../ui/client-entities.md).)

Die Datenschicht ist ganz normales EF Core. Handler bekommen `CoworkeeDbContext` injiziert und rufen `db.Set<T>()` auf, ohne Repository-Schicht dazwischen (EF Core ist ja schon eine).

## Ein DbContext, Marker an den Entities

Die App leitet genau einen Kontext ab. Die Module steuern ihre Entities bei, die Bibliothek die Tabellen für Identity, Einstellungen, Audit und Outbox.

```csharp
public sealed class MyAppDbContext(DbContextOptions<MyAppDbContext> options, ICurrentUser currentUser, IEnumerable<IModelContributor> contributors)
    : CoworkeeDbContext(options, currentUser, contributors);

context.Services.AddCoworkeeDbContext<MyAppDbContext>((provider, options) =>
    options.UseCoworkeeDatabase(provider.GetRequiredService<IConfiguration>(), "myapp"));
```

Was eine Entity bekommt, hängt davon ab, was sie implementiert. `IMultiTenant` filtert Abfragen auf den aktuellen Mandanten und setzt `TenantId` beim Einfügen. Mit `ISoftDelete` setzt `Remove` nur ein Flag, und Abfragen blenden die Zeile aus. `AuditedEntity` füllt die Spalten für Anlage und Änderung, und `[Realtime(permission)]` schickt jede gespeicherte Änderung per SignalR an alle Clients mit dieser Berechtigung.

Änderungen an auditierten Entities landen außerdem Feld für Feld im Audit, mit Benutzer, Zeitpunkt, altem und neuem Wert, in derselben Transaktion. In der Admin-Oberfläche siehst du sie im globalen *Audit-Log* und pro Datensatz über `AuditTimeline`. Bei einer Eigenschaft mit `[Sensitive]` hält das Audit fest, dass sie sich geändert hat, aber nicht den Wert.

Domain Events (`Raise(...)` an einem `AggregateRoot`) und Integration Events laufen über eine Outbox in genau dieser Transaktion. Zu einer zurückgerollten Änderung wird also nichts verschickt.

`Coworkee:Database:Provider` wählt PostgreSQL (Standard), SQL Server oder SQLite. Um die Unterschiede kümmert sich die Bibliothek, etwa um die Zeilensperren der Outbox oder darum, wo Hangfire seine Jobs ablegt. SQLite ist für Demos und Installationen auf einem Rechner gedacht: ein Schreiber zur Zeit, Hintergrundjobs nur im Speicher.

Tabellen einer anderen Datenbank bleiben in einem eigenen, einfachen `DbContext`. Mit `AddCoworkeeExternalDbContext<TContext>()` können OData-Sets, Zeilenfilter, Suche, Export, Berichte und Client-Entities seine Entities lesen, und die Unit of Work speichert ihn zusammen mit dem Kontext der App ([externe Datenbanken](../fundamentals/persistence.md#externe-datenbanken)).

## OData-Sets mit Facetten

```csharp
context.Services.AddODataEntity<Product>("Products", CatalogPermissions.Products.View);
```

Mit dieser Zeile bekommt die Entity ein Set mit `$filter`, `$orderby`, `$expand`, Blättern und Zählen. Die Berechtigung wird bei jedem Aufruf geprüft, Mandanten- und Soft-Delete-Filter greifen wie überall. Zeilen, die nur manche Benutzer sehen dürfen, schränkst du mit einem `IODataEntityFilter<T>` ein; der wirkt auf Listen, Zählungen und Facetten gleichermaßen.

Ein Set hat weitere Optionen:

- einen anderen Schlüssel als `Id` (`o => o.Key(c => c.IsoCode)`)
- Eigenschaften, die ausgeblendet oder nur mit einer Berechtigung sichtbar sind (`Hide`, `HideUnless`), siehe [Eigenschaften ausblenden](../web/odata.md#eigenschaften-ausblenden)
- ein eigenes Abfragelimit (`o => o.MaxNodeCount(1000)` statt `Coworkee:OData:MaxNodeCount`)

Untergeordnete Zeilen können den Zeilenfiltern ihrer übergeordneten Zeile folgen (`AddODataChildFilter<TChild, TParent>`), und für Navigationen gelten die Regeln ihres Ziels. Eine zweite Route mit anderen Namen (`AddCoworkeeODataRoute("rt/odata", ...)`) liefert dieselben Sets mit denselben Prüfungen ([Routen mit anderen Namen](../web/odata.md#routen-mit-anderen-namen)). `IODataQueries.QueryAsync` führt eine Listenabfrage einer Route im selben Prozess aus, mit Anzahl, Facetten und der Facettenauswahl einer Tabelle ([Abfragen im Code](../web/odata.md#abfragen-im-code)).

Eigenschaften mit `[ProvideFacet]` kommen als Facettengruppen zurück: jede Option mit Beschriftung, Anzahl und dem Filterausdruck, der sie anwendet. Die Zahlen richten sich nach dem aktuellen Filter, wie man es aus Online-Shops kennt. Zahlen- und Datumsfacetten enthalten ein Histogramm.

Die meisten Facetten eines gefilterten Sets von bis zu `FacetRowLimit` Zeilen (50.000) werden nach einem einzigen Lesevorgang im Speicher gezählt. Setzt du `MaxFacetRows`, kommen größere Ergebnisse ohne Facetten ([wie Facetten gezählt werden](../web/odata.md#wie-facetten-gezahlt-werden)). Bei einer Liste mit bis zu `KeyedRowLimit` sichtbaren Zeilen (Standard 50.000) liest der Server zuerst deren Schlüssel und ermittelt daraus die Seite, die Anzahl und die Facetten ([Listen nach Schlüssel](../web/odata.md#listen-nach-schlussel)).

Dieselben Sets dienen auch für Export und Import. Exporte schreiben die aktuelle Ansicht als Excel, CSV oder JSON, mit eigenen Spaltenköpfen (`columns=Number:Shipment no.`), in den Namen einer anderen Route (`route=`) und unter einem Dateinamen (`fileName=`). Ein Fortschritts-Stream meldet die gelesenen und geschriebenen Zeilen und endet mit einem einmaligen Download-Link. Über `BackgroundExportRows` (10.000) läuft der Export als Job, und der Stream folgt ihm; hat der Benutzer die Seite inzwischen verlassen, kommt die Datei per Mail. Exporte lassen sich auch mailen oder planen.

Mit `AddODataImport` können Benutzer über einen Assistenten in ein Set importieren. Sie ordnen Spalten den Feldern zu, Werte werden in der Sprache der Datei gelesen, und die Validatoren des Commands prüfen jede Zeile, bevor etwas geschrieben wird. Der Import selbst (neue Zeilen, Änderungen per Schlüssel oder beides) läuft als Job, mit Live-Fortschritt, einer Datei der fehlerhaften Zeilen und Rückgängig. Siehe [Import und Export](../web/import-export.md).

Für Bedingungen, die Benutzer selbst zusammenklicken, gibt es den `QueryBuilder` mit verschachtelten *alle / irgendeine*-Gruppen. `ODataQueryTranslator.ToFilter` macht daraus `$filter`-Text, `LinqQueryTranslator.ToExpression<T>` einen Ausdruck, den EF Core ausführt, und die Tests prüfen, dass beide dieselben Zeilen liefern.

Filter, die Administratoren pro System, Mandant, Gruppe oder Rolle setzen und die Benutzer nie sehen, beschreibt die Seite [Gestaffelte Datenfilter](data-filters.de.md).

## Client-Entities: Abfragen im Browser

Setz `[ClientEntity]` an eine Entity, und der Blazor-Client hält eine Kopie ihres OData-Sets. Solange die Kopie lädt, gehen Abfragen an den Server. Ist sie vollständig, laufen Filter, Suche, Sortierung und Facettenzählung lokal, und Änderungen kommen als Deltas nach.

Die Kopie ist ein kleiner Spaltenspeicher mit einem Index pro Spalte und liegt in IndexedDB. Bei den 100.000 Aufträgen dauert der erste Download etwa 14,5 s. Nach einem Neuladen der Seite laufen Abfragen 0,3 s nach den ersten Zeilen wieder lokal. Ohne Filter brauchte die Tabellenabfrage auf dem Server 216 bis 236 ms, im Browser 39 bis 56 ms.

Große Kopien und Zeilentypen mit Listen können stattdessen in [SQLite im Browser](../ui/client-entities.md#sqlite-im-browser-optional) liegen, dafür brauchst du ein Paket und eine Zeile mehr. Der Server schickt die erste Kopie dann als SQLite-Datei, nach einem Neuladen ist sie in etwa einer Sekunde wieder offen, und EF Core antwortet mit SQL.

Jede Tabelle über so einem Set hat einen Schalter mit *Vergleichen und das Schnellere wählen*: Er führt die aktuelle Abfrage auf jeder Seite dreimal aus und behält die schnellere. In der Kopie steht nur, was der Benutzer per OData ohnehin lesen darf. Auf dem Gerät ist sie allerdings nicht verschlüsselt. Sets mit sensiblen Daten lässt du deshalb besser auf dem Server.

## Attribute und Backups

Mit `AddExtendedAttributes<T>` hängen Benutzer Schlüssel-Wert-Paare (Text, Dezimalzahl, Datum oder JSON) an jede Entity, ohne Migration; der eigene Code der App liest und schreibt sie mit `IExtendedAttributes`. `CoworkeeBackupModule` schreibt die ganze Datenbank als eine ZIP-Datei in den Dateispeicher und spielt sie in einer Transaktion zurück. Ein Backup aus einem anderen Migrationsstand lehnt es ab.

**Stand:** Backups brauchen PostgreSQL oder SQL Server. MySQL und MariaDB gibt es nicht, weil Pomelo noch kein Release für EF Core 10 hat. Facetten über `bool`-Spalten scheitern auf SQL Server und SQLite bis zum nächsten Nextended-Release. Der Query-Builder kann noch keinen OData-Text importieren, und Regeln lassen sich nicht per Drag and Drop umsortieren.

- [Persistenz](../fundamentals/persistence.md): Provider, Basisklassen, Migrationen und Seed-Daten
- [OData und Facetten](../web/odata.md), [Query-Builder](../ui/query-builder.md) und [Client-Entities](../ui/client-entities.md) mit allen Messungen
- [Audit](../modules/auditing.md), [erweiterte Attribute](../modules/extended-attributes.md) und [Datenbank-Backups](../modules/backups.md)
