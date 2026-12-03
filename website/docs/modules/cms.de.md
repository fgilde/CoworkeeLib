# CMS-Seiten

`Coworkee.Cms` (Server) und `Coworkee.Client.Blazor.Cms` (Client) ergänzen Seiten, die Administratoren in Markdown oder HTML schreiben: ein Impressum, eine Datenschutzseite, Hilfe, eine Startseite. Jedes Speichern ist eine Version, der Zugriff steht allen, den Angemeldeten, Rollen oder Gruppen offen, eine Seite zeigt sich mit oder ohne Layout der App, und Seiten werden zu Einträgen der Navigation, der Kopfzeile und einer Fußzeile. Der Server rendert und bereinigt; der Browser zeigt nur das Ergebnis.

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
- **Format** (`Markdown` oder `Html`) und den **Quelltext** (höchstens 200.000 Zeichen) im Code-Editor, mit einer Live-Vorschau, die der Server rendert.
- **Zugriff**, mit der Rollenliste und der Gruppenauswahl für *Ausgewählte Rollen* und *Ausgewählte Gruppen* (je höchstens 100; eine gewählte Rolle, die der Administrator nicht lesen kann, ohne `Roles.View` oder gelöscht, zeigt sich als *Unbekannte Rolle* und lässt sich trotzdem entfernen). Jedes Speichern sendet ihn mit (`SaveCmsPageRequest.Access`); eine Anfrage ohne ihn antwortet mit `400` (*Wählen Sie, wer die Seite öffnen darf.*), so macht eine Änderung, die ihn weglässt, eine eingeschränkte Seite nie offener.
- **Platzierung**: ein Symbol für die Seitenliste aus der Symbolauswahl (gespeichert als sein SVG, bis 4.000 Zeichen) oder getippt: der Name eines Material-Symbols (`HelpOutline` für das umrandete, `Filled.Help` für einen anderen Stil), Klassen eines Schriftsymbols (`fas fa-circle-question`) oder einfache SVG-Formen, wie in der Navigation. Anderes Markup wird mit `400` abgelehnt; ein einzelnes Wort, das kein Material-Symbol benennt, zeigt statt einer Lücke das Standardsymbol, *Mit App-Leiste, Navigation und Fußzeile anzeigen*, *Link in der Fußzeile* und dessen *Position in der Fußzeile* (kleinere Zahlen zuerst).
- **Versionen**: neueste zuerst mit Autor und Zeit; ein Klick zeigt eine in der Vorschau, *Wiederherstellen* speichert ihren Titel, ihr Format und ihren Quelltext als neue Version (Zugriff und Platzierung bleiben). Alle Versionen bleiben erhalten.

Jedes Speichern schreibt eine Version und das bereinigte HTML. Hat jemand anderes die Seite inzwischen gespeichert, sagt der Editor *Diese Seite wurde von jemand anderem geändert.* mit *Neueste laden*; das Speichern selbst antwortet mit `409 Conflict` (`SaveCmsPageRequest.ExpectedVersion`, `RestoreCmsPageVersionCommand.ExpectedVersion`), so überschreibt niemand ungesehen eine neuere Version; von zwei Speichervorgängen im selben Augenblick bekommt der spätere dasselbe `409`. Jede Meldung eines abgelehnten Speicherns ist ein Text der Bibliothek und erscheint in der Sprache des Benutzers. Wer mit ungespeicherten Änderungen geht, wird vorher gefragt, und das Wiederherstellen einer Version sagt dann, dass sie verloren gehen. Das Löschen einer Seite löscht ihre Versionen mit.

![Die Versionsliste mit Autor und Zeit und der Vorschau einer älteren Version](../assets/screenshots/cms-versions-light.webp){ .shot loading=lazy }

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

