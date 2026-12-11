# CMS-Seiten

`Coworkee.Cms` (Server) und `Coworkee.Client.Blazor.Cms` (Client) ergänzen Seiten, die Administratoren in Markdown oder HTML schreiben: ein Impressum, eine Datenschutzseite, Hilfe, eine Startseite. Jedes Speichern ist eine Version, eine Seite kann je Sprache eine Übersetzung haben, der Zugriff steht allen, den Angemeldeten, Rollen oder Gruppen offen, eine Seite lässt sich auf Netze und Domains beschränken, sie zeigt sich mit oder ohne Layout der App, HTML-Seiten können die [Web-Komponenten](../web/web-components.md) der App enthalten, und Seiten werden zu Einträgen der Navigation, der Kopfzeile und einer Fußzeile. Der Server rendert und bereinigt; der Browser zeigt nur das Ergebnis.

## Einrichtung

```csharp
// API: Tabellen, Endpunkte, die Berechtigung Cms.Manage, die OData-Menge CmsPages und Live-Updates
[DependsOn(typeof(CoworkeeCmsModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

```csharp
// WebAssembly-Client: die Seitenansicht unter /pages, die Admin-Seiten, Einträge für Navigation und Kopfzeile, die Fußzeilen-Links
builder.Services.AddCoworkeeCms(baseAddress);
```

Ergänze `typeof(Coworkee.Client.Blazor.Cms.CmsOptions).Assembly` in den `AdditionalAssemblies` des Routers (in `Routes.razor` und in `AddAdditionalAssemblies` des Web-Hosts) und lege eine Migration für die Tabellen `cw.CmsPages` und `cw.CmsPageVersions` an. Das Template erledigt all das mit der Option `--cms` (standardmäßig aus); in einer bestehenden App führt `coworkee add cms` dieselben Zeilen zusammen und legt die Migration `AddCms` an. Administratoren bekommen die Berechtigung über die Systemrolle *Admin*; gib `Cms.Manage` weiteren Rollen, die Seiten bearbeiten sollen.

## Optionen

```csharp
builder.Services.AddCoworkeeCms(baseAddress, cms => cms.BasePath = "content");   // Seiten unter /content/{slug}
```

| Option | Standard | |
|---|---|---|
| `CmsOptions.BasePath` | `pages` | wo die Seiten liegen, ohne Schrägstriche: Eine Seite öffnet unter `/{BasePath}/{slug}`. Eine App, die `/pages` für etwas anderes braucht, legt sie woanders ab; die Links von Navigation, Kopfzeile, Fußzeile und Admin-Liste folgen. |

Die Seitenansicht ist eine Bibliotheksseite mit einer Catch-all-Route (`{*Slug}`), registriert unter dem Schlüssel `cms-page`; die Admin-Seiten sind `cms-pages` (Liste), `cms-page-new` und `cms-page-edit` und liegen unter dem [Admin-Präfix](../ui/customizing.md#seiten-der-bibliothek) (`/cw/admin/pages`). `options.Pages.Replace(...)` und `Disable(...)` von `AddCoworkeeClient` wirken mit diesen Schlüsseln wie bei jeder Bibliotheksseite.

## Seiten schreiben

*Administration → Benutzeroberfläche → Seiten* (`Cms.Manage`) listet die Seiten des Mandanten in einer Datentabelle (Suche, Filter, Sortierung, Export) mit Titel, Adresse, Zugriff, Format, Fußzeile, Version und letzter Änderung; sie aktualisiert sich live, wenn ein anderer Administrator speichert.

![Die Admin-Liste Seiten mit den Spalten Titel, Adresse, Zugriff, Format und Fußzeile](../assets/screenshots/cms-pages-light.webp){ .shot loading=lazy }

Der Editor hat:

- **Titel** und **Adresse** (den Slug): Kleinbuchstaben, Ziffern und Bindestriche, ein Schrägstrich zwischen Teilen, z. B. `help/getting-started` (`^[a-z0-9]+(-[a-z0-9]+)*(/[a-z0-9]+(-[a-z0-9]+)*)*$`, höchstens 200 Zeichen). Eine neue Seite schlägt die Adresse aus dem Titel vor. Die Adresse ist pro Mandant eindeutig.
- **Format** (`Markdown` oder `Html`) und den **Inhalt** (höchstens 200.000 Zeichen), mit einer Live-Vorschau, die der Server rendert. HTML-Seiten nutzen den Seiteneditor mit den Modi **Visuell** und **Quelltext**, denselben Editor wie [Mail-Vorlagen](mailing.md#vorlage-bearbeiten) (`MailBodyEditor` ohne Platzhalter) im Layout-Modus: Der visuelle Modus behält Container (`div`, `section`, `header`, `footer`, `nav`, `main`, `article`, `aside`, `figure`, `blockquote`), Listen und Inline-Elemente mit ihren Klassen, `role`, `aria-*` und übrigen Attributen, sodass eine gestaltete Seite ihre Struktur zeigt und jeder Text darin bearbeitbar bleibt; nach einer Textänderung schreibt das Speichern dieselben Elemente in derselben Reihenfolge zurück. Er zeigt den Inhalt mit den Styles der Seite (`cw-cms-content` und das CSS der App). Web-Komponenten, Tabellen, Formulare, Skripte, Ereignis-Handler und ein Element, das Text und Blöcke nebeneinander enthält, bleiben geschützte Chips; eine Seite, die ein einziger Chip wäre, öffnet mit einem Hinweis im Quelltext. Die Listen-Buttons der Toolbar wirken auch auf behaltene Listen (derselbe Button nimmt einen Eintrag aus der Liste, der andere wechselt zwischen `ul` und `ol` und behält die Attribute der Liste), und der Link-Button ändert oder entfernt die Adresse eines behaltenen Links und behält seine übrigen Attribute. Nicht erhalten bleibt der Formatierungs-Leerraum zwischen Tags (Einrückungen und Zeilenumbrüche zwischen Elementen entfallen beim ersten visuellen Speichern; Elemente, Attribute und Reihenfolge bleiben); Tabellen und Bilder mit einer `data:`-Adresse bleiben immer Chips. Der visuelle Modus läuft hier immer auf TipTap, auch wenn die Einstellung *Rich-Text-Editor* (`Editors.RichTextEditor`) Quill wählt, das keine verschachtelten Container kennt. Markdown-Seiten werden als Quelltext im Code-Editor bearbeitet. Mit Web-Komponenten in der App fügt *Web-Komponente einfügen* eine an der Cursorposition ein, siehe [unten](#web-komponenten-auf-seiten).
- **Zugriff**, mit der Rollenliste und der Gruppenauswahl für *Ausgewählte Rollen* und *Ausgewählte Gruppen* (je höchstens 100; eine gewählte Rolle, die der Administrator nicht lesen kann, ohne `Roles.View` oder gelöscht, zeigt sich als *Unbekannte Rolle* und lässt sich trotzdem entfernen). Jedes Speichern sendet ihn mit (`SaveCmsPageRequest.Access`); eine Anfrage ohne ihn antwortet mit `400` (*Wählen Sie, wer die Seite öffnen darf.*), so macht eine Änderung, die ihn weglässt, eine eingeschränkte Seite nie offener.
- **Nur von**: *Erlaubte IP-Bereiche* und *Erlaubte Domains*, einer pro Zeile; leere Felder beschränken nichts, siehe [unten](#erlaubte-ip-bereiche-und-domains).
- **Platzierung**: ein Symbol für die Seitenliste aus der Symbolauswahl (gespeichert als sein SVG, bis 4.000 Zeichen) oder getippt: der Name eines Material-Symbols (`HelpOutline` für das umrandete, `Filled.Help` für einen anderen Stil), Klassen eines Schriftsymbols (`fas fa-circle-question`) oder einfache SVG-Formen, wie in der Navigation. Anderes Markup wird mit `400` abgelehnt; ein einzelnes Wort, das kein Material-Symbol benennt, zeigt statt einer Lücke das Standardsymbol, *Mit App-Leiste, Navigation und Fußzeile anzeigen*, *Volle Breite* (siehe [unten](#ohne-layout)), *Link in der Fußzeile* und dessen *Position in der Fußzeile* (kleinere Zahlen zuerst).
- **Sprache** (sichtbar, wenn mehr als eine Sprache eingeschaltet ist oder die Seite Übersetzungen hat): *Standard* bearbeitet Titel und Inhalt der Seite selbst, die jede Sprache ohne Übersetzung zeigt; jede andere Sprache bearbeitet ihre Übersetzung, siehe [Sprachen](#sprachen).
- **Versionen**: neueste zuerst mit Autor und Zeit; ein Klick zeigt eine mit ihren Übersetzungen in der Vorschau, *Wiederherstellen* speichert ihren Titel, ihr Format, ihren Quelltext und ihre Übersetzungen als neue Version (Zugriff und Platzierung bleiben). Alle Versionen bleiben erhalten.

Jedes Speichern schreibt eine Version und das bereinigte HTML. Hat jemand anderes die Seite inzwischen gespeichert, sagt der Editor *Diese Seite wurde von jemand anderem geändert.* mit *Neueste laden*; das Speichern selbst antwortet mit `409 Conflict` (`SaveCmsPageRequest.ExpectedVersion`, `RestoreCmsPageVersionCommand.ExpectedVersion`), so überschreibt niemand ungesehen eine neuere Version; von zwei Speichervorgängen im selben Augenblick bekommt der spätere dasselbe `409`. Jede Meldung eines abgelehnten Speicherns ist ein Text der Bibliothek und erscheint in der Sprache des Benutzers. Wer mit ungespeicherten Änderungen geht, wird vorher gefragt, auch über *Seiten* oben links (zurück zur Liste), und das Wiederherstellen einer Version sagt dann, dass sie verloren gehen. Das Löschen einer Seite löscht ihre Versionen mit.

![Die Versionsliste mit Autor und Zeit und der Vorschau einer älteren Version](../assets/screenshots/cms-versions-light.webp){ .shot loading=lazy }

## Sprachen

Eine Seite hat ihren eigenen Titel und Inhalt, den *Standard*, und optional je Sprache eine Übersetzung: Titel und Inhalt in dieser Sprache, im Format der Seite, gerendert und bereinigt wie die Seite (`SaveCmsPageRequest.Translations`, `CmsPageTranslationDto`, höchstens 50). Die Auswahl *Sprache* im Editor bietet die in der App eingeschalteten Sprachen (*Administration → Sprachen*) und die, für die die Seite schon eine Übersetzung hat; ein Haken markiert die übersetzten. Eine neue Übersetzung beginnt leer mit dem Standardtitel als Hinweis; eine Übersetzung ohne Titel zeigt den Standardtitel mit ihrem eigenen Inhalt, eine ohne Inhalt ihren eigenen Titel über dem Standardinhalt. Titel und Inhalt leeren oder *Übersetzung entfernen* entfernt sie beim nächsten Speichern.

Besucher bekommen die Seite in der Sprache der Anfrage (`Accept-Language`; die App sendet die Sprache, die der Nutzer gewählt hat): die Übersetzung dieser Kultur, sonst die ihrer neutralen Kultur (`de-AT`, dann `de`), sonst den Standardinhalt. Eine Übersetzung für `de-AT` ist kein Ersatz für `de`. `CmsPageViewDto.Culture` nennt die gezeigte Übersetzung (null: der Standard), und die Seitenansicht setzt sie als `lang` der Seite. Navigation, Kopfzeile und Fußzeile listen den Titel in derselben Sprache. Ein Sprachwechsel in der App (ihr Menü oder eine [`cw-language-switch`](../web/web-components.md#bibliothekskomponenten) auf einer Seite) lädt die offene Seite in der neuen Sprache neu, sodass eine öffentliche Seite mit Sprachauswahl immer nur eine Sprache zeigt.

Übersetzungen liegen als JSON bei der Seite (`cw.CmsPages.Translations`) und bei jeder Version (`cw.CmsPageVersions.Translations`, ohne HTML); ein Update ohne `Translations` (`null`, ein älterer Client oder ein Werkzeug) behält sie, eine leere Liste entfernt sie. Ein Wechsel des Formats rendert die behaltenen Übersetzungen neu.

## Zugriffsregeln

| `CmsAccess` | Text | Wer die Seite öffnen darf |
|---|---|---|
| `Anonymous` | Alle, auch abgemeldet | jeder Besucher, angemeldet oder nicht |
| `SignedIn` | Alle Angemeldeten | jeder angemeldete Benutzer des Mandanten (der Standard) |
| `Roles` | Ausgewählte Rollen | Inhaber einer der `RoleIds` |
| `Groups` | Ausgewählte Gruppen | Benutzer, deren aktive Gruppen (`IGroupScope.ActiveAsync`: die Gruppen, in denen sie Mitglied sind, und die darunter, eingeschränkt durch ihre Gruppenauswahl) eine der `GroupIds` enthalten, dieselbe Regel wie bei der [Freigabe von Berichten](reporting.md#freigabe-und-berechtigungen) |

`CmsAccessService.VisibleAsync` wendet die Regel auf jedes Lesen durch Besucher an: die Seite per Adresse und die Liste der sichtbaren Seiten. Eine fehlende Seite und eine, die der Aufrufer nicht öffnen darf, antworten beide mit `404`, nie mit `403`, so verrät nichts, dass es eine Seite gibt.

Abgemeldet gibt es keinen Mandanten, der Mandantenfilter würde also jede Seite verbergen. Die Lesezugriffe für Besucher ignorieren dann den Mandantenfilter und behalten nur `Anonymous`-Seiten aktiver Mandanten. Deshalb muss die Adresse einer `Anonymous`-Seite über alle Mandanten eindeutig sein: Das Speichern einer Seite, deren Adresse ein anderer Mandant schon für alle nutzt, scheitert mit *Eine Seite eines anderen Mandanten nutzt diese Adresse bereits für alle.* Seiten mit anderem Zugriff dürfen eine Adresse mit der Seite eines anderen Mandanten teilen; jeder Mandant sieht seine eigene.

Im Client kommt ein abgemeldeter Besucher, der eine Seite öffnet, die er nicht sehen darf (oder die es nicht gibt), zur Anmeldung, mit der Seite als Rücksprungadresse; angemeldet sieht er *Nicht gefunden.*. `CmsPageView` ist mit `[AllowAnonymous]` markiert, daher lässt die Shell auch mit `CoworkeeClientOptions.AllowAnonymous = false` abgemeldete Besucher öffentliche Seiten öffnen (siehe [Registrierung und Anmelderegeln](../security/registration.md)).

## Ohne Layout

Ist *Mit App-Leiste, Navigation und Fußzeile anzeigen* aus (`WithLayout = false`), ruft die Seitenansicht `LayoutState.SetBare(true)` auf: `CoworkeeLayout` zeigt nur die Seite, keine App-Leiste, Navigation, Fußzeile oder Assistent, wie mit `?embed=1`. Direkt geöffnet (`[LayoutAfterLoad]`) zeigt das Layout nur die Seite, bis sie geladen ist; eine Seite ohne Layout startet App-Leiste, Navigation und deren Ladevorgänge also nie (scheitert das Laden, kommt das Layout mit dem Fehler und *Erneut versuchen* zurück); abgemeldet fragt das Layout nichts, was eine Anmeldung braucht. Der Wechsel zu einer anderen Seite stellt das Layout wieder her. Siehe [Client und Layout](../ui/client.md#eingebettete-seiten). In der Navigation öffnet ein Eintrag einer solchen Seite standardmäßig in neuem Tab (`CmsVisiblePageDto.WithLayout`); Layout ein- oder ausschalten nimmt ihre Einträge sofort mit, siehe [Wie ein Eintrag öffnet](../ui/client.md#wie-ein-eintrag-offnet).

*Volle Breite* (`FullWidth`, standardmäßig aus) verzichtet auf die lesbare Spalte von etwa 860 Pixeln und ihren Innenabstand: Der Inhalt nutzt die ganze Breite, die das Layout ihm gibt, mit oder ohne Layout der App, für eine Karte, eine breite Tabelle oder ein Dashboard aus Web-Komponenten. Wie das Layout gehört sie zur Seite, nicht zu einer Version: Eine Wiederherstellung behält sie, ebenso ein Update ohne sie (`null`, ein älterer Client oder ein Werkzeug).

So eine eigenständige Seite kann eine Seite einer anderen Website ersetzen: Eine Tracking-Seite mit einer `cw-data-table`, von der Website des Kunden unter einer eigenen Domain geöffnet (*Erlaubte Domains*), zeigt nichts von der App außer ihrem Inhalt und ihren Komponenten.

## Erlaubte IP-Bereiche und Domains

*Nur von* im Editor beschränkt eine Seite auf Netze und Hostnamen (`SaveCmsPageRequest.AllowedIpRanges`, `AllowedDomains`, je höchstens 50):

- **Erlaubte IP-Bereiche**: Adressen oder CIDR-Bereiche (`203.0.113.0/24`, `2001:db8::/32`), die Client-Adresse wird hinter vertrauenswürdigen Proxys ermittelt;
- **Erlaubte Domains**: schlichte Hostnamen (`tracking.example.com`), kleingeschrieben, ohne Schema, Pfad oder Port.

Ein Besucher außerhalb bekommt `404` für die Seite, und die Seite fehlt in Navigation, Kopf- und Fußzeile, genau so, als gäbe es sie nicht. Sind beide Listen gesetzt, müssen beide passen; leere Listen beschränken nichts. Die Admin-Seiten und -Endpunkte ignorieren die Beschränkungen, Redakteure finden die Seite also weiter. Ein Speichern, das eine Liste weglässt (`null`, etwa ein älterer Client oder ein Werkzeug), behält sie, eine leere Liste entfernt sie. Domains platzieren eine Seite, IP-Bereiche schützen sie: siehe [IP- und Domain-Beschränkungen](../security/ip-and-domain-restrictions.md).

![Der Zugriffsbereich des Seiteneditors mit Nur von: erlaubte IP-Bereiche und erlaubte Domains, hell](../assets/screenshots/cms-page-restrictions-light.webp){ .shot loading=lazy }

## Web-Komponenten auf Seiten

HTML-Seiten behalten die Tags der registrierten [Web-Komponenten](../web/web-components.md) der App mit den Attributen, die jede deklariert (dazu `group` und `class`), und die Seitenansicht rendert sie an ihrer Stelle als die echten Komponenten, auch innerhalb anderer Elemente:

```html
<h2>Unsere Produkte</h2>
<div class="cols">
  <cw-data-table set="Products" columns="Name,Price" group="shop"></cw-data-table>
  <cw-record set="Products" fields="Name,Price,Description" group="shop"></cw-record>
