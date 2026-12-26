# CMS-Seiten

`Coworkee.Cms` (Server) und `Coworkee.Client.Blazor.Cms` (Client) ergänzen Seiten, die Administratoren in Markdown oder HTML schreiben: ein Impressum, eine Datenschutzseite, Hilfe, eine Startseite.

- Jedes Speichern ist eine Version, und eine Seite kann je Sprache eine Übersetzung haben.
- Eine Seite ist für alle offen, für Angemeldete, für Rollen oder für Gruppen. Sie lässt sich auch auf Netze und Domains beschränken.
- Sie wird mit oder ohne Layout der App angezeigt und kann Einträge in der Navigation, der Kopfzeile und einer Fußzeile haben.
- HTML-Seiten können die [Web-Komponenten](../web/web-components.md) der App enthalten.

Der Server rendert und bereinigt die Seiten; der Browser zeigt nur das Ergebnis.

## Einrichtung

```csharp
// API: Tabellen, Endpunkte, die Berechtigung Cms.Manage, das OData-Set CmsPages und Live-Updates
[DependsOn(typeof(CoworkeeCmsModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

```csharp
// WebAssembly-Client: die Seitenansicht unter /pages, die Admin-Seiten, Einträge für Navigation und Kopfzeile, die Fußzeilen-Links
builder.Services.AddCoworkeeCms(baseAddress);
```

Ergänze `typeof(Coworkee.Client.Blazor.Cms.CmsOptions).Assembly` in den `AdditionalAssemblies` des Routers (in `Routes.razor` und in `AddAdditionalAssemblies` des Web-Hosts) und lege eine Migration für die Tabellen `cw.CmsPages` und `cw.CmsPageVersions` an. Das Template erledigt all das mit der Option `--cms` (standardmäßig aus). In einer bestehenden App fügt `coworkee add cms` dieselben Zeilen und die Migration `AddCms` hinzu.

Administratoren bekommen die Berechtigung über die Systemrolle *Admin*. Gib `Cms.Manage` weiteren Rollen, die Seiten bearbeiten sollen.

## Optionen

```csharp
builder.Services.AddCoworkeeCms(baseAddress, cms => cms.BasePath = "content");   // Seiten unter /content/{slug}
```

| Option | Standard | |
|---|---|---|
| `CmsOptions.BasePath` | `pages` | der Pfad der Seiten, ohne Schrägstriche: Eine Seite öffnet sich unter `/{BasePath}/{slug}`. Ändere ihn, wenn deine App `/pages` für etwas anderes braucht; die Links in Navigation, Kopfzeile, Fußzeile und Admin-Liste folgen. |

Die Seitenansicht ist eine Bibliotheksseite mit einer Catch-all-Route (`{*Slug}`) und dem Schlüssel `cms-page`. Die Admin-Seiten haben die Schlüssel `cms-pages` (Liste), `cms-page-new` und `cms-page-edit` und liegen unter dem [Admin-Präfix](../ui/customizing.md#seiten-der-bibliothek) (`/cw/admin/pages`). Wie bei jeder Bibliotheksseite kannst du diese Schlüssel mit `options.Pages.Replace(...)` und `Disable(...)` von `AddCoworkeeClient` verwenden.

## Seiten schreiben

*Administration → Benutzeroberfläche → Seiten* (`Cms.Manage`) zeigt die Seiten des Mandanten in einer Datentabelle (Suche, Filter, Sortierung, Export) mit Titel, Adresse, Zugriff, Format, Fußzeile, Version und letzter Änderung. Die Tabelle aktualisiert sich live, wenn ein anderer Administrator speichert.

![Die Admin-Liste Seiten mit den Spalten Titel, Adresse, Zugriff, Format und Fußzeile](../assets/screenshots/cms-pages-light.webp){ .shot loading=lazy }

Der Editor hat:

- **Titel** und **Adresse** (den Slug). Die Adresse besteht aus Kleinbuchstaben, Ziffern und Bindestrichen, mit einem Schrägstrich zwischen den Teilen, z. B. `help/getting-started` (`^[a-z0-9]+(-[a-z0-9]+)*(/[a-z0-9]+(-[a-z0-9]+)*)*$`, höchstens 200 Zeichen). Bei einer neuen Seite wird sie aus dem Titel vorgeschlagen. Sie ist pro Mandant eindeutig.
- **Format** (`Markdown` oder `Html`) und den **Inhalt** (höchstens 200.000 Zeichen), mit einer Live-Vorschau, die der Server rendert. Markdown-Seiten bearbeitest du als Quelltext im Code-Editor, HTML-Seiten im Seiteneditor mit den Modi **Visuell** und **Quelltext**, siehe [unten](#der-visuelle-modus). Hat die App Web-Komponenten, fügt *Web-Komponente einfügen* eine an der Cursorposition ein, siehe [unten](#web-komponenten-auf-seiten).
- **Zugriff**, mit der Rollenliste und der Gruppenauswahl für *Ausgewählte Rollen* und *Ausgewählte Gruppen* (je höchstens 100). Eine gewählte Rolle, die der Administrator nicht lesen kann, weil sie gelöscht wurde oder `Roles.View` fehlt, erscheint als *Unbekannte Rolle* und lässt sich trotzdem entfernen. Jedes Speichern sendet den Zugriff mit (`SaveCmsPageRequest.Access`). Eine Anfrage ohne ihn wird mit `400` beantwortet (*Wählen Sie, wer die Seite öffnen darf.*); eine Änderung kann eine eingeschränkte Seite also nie dadurch öffnen, dass sie ihn weglässt.
- **Nur von**: *Erlaubte IP-Bereiche* und *Erlaubte Domains*, einer pro Zeile. Leere Felder beschränken nichts, siehe [unten](#erlaubte-ip-bereiche-und-domains).
- **Platzierung**:
    - Ein Symbol für die Seitenliste. Du wählst es in der Symbolauswahl (gespeichert als sein SVG, bis 4.000 Zeichen) oder tippst es wie in der Navigation ein: den Namen eines Material-Symbols (`HelpOutline` für das umrandete, `Filled.Help` für einen anderen Stil), Klassen eines Schriftsymbols (`fas fa-circle-question`) oder einfache SVG-Formen. Anderes Markup wird mit `400` abgelehnt. Ein einzelnes Wort, das kein Name eines Material-Symbols ist, zeigt das Standardsymbol.
    - *Mit App-Leiste, Navigation und Fußzeile anzeigen* und *Volle Breite* (siehe [unten](#ohne-layout)).
    - *Link in der Fußzeile* und dessen *Position in der Fußzeile* (kleinere Zahlen zuerst).
- **Sprache**, sichtbar, wenn mehr als eine Sprache eingeschaltet ist oder die Seite Übersetzungen hat. *Standard* bearbeitet Titel und Inhalt der Seite selbst, die jede Sprache ohne Übersetzung zeigt. Jede andere Sprache bearbeitet ihre Übersetzung, siehe [Sprachen](#sprachen).
- **Versionen**, neueste zuerst, mit Autor und Zeit. Ein Klick zeigt eine Version mit ihren Übersetzungen in der Vorschau. *Wiederherstellen* speichert ihren Titel, ihr Format, ihren Quelltext und ihre Übersetzungen als neue Version; Zugriff und Platzierung bleiben, wie sie sind. Alle Versionen bleiben erhalten.

Jedes Speichern schreibt eine Version und das bereinigte HTML. Hat inzwischen jemand anderes die Seite gespeichert, sagt der Editor *Diese Seite wurde von jemand anderem geändert.* und bietet *Neueste laden* an. Das Speichern selbst wird mit `409 Conflict` beantwortet (`SaveCmsPageRequest.ExpectedVersion`, `RestoreCmsPageVersionCommand.ExpectedVersion`), so überschreibt niemand ungesehen eine neuere Version. Speichern zwei Personen im selben Augenblick, bekommt die spätere dasselbe `409`. Die Meldungen bei abgelehntem Speichern sind Texte der Bibliothek und erscheinen in der Sprache des Benutzers.

Verlässt du den Editor mit ungespeicherten Änderungen, auch über *Seiten* oben links (zurück zur Liste), fragt er vorher nach. Stellst du eine Version wieder her, warnt er, dass sie verloren gehen. Mit einer Seite werden auch ihre Versionen gelöscht.

![Die Versionsliste mit Autor und Zeit und der Vorschau einer älteren Version](../assets/screenshots/cms-versions-light.webp){ .shot loading=lazy }

### Der visuelle Modus

HTML-Seiten nutzen denselben Editor wie [Mail-Vorlagen](mailing.md#vorlage-bearbeiten) (`MailBodyEditor`, hier ohne Platzhalter) im Layout-Modus. Der Inhalt erscheint mit den Styles der Seite (`cw-cms-content` und das CSS der App).

- **Was du bearbeiten kannst.** Der visuelle Modus behält Container (`div`, `section`, `header`, `footer`, `nav`, `main`, `article`, `aside`, `figure`, `blockquote`), Listen und Inline-Elemente mit ihren Klassen, `role`, `aria-*` und übrigen Attributen. Eine gestaltete Seite zeigt also ihre Struktur, und jeder Text darin lässt sich bearbeiten. Speicherst du nach einer Textänderung, werden dieselben Elemente in derselben Reihenfolge zurückgeschrieben.
- **Was ein geschützter Chip bleibt.** Web-Komponenten, Tabellen, Formulare, Skripte, Ereignis-Handler und Elemente, die Text und Blöcke nebeneinander enthalten, außerdem Bilder mit einer `data:`-Adresse. Eine Seite, die ein einziger Chip wäre, öffnet sich mit einem Hinweis im Quelltext.
- **Listen und Links.** Die Listen-Schaltflächen der Werkzeugleiste wirken auch auf behaltene Listen: Dieselbe Schaltfläche nimmt einen Eintrag aus der Liste, die andere wechselt zwischen `ul` und `ol` und behält die Attribute der Liste. Die Link-Schaltfläche ändert oder entfernt die Adresse eines behaltenen Links und lässt seine übrigen Attribute stehen.
- **Was verloren geht.** Einrückungen und Zeilenumbrüche zwischen Elementen entfallen beim ersten Speichern im visuellen Modus. Elemente, Attribute und ihre Reihenfolge bleiben.

Der visuelle Modus läuft hier immer auf TipTap, auch wenn die Einstellung *Rich-Text-Editor* (`Editors.RichTextEditor`) auf Quill steht, denn Quill kennt keine verschachtelten Container.

## Sprachen

Eine Seite hat ihren eigenen Titel und Inhalt, den *Standard*. Je Sprache kann sie außerdem eine Übersetzung von Titel und Inhalt haben, im selben Format wie die Seite und genauso gerendert und bereinigt (`SaveCmsPageRequest.Translations`, `CmsPageTranslationDto`, höchstens 50).

Die Auswahl *Sprache* im Editor bietet die Sprachen an, die in der App eingeschaltet sind (*Administration → Sprachen*), und die, für die es schon eine Übersetzung der Seite gibt. Ein Haken markiert die übersetzten. Eine neue Übersetzung ist anfangs leer, mit dem Standardtitel als Hinweis. Hat eine Übersetzung keinen Titel, steht der Standardtitel über ihrem Inhalt; hat sie keinen Inhalt, steht ihr Titel über dem Standardinhalt. Um eine Übersetzung zu entfernen, leere Titel und Inhalt oder wähle *Übersetzung entfernen*; nach dem nächsten Speichern ist sie weg.

Besucher bekommen die Seite in der Sprache der Anfrage (`Accept-Language`; die App sendet die Sprache, die der Benutzer gewählt hat). Die Seite zeigt die Übersetzung für diese Kultur. Gibt es keine, zeigt sie die für die neutrale Kultur (bei `de-AT` ist das `de`), sonst den Standardinhalt. Eine Übersetzung für `de-AT` wird nicht für `de` verwendet. `CmsPageViewDto.Culture` nennt die gezeigte Übersetzung (null beim Standard), und die Seitenansicht setzt sie als `lang` der Seite. Navigation, Kopfzeile und Fußzeile zeigen den Titel in derselben Sprache.

Wird die Sprache in der App gewechselt (in ihrem Menü oder mit einer [`cw-language-switch`](../web/web-components.md#bibliothekskomponenten) auf einer Seite), lädt die offene Seite in der neuen Sprache neu. Eine öffentliche Seite mit Sprachauswahl zeigt also immer nur eine Sprache.

Übersetzungen werden als JSON bei der Seite (`cw.CmsPages.Translations`) und bei jeder Version gespeichert (`cw.CmsPageVersions.Translations`, ohne HTML). Eine Änderung ohne `Translations` (`null`, etwa von einem älteren Client oder einem Werkzeug) behält sie, eine leere Liste entfernt sie. Wechselt das Format, werden die behaltenen Übersetzungen neu gerendert.

## Zugriffsregeln

| `CmsAccess` | Text | Wer die Seite öffnen darf |
|---|---|---|
| `Anonymous` | Alle, auch abgemeldet | jeder Besucher, angemeldet oder nicht |
| `SignedIn` | Alle Angemeldeten | jeder angemeldete Benutzer des Mandanten (der Standard) |
| `Roles` | Ausgewählte Rollen | Inhaber einer der `RoleIds` |
| `Groups` | Ausgewählte Gruppen | Benutzer, deren aktive Gruppen eine der `GroupIds` enthalten. Aktive Gruppen (`IGroupScope.ActiveAsync`) sind die, in denen sie Mitglied sind, und die darunter, eingeschränkt durch ihre Gruppenauswahl; dieselbe Regel gilt bei der [Freigabe von Berichten](reporting.md#freigabe-und-berechtigungen) |

`CmsAccessService.VisibleAsync` wendet die Regel immer an, wenn ein Besucher liest: bei einer Seite über ihre Adresse und bei der Liste der sichtbaren Seiten. Eine fehlende Seite und eine, die der Aufrufer nicht öffnen darf, antworten beide mit `404`, nie mit `403`. So erfährt niemand, dass es eine Seite gibt.

Ein abgemeldeter Besucher hat keinen Mandanten, der Mandantenfilter würde also jede Seite verbergen. Für solche Besucher wird er ignoriert, und es kommen nur `Anonymous`-Seiten aktiver Mandanten zurück. Deshalb muss die Adresse einer `Anonymous`-Seite über alle Mandanten hinweg eindeutig sein. Nutzt ein anderer Mandant die Adresse schon für alle, scheitert das Speichern mit *Eine Seite eines anderen Mandanten nutzt diese Adresse bereits für alle.* Seiten mit anderem Zugriff dürfen dieselbe Adresse haben wie die Seite eines anderen Mandanten; jeder Mandant sieht seine eigene.

Öffnet ein abgemeldeter Besucher im Client eine Seite, die er nicht sehen darf oder die es nicht gibt, kommt er zur Anmeldung, mit der Seite als Rücksprungadresse. Ein angemeldeter Benutzer sieht dann *Nicht gefunden.* `CmsPageView` ist mit `[AllowAnonymous]` markiert, abgemeldete Besucher können öffentliche Seiten also auch mit `CoworkeeClientOptions.AllowAnonymous = false` öffnen (siehe [Registrierung und Anmelderegeln](../security/registration.md)).

## Ohne Layout

Ist *Mit App-Leiste, Navigation und Fußzeile anzeigen* aus (`WithLayout = false`), ruft die Seitenansicht `LayoutState.SetBare(true)` auf. `CoworkeeLayout` zeigt dann nur die Seite, ohne App-Leiste, Navigation, Fußzeile und Assistent, wie mit `?embed=1`. Beim Wechsel zu einer anderen Seite kommt das Layout zurück. Siehe [Client und Layout](../ui/client.md#eingebettete-seiten).

Wird eine solche Seite direkt geöffnet (`[LayoutAfterLoad]`), wartet das Layout, bis sie geladen ist. App-Leiste und Navigation starten gar nicht erst, und auch nichts von dem, was sie laden würden. Scheitert das Laden der Seite, kommt das Layout mit dem Fehler und *Erneut versuchen* zurück. Bei abgemeldeten Besuchern fragt das Layout nichts ab, was eine Anmeldung braucht.

In der Navigation öffnet sich der Eintrag einer solchen Seite standardmäßig in einem neuen Tab (`CmsVisiblePageDto.WithLayout`). Schaltest du das Layout ein oder aus, ändern sich ihre Einträge sofort mit, siehe [Wie ein Eintrag öffnet](../ui/client.md#wie-ein-eintrag-offnet).

Normalerweise steht der Inhalt in einer gut lesbaren Spalte von etwa 860 Pixeln mit Innenabstand. *Volle Breite* (`FullWidth`, standardmäßig aus) entfernt beides, der Inhalt nutzt dann die ganze Breite, die das Layout ihm gibt, mit oder ohne Layout der App. Das ist praktisch für eine Karte, eine breite Tabelle oder ein Dashboard aus Web-Komponenten. Wie das Layout gehört die Einstellung zur Seite und nicht zu einer Version: Sie bleibt, wenn eine Version wiederhergestellt wird oder eine Änderung sie weglässt (`null`, etwa von einem älteren Client oder einem Werkzeug).

Eine solche eigenständige Seite kann eine Seite einer anderen Website ersetzen. Ein Beispiel ist eine Tracking-Seite mit einer `cw-data-table`, die Kunden von ihrer Website aus unter einer eigenen Domain öffnen (*Erlaubte Domains*): Sie zeigt von der App nichts außer ihrem Inhalt und ihren Komponenten.

## Erlaubte IP-Bereiche und Domains

*Nur von* im Editor beschränkt eine Seite auf Netze und Hostnamen (`SaveCmsPageRequest.AllowedIpRanges`, `AllowedDomains`, je höchstens 50):

- **Erlaubte IP-Bereiche**: Adressen oder CIDR-Bereiche (`203.0.113.0/24`, `2001:db8::/32`). Hinter vertrauenswürdigen Proxys gilt die tatsächliche Adresse des Clients.
- **Erlaubte Domains**: einfache Hostnamen (`tracking.example.com`), kleingeschrieben, ohne Schema, Pfad oder Port.

Besucher von außerhalb bekommen `404`, und die Seite fehlt in Navigation, Kopf- und Fußzeile, als gäbe es sie nicht. Sind beide Listen gesetzt, müssen beide passen; leere Listen beschränken nichts. Die Admin-Seiten und -Endpunkte ignorieren die Beschränkungen, Redakteure finden die Seite also weiterhin. Eine Änderung, die eine Liste weglässt (`null`, etwa von einem älteren Client oder einem Werkzeug), behält sie; eine leere Liste entfernt sie. Nimm IP-Bereiche, wenn eine Seite Schutz braucht; Domains steuern nur, wo sie erscheint. Siehe [IP- und Domain-Beschränkungen](../security/ip-and-domain-restrictions.md).

![Der Zugriffsbereich des Seiteneditors mit Nur von: erlaubte IP-Bereiche und erlaubte Domains, hell](../assets/screenshots/cms-page-restrictions-light.webp){ .shot loading=lazy }

## Web-Komponenten auf Seiten

HTML-Seiten behalten die Tags der registrierten [Web-Komponenten](../web/web-components.md) der App, mit den Attributen, die jede deklariert, dazu `group` und `class`. Die Seitenansicht rendert an ihrer Stelle die echten Komponenten, auch innerhalb anderer Elemente:

```html
<h2>Unsere Produkte</h2>
<div class="cols">
  <cw-data-table set="Products" columns="Name,Price" group="shop"></cw-data-table>
  <cw-record set="Products" fields="Name,Price,Description" group="shop"></cw-record>
