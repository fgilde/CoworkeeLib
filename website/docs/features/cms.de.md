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

Das ist die ganze Einrichtung, dazu kommt eine Migration für die Tabellen `cw.CmsPages` und `cw.CmsPageVersions`. Für eine neue App nimmst du die Template-Option `--cms` (standardmäßig aus). In einer bestehenden rufst du `coworkee add cms` auf, das auch die Migration anlegt.

Administratoren mit `Cms.Manage` schreiben dann Seiten unter *Administration → Benutzeroberfläche → Seiten*: das Impressum, eine Datenschutzseite, Hilfe, eine Startseite. Um einen Satz zu ändern, braucht es kein Deployment.

![Die Admin-Liste Seiten: Impressum, Datenschutz, Hilfe, eine Seite für ausgewählte Rollen, eine ohne Layout und eine für ausgewählte Gruppen](../assets/screenshots/cms-pages-light.webp){ .shot loading=lazy }

## Schreiben, versionieren, wiederherstellen

Eine Seite hat einen Titel, eine Adresse (`imprint`, `help/getting-started`) und ihren Inhalt in **Markdown** oder **HTML**. HTML-Seiten schreibst du im selben Editor wie Mail-Vorlagen, **Visuell** oder **Quelltext**, Markdown-Seiten als Quelltext. Daneben zeigt der Editor eine Live-Vorschau, die der Server genau so rendert, wie Besucher sie bekommen.

Mit jedem Speichern entsteht eine neue Version. Die Versionsliste zeigt, wer wann gespeichert hat, und du kannst jede Version in der Vorschau ansehen und wiederherstellen. Beim Wiederherstellen wird der alte Inhalt als neueste Version gespeichert, der Verlauf bleibt also vollständig. Zwei Administratoren, die an derselben Seite arbeiten, überschreiben sich nicht: Das zweite Speichern bekommt *Diese Seite wurde von jemand anderem geändert.* und lädt zuerst die neueste Version.

![Der Editor des Impressums: links der Markdown-Quelltext, rechts die vom Server gerenderte Vorschau](../assets/screenshots/cms-editor-dark.webp){ .shot loading=lazy }

Das Impressum im Editor: links der Markdown-Quelltext, rechts die Vorschau, wie der Server sie gerendert hat.

Eine gestaltete HTML-Seite behält im Modus **Visuell** ihre Struktur: Abschnitte, Karten, Kopf, Fuß und Listen behalten ihre Elemente, Klassen, `role` und `aria-*` und erscheinen mit den Styles der Seite. Du kannst jeden Text direkt ändern, und beim Speichern wird dieselbe Struktur mit dem neuen Text geschrieben.

Web-Komponenten und alles, was der Editor nicht darstellen kann (Skripte, Formulare, Tabellen, ein Element mit Text und Blöcken nebeneinander), erscheinen als Chips. Eine Seite, die ein einziger großer Chip wäre, öffnet sich mit einem Hinweis im Quelltext.

![Eine gestaltete Hilfeseite im visuellen Modus: Kopf und Schritte gestaltet wie auf der Seite, die Überschrift gerade bearbeitet, daneben die Vorschau](../assets/screenshots/cms-visual-layout-light.webp){ .shot loading=lazy }

![Die Versionen des Impressums, Version 2 ausgewählt und neben der Liste in der Vorschau](../assets/screenshots/cms-versions-light.webp){ .shot loading=lazy }

Die Liste enthält fünf Versionen mit Autor und Zeit. Version 2 steht in der Vorschau, und der Pfeil neben einer Version stellt sie wieder her.

## Wer eine Seite öffnen darf

| Zugriff | Wer |
|---|---|
| Alle, auch abgemeldet | jeder Besucher, ohne Anmeldung (Impressum, Datenschutz) |
| Alle Angemeldeten | jeder angemeldete Benutzer des Mandanten |
| Ausgewählte Rollen | Inhaber einer der Rollen der Seite |
| Ausgewählte Gruppen | Mitglieder einer der Gruppen der Seite, nach derselben Regel wie bei der Freigabe von Berichten |

Die API prüft die Regel bei jedem Lesen. Eine Seite, die der Besucher nicht öffnen darf, ist für ihn *nicht gefunden*, nie *verboten*. So erfährt niemand, dass es sie gibt. Ein abgemeldeter Besucher, der eine solche Seite öffnet, kommt zur Anmeldung und landet danach auf der Seite, wenn er sie sehen darf.

![Zugriff auf Ausgewählte Gruppen mit Europe und North America, daneben die Schalter der Platzierung](../assets/screenshots/cms-editor-access-light.webp){ .shot loading=lazy }

Diese Seite ist für zwei Gruppen. Die Gruppenauswahl steht unter *Zugriff*, die Schalter für Layout und Fußzeile stehen unter *Platzierung*.

## Nur aus bestimmten Netzen oder Domains

