---
title: "CMS-Seiten für Blazor-Apps"
description: "Impressum, Hilfe und Startseiten für Blazor- und ASP.NET-Core-Apps: Markdown oder HTML mit visuellem Editor, Versionen, Zugriffsregeln, IP-Bereiche und Domains, Web-Komponenten in Seiten, mit oder ohne Layout, in Navigation, Kopfzeile und Fußzeile."
---

# CMS-Seiten

```csharp
[DependsOn(typeof(CoworkeeCmsModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;

builder.Services.AddCoworkeeCms(baseAddress);
```

Das ist die Einrichtung (dazu eine Migration für die Tabellen `cw.CmsPages` und `cw.CmsPageVersions`). In einer neuen App ist es die Template-Option `--cms` (standardmäßig aus), in einer bestehenden `coworkee add cms`, das auch die Migration anlegt. Administratoren mit `Cms.Manage` schreiben dann Seiten unter *Administration → Benutzeroberfläche → Seiten*: das Impressum, eine Datenschutzseite, Hilfe, eine Startseite. Kein Deployment für einen geänderten Satz.

![Die Admin-Liste Seiten: Impressum, Datenschutz, Hilfe, eine Seite für ausgewählte Rollen, eine ohne Layout und eine für ausgewählte Gruppen](../assets/screenshots/cms-pages-light.webp){ .shot loading=lazy }

## Schreiben, versionieren, wiederherstellen

Eine Seite hat einen Titel, eine Adresse (`imprint`, `help/getting-started`) und ihren Inhalt in **Markdown** oder **HTML**. HTML-Seiten entstehen im selben Editor wie Mail-Vorlagen, **Visuell** oder **Quelltext**; Markdown-Seiten als Quelltext. Der Editor zeigt daneben eine Live-Vorschau, vom Server genau so gerendert, wie Besucher sie bekommen. Jedes Speichern ist eine neue Version; die Versionsliste zeigt, wer wann gespeichert hat, zeigt jede Version in der Vorschau und stellt sie wieder her, indem ihr Inhalt als neueste Version gespeichert wird, so bleibt die Historie vollständig. Zwei Administratoren an derselben Seite überschreiben sich nicht: Das zweite Speichern bekommt *Diese Seite wurde von jemand anderem geändert.* und lädt zuerst die neueste Version.

![Der Editor des Impressums: links der Markdown-Quelltext, rechts die vom Server gerenderte Vorschau](../assets/screenshots/cms-editor-dark.webp){ .shot loading=lazy }

Das Impressum im Editor: links der Markdown-Quelltext, rechts die Vorschau, wie der Server sie gerendert hat.

Eine gestaltete HTML-Seite bleibt im Modus **Visuell**, was sie ist: Abschnitte, Karten, Kopf, Fuß und Listen behalten ihre Elemente, Klassen, `role` und `aria-*`, erscheinen mit den Styles der Seite, und jeder Text darin lässt sich direkt ändern; beim Speichern kommt dieselbe Struktur mit dem neuen Text zurück. Nur Web-Komponenten und was der Editor nicht halten kann (Skripte, Formulare, Tabellen, ein Element mit Text und Blöcken nebeneinander) sind Chips; eine Seite, die ein einziger großer Chip wäre, öffnet mit einem Hinweis im Quelltext.

![Eine gestaltete Hilfeseite im visuellen Modus: Kopf und Schritte gestaltet wie auf der Seite, die Überschrift gerade bearbeitet, daneben die Vorschau](../assets/screenshots/cms-visual-layout-light.webp){ .shot loading=lazy }

![Die Versionen des Impressums, Version 2 ausgewählt und neben der Liste in der Vorschau](../assets/screenshots/cms-versions-light.webp){ .shot loading=lazy }

Fünf Versionen mit Autor und Zeit; Version 2 steht in der Vorschau, der Pfeil neben einer Version stellt sie wieder her.

## Wer eine Seite öffnen darf

| Zugriff | Wer |
|---|---|
| Alle, auch abgemeldet | jeder Besucher, ohne Anmeldung (Impressum, Datenschutz) |
| Alle Angemeldeten | jeder angemeldete Benutzer des Mandanten |
| Ausgewählte Rollen | Inhaber einer der Rollen der Seite |
| Ausgewählte Gruppen | Mitglieder einer der Gruppen der Seite, nach derselben Regel wie bei der Freigabe von Berichten |

Die API prüft die Regel bei jedem Lesen. Eine Seite, die der Besucher nicht öffnen darf, ist *nicht gefunden*, nie *verboten*, so erfährt niemand, dass es sie gibt. Ein abgemeldeter Besucher, der eine solche Seite öffnet, kommt zur Anmeldung und landet danach auf der Seite, wenn er sie sehen darf.

![Zugriff auf Ausgewählte Gruppen mit Europe und North America, daneben die Schalter der Platzierung](../assets/screenshots/cms-editor-access-light.webp){ .shot loading=lazy }

Eine Seite für zwei Gruppen: die Gruppenauswahl unter *Zugriff*, die Schalter für Layout und Fußzeile unter *Platzierung*.

