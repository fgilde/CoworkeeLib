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

Das ist die Einrichtung (dazu eine Migration für die Schema-Tabellen). In einer neuen App ist es die Template-Option `--dynamic-entities` (braucht die Dateien), in einer bestehenden `coworkee add files dynamicEntities`. Administratoren legen dann unter *Administration → System → Schemas* **Schemas** an: Kunden, Umzüge, Fälle, Geräte, mit Gruppen und typisierten Eigenschaften. Ein veröffentlichtes Schema ist ein Entity Set wie eines in C#, auf jedem Replikat, ohne Neustart.

![Die Schemas einer App: Titel, Schlüssel, Entity Set, Version, Datensätze, aus dem Code](../assets/screenshots/dynamic-entities-schemas-light.webp){ .shot loading=lazy }

## Anlegen, veröffentlichen, anheben

Änderungen sammeln sich in einem Entwurf; *Veröffentlichen* zeigt zuerst, was sich ändert: neue Spalten, Werte, die sich umwandeln, betroffene Datensätze. Jedes Veröffentlichen ist eine Version; Datensätze behalten die Version, mit der sie gespeichert wurden, bis sie angehoben werden, und ein Datensatz, der zu einem anderen gehört, wird mit ihm angehoben.

![Die Vorschau beim Veröffentlichen: Änderungen, neue Spalten, Datensätze](../assets/screenshots/dynamic-entities-publish-dark.webp){ .shot loading=lazy }

## Datensätze wie jede andere Entität

Jedes veröffentlichte Schema hat eine eigene Tabelle, OData mit Filtern, Facetten und Export, Berechtigungen `Dynamic.<Key>.View/Create/Edit/Delete`, Mandanten und Datenfilter, Echtzeit, Import und Export, eine Liste unter `/data/<Set>`, einen Bearbeiten-Dialog und eine Seite pro Datensatz. Ein Umzug kann zu seinem Kunden **gehören**: Die Seite des Kunden zeigt seine Umzüge in einem Tab, Löschen des Kunden löscht sie, und mit dem Berechtigungsmodus *Owner* sieht, wer den Kunden sieht, auch seine Umzüge.

![Ein Kunde mit seinen Umzügen in einem Tab, und Version anheben](../assets/screenshots/dynamic-entities-detail-light.webp){ .shot loading=lazy }

Die Datensatzseite hat außerdem den *Verlauf* des Datensatzes (wer was geändert hat, einen früheren Stand wiederherstellen), einen Tab pro Files-Eigenschaft für ihre Anhänge und *Herunterladen als…* für Dokumentvorlagen.

![Der Verlauf eines Umzugs: jede Änderung mit Autor und Zeit](../assets/screenshots/dynamic-entities-history-light.webp){ .shot loading=lazy }

![Die Unterlagen eines Umzugs in seinem Dateien-Tab](../assets/screenshots/dynamic-entities-files-dark.webp){ .shot loading=lazy }

## Wertelisten, Formeln, Zeitreihen

Eigenschaften wählen aus **Wertelisten** (Länder, Umzugsarten), deren Werte Attribute tragen, einfach oder pro Zeitraum: den Mehrwertsteuersatz eines Landes, den Preis pro m³ einer Umzugsart ab Januar. Eine Eigenschaft mit **Formel** wird vor jedem Speichern und live im Bearbeitungsdialog berechnet: `round({Volume} * {Type.Rate}, 2)`, `{Customer.Name}`, `sum(children("Positions").Amount)`, `const("Rate")` für eine am Tag gültige Konstante. Eine **Zeitreihe** hält eine Zahl pro Monat zwischen zwei Daten des Datensatzes. Eine Änderung an Liste oder Konstante berechnet die Datensätze, die sie lesen, als Job neu.

![Der Bearbeiten-Dialog rechnet die Schätzung beim Tippen](../assets/screenshots/dynamic-entities-formula-light.webp){ .shot loading=lazy }

![Eine Werteliste mit einem Preis je Zeitraum](../assets/screenshots/dynamic-entities-value-lists-dark.webp){ .shot loading=lazy }

![Geplanter Umsatz je Monat mit seiner Summe](../assets/screenshots/dynamic-entities-time-series-dark.webp){ .shot loading=lazy }

## Auch aus dem Code

Code liest und schreibt dieselben Datensätze über `IDynamicEntities` (`Set("Moves").CreateAsync(new { Number = "M-2", Customer = id })`, typisierte Sichten mit LINQ nach SQL), und eine App kann Schemas im Code deklarieren (`AddDynamicEntities(o => o.Schema("Customer", ...))`), die die Migrationen veröffentlichen. Die Demo des Templates bringt zwei davon mit, DemoCustomer und DemoMove (so benannt, dass sie nie auf eine Entität der App treffen), mit drei Kunden und acht Umzügen, einer Werteliste der Umzugsarten und einer berechneten Schätzung.

Alles im Detail, mit den Typen, Versionen, Berechtigungen, was heute mit dynamischen Sets geht, der Entwickler-API und den Grenzen: [Dynamische Entitäten](../modules/dynamic-entities.md).
