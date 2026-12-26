---
title: "Dynamische Entitäten für Blazor-Apps"
description: "Administratoren legen neue Arten von Datensätzen an, während eine .NET-App läuft: typisierte Eigenschaften, Gruppen, Versionen, „gehört zu“, Wertelisten, Formeln und Zeitreihen; jedes Schema wird ein OData-Entity-Set mit Berechtigungen, Mandanten, Listen, Dialogen, Datensatzseiten, Verlauf und Dateien, ohne Release."
---

# Dynamische Entitäten

```csharp
[DependsOn(typeof(CoworkeeDynamicEntitiesModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;

builder.Services.AddCoworkeeDynamicEntities(baseAddress);
```

Das ist die ganze Einrichtung, dazu kommt eine Migration für die Schema-Tabellen. Für eine neue App nimmst du die Template-Option `--dynamic-entities` (sie braucht das Files-Modul), in einer bestehenden rufst du `coworkee add files dynamicEntities` auf. Administratoren legen dann unter *Administration → System → Schemas* **Schemas** an: Kunden, Umzüge, Fälle, Geräte, mit Gruppen und typisierten Eigenschaften. Ein veröffentlichtes Schema ist ein Entity-Set wie eines, das in C# geschrieben ist, auf jedem Replikat, ohne Neustart.

![Die Schemas einer App: Titel, Schlüssel, Entity-Set, Version, Datensätze, aus dem Code](../assets/screenshots/dynamic-entities-schemas-light.webp){ .shot loading=lazy }

## Entwurf und Versionen

Änderungen an einem Schema sammeln sich in einem Entwurf. *Veröffentlichen* zeigt zuerst, was sich ändert: neue Spalten, umgewandelte Werte und betroffene Datensätze. Mit jedem Veröffentlichen entsteht eine neue Version. Datensätze behalten die Version, mit der sie gespeichert wurden, bis jemand sie auf die neue anhebt. Ein Datensatz, der zu einem anderen gehört, wird mit ihm zusammen angehoben.

![Die Vorschau beim Veröffentlichen: Änderungen, neue Spalten, Datensätze](../assets/screenshots/dynamic-entities-publish-dark.webp){ .shot loading=lazy }

## Datensätze wie jede andere Entity

Jedes veröffentlichte Schema hat eine eigene Tabelle und bringt mit:

- OData mit Filtern, Facetten und Export sowie die Berechtigungen `Dynamic.<Key>.View/Create/Edit/Delete`
- Mandanten, Datenfilter und Realtime
- Import und Export
- eine Liste unter `/data/<Set>`, einen Bearbeitungsdialog und eine Seite pro Datensatz

Ein Umzug kann zu seinem Kunden **gehören**. Die Seite des Kunden zeigt dann seine Umzüge in einem Reiter, und wenn du den Kunden löschst, werden sie mitgelöscht. Mit dem Berechtigungsmodus *Owner* sieht jeder, der den Kunden sieht, auch seine Umzüge.

![Ein Kunde mit seinen Umzügen in einem Reiter, und Version anheben](../assets/screenshots/dynamic-entities-detail-light.webp){ .shot loading=lazy }

Die Datensatzseite hat außerdem den *Verlauf* des Datensatzes (wer was geändert hat, mit der Möglichkeit, einen früheren Stand wiederherzustellen), einen Reiter mit den Anhängen jeder Files-Eigenschaft und *Herunterladen als…* für Dokumentvorlagen.

![Der Verlauf eines Umzugs: jede Änderung mit Autor und Zeit](../assets/screenshots/dynamic-entities-history-light.webp){ .shot loading=lazy }

![Die Unterlagen eines Umzugs in seinem Dateien-Reiter](../assets/screenshots/dynamic-entities-files-dark.webp){ .shot loading=lazy }

## Wertelisten, Formeln, Zeitreihen

Eigenschaften können ihre Werte aus **Wertelisten** beziehen (Länder, Umzugsarten). Die Werte haben Attribute, entweder fest oder pro Zeitraum: den Mehrwertsteuersatz eines Landes oder den Preis pro m³ einer Umzugsart ab Januar.

Eine Eigenschaft mit **Formel** wird vor jedem Speichern und live im Bearbeitungsdialog berechnet, zum Beispiel `round({Volume} * {Type.Rate}, 2)`, `{Customer.Name}` oder `sum(children("Positions").Amount)`. `const("Rate")` liest eine Konstante mit dem Wert, der an diesem Tag gilt.

Eine **Zeitreihe** enthält eine Zahl pro Monat zwischen zwei Daten des Datensatzes. Ändert sich eine Liste oder eine Konstante, berechnet ein Job die Datensätze neu, die sie verwenden.

![Der Bearbeitungsdialog berechnet die Schätzung schon beim Tippen](../assets/screenshots/dynamic-entities-formula-light.webp){ .shot loading=lazy }

![Eine Werteliste mit einem Preis je Zeitraum](../assets/screenshots/dynamic-entities-value-lists-dark.webp){ .shot loading=lazy }

![Geplanter Umsatz je Monat mit seiner Summe](../assets/screenshots/dynamic-entities-time-series-dark.webp){ .shot loading=lazy }

## Dynamische Entitäten im Code

Dein Code liest und schreibt dieselben Datensätze über `IDynamicEntities` (`Set("Moves").CreateAsync(new { Number = "M-2", Customer = id })`, typisierte Sichten mit LINQ to SQL). Eine App kann Schemas auch im Code deklarieren (`AddDynamicEntities(o => o.Schema("Customer", ...))`), die Migrationen veröffentlichen sie dann. Die Demo des Templates hat zwei davon, DemoCustomer und DemoMove (die Namen vermeiden einen Konflikt mit Entities der App), mit drei Kunden und acht Umzügen, einer Werteliste der Umzugsarten und einer berechneten Schätzung.

Die Typen, Versionen, Berechtigungen, die Entwickler-API, was heute mit dynamischen Sets geht und die Grenzen beschreibt die Modulreferenz im Detail: [Dynamische Entitäten](../modules/dynamic-entities.md).