## Nur aus bestimmten Netzen oder Domains

*Nur von* beschränkt eine Seite auf IP-Bereiche (`203.0.113.0/24`) und Hostnamen (`tracking.example.com`). Außerhalb gibt es die Seite nicht: `404`, und sie fehlt in Navigation, Kopf- und Fußzeile. Domains entscheiden, wo eine Seite erscheint, IP-Bereiche schützen sie, siehe [IP- und Domain-Beschränkungen](../security/ip-and-domain-restrictions.md).

![Der Zugriffsbereich des Editors mit erlaubten IP-Bereichen und erlaubten Domains, hell](../assets/screenshots/cms-page-restrictions-light.webp){ .shot loading=lazy }

## Web-Komponenten in Seiten

Mit [Web-Komponenten](../web/web-components.md) in der App enthält eine HTML-Seite sie als schlichte Tags (`<cw-data-table set="Products">`), und *Web-Komponente einfügen* wählt eine aus und setzt ihre Attribute; die Vorschau des Editors zeigt sie live. Besucher bekommen die echten Komponenten mit der Anmeldung der App und Live-Updates: eine Produktliste, eine Tracking-Tabelle oder ein Angebotsformular in einer Hilfe- oder Startseite, geschrieben ohne Deployment.

![Eine Seite mit einer Datentabelle und einem Datensatz, in der App gerendert, hell](../assets/screenshots/web-components-cms-page-light.webp){ .shot loading=lazy }

## Mit oder ohne Layout

Standardmäßig öffnet eine Seite unter `/pages/{adresse}` in der App: App-Leiste, Navigation, Fußzeile. Ausgeschaltet zeigt sich nur der Inhalt, nichts drumherum, für eine Seite, die von einer anderen Website aus geöffnet wird.

![Eine Lagertafel in HTML, ohne App-Leiste, Navigation und Fußzeile angezeigt](../assets/screenshots/cms-without-layout-dark.webp){ .shot loading=lazy }

Eine Lagertafel in HTML mit ausgeschaltetem Layout, für den Bildschirm an der Laderampe.

## Navigation, Kopfzeile und Fußzeile

Seiten sind Einträge, die der [Navigationseditor](../ui/client.md#navigationseditor) und die Kopfzeilen-Seite neben Berichten und Links anbieten, und jeder Eintrag zeigt sich nur den Benutzern, die die Seite öffnen dürfen. Mit *Link in der Fußzeile* erscheint eine Seite in einer Fußzeile unter jeder Seite des Layouts, nach ihrer Position sortiert; abgemeldete Besucher sehen die Fußzeilen-Links der Seiten, die für alle offen sind. Fußzeile und offene Seiten folgen einer Umbenennung sofort bei allen angemeldeten Benutzern; Einträge in Navigation und Kopfzeile behalten das feste Seiten-Symbol und den Titel, den die Seite beim Hinzufügen des Eintrags hatte (der Administrator bearbeitet den Eintrag). Löschen oder ein eingeschränkter Zugriff entfernt sie sofort aus offenen Seiten, Navigation, Kopfzeile und Fußzeile.

![Das Menü Eintrag hinzufügen des Navigationseditors: ein Bericht und fünf Seiten, jeweils mit dem Zugriff](../assets/screenshots/cms-nav-add-entry-dark.webp){ .shot loading=lazy }

*Eintrag hinzufügen* im Navigationseditor bietet Berichte und Seiten an, jeweils mit dem, wer sie öffnen darf.

![Die Datenschutzseite abgemeldet geöffnet, mit den Fußzeilen-Links Imprint und Privacy policy](../assets/screenshots/cms-public-page-light.webp){ .shot loading=lazy }

Die Datenschutzseite abgemeldet: Die Fußzeile unten listet die Seiten, die für alle offen sind.

![Eine Hilfeseite auf dem Smartphone](../assets/screenshots/cms-phone-dark.webp){ .shot loading=lazy width=300 }

Eine Hilfeseite auf dem Smartphone.

## Sicher von Grund auf

Der Quelltext wird gespeichert, wie er geschrieben ist; der Server rendert ihn (Markdig für Markdown) und bereinigt das HTML bei jedem Speichern, HTML-Seiten erneut bei jedem Lesen. Nur die registrierten Web-Komponenten kommen durch, jede mit ihren eigenen Attributen. Skripte, Frames, Objekte, Formulare, Event-Handler wie `onerror` und `javascript:`-Adressen erreichen nie einen Besucher, egal was ein Administrator einfügt. Der Browser zeigt nur das bereinigte HTML, er rendert nie Markdown oder den Quelltext selbst.

**Stand:** keine Entwürfe oder Veröffentlichungstermine, keine Mediathek (Bilder per Adresse oder öffentlichem Link aus [Dateien](../modules/files.md)), kein Seitenbaukasten (der visuelle Modus bearbeitet Text), keine Kommentare. Details, Endpunkte und Optionen: [Modul CMS-Seiten](../modules/cms.md).