</div>
```

*Web-Komponente einfügen* (sichtbar, wenn die API Komponenten liefert) öffnet einen Dialog mit der Komponentenauswahl, ihrer Beschreibung, dem Attributformular des [Entwicklerportals](../web/web-components.md#die-seite-im-entwicklerportal) und dem entstehenden HTML und fügt das schlichte Tag an der Cursorposition ein: im Quelltext als Text, im visuellen Modus als geschützten Chip. Set und Spalten der Datenkomponenten werden aus den Sets gewählt, die der Nutzer lesen darf (siehe [die Seite im Entwicklerportal](../web/web-components.md#die-seite-im-entwicklerportal)). Ein Klick auf den Chip einer Komponente im visuellen Modus öffnet denselben Dialog mit ihren Attributen; *Anwenden* schreibt ihre Attribute in diesem Tag neu und behält die übrigen (class, id, style, data-*), ihre Kinder und das End-Tag (`MailBodyEditor.EditChip`). Die Vorschau des Editors rendert die Komponenten live.

![Der Seiteneditor mit einem Chip einer Web-Komponente im visuellen Modus und der Live-Vorschau der Komponenten, dunkel](../assets/screenshots/web-components-cms-editor-dark.webp){ .shot loading=lazy }

In der App nutzen die Komponenten die Anmeldung der App (kein Popup, kein veröffentlichbarer Schlüssel) und ihre Echtzeitverbindung und lesen mit den Rechten des Besuchers; ein abgemeldeter Besucher sieht, was anonyme Komponenten zeigen, und *Anmelden* führt zur Anmeldung der App. Eine Komponente, die nach dem [Captcha](../web/web-components.md#anonyme-nutzung) fragt, bekommt denselben Dialog und denselben Proof-of-Work-Löser wie auf anderen Websites, in Texten, Sprache und hellem oder dunklem Modus der App. Der Web-Client schaltet es mit einer Referenz auf `MyApp.Widgets.Components` ein:

```csharp
builder.Services.AddCoworkeeCms(baseAddress);
builder.Services.AddCoworkeeCmsWidgets(baseAddress, WidgetCatalog.Register);
```

Die Vorlage tut das, wenn beide Optionen `cms` und `widgets` an sind. Ohne rendern Seiten wie bisher. Eine Komponente, deren Attribut sich nicht lesen lässt, rendert ohne dieses Attribut, und eine, die scheitert, entfällt; Redakteure (`Cms.Manage`) sehen eine Zeile, die sagt, welche. HTML-Seiten rendern aus ihrem Quelltext mit den jetzt registrierten Komponenten, eine später registrierte Komponente erscheint also auch auf früher gespeicherten Seiten ohne erneutes Speichern.

![Eine CMS-Seite mit Web-Komponenten, in der App gerendert, hell](../assets/screenshots/web-components-cms-page-light.webp){ .shot loading=lazy }

## Navigation, Kopfzeile und Fußzeile

`CmsNavigationTargets` ist ein `INavigationTargetProvider` der Art `page`: Der [Navigationseditor](../ui/client.md#navigationseditor) und die Kopfzeilen-Seite bieten jede Seite als Eintrag an (`page:<id>`), beschriftet mit ihrem Zugriffstext. Ein Eintrag zeigt sich nur Benutzern, die die Seite öffnen dürfen, und seine Adresse folgt dem Slug. Titel und Symbol folgen nicht: Der Eintrag zeigt das feste Seiten-Symbol und den Titel, den die Seite beim Hinzufügen des Eintrags hatte; der Administrator ändert beides am Eintrag selbst, das Umbenennen der Seite nicht.

![Das Menü Eintrag hinzufügen des Navigationseditors mit den Seiten und ihrem Zugriffstext](../assets/screenshots/cms-nav-add-entry-dark.webp){ .shot loading=lazy }

`CmsFooterContributor` ist ein `IFooterContributor`: die Seiten mit *Link in der Fußzeile*, die der Besucher öffnen darf, nach Position in der Fußzeile, dann nach Titel sortiert. Abgemeldet listet die Fußzeile die `Anonymous`-Seiten. Die Fußzeile gehört zum Layout der Bibliothek, siehe [Client und Layout](../ui/client.md#fuzeile).

## Live-Updates

Eine gespeicherte, gelöschte oder anders freigegebene Seite sendet das Signal ohne Inhalt `CmsTopics.Changed` (`tenant:cms-pages`) an jeden angemeldeten Benutzer des Mandanten; offene Seiten, Navigation, Kopfzeile und Fußzeile laden neu und lassen weg, was der Benutzer nicht mehr öffnen darf. Geänderte Rollen oder Gruppen (`tenant:permissions`, `global:permissions`) laden sie ebenfalls neu. Die Admin-Liste folgt `type:CmsPage`, das nur Inhaber von `Cms.Manage` erreicht. Abgemeldete Besucher sind nicht mit dem Realtime-Hub verbunden; sie sehen Änderungen beim nächsten Laden.

## Seiten mit CSS-Klassen der App gestalten

HTML-Seiten (und rohes HTML in Markdown-Seiten) dürfen `class` tragen: `<section class="hero">`. Es zählen nur Token aus Buchstaben, Ziffern, `-`, `_` und `:` (also auch `md:flex-row`); andere Token entfallen. Das Stylesheet der App legt die Regeln fest (`.hero { ... }`), die Seite bringt kein eigenes CSS mit (`<style>` und `style` mit Skriptadressen werden entfernt). `role` und `aria-*` (`aria-label`, `aria-hidden` ...) bleiben für Barrierefreiheit. `id`, `name`, `data-*` und Ereignis-Handler fallen weg. Web-Komponenten behalten nur ihre eigenen Attribute (und `class`).

## Rendern und Bereinigen

Der Quelltext wird gespeichert, wie er ist; bei jedem Speichern (und für die Vorschau) macht `CmsRenderer.Render(format, content, elements)` daraus das HTML, das Besucher bekommen. HTML-Seiten werden bei jedem Lesen erneut aus ihrem Quelltext gerendert, mit den jetzt registrierten Web-Komponenten (`CmsRenderer.Current`); Markdown-Seiten werden so ausgeliefert, wie sie gespeichert sind:

1. Markdown geht durch Markdig mit den erweiterten Extensions (Tabellen, Aufgabenlisten, Fußnoten und mehr); HTML in Markdown bleibt erhalten, weil beide Formate danach denselben Sanitizer durchlaufen. Ein Zeilenumbruch innerhalb eines Absatzes ist Standard-Markdown: zwei Leerzeichen oder ein Backslash am Zeilenende; der Seiteneditor behält beides. Texteditoren, die Leerzeichen am Zeilenende beim Speichern entfernen (ein Skript, das Seiten über die API sendet), verlieren die zwei Leerzeichen; der Backslash übersteht das.
2. `HtmlSanitizer` entfernt alles, was ausgeführt oder abgeschickt wird: `<script>`, `<iframe>`, `<object>`, `<embed>`, `<form>` und Formularfelder, `on*`-Attribute für Event-Handler, `style`-Werte mit `expression(` oder `url(javascript:...)`, `javascript:`- und `data:`-Adressen (außer `data:image/` in `<img src>`). Auch `id`- und `name`-Attribute fallen weg, damit eine Seite keine Eigenschaften des Dokuments überschreiben kann (DOM Clobbering). `class`, `role` und `aria-*` bleiben an jedem Element, damit das CSS der App Seiteninhalte gestalten kann (unten); `data-*` fällt weg, damit eine Seite Widgets keine Daten unterschieben kann. `mailto:`- und `tel:`-Links bleiben.
3. Registrierte Custom Elements (`CustomElementOptions`, von `Coworkee.Widgets.Server` aus dem Manifest gefüllt) bleiben in HTML-Seiten erhalten, nie in Markdown, jedes nur mit seinen eigenen Attributen. `on*`-Attribute, `srcdoc` und Werte, die mit `javascript:`, `vbscript:` oder `data:` beginnen, bleiben nie, auch nicht hinter Steuerzeichen; die URL- und Stilregeln des Sanitizers gelten weiter. Nur gültige Custom-Element-Namen lassen sich erlauben (ASCII-Kleinbuchstaben mit Bindestrich, kein SVG- oder MathML-Name wie `font-face`), `script` oder `iframe` kommen auf diesem Weg also nie durch.
4. Links auf andere Websites (eine absolute Adresse, `//host`, alles, was kein schlichter Pfad dieser Website ist) bekommen `rel="noopener noreferrer"`.

Der Client zeigt nur das HTML, das der Server schickt; er rendert nie Markdown oder den Quelltext. Mit Web-Komponenten liest er dieses HTML in Markup und Komponenten-Tags; kann er es nicht lesen (ein Tag, das er nicht kennt, ein rohes `<`, eine Verschachtelung tiefer als 256 Ebenen), zeigt sich die ganze Seite als schlichtes Markup ohne Komponenten (fail closed). Quelltext und gerendertes HTML werden nicht ins Audit-Protokoll kopiert (die Versionen sind die Historie); der Autor einer Version (`CreatedBy`) wird ersetzt, wenn der Benutzer gelöscht wird, wie jede `CreatedBy`-Spalte.

## Berechtigungen

| Berechtigung | Erlaubt |
|---|---|
| `Cms.Manage` (`CmsPermissions.Manage`) | die Admin-Seiten, jeden Admin-Endpunkt, die OData-Menge `CmsPages` und das Realtime-Topic `type:CmsPage` |

Das Lesen von Seiten braucht keine Berechtigung: Die Zugriffsregel jeder Seite entscheidet. Die Requests sind auch Werkzeuge des [KI-Assistenten](ai.md) (das Löschen einer Seite nicht).

## Endpunkte

| Endpunkt | |
|---|---|
| `GET /api/v1/cms/pages/by-slug/{slug}` | eine Seite, wie ein Besucher sie sieht in der Sprache von `Accept-Language` (`CmsPageViewDto`: Id, Slug, Titel, bereinigtes HTML, `WithLayout`, Version, die Kultur der gezeigten Übersetzung); auch abgemeldet; `404`, wenn sie fehlt, nicht sichtbar ist oder außerhalb ihrer IP-Bereiche und Domains aufgerufen wird |
| `GET /api/v1/cms/pages/visible` | die Seiten, die der Aufrufer von seiner Adresse und seinem Host aus öffnen darf (`CmsVisiblePageDto`, Titel in der Sprache von `Accept-Language`), nach Position in der Fußzeile und Titel sortiert; auch abgemeldet |
| `GET /api/v1/cms/pages` | alle Seiten des Mandanten (`CmsPageSummaryDto`), nach Adresse |
| `POST /api/v1/cms/pages`, `GET`, `PUT`, `DELETE /api/v1/cms/pages/{id}` | anlegen (Version 1), mit Quelltext lesen, als neue Version speichern (`409` bei veralteter `ExpectedVersion`), mit den Versionen löschen |
| `GET /api/v1/cms/pages/{id}/versions`, `GET /api/v1/cms/pages/{id}/versions/{number}` | die Versionen ohne Quelltext, eine Version mit Quelltext, HTML und Übersetzungen |
| `POST /api/v1/cms/pages/{id}/versions/{number}/restore?expectedVersion=` | der Inhalt der Version als neue Version |
| `POST /api/v1/cms/pages/preview` | `{ "format": "Markdown", "content": "..." }` → das bereinigte HTML, nichts wird gespeichert |
| OData `CmsPages` | die Admin-Liste (`Cms.Manage`); Quelltext, HTML, Übersetzungen, Rollen und Gruppen gehören nicht dazu |

Alle außer den beiden Lesezugriffen für Besucher brauchen `Cms.Manage`. Der Client kapselt sie in `ICmsApi`.

## Grenzen

Keine Entwürfe oder Veröffentlichungstermine, keine Adresse je Sprache (ein Slug, der Inhalt folgt der Sprache), keine Mediathek (Bilder per Adresse, zum Beispiel ein öffentlicher Link aus [Dateien](files.md)), keine Menüs in Seiten, kein Seitenbaukasten (der visuelle Modus bearbeitet den Text eines Layouts, neue Abschnitte und Karten entstehen im Quelltext), keine Kommentare. HTML wird bei jedem Lesen bereinigt, ein Aufwand, der mit Seitengröße und Verkehr wächst. Abgemeldete Besucher bekommen keine Live-Updates.