*Nur von* beschränkt eine Seite auf IP-Bereiche (`203.0.113.0/24`) und Hostnamen (`tracking.example.com`). Für alle anderen gibt es die Seite nicht: Sie antwortet mit `404` und fehlt in Navigation, Kopf- und Fußzeile. Domains entscheiden nur, wo eine Seite erscheint; schützen kannst du sie mit IP-Bereichen. Siehe [IP- und Domain-Beschränkungen](../security/ip-and-domain-restrictions.md).

![Der Zugriffsbereich des Editors mit erlaubten IP-Bereichen und erlaubten Domains, hell](../assets/screenshots/cms-page-restrictions-light.webp){ .shot loading=lazy }

## Web-Komponenten in Seiten

Hat die App [Web-Komponenten](../web/web-components.md), kannst du sie in einer HTML-Seite als einfache Tags verwenden (`<cw-data-table set="Products">`). Mit *Web-Komponente einfügen* wählst du eine aus und setzt ihre Attribute, und die Vorschau des Editors zeigt sie live. Besucher bekommen die echten Komponenten mit der Anmeldung der App und Live-Updates: eine Produktliste, eine Tracking-Tabelle oder ein Angebotsformular in einer Hilfe- oder Startseite, geschrieben ohne Deployment.

![Eine Seite mit einer Datentabelle und einem Datensatz, in der App gerendert, hell](../assets/screenshots/web-components-cms-page-light.webp){ .shot loading=lazy }

## Mit oder ohne Layout

Standardmäßig öffnet eine Seite unter `/pages/{adresse}` in der App, mit App-Leiste, Navigation und Fußzeile. Schaltest du das Layout aus, erscheint nur der Inhalt. Das passt für eine Seite, die von einer anderen Website aus geöffnet wird.

![Eine Lagertafel in HTML, ohne App-Leiste, Navigation und Fußzeile angezeigt](../assets/screenshots/cms-without-layout-dark.webp){ .shot loading=lazy }

Diese Lagertafel ist eine HTML-Seite ohne Layout, gemacht für den Bildschirm an der Laderampe.

## Navigation, Kopfzeile und Fußzeile

Der [Navigationseditor](../ui/client.md#navigationseditor) und die Kopfzeilen-Seite bieten Seiten als Einträge an, neben Berichten und Links. Jeder Eintrag erscheint nur bei Benutzern, die die Seite öffnen dürfen.

Ist bei einer Seite *Link in der Fußzeile* gesetzt, erscheint sie in einer Fußzeile unter jeder Seite des Layouts, sortiert nach ihrer Position. Abgemeldete Besucher sehen die Fußzeilen-Links der Seiten, die für alle offen sind.

Wird eine Seite umbenannt, ändern sich Fußzeile und offene Seiten sofort bei allen angemeldeten Benutzern. Einträge in Navigation und Kopfzeile behalten das feste Seiten-Symbol und den Titel, den die Seite beim Hinzufügen hatte, bis ein Administrator den Eintrag bearbeitet. Wird eine Seite gelöscht oder ihr Zugriff eingeschränkt, verschwindet sie sofort aus offenen Seiten, Navigation, Kopfzeile und Fußzeile.

![Das Menü Eintrag hinzufügen des Navigationseditors: ein Bericht und fünf Seiten, jeweils mit dem Zugriff](../assets/screenshots/cms-nav-add-entry-dark.webp){ .shot loading=lazy }

*Eintrag hinzufügen* im Navigationseditor bietet Berichte und Seiten an und zeigt jeweils, wer sie öffnen darf.

![Die Datenschutzseite abgemeldet geöffnet, mit den Fußzeilen-Links Imprint und Privacy policy](../assets/screenshots/cms-public-page-light.webp){ .shot loading=lazy }

So sieht ein abgemeldeter Besucher die Datenschutzseite. Die Fußzeile unten listet die Seiten auf, die für alle offen sind.

![Eine Hilfeseite auf dem Smartphone](../assets/screenshots/cms-phone-dark.webp){ .shot loading=lazy width=300 }

Eine Hilfeseite auf dem Smartphone.

## Was Besucher bekommen und was nicht

Der Quelltext wird gespeichert, wie er geschrieben ist; der Server rendert ihn (Markdig für Markdown) und bereinigt das HTML bei jedem Speichern, HTML-Seiten erneut bei jedem Lesen. Von den eigenen HTML-Elementen bleiben nur die registrierten Web-Komponenten erhalten, jede mit ihren eigenen Attributen. Skripte, Frames, Objekte, Formulare, Event-Handler wie `onerror` und `javascript:`-Adressen erreichen nie einen Besucher, egal was ein Administrator einfügt. Der Browser zeigt nur das bereinigte HTML; er rendert nie Markdown oder den Quelltext selbst.

**Stand:** Es gibt keine Entwürfe, keine geplante Veröffentlichung und keine Kommentare. Auch eine Mediathek gibt es nicht; Bilder fügst du über ihre Adresse oder einen öffentlichen Link aus [Dateien](../modules/files.md) ein. Der visuelle Modus bearbeitet Text und ist kein Seitenbaukasten. Details, Endpunkte und Optionen: [Modul CMS-Seiten](../modules/cms.md).