Ist *Mit App-Leiste, Navigation und Fußzeile anzeigen* aus (`WithLayout = false`), ruft die Seitenansicht `LayoutState.SetBare(true)` auf: `CoworkeeLayout` zeigt nur die Seite, keine App-Leiste, Navigation, Fußzeile oder Assistent, wie mit `?embed=1`. Der Wechsel zu einer anderen Seite stellt das Layout wieder her. Siehe [Client und Layout](../ui/client.md#eingebettete-seiten).

## Navigation, Kopfzeile und Fußzeile

`CmsNavigationTargets` ist ein `INavigationTargetProvider` der Art `page`: Der [Navigationseditor](../ui/client.md#navigationseditor) und die Kopfzeilen-Seite bieten jede Seite als Eintrag an (`page:<id>`), beschriftet mit ihrem Zugriffstext. Ein Eintrag zeigt sich nur Benutzern, die die Seite öffnen dürfen, und seine Adresse folgt dem Slug. Titel und Symbol folgen nicht: Der Eintrag zeigt das feste Seiten-Symbol und den Titel, den die Seite beim Hinzufügen des Eintrags hatte; der Administrator ändert beides am Eintrag selbst, das Umbenennen der Seite nicht.

![Das Menü Eintrag hinzufügen des Navigationseditors mit den Seiten und ihrem Zugriffstext](../assets/screenshots/cms-nav-add-entry-dark.webp){ .shot loading=lazy }

`CmsFooterContributor` ist ein `IFooterContributor`: die Seiten mit *Link in der Fußzeile*, die der Besucher öffnen darf, nach Position in der Fußzeile, dann nach Titel sortiert. Abgemeldet listet die Fußzeile die `Anonymous`-Seiten. Die Fußzeile gehört zum Layout der Bibliothek, siehe [Client und Layout](../ui/client.md#fuzeile).

## Live-Updates

Eine gespeicherte, gelöschte oder anders freigegebene Seite sendet das Signal ohne Inhalt `CmsTopics.Changed` (`tenant:cms-pages`) an jeden angemeldeten Benutzer des Mandanten; offene Seiten, Navigation, Kopfzeile und Fußzeile laden neu und lassen weg, was der Benutzer nicht mehr öffnen darf. Geänderte Rollen oder Gruppen (`tenant:permissions`, `global:permissions`) laden sie ebenfalls neu. Die Admin-Liste folgt `type:CmsPage`, das nur Inhaber von `Cms.Manage` erreicht. Abgemeldete Besucher sind nicht mit dem Realtime-Hub verbunden; sie sehen Änderungen beim nächsten Laden.

## Rendern und Bereinigen

Der Quelltext wird gespeichert, wie er ist; bei jedem Speichern (und für die Vorschau) macht `CmsRenderer.Render(format, content)` daraus das HTML, das Besucher bekommen:

1. Markdown geht durch Markdig mit den erweiterten Extensions (Tabellen, Aufgabenlisten, Fußnoten und mehr); HTML in Markdown bleibt erhalten, weil beide Formate danach denselben Sanitizer durchlaufen. Ein Zeilenumbruch innerhalb eines Absatzes ist Standard-Markdown: zwei Leerzeichen oder ein Backslash am Zeilenende; der Seiteneditor behält beides. Texteditoren, die Leerzeichen am Zeilenende beim Speichern entfernen (ein Skript, das Seiten über die API sendet), verlieren die zwei Leerzeichen; der Backslash übersteht das.
2. `HtmlSanitizer` entfernt alles, was ausgeführt oder abgeschickt wird: `<script>`, `<iframe>`, `<object>`, `<embed>`, `<form>` und Formularfelder, `on*`-Attribute für Event-Handler, `style`-Werte mit `expression(` oder `url(javascript:...)`, `javascript:`- und `data:`-Adressen (außer `data:image/` in `<img src>`). Auch `id`- und `name`-Attribute fallen weg, damit eine Seite keine Eigenschaften des Dokuments überschreiben kann (DOM Clobbering). `mailto:`- und `tel:`-Links bleiben.
3. Links auf andere Websites (eine absolute Adresse, `//host`, alles, was kein schlichter Pfad dieser Website ist) bekommen `rel="noopener noreferrer"`.

Der Client zeigt nur das gespeicherte `RenderedHtml` als Markup; er rendert nie Markdown oder den Quelltext. Quelltext und gerendertes HTML werden nicht ins Audit-Protokoll kopiert (die Versionen sind die Historie); der Autor einer Version (`CreatedBy`) wird ersetzt, wenn der Benutzer gelöscht wird, wie jede `CreatedBy`-Spalte.

## Berechtigungen

| Berechtigung | Erlaubt |
|---|---|
| `Cms.Manage` (`CmsPermissions.Manage`) | die Admin-Seiten, jeden Admin-Endpunkt, die OData-Menge `CmsPages` und das Realtime-Topic `type:CmsPage` |

Das Lesen von Seiten braucht keine Berechtigung: Die Zugriffsregel jeder Seite entscheidet. Die Requests sind auch Werkzeuge des [KI-Assistenten](ai.md) (das Löschen einer Seite nicht).

## Endpunkte

| Endpunkt | |
|---|---|
| `GET /api/v1/cms/pages/by-slug/{slug}` | eine Seite, wie ein Besucher sie sieht (`CmsPageViewDto`: Id, Slug, Titel, bereinigtes HTML, `WithLayout`, Version); auch abgemeldet; `404`, wenn sie fehlt oder nicht sichtbar ist |
| `GET /api/v1/cms/pages/visible` | die Seiten, die der Aufrufer öffnen darf (`CmsVisiblePageDto`), nach Position in der Fußzeile und Titel sortiert; auch abgemeldet |
| `GET /api/v1/cms/pages` | alle Seiten des Mandanten (`CmsPageSummaryDto`), nach Adresse |
| `POST /api/v1/cms/pages`, `GET`, `PUT`, `DELETE /api/v1/cms/pages/{id}` | anlegen (Version 1), mit Quelltext lesen, als neue Version speichern (`409` bei veralteter `ExpectedVersion`), mit den Versionen löschen |
| `GET /api/v1/cms/pages/{id}/versions`, `GET /api/v1/cms/pages/{id}/versions/{number}` | die Versionen ohne Quelltext, eine Version mit Quelltext und HTML |
| `POST /api/v1/cms/pages/{id}/versions/{number}/restore?expectedVersion=` | der Inhalt der Version als neue Version |
| `POST /api/v1/cms/pages/preview` | `{ "format": "Markdown", "content": "..." }` → das bereinigte HTML, nichts wird gespeichert |
| OData `CmsPages` | die Admin-Liste (`Cms.Manage`); Quelltext, HTML, Rollen und Gruppen gehören nicht dazu |

Alle außer den beiden Lesezugriffen für Besucher brauchen `Cms.Manage`. Der Client kapselt sie in `ICmsApi`.

## Grenzen

Keine Entwürfe oder Veröffentlichungstermine, keine Mediathek (Bilder per Adresse, zum Beispiel ein öffentlicher Link aus [Dateien](files.md)), keine Menüs in Seiten, kein Seitenbaukasten oder WYSIWYG-Editor, keine Kommentare. Abgemeldete Besucher bekommen keine Live-Updates.
