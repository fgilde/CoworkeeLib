---
title: "CMS-Seiten für Blazor-Apps"
description: "Impressum, Hilfe und Startseiten für Blazor- und ASP.NET-Core-Apps: Markdown oder HTML, Versionen, Zugriffsregeln, mit oder ohne Layout, in Navigation, Kopfzeile und Fußzeile."
---

# CMS-Seiten

```csharp
[DependsOn(typeof(CoworkeeCmsModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;

builder.Services.AddCoworkeeCms(baseAddress);
```

Das ist die Einrichtung (dazu eine Migration für die Tabellen `cw.CmsPages` und `cw.CmsPageVersions`). In einer neuen App ist es die Template-Option `--cms` (standardmäßig aus), in einer bestehenden `coworkee add cms`, das auch die Migration anlegt. Administratoren mit `Cms.Manage` schreiben dann Seiten unter *Administration → Benutzeroberfläche → Seiten*: das Impressum, eine Datenschutzseite, Hilfe, eine Startseite. Kein Deployment für einen geänderten Satz.

## Schreiben, versionieren, wiederherstellen

Eine Seite hat einen Titel, eine Adresse (`imprint`, `help/getting-started`) und ihren Quelltext in **Markdown** oder **HTML**. Der Editor zeigt neben dem Quelltext eine Live-Vorschau, vom Server genau so gerendert, wie Besucher sie bekommen. Jedes Speichern ist eine neue Version; die Versionsliste zeigt, wer wann gespeichert hat, zeigt jede Version in der Vorschau und stellt sie wieder her, indem ihr Inhalt als neueste Version gespeichert wird, so bleibt die Historie vollständig. Zwei Administratoren an derselben Seite überschreiben sich nicht: Das zweite Speichern bekommt *Diese Seite wurde von jemand anderem geändert.* und lädt zuerst die neueste Version.

## Wer eine Seite öffnen darf

| Zugriff | Wer |
|---|---|
| Alle, auch abgemeldet | jeder Besucher, ohne Anmeldung (Impressum, Datenschutz) |
| Alle Angemeldeten | jeder angemeldete Benutzer des Mandanten |
| Ausgewählte Rollen | Inhaber einer der Rollen der Seite |
| Ausgewählte Gruppen | Mitglieder einer der Gruppen der Seite, nach derselben Regel wie bei der Freigabe von Berichten |

Die API prüft die Regel bei jedem Lesen. Eine Seite, die der Besucher nicht öffnen darf, ist *nicht gefunden*, nie *verboten*, so erfährt niemand, dass es sie gibt. Ein abgemeldeter Besucher, der eine solche Seite öffnet, kommt zur Anmeldung und landet danach auf der Seite, wenn er sie sehen darf.

## Mit oder ohne Layout

Standardmäßig öffnet eine Seite unter `/pages/{adresse}` in der App: App-Leiste, Navigation, Fußzeile. Ausgeschaltet zeigt sich nur der Inhalt, nichts drumherum, für eine Seite, die von einer anderen Website aus geöffnet wird.

## Navigation, Kopfzeile und Fußzeile

Seiten sind Einträge, die der [Navigationseditor](../ui/client.md#navigationseditor) und die Kopfzeilen-Seite neben Berichten und Links anbieten, und jeder Eintrag zeigt sich nur den Benutzern, die die Seite öffnen dürfen. Mit *Link in der Fußzeile* erscheint eine Seite in einer Fußzeile unter jeder Seite des Layouts, nach ihrer Position sortiert; abgemeldete Besucher sehen die Fußzeilen-Links der Seiten, die für alle offen sind. Fußzeile und offene Seiten folgen einer Umbenennung sofort bei allen angemeldeten Benutzern; Einträge in Navigation und Kopfzeile behalten das feste Seiten-Symbol und den Titel, den die Seite beim Hinzufügen des Eintrags hatte (der Administrator bearbeitet den Eintrag). Löschen oder ein eingeschränkter Zugriff entfernt sie sofort aus offenen Seiten, Navigation, Kopfzeile und Fußzeile.

## Sicher von Grund auf

Der Quelltext wird gespeichert, wie er geschrieben ist; der Server rendert ihn (Markdig für Markdown) und bereinigt das HTML bei jedem Speichern. Skripte, Frames, Objekte, Formulare, Event-Handler wie `onerror` und `javascript:`-Adressen erreichen nie einen Besucher, egal was ein Administrator einfügt. Der Browser zeigt nur das bereinigte HTML, er rendert nie Markdown oder den Quelltext selbst.

**Stand:** keine Entwürfe oder Veröffentlichungstermine, keine Mediathek (Bilder per Adresse oder öffentlichem Link aus [Dateien](../modules/files.md)), kein Seitenbaukasten, keine Kommentare. Details, Endpunkte und Optionen: [Modul CMS-Seiten](../modules/cms.md).
