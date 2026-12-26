# AirWorks-Client

[![AirWorks](../assets/brands/airworks.png){ .cw-product-logo }](https://fgilde.github.io/AirWorks/)

Eine Coworkee-App kann neben der Blazor-App einen zweiten Client haben: einen Web-Desktop auf Basis von [AirWorks](https://fgilde.github.io/AirWorks/de.html), mit Fenstern, Taskleiste, mehreren Desktops, Ordnern, Suche und Pop-outs. Er meldet sich über denselben Auth-Server an (und damit über denselben Keycloak-Realm), nutzt dieselbe API und zeigt Logo und Theme der App.

Er kann fast alles, was die Blazor-App bietet:

- Einstellungen, Profil, Benachrichtigungen
- Dateien mit Vorschau, Datentabellen, Berichte
- Chat und den KI-Assistenten
- die Administration: Benutzer, Gruppen, Rollen, Anwendungen, Scopes, API-Schlüssel, Themes, Sprachen, Übersetzungen, Mail-Vorlagen, Kampagnen, Empfängerlisten, Mail-Protokoll, Mail- und KI-Einstellungen, Backups, Mandanten, Editionen, Audit-Log

Die Bibliothek liefert diese Apps als npm-Pakete. Deine App wählt aus, welche sie braucht, und ergänzt eigene.

## Eine App damit erstellen

```bash
coworkee new Shop --airworks
```

In Coworkee Studio schaltest du die Karte *AirWorks-Client* unter *Allgemein* ein (sie hat einen Link zur AirWorks-Dokumentation). Die Solution bekommt das Projekt `Shop.AirWorks` und der AppHost eine Zeile:

```csharp
app.AddWeb<Projects.Shop_Web>();
app.AddAirWorks<Projects.Shop_AirWorks>();
```

Starte den AppHost wie gewohnt und öffne *shop-airworks* aus dem Aspire-Dashboard. Zum Bauen braucht das Projekt Node.js 22.18 oder neuer: `dotnet build` führt `npm install` und `npm run build` in `ClientApp` aus (überspringen mit `-p:SkipClientBuild=true`). AirWorks selbst wird von GitHub installiert; `ClientApp/.npmrc` erlaubt diese Git-Abhängigkeit (`allow-git=root`), die npm ab Version 12 sonst ablehnt.

Die [Demo-App](https://github.com/fgilde/Coworkee/tree/master) hat einen solchen Client mit eigenen Apps. [Eine eigene AirWorks-App schreiben](#eine-eigene-airworks-app-schreiben) geht sie Schritt für Schritt durch.

## So meldet er sich an

`Shop.AirWorks` ist ein kleiner ASP.NET-Core-Host mit [Coworkee.Bff](../security/clients.md), genau wie der Web-Host der Blazor-App:

- `AddAirWorks` registriert ihn als zweiten Client am Auth-Server (`shop-airworks`, Redirect `/signin-oidc`, Scope `shop_api`) und richtet seinen BFF auf die erste API aus.
- Benutzer melden sich am Auth-Server an, mit ihrem Passwort oder einem der Anmeldeanbieter, die in seinen [Anmeldemethoden](../security/sign-in-providers.md#anmeldemethoden) eingestellt sind. Benutzer, Rollen und Berechtigungen sind die der Blazor-App.
- Die Tokens bleiben auf dem Server. Der Browser hält ein Sitzungs-Cookie namens `shop-airworks` (Browser senden Cookies an jeden Port von `localhost`, deshalb brauchen die beiden Clients verschiedene Namen) und schickt bei jeder Änderung `X-CSRF: 1` mit.
- `/api`, `/odata`, `/hubs`, `/openapi` und die API-Doku (`/api-docs`, `/swagger`, `/scalar`, `/redoc`) werden mit dem Access-Token an die API weitergeleitet. So läuft auch der Realtime-Hub über dieselbe Sitzung.

## Die Client-App

`ClientApp/src/main.ts` gehört der App:

```ts
import { adminApps, defaultApps, entityApp, useCoworkee } from '@coworkee/airworks';
import { AirWorks } from '@fgilde/airworks';
import '@fgilde/airworks/style.css';
import '@coworkee/airworks/style.css';
import logo from '../../../Shop.Web.Client/wwwroot/coworkee-icon.svg?url';

const coworkee = await useCoworkee(AirWorks, { title: 'Shop', logo });
await coworkee.register(
  ...defaultApps,
  ...adminApps,
  entityApp({ entitySet: 'Products', liveType: 'Product', icon: 'ratio-product.png', requiredPermissions: ['Catalog.Products.View'] }),
);
document.body.append(document.createElement('air-desktop'));
```

`useCoworkee` macht Folgendes:

- Es liest den Benutzer vom BFF, die Client-Einstellungen und die Texte in der Sprache des Benutzers.
- Es liest das Theme von `/api/v1/themes/current`. Die Farben des Farbmodus des Benutzers werden zu CSS-Variablen (`--cw-primary`, `--cw-surface`, `--cw-text`, ...), die Primärfarbe wird zur Systemfarbe von AirWorks. Das Logo ist das des Themes oder das, das du übergibst.
- Es registriert Anmeldung und Berechtigungen (`/api/v1/identity/permissions/me`) bei AirWorks und konfiguriert es.

Optionen von AirWorks selbst (Hintergründe, `initialShortcuts`, `initialApps`, ...) gehören in `airWorks: { ... }`.

### Apps für alle Benutzer (`defaultApps`)

| App | Id | Sichtbar, wenn |
|---|---|---|
| Eingang: Genehmigungen zum Entscheiden (genehmigen oder ablehnen mit Kommentar, Fälligkeit, öffnet den Datensatz) und Benachrichtigungen (Links öffnen die Seite der Web-App); die Anzahl beider steht auf der Kachel | `coworkee.inbox` | die App hat das Notifications-Modul; Genehmigungen mit `Workflows.View` |
| Einstellungen: Profil (Name, Telefon, Kontoseiten, Abmelden), die Einstellungen des Benutzers, des Mandanten und des Systems | `coworkee.settings` | immer; Mandant und System mit `Settings.Manage` |
| Dateien: Ordner, Hochladen (auch per Drag & Drop), Umbenennen, Löschen, Herunterladen | `coworkee.files` | `Files.View` |
| Dateivorschau mit der MudEx-Dateianzeige (PDF, Bilder, Office, Archive, Markdown, Audio, Video) | `coworkee.file-preview` | aus Dateien geöffnet |
| Datensätze: jedes OData-Entity-Set als Tabelle mit Seiten, Sortierung und Suche; gelöschte Datensätze der Sets mit Soft Delete | `coworkee.data` | die App hat OData |
| Datensatzfenster: Felder, Verlauf mit Rückgängig, Wiederherstellen des Stands vor oder nach einer Änderung (mit Vorschau), Workflow-Status, Schritte und Genehmigungen; *In der Web-App öffnen* öffnet die Seite des Datensatzes in der Web-App (den Link seines Treffers der globalen Suche) in einem Fenster, oder in einem Browser-Tab, wenn die Seite sich nicht in einem Frame anzeigen lässt; geöffnet aus Datensätzen, Suche, Eingang und Audit-Log | `coworkee.record` | geöffnet mit `{ set, id }` |
| Chat: Personen des Mandanten mit Anwesenheit und ungelesenen Nachrichten, Nachrichten kommen live an; die Zahl der ungelesenen steht auf der Kachel | `coworkee.chat` | `Chat.Use` und das Chat-Modul |
| Berichte: Liste, Favoriten, Duplizieren, Löschen, ein Bericht mit KPIs, Diagrammen und Tabellen und der Berichtsdesigner | `coworkee.reports`, `coworkee.report`, `coworkee.report-designer` | `Reports.View` und das Reporting-Modul |
| Assistent: Unterhaltungen, Antworten erscheinen beim Schreiben, Bestätigung von Tools, die Daten ändern | `coworkee.assistant` | `Ai.Chat` und das KI-Modul |
| Webseite: jede Seite der Web-App in einem Fenster, ohne App-Leiste und Menü (`?embed=1`) | `coworkee.web-page` | der BFF kennt die Web-App |
| `entityApp({ entitySet, ... })`: ein Entity-Set als eigene App; `liveType` lädt bei Änderungen neu | `coworkee.entity.{set}` | ihre `requiredPermissions` |

### Administration (`adminApps`)

Die Administrations-Apps bekommen keine eigene Desktop-Verknüpfung. Die App *Administration* listet sie auf, gruppiert wie das Administrationsmenü der Web-App, und erscheint nur, wenn der Benutzer mindestens eine davon öffnen darf. Jede App braucht die Berechtigung ihrer Seite in der Blazor-App. Apps mit *System* erscheinen nur für Benutzer des System-Mandanten, wie die Host-Seiten.

| Bereich | Apps (Berechtigung) |
|---|---|
| Identität | Benutzer (`Identity.Users.View`; bearbeiten, Rollen, Gruppen, Berechtigungen, Passwort, sperren, Reset-Mail, überall abmelden), Gruppen (`Identity.Groups.View`), Rollen mit ihren Berechtigungen (`Identity.Roles.View`), Anwendungen und Scopes (`Identity.Clients.Manage`, System), API-Schlüssel (`ApiKeys.Manage`) |
| System | Themes (`Themes.Manage`; der Theme-Editor der Web-App in einem Fenster, wenn der BFF die Web-App kennt, sonst neu aus einem eingebauten Theme, Paletten, Logo, CSS, Standard, Keycloak-Anmeldeseite), Workflow-Designer (`Workflows.Elsa.Manage`; öffnet Elsa Studio in einem Browser-Tab), Backups, Dienste, Editionen und Mandanten mit ihren Features (jeweils System), KI-Einstellungen mit Verbindungstest (System) |
| Kommunikation | Mail-Vorlagen (`Mail.Templates.Manage`; der Vorlagen-Editor der Web-App in einem Fenster, wenn der BFF die Web-App kennt, sonst Betreff und Text mit Live-Vorschau und Testmail), Mail-Kampagnen mit Empfängervorschau, Test, Planen und Abbrechen, Empfängerlisten (`Mail.Campaigns.Send`), Mail-Protokoll (`Mail.Log.View`), Mail-Einstellungen mit Verbindungstest (`Settings.Manage`) |
| Lokalisierung | Sprachen (ein-/ausschalten, Standard), Übersetzungen mit maschineller Übersetzung der fehlenden Texte (`Localization.Manage`) |
| Überwachung | Audit-Log mit den geänderten Feldern und dem Verlauf des Datensatzes (`Audit.View`), KI-Tool-Aufrufe (`Ai.Audit`), API-Dokumentation (`ApiDocs.View`) |

Um Apps wegzulassen, registrierst du nur die gewünschten. Um eine zu ersetzen, registrierst du nach `defaultApps` eine eigene App mit derselben Id. Eigene Apps sind normale AirWorks-Apps (siehe [AirWorks-Dokumentation](https://fgilde.github.io/AirWorks/de.html)). Eine Factory bekommt das `coworkee`-Objekt mit dem typisierten API-Client, `request`, dem Realtime-Hub, der Übersetzungsfunktion `t`, dem Benutzer, dem Theme und `notify`:

```ts
const ordersApp = (coworkee: Coworkee): CoworkeeApp => ({
  id: 'shop.orders', title: coworkee.t('Orders'), icon: 'fn-planning.png', requiredPermissions: ['Orders.View'],
  render: async ({ host }) => {
    const orders = await coworkee.request<Order[]>('/api/v1/orders');
    host.innerHTML = `<div class="cw-app">${orders.length} orders</div>`;
  },
});
await coworkee.register(...defaultApps, ordersApp);
```

Für eine Liste mit Anlegen, Bearbeiten, Löschen und Zeilenaktionen reicht ein Aufruf: `crudApp({ id, title, icon, permissions, load, columns, create, edit, remove, actions })`. Die Administrations-Apps sind damit gebaut. Er verwendet die Dialoge `formDialog`, `confirmDialog` und `infoDialog`, die du auch selbst aufrufen kannst.

Zusätzlich zur App-Definition von AirWorks hat eine `CoworkeeApp` diese Felder:

- `probe`: ein API-Pfad, der für den angemeldeten Benutzer auf ein `GET` antworten muss, bevor die App hinzukommt. So erscheint die App eines optionalen Moduls nicht, wenn das Modul fehlt.
- `hostOnly`: nur für Benutzer des System-Mandanten.
- `group`, `launcherGroup` und `shortcut`: für den Starter, siehe [App-Starter](#app-starter).

### Icons

Das `icon` einer App ist ein Name aus dem kleinen Icon-Satz von AirWorks (`fn-planning.png`, `ratio-product.png`, ...) oder eine Adresse. Für Chat, Benachrichtigungen, Schlüssel, Übersetzungen und Ähnliches hat dieser Satz nichts Passendes. Dafür liefert das Paket weiße Glyphen von [Material Symbols](https://fonts.google.com/icons) als `data:`-URLs, auf die Kachel zugeschnitten wie die AirWorks-Icons. Du kannst sie auch in eigenen Apps verwenden (Lizenz der Glyphen: Apache 2.0):

```ts
import { icons } from '@coworkee/airworks';

const alertsApp = (coworkee: Coworkee): CoworkeeApp => ({
  id: 'shop.alerts', title: coworkee.t('Alerts'), icon: icons.notifications, accent: '#a3283d',
  render: ({ host }) => { host.textContent = 'No alerts'; },
});
```

Verfügbar sind `inbox`, `web`, `chat`, `sparkles`, `smartToy`, `notifications`, `dataObject`, `adminPanel`, `manageAccounts`, `groups`, `roles`, `apps`, `checklist`, `key`, `language`, `translate`, `backup`, `dns`, `domain`, `history`, `drafts`, `campaign`, `contactMail`, `receiptLong`, `mail`, `build`, `table`, `description` und `dashboardCustomize`.

### Realtime

`coworkee.realtime` verbindet sich beim ersten Abonnement mit dem Realtime-Hub der App (SignalR über den BFF). Nach einem Wiederverbinden abonniert es alle Themen erneut:

```ts
const stop = coworkee.realtime.subscribe('type:Order', ({ type, payload }) => reload());
```

Der Desktop selbst folgt dem Thema des Benutzers: Neue Benachrichtigungen erscheinen als Hinweis, und eine anderswo beendete Sitzung wird abgemeldet. Außerdem folgt er den Berechtigungs-Themen, sodass Apps sofort erscheinen oder verschwinden, wenn sich Rollen oder Berechtigungen ändern. Chat und Anwesenheit, die Benachrichtigungs-App und `entityApp({ liveType })` folgen ihren Themen, solange ihr Fenster offen ist.

### Berichtsdesigner

*Neuer Bericht* in Berichte und *Bearbeiten* in einem geöffneten Bericht öffnen den Designer, für Benutzer, die den Bericht ändern dürfen (`Reports.Manage`). Er hat:

- die Widget-Palette der Web-App: KPI, Balken, horizontal, gestapelt, Linie, Fläche, Kreis, Ring, Streuung, Netz, Treemap, Heatmap, Tabelle, Datentabelle, Pivot, Text, Bild, Webseite
- ein Raster mit 12 Spalten: Am Titel verschiebst du ein Widget, an der Ecke änderst du seine Größe
- einen Seitenbereich je Widget für die Daten: Datenquelle, Gruppierung und Serien (mit Zeiteinheiten), Werte (Anzahl, Summe, Durchschnitt, Minimum, Maximum, Anzahl verschiedener), Spalten und Sortierung, Top, das Datumsfeld für den Zeitraum des Berichts und einen OData-Filter
- im selben Bereich die Darstellung: Zahlenformat, Währung, Zielwert, Vergleich, Verlauf, Legende, Werte im Diagramm, Kreuzfilter, Tabellenansicht, Markdown-Text, Adresse von Bildern und Webseiten
- die Berichtseinstellungen: Name, Beschreibung, Symbol, automatische Aktualisierung und Freigabe (nur ich, Rollen, Mandant; mit `Reports.Share`)

Rückgängig und Wiederholen gelten für jede Änderung. Ansicht und Designer wenden den Zeitraum des Berichts auf jedes Widget mit Datumsfeld an.

### Auswahlfelder

Felder, in denen du Benutzer oder Gruppen auswählst (Gruppenmitglieder, die Gruppen eines Benutzers, die Empfänger einer Mail-Kampagne), suchen auf dem Server und laden die Ergebnisse seitenweise (`type: 'lookup'` in `formDialog`, `userLookup`/`groupLookup`). Sie funktionieren deshalb mit beliebig vielen Benutzern.

### Seiten der Web-App (`embedApp`)

Seiten, die stark auf Blazor aufbauen, etwa Datentabellen mit Facetten und QueryBuilder oder Editoren, musst du nicht nachbauen. `embedApp({ id, title, path })` zeigt eine Seite der Web-App in einem Fenster, und `openWebPage(coworkee, path)` öffnet eine aus dem Code. Die Seite läuft in der eingebetteten Shell von `CoworkeeLayout` (`?embed=1`: ohne App-Leiste, Menü und Assistent).

Unter Aspire gibt `AddAirWorks` dem AirWorks-Host die Adresse der Web-App (`Coworkee:Bff:WebAppUrl`, als `appUrl` von `/bff/user`) und erlaubt ihm, die Web-App in einem Frame anzuzeigen (`Coworkee:Bff:FrameAncestors` des Web-Hosts). Ohne diese Adresse fehlen diese Apps.

Das Fenster meldet sich ohne Rückfrage mit der Sitzung an, die der Benutzer am Auth-Server hat. Die Schaltfläche in seiner Ecke öffnet die Seite in einem Browser-Tab. Jedes solche Fenster startet die WebAssembly-Laufzeit der Web-App; das dauert etwa eine Sekunde, sobald der Browser sie zwischengespeichert hat. Gründe und Alternativen stehen in `docs/airworks-concept.md` des Repositorys.

`embedOr(options, fallback)` verwendet die Seite der Web-App, wenn der BFF die Web-App kennt, und sonst die App `fallback`. So sind der Theme- und der Mail-Vorlagen-Editor von `adminApps` gebaut. Elsa Studio ist ein eigener Host, der sich von anderen Origins nicht in einem Frame anzeigen lässt. Seine App öffnet deshalb nur einen Browser-Tab.

Hat der Benutzer keine Sitzung am Auth-Server, kann das Fenster die Anmeldeseite nur zeigen, wenn der Auth-Server dem AirWorks-Origin den Frame erlaubt. `Coworkee:Auth:FrameAncestors` (etwa `["https://desk.example.com"]`) setzt diese Origins statt `'none'` in `frame-ancestors` der Kontoseiten. Solange du nichts einträgst, bleibt das aus, denn eine Seite kann das, was sie in einem Frame anzeigt, mit eigenen Inhalten überdecken (Clickjacking). Trag nur den AirWorks-Origin deines eigenen Deployments ein.

Es klappt nur, wenn AirWorks, Web-App und Auth-Server auf derselben Site liegen (eine Domain mit Subdomains, oder localhost), denn Browser schicken die Anmelde-Cookies nicht an einen Frame einer anderen Site. Anmeldeanbieter wie Google lassen sich nicht in einem Frame anzeigen; ihre Schaltflächen brauchen den Browser-Tab.

### App-Starter

Die Start-Schaltfläche öffnet entweder das Startmenü an der Seite (`menu`, Standard) oder ein bildschirmfüllendes Raster großer Icons über dem unscharfen Desktop (`overlay`). Im Raster filtert ein Suchfeld oben beim Tippen, und Enter startet den ersten Treffer. Mit den Pfeiltasten wechselst du zwischen den Apps, Esc oder ein Klick auf den Hintergrund schließt das Raster. Es funktioniert auch auf dem Smartphone. Welcher Starter gilt, legt der AirWorks-Host in seiner `appsettings.json` fest:

```json
{ "Coworkee": { "AirWorks": { "Launcher": "overlay" } } }
```

Der BFF meldet den Wert als `launcher` von `/bff/user`, und `useCoworkee` gibt ihn an AirWorks weiter. `airWorks: { launcher: 'overlay' }` im Code hat Vorrang davor. Benutzer stellen den Starter unter *Einstellungen → Allgemein* des Desktops um, und ihre Wahl hat Vorrang vor beidem.

`coworkee new --airworks --airworks-launcher overlay` schreibt die Einstellung (in Studio: die Karte *AirWorks-App-Starter*, sichtbar, wenn *AirWorks-Client* an ist). Sie braucht AirWorks 0.6.0 (Commit 9657ff3) oder neuer.

Das Raster hat eine Überschrift je Gruppe. Apps ohne Gruppe kommen zuerst.

- Die Apps der Administration stehen unter *Administration* (`group` einer `CoworkeeApp` ist ihr Bereich in der App *Administration*).
- `launcherGroup` setzt jede andere Überschrift, etwa die Navigationsgruppe der Seite in der Web-App: `entityApp({ entitySet: 'Products', launcherGroup: coworkee.t('Catalog Management') })`. Auch `embedApp` hat dieses Feld.
- `shortcut: false` hält eine Seite vom ersten Desktop fern.

Tab und Umschalt+Tab bleiben im Starter, Esc gibt den Fokus an die Start-Schaltfläche zurück. Rechtsklick oder langes Tippen auf ein Icon öffnet ein Menü mit *Öffnen* und *Zum Desktop hinzufügen*. Ziehst du ein Icon, blendet sich der Starter aus, damit du es auf dem Desktop ablegen kannst.

### Badges

Mit AirWorks 0.5 (`AirWorks.setBadge`) zeigt der Eingang die Zahl der offenen Genehmigungen und ungelesenen Benachrichtigungen, der Chat die seiner ungelesenen Nachrichten. Die Zahlen stehen auf der Kachel, im Startmenü und auf der Schaltfläche in der Taskleiste. `coworkee.refreshBadges()` liest sie neu.

### Dateivorschau

Die Dateivorschau nutzt die [Web-Komponenten von MudBlazor.Extensions](https://www.mudex.org) in einem eigenen Frame (`mudExFrame`). Die Seitenstyles von MudBlazor bleiben im Frame und verändern weder den Desktop noch deine Apps. Beim Schließen des Fensters wird auch die .NET-Laufzeit der Vorschau freigegeben.

Die Frame-Seite (`@coworkee/airworks/mudex-frame.html`) liegt neben dem Bundle auf dem Origin der App, die Komponente liest die Datei also mit dem Sitzungs-Cookie. Das Template hostet beides: `mudex-webcomponents` ist eine Dev-Abhängigkeit von `ClientApp`, der Vite-Build kopiert es und die Frame-Seite (als `coworkee-frame.html`) nach `wwwroot/mudex`, und der Host liefert die `.dat`-Dateien der .NET-Laufzeit aus. In anderen Setups übergibst du `mudExFrameUrl` an `useCoworkee`.

AirWorks speichert den Desktop (Verknüpfungen, offene Fenster, Hintergrund) je Browser im Local Storage.

## Eine eigene AirWorks-App schreiben

Die [Demo-App](https://github.com/fgilde/Coworkee/tree/master) hat neben ihrer Blazor-App einen AirWorks-Client, [`src/MyApp.AirWorks`](https://github.com/fgilde/Coworkee/tree/master/src/MyApp.AirWorks), genau so eingerichtet, wie `--airworks` ihn erzeugt. Zusätzlich zu den Apps der Bibliothek hat er drei von Hand geschriebene in [`ClientApp/src/apps`](https://github.com/fgilde/Coworkee/tree/master/src/MyApp.AirWorks/ClientApp/src/apps), gebaut auf den Katalog- und Verkaufsdaten der Demo:

| Datei | App | Zeigt |
|---|---|---|
| [`catalog.ts`](https://github.com/fgilde/Coworkee/blob/master/src/MyApp.AirWorks/ClientApp/src/apps/catalog.ts) | *Katalog*: Produkte als Karten mit Bild, Marke und Preis | OData mit `odataPage`, Berechtigung, Desktop-Suche, eine andere App öffnen, Realtime-Aktualisierung |
| [`product.ts`](https://github.com/fgilde/Coworkee/blob/master/src/MyApp.AirWorks/ClientApp/src/apps/product.ts) | Produktfenster: Bild, Details, *Bild ändern* | den eigenen REST-Endpunkt der App, typisiert mit ihrem SDK, Intents, `coworkee.can`, eine MudEx-Web-Komponente, einen Schreibzugriff |
| [`sales-dashboard.ts`](https://github.com/fgilde/Coworkee/blob/master/src/MyApp.AirWorks/ClientApp/src/apps/sales-dashboard.ts) | *Verkaufsübersicht*: 100.000 Aufträge pro Status und Region | Zählen auf dem Server (Facetten), Realtime-Aktualisierung mit einer Pause |

![Der Katalog und ein Produktfenster mit der MudEx-Bildvorschau](../assets/screenshots/airworks-catalog-product-dark.webp){ .shot }

### 1. Die App schreiben

Eine App ist eine Funktion, die das `coworkee`-Objekt bekommt und eine AirWorks-App-Definition zurückgibt. Die Demo legt jede App in eine eigene Datei:

```ts
import { esc, type Coworkee, type CoworkeeApp } from '@coworkee/airworks';
import type { AppContext } from '@fgilde/airworks';

export const catalogApp = (coworkee: Coworkee): CoworkeeApp => ({
  id: 'myapp.catalog',
  title: coworkee.t('Catalog'),
  icon: 'ratio-product.png',
  accent: '#6a3fb5',
  width: 960,
  height: 640,
  requiredPermissions: ['Catalog.Products.View'],
  render: ({ host, intent, onIntent, onClose }: AppContext) => {
    host.classList.add('cw-host');
    host.innerHTML = `<div class="cw-app myapp-catalog">...</div>`;
    // ...
  },
});
```

`render` bekommt das Element des Fensters (`host`) und den Kontext des Fensters: `onClose` zum Aufräumen, `setTitle` sowie `intent`/`onIntent`/`setState` für Daten, die dem Fenster übergeben werden.

Icons sind Dateinamen aus dem Icon-Satz von AirWorks, den das Template unter `/icons/` ausliefert (`ratio-product.png`, `ratio-graph.png`, `fn-dashboard.png`, ...). Mit den Klassen `cw-host`, `cw-app`, `cw-toolbar`, `cw-muted` und `cw-error` sieht deine App aus wie die Apps der Bibliothek. Eigene Styles gehören in `ClientApp/src/styles.css` und nutzen die CSS-Variablen des Themes (`--cw-primary`, `--cw-surface`, `--cw-text`, ...).

### 2. Registrieren

In `ClientApp/src/main.ts` übergibst du deine Apps nach denen der Bibliothek an `register`:

```ts
await coworkee.register(
  ...defaultApps,
  ...adminApps,
  catalogApp,
  productApp,
  salesDashboardApp,
  embedApp({ id: 'myapp.orders', title: 'Orders', path: '/sales/orders', icon: 'fn-planning.png', accent: '#2e7d32', requiredPermissions: ['SalesOrders.View'] }),
);
```

Jede sichtbare App bekommt eine Desktop-Verknüpfung. `hidden: true` hält eine App aus dem Startmenü heraus, wie beim Produktfenster, das sich nur mit einem Produkt öffnet.

### 3. Daten lesen

OData-Entity-Sets liest du mit `odataPage` aus `@coworkee/client`. Die Zeilen haben die Eigenschaftsnamen der Entity:

```ts
import { odataPage, searchFilter } from '@coworkee/client';

type ProductRow = { Id: string; Name: string; Rate: number; ImageDataUrl?: string | null; Brand?: { Name: string } | null };

const loadProducts = (text: string, top: number) => odataPage<ProductRow>('Products', {
  select: ['Id', 'Name', 'Rate', 'ImageDataUrl'],
  expand: 'Brand($select=Name)',
  filter: searchFilter(['Name', 'Brand/Name'], text),
  orderBy: 'Name',
  top,
});
```

Für eigene Endpunkte der App nimmst du `coworkee.request`, das Sitzungs-Cookie und CSRF-Header über den BFF sendet. Die Demo typisiert die Antworten mit den DTOs ihres generierten TypeScript-SDKs (`sdk/typescript`), nur als Typen importiert:

```ts
import type { components } from '../../../../../sdk/typescript/src/schema';

type Product = components['schemas']['ProductDto'];

const product = await coworkee.request<Product>(`/api/v1/products/${encodeURIComponent(id)}`);
```

Die Endpunkte der Bibliothek sind schon typisiert: `coworkee.api.GET('/api/v1/...')`.

### 4. Berechtigungen

`requiredPermissions` blendet eine App für Benutzer aus, denen eine dieser Berechtigungen fehlt: keine Verknüpfung, kein Eintrag im Startmenü, keine Suchtreffer. Ändert sich eine Berechtigung, blendet der Desktop die App sofort ein oder aus. Für Teile einer App prüfst du `coworkee.can`. Die API prüft die Berechtigung bei jedem Aufruf noch einmal:

```ts
${coworkee.can('Catalog.Products.Edit')
  ? `<label class="myapp-upload"><span>${esc(t('Change image'))}</span><input type="file" accept="image/*" hidden/></label>` : ''}
```

Meldest du dich mit dem Demo-Benutzer ohne Rollen an, zeigt der Desktop weder *Katalog* noch *Verkaufsübersicht*.

### 5. Eine andere App mit Daten öffnen

Eine App öffnet eine andere mit einem Intent. Die geöffnete App liest ihn in `render`, oder in `onIntent`, wenn ihr Fenster schon offen ist. Mit `setState` speichert sie ihn, damit das Fenster nach einem Neuladen mit denselben Daten wiederkommt:

```ts
// catalog.ts
const open = (id?: string) => id && coworkee.airWorks.openApp(productAppId, { id });

// product.ts
onIntent(show);
void show(intent);
// in show: setTitle(product.name); setState({ id: product.id }, product.name);
```

### 6. Desktop-Suche

`search` ergänzt die Suche des Desktops um Treffer; ein gewählter Treffer öffnet die App mit seinem Intent:

```ts
search: async (query) => (await loadProducts(query, 8)).items.map((product) => ({
  title: product.Name, description: product.Brand?.Name ?? '', icon: 'ratio-product.png', intent: { id: product.Id },
})),
```

Die Desktop-Suche enthält auch die [globale Suche](global-search.md) des Servers. `useCoworkee` registriert `globalSearchProvider`, der `GET /api/v1/search` aufruft. Berichte, Chats und Dateien öffnet er in ihren Apps, Datensätze von OData-Sets in der Daten-App. Sollen die Datensätze eines Sets deine eigene App öffnen, registrierst du den Provider mit einem eigenen Ziel neu (dieselbe Id ersetzt ihn):

```ts
airWorks.registerSearchProvider(globalSearchProvider(coworkee, (hit) =>
  hit.provider === 'products' ? { appId: 'myapp.product', intent: { id: hit.id! } } : defaultSearchTarget(hit)));
```

### 7. Eine MudEx-Web-Komponente

`mudExFrame` setzt eine [Web-Komponente von MudBlazor.Extensions](https://www.mudex.org) in einen eigenen Frame (siehe [Dateivorschau](#dateivorschau)). Das Produktfenster zeigt das Produktbild mit der Dateianzeige, die auch Data-URLs akzeptiert:

```ts
image.append(mudExFrame('mudex-file-display',
  { url: item.imageDataUrl, 'content-type': contentType, 'file-name': item.name, 'show-file-name': 'false' },
  { frameUrl: coworkee.mudExFrameUrl, dark: coworkee.mode === 'dark', title: item.name }));
```

### 8. Realtime

Entities mit `[Realtime]` melden ihre Änderungen auf dem Thema `type:{Entity}` an alle, die sie lesen dürfen. Folge dem Thema, solange das Fenster offen ist. `subscribe` gibt die Funktion zurück, mit der du das Abonnement beendest:

```ts
onClose(coworkee.realtime.subscribe(realtimeTopics.type('Product'), () => void show()));
```

Speicherst du im Produktfenster ein neues Bild, erscheint es sofort auf der Karte im Katalog, auch in anderen Browsern.

### 9. Auf dem Server zählen

Die Verkaufsübersicht liest keine Zeilen. OData beantwortet `$top=0&$count=true` mit der Gesamtzahl. Mit dem `Prefer`-Header kommen auch die Facetten, die die Entity mit `[ProvideFacet]` deklariert, auf dem Server über alle 100.000 Aufträge gezählt:

```ts
const page = await coworkee.request<FacetPage>('/odata/SalesOrders?$top=0&$count=true',
  { headers: { Prefer: 'odata.include-annotations="cn.facets"' } });
// page['@odata.count'], page['@cn.facets']: [{ field: 'Status', options: [{ label, count, meta: { color } }] }, ...]
```

![Die Verkaufsübersicht der Demo-App](../assets/screenshots/airworks-sales-dashboard-dark.webp){ .shot }

### 10. Texte

`coworkee.t` sucht den englischen Text in den Texten, die die API für die Sprache des Benutzers liefert. Das sind die Texte der Bibliothek, die eigenen der App (`Localization/*.json`, eingebettet in ein Projekt der App, in der Demo `src/MyApp.Contracts/Localization/de.json`) und Übersetzungen, die unter *Übersetzungen* angelegt wurden. Platzhalter funktionieren wie in .NET:

```json
"Catalog": "Katalog",
"Sales dashboard": "Verkaufsübersicht",
"The image must be smaller than {0}.": "Das Bild muss kleiner als {0} sein."
```

```ts
coworkee.notify(t('The image must be smaller than {0}.', '1.5 MB'), 'error');
```

### 11. Bauen und starten

`dotnet build` baut den Client mit npm (`tsc --noEmit` prüft vorher die Typen). Starte den AppHost und öffne *myapp-airworks* aus dem Aspire-Dashboard. Solange der Host läuft, reicht nach einer Änderung `npm run build` in `ClientApp`, weil der Host `wwwroot` so ausliefert, wie es ist.

Die Demo bezieht `@coworkee/client` und `@coworkee/airworks` von npm, in der Version des Releases, gegen das sie gebaut ist (`0.0.1023`), nicht aus den Tarballs des Templates.

## Die Pakete

| Paket | Inhalt |
|---|---|
| `@coworkee/client` | Aus der OpenAPI-Beschreibung erzeugte Typen der Bibliotheks-API, `createCoworkeeClient()` (openapi-fetch mit Sitzungs-Cookie und CSRF-Header oder mit Bearer-Token), `apiRequest`, `ApiError` mit den Problem Details, `createRealtime()` (SignalR), `postNdjson` für gestreamte Antworten, BFF-Helfer, Theme, Texte und OData-Helfer. Funktioniert ohne Framework, siehe [SDKs](sdk.md). |
| `@coworkee/airworks` | `useCoworkee`, die Apps oben, `crudApp`, Dialoge und Auswahlfelder, `renderEntityTable`, `renderWidget`, `mudExFrame`, die Styles. Braucht `@fgilde/airworks`. |

Die Quellen liegen in `typescript/` der Bibliothek. Das Template liefert beide Pakete als Tarballs mit, und eine erzeugte App verwendet sie aus `ClientApp/vendor` (`file:vendor/*.tgz`). `npm install` braucht dafür also keine npm-Registry, und eine App funktioniert direkt nach einem Release und offline aus dem Template. AirWorks selbst kommt von GitHub mit einem festen Commit.

Jedes Release veröffentlicht sie auch auf npm in der Version des Releases. npm kennt keinen vierten Versionsteil, deshalb bleibt `a.b.c`, und `a.b.c.d` wird zu `a.b.(c*1000+d)` (Release `0.0.1.21` ist auf npm `0.0.1021`).

Um sie von npm zu beziehen, erstellst du die App mit `coworkee new --airworks --airworks-packages npm` (Studio: *AirWorks-Pakete*, `dotnet new coworkee --airworksPackages npm`). `ClientApp/package.json` verweist dann genau auf die Version des Templates. Um eine bestehende App umzustellen, trägst du diese Version in `ClientApp/package.json` ein und löschst `ClientApp/vendor`.

`coworkee new --template-source <nupkg>` mit einem lokalen Build (`pwsh build/pack-local.ps1`) trägt den Ordner des Templates als Paketquelle `coworkee-local` in die `nuget.config` der App ein. Beim Restore verwendet die App dann die Coworkee-Pakete desselben Builds.