</div>
```

*Web-Komponente einfügen* (sichtbar, wenn die API Komponenten liefert) öffnet einen Dialog mit der Komponentenauswahl, einer Beschreibung, dem Attributformular des [Entwicklerportals](../web/web-components.md#die-seite-im-entwicklerportal) und dem entstehenden HTML. Er fügt das einfache Tag an der Cursorposition ein, im Quelltext als Text und im visuellen Modus als geschützten Chip. Bei Datenkomponenten wählst du Set und Spalten aus den Sets, die du lesen darfst (siehe [die Seite im Entwicklerportal](../web/web-components.md#die-seite-im-entwicklerportal)).

Im visuellen Modus öffnet ein Klick auf den Chip einer Komponente denselben Dialog mit ihren Attributen. *Anwenden* schreibt diese Attribute im Tag neu und behält die übrigen (class, id, style, data-*), die Kinder und das End-Tag (`MailBodyEditor.EditChip`). Die Vorschau des Editors rendert die Komponenten live.

![Der Seiteneditor mit einem Chip einer Web-Komponente im visuellen Modus und der Live-Vorschau der Komponenten, dunkel](../assets/screenshots/web-components-cms-editor-dark.webp){ .shot loading=lazy }

In der App nutzen die Komponenten die Anmeldung der App (kein Popup, kein veröffentlichbarer Schlüssel) und ihre Realtime-Verbindung, und sie lesen mit den Berechtigungen des Besuchers. Ein abgemeldeter Besucher sieht, was anonyme Komponenten zeigen, und *Anmelden* führt zur Anmeldung der App. Fragt eine Komponente nach dem [Captcha](../web/web-components.md#anonyme-nutzung), erscheinen derselbe Dialog und derselbe Proof-of-Work-Löser wie auf anderen Websites, in den Texten, der Sprache und dem hellen oder dunklen Modus der App.

Um das einzuschalten, referenziert der Web-Client `MyApp.Widgets.Components`:

```csharp
builder.Services.AddCoworkeeCms(baseAddress);
builder.Services.AddCoworkeeCmsWidgets(baseAddress, WidgetCatalog.Register);
```

Das Template tut das, wenn beide Optionen `cms` und `widgets` an sind. Ohne diesen Aufruf rendern Seiten ohne die Komponenten.

Lässt sich ein Attribut einer Komponente nicht lesen, rendert die Komponente ohne es. Eine Komponente, die scheitert, entfällt, und Redakteure (`Cms.Manage`) sehen eine Zeile, die sagt, welche es ist. HTML-Seiten werden aus ihrem Quelltext mit den Komponenten gerendert, die in diesem Moment registriert sind. Eine Komponente, die du später registrierst, erscheint also auch auf früher gespeicherten Seiten, ohne dass du sie erneut speicherst.

![Eine CMS-Seite mit Web-Komponenten, in der App gerendert, hell](../assets/screenshots/web-components-cms-page-light.webp){ .shot loading=lazy }

## Navigation, Kopfzeile und Fußzeile

`CmsNavigationTargets` ist ein `INavigationTargetProvider` der Art `page`. Der [Navigationseditor](../ui/client.md#navigationseditor) und die Kopfzeilen-Seite bieten jede Seite als Eintrag an (`page:<id>`), beschriftet mit ihrem Zugriffstext. Nur Benutzer, die die Seite öffnen dürfen, sehen den Eintrag, und seine Adresse folgt dem Slug. Titel und Symbol folgen nicht: Der Eintrag zeigt das feste Seiten-Symbol und den Titel, den die Seite beim Hinzufügen des Eintrags hatte. Beides ändern Administratoren am Eintrag selbst; die Seite umzubenennen wirkt sich nicht auf ihn aus.

![Das Menü Eintrag hinzufügen des Navigationseditors mit den Seiten und ihrem Zugriffstext](../assets/screenshots/cms-nav-add-entry-dark.webp){ .shot loading=lazy }

`CmsFooterContributor` ist ein `IFooterContributor`. Er fügt die Seiten mit *Link in der Fußzeile* hinzu, die der Besucher öffnen darf, sortiert nach Position in der Fußzeile und dann nach Titel. Bei abgemeldeten Besuchern sind das die `Anonymous`-Seiten. Die Fußzeile gehört zum Layout der Bibliothek, siehe [Client und Layout](../ui/client.md#fuzeile).

## Live-Updates

Wird eine Seite gespeichert, gelöscht oder ihr Zugriff geändert, geht das Signal `CmsTopics.Changed` (`tenant:cms-pages`, ohne Inhalt) an jeden angemeldeten Benutzer des Mandanten. Offene Seiten, Navigation, Kopfzeile und Fußzeile laden dann neu und lassen weg, was der Benutzer nicht mehr öffnen darf. Auch bei geänderten Rollen oder Gruppen laden sie neu (`tenant:permissions`, `global:permissions`). Die Admin-Liste folgt `type:CmsPage`, das nur Inhaber von `Cms.Manage` erreicht. Abgemeldete Besucher sind nicht mit dem Realtime-Hub verbunden; sie sehen Änderungen beim nächsten Laden.

## Seiten mit CSS-Klassen der App gestalten

Elemente in HTML-Seiten und in rohem HTML in Markdown-Seiten dürfen eine `class` haben: `<section class="hero">`. Klassennamen dürfen nur Buchstaben, Ziffern, `-`, `_` und `:` enthalten (`md:flex-row` funktioniert also); andere entfallen. Die Regeln stehen im Stylesheet der App (`.hero { ... }`). Eigenes CSS kann die Seite nicht mitbringen: `<style>` und `style`-Werte mit Skriptadressen werden entfernt. `role` und `aria-*` (`aria-label`, `aria-hidden` ...) bleiben für die Barrierefreiheit. `id`, `name`, `data-*` und Ereignis-Handler werden entfernt. Web-Komponenten behalten nur ihre eigenen Attribute (und `class`).

## Rendern und Bereinigen

Der Quelltext wird gespeichert, wie er ist. Bei jedem Speichern und für die Vorschau macht `CmsRenderer.Render(format, content, elements)` daraus das HTML, das Besucher bekommen. Markdown-Seiten werden so ausgeliefert, wie sie gespeichert sind. HTML-Seiten werden bei jedem Lesen erneut aus ihrem Quelltext gerendert, mit den Web-Komponenten, die in diesem Moment registriert sind (`CmsRenderer.Current`). Die Schritte sind:

1. Markdown geht durch Markdig mit den erweiterten Extensions (Tabellen, Aufgabenlisten, Fußnoten und mehr). HTML in Markdown bleibt erhalten, weil beide Formate danach denselben Sanitizer durchlaufen. Zeilenumbrüche innerhalb eines Absatzes funktionieren wie in Standard-Markdown, mit zwei Leerzeichen oder einem Backslash am Zeilenende; der Seiteneditor behält beides. Schreibst du Seiten in einem Texteditor und sendest sie über die API, nimm den Backslash: Manche Editoren entfernen beim Speichern Leerzeichen am Zeilenende.
2. `HtmlSanitizer` entfernt alles, was ausgeführt oder abgeschickt wird: `<script>`, `<iframe>`, `<object>`, `<embed>`, `<form>` und Formularfelder, `on*`-Attribute für Ereignis-Handler, `style`-Werte mit `expression(` oder `url(javascript:...)`, `javascript:`- und `data:`-Adressen (außer `data:image/` in `<img src>`). Auch `id` und `name` werden entfernt, damit eine Seite keine Eigenschaften des Dokuments überschreiben kann (DOM Clobbering), und `data-*`, damit sie Widgets keine Daten unterschieben kann. `class`, `role` und `aria-*` bleiben an jedem Element, damit das CSS der App den Inhalt gestalten kann (siehe oben). `mailto:`- und `tel:`-Links bleiben.
3. Registrierte Custom Elements (`CustomElementOptions`, von `Coworkee.Widgets.Server` aus dem Manifest gefüllt) bleiben in HTML-Seiten erhalten, nicht aber in Markdown, und jedes nur mit seinen eigenen Attributen. `on*`-Attribute, `srcdoc` und Werte, die mit `javascript:`, `vbscript:` oder `data:` beginnen, bleiben nie, auch nicht hinter Steuerzeichen. Die URL- und Stilregeln des Sanitizers gelten weiter. Erlauben lassen sich nur gültige Namen für Custom Elements (ASCII-Kleinbuchstaben mit Bindestrich, kein SVG- oder MathML-Name wie `font-face`), `script` oder `iframe` kommen auf diesem Weg also nie durch.
4. Links auf andere Websites (eine absolute Adresse, `//host`, alles, was kein einfacher Pfad dieser Website ist) bekommen `rel="noopener noreferrer"`.

Der Client rendert nur das HTML, das der Server schickt, nie Markdown oder den Quelltext. Hat die App Web-Komponenten, zerlegt er dieses HTML in Markup und Komponenten-Tags. Gelingt das nicht (ein Tag, das er nicht kennt, ein rohes `<`, eine Verschachtelung tiefer als 256 Ebenen), zeigt er die ganze Seite als einfaches Markup ohne Komponenten.

Quelltext und gerendertes HTML werden nicht ins Audit-Log kopiert, denn die Versionen sind die Historie. Wird ein Benutzer gelöscht, wird der Autor einer Version (`CreatedBy`) ersetzt, wie in jeder `CreatedBy`-Spalte.

## Berechtigungen

| Berechtigung | Erlaubt |
|---|---|
| `Cms.Manage` (`CmsPermissions.Manage`) | die Admin-Seiten, jeden Admin-Endpunkt, das OData-Set `CmsPages` und das Realtime-Topic `type:CmsPage` |

Zum Lesen von Seiten ist keine Berechtigung nötig; es entscheidet die Zugriffsregel jeder Seite. Die Requests stehen auch als Tools des [KI-Assistenten](ai.md) zur Verfügung, außer dem Löschen einer Seite.

## Endpunkte

| Endpunkt | |
|---|---|
| `GET /api/v1/cms/pages/by-slug/{slug}` | eine Seite, wie ein Besucher sie sieht, in der Sprache von `Accept-Language` (`CmsPageViewDto`: Id, Slug, Titel, bereinigtes HTML, `WithLayout`, Version, die Kultur der gezeigten Übersetzung); auch abgemeldet; `404`, wenn sie fehlt, nicht sichtbar ist oder von außerhalb ihrer IP-Bereiche und Domains aufgerufen wird |
| `GET /api/v1/cms/pages/visible` | die Seiten, die der Aufrufer von seiner Adresse und seinem Host aus öffnen darf (`CmsVisiblePageDto`, Titel in der Sprache von `Accept-Language`), nach Position in der Fußzeile und Titel sortiert; auch abgemeldet |
| `GET /api/v1/cms/pages` | alle Seiten des Mandanten (`CmsPageSummaryDto`), nach Adresse |
| `POST /api/v1/cms/pages`, `GET`, `PUT`, `DELETE /api/v1/cms/pages/{id}` | anlegen (Version 1), mit Quelltext lesen, als neue Version speichern (`409` bei veralteter `ExpectedVersion`), mit den Versionen löschen |
| `GET /api/v1/cms/pages/{id}/versions`, `GET /api/v1/cms/pages/{id}/versions/{number}` | die Versionen ohne Quelltext, eine Version mit Quelltext, HTML und Übersetzungen |
| `POST /api/v1/cms/pages/{id}/versions/{number}/restore?expectedVersion=` | der Inhalt der Version als neue Version |
| `POST /api/v1/cms/pages/preview` | `{ "format": "Markdown", "content": "..." }` → das bereinigte HTML, nichts wird gespeichert |
| OData `CmsPages` | die Admin-Liste (`Cms.Manage`); Quelltext, HTML, Übersetzungen, Rollen und Gruppen gehören nicht dazu |

Alle Endpunkte außer den beiden für Besucher brauchen `Cms.Manage`. Der Client kapselt sie in `ICmsApi`.

## Grenzen

- Es gibt keine Entwürfe und keine Veröffentlichungstermine.
- Eine Seite hat eine Adresse für alle Sprachen; nur ihr Inhalt richtet sich nach der Sprache.
- Es gibt keine Mediathek. Bilder bindest du über ihre Adresse ein, zum Beispiel über einen öffentlichen Link aus [Dateien](files.md).
- Seiten haben keine Menüs in sich und keine Kommentare.
- Es gibt keinen Seitenbaukasten. Der visuelle Modus bearbeitet den Text eines Layouts; neue Abschnitte und Karten schreibst du im Quelltext.
- HTML wird bei jedem Lesen bereinigt; der Aufwand wächst mit der Größe der Seite und dem Verkehr.
- Abgemeldete Besucher bekommen keine Live-Updates.
