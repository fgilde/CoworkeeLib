# AirWorks client

[![AirWorks](../assets/brands/airworks.png){ .cw-product-logo }](https://fgilde.github.io/AirWorks/)

A Coworkee app can have a second client next to the Blazor app: a web desktop built on [AirWorks](https://fgilde.github.io/AirWorks/), with windows, a taskbar, several desktops, folders, search and pop-outs. It signs in through the same auth server (and therefore the same Keycloak realm), uses the same API and shows the logo and theme of the app.

It has nearly everything the Blazor app offers:

- settings, profile, notifications
- files with preview, data tables, reports
- chat and the AI assistant
- the administration: users, groups, roles, applications, scopes, API keys, themes, languages, translations, mail templates, campaigns, recipient lists, mail log, mail and AI settings, backups, tenants, editions, audit log

The library ships these apps as npm packages. Your app picks the ones it needs and adds its own.

## Create an app with it

```bash
coworkee new Shop --airworks
```

In Coworkee Studio, turn on the card *AirWorks client* under *General* (it has a link to the AirWorks documentation). The solution gets the project `Shop.AirWorks`, and the app host one line:

```csharp
app.AddWeb<Projects.Shop_Web>();
app.AddAirWorks<Projects.Shop_AirWorks>();
```

Start the app host as usual and open *shop-airworks* from the Aspire dashboard. Building the project needs Node.js 22.18 or newer: `dotnet build` runs `npm install` and `npm run build` in `ClientApp` (skip it with `-p:SkipClientBuild=true`). AirWorks itself is installed from GitHub; `ClientApp/.npmrc` allows that git dependency (`allow-git=root`), which npm 12 and later refuse otherwise.

The [demo app](https://github.com/fgilde/Coworkee/tree/master) has such a client with apps of its own. [Write your own AirWorks app](#write-your-own-airworks-app) walks you through them.

## How it signs in

`Shop.AirWorks` is a small ASP.NET Core host with [Coworkee.Bff](../security/clients.md), exactly like the web host of the Blazor app:

- `AddAirWorks` registers it as a second client of the auth server (`shop-airworks`, redirect `/signin-oidc`, scope `shop_api`) and points its BFF at the first API.
- Users sign in at the auth server, with their password or one of the sign-in providers set in its [sign-in methods](../security/sign-in-providers.md#sign-in-methods). The users, roles and permissions are those of the Blazor app.
- The tokens stay on the server. The browser holds a session cookie named `shop-airworks` (browsers send cookies to every port of `localhost`, so the two clients need different names) and sends `X-CSRF: 1` with every change.
- `/api`, `/odata`, `/hubs`, `/openapi` and the API docs (`/api-docs`, `/swagger`, `/scalar`, `/redoc`) are forwarded to the API with the access token, so the realtime hub works through the same session.

## The client app

`ClientApp/src/main.ts` belongs to the app:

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

`useCoworkee` does the following:

- It reads the user from the BFF, the client settings and the texts of the user's language.
- It reads the theme from `/api/v1/themes/current`. The colors of the user's color mode become CSS variables (`--cw-primary`, `--cw-surface`, `--cw-text`, ...), and the primary color becomes AirWorks' system color. The logo is the theme's, or the one you pass.
- It registers the sign-in and the permissions (`/api/v1/identity/permissions/me`) with AirWorks and configures it.

Options of AirWorks itself (wallpapers, `initialShortcuts`, `initialApps`, ...) go into `airWorks: { ... }`.

### Apps for every user (`defaultApps`)

| App | Id | Shown when |
|---|---|---|
| Inbox: approvals to decide (approve or reject with a comment, due date, opens the record) and notifications (links open the page of the web app); the count of both shows on the tile | `coworkee.inbox` | the app has the Notifications module; approvals with `Workflows.View` |
| Settings: profile (name, phone, account pages, sign out), the user's, the tenant's and the system's settings | `coworkee.settings` | always; tenant and system with `Settings.Manage` |
| Files: folders, upload (also by dropping files), rename, delete, download | `coworkee.files` | `Files.View` |
| File preview with the MudEx file display (pdf, images, office, archives, markdown, audio, video) | `coworkee.file-preview` | opened from Files |
| Records: every OData entity set as a paged, sortable and searchable table; deleted records of sets with soft delete | `coworkee.data` | the app has OData |
| Record window: fields, history with undo, restore of a state before or after a change (with a preview), workflow state, steps and approvals; *Open in the web app* opens the record's page of the web app (the link of its global search hit) in a window, or in a browser tab when the page cannot be framed; opened from records, search, inbox and audit log | `coworkee.record` | opened with `{ set, id }` |
| Chat: people of the tenant with presence and unread counts, messages arrive live; the unread count shows on the tile | `coworkee.chat` | `Chat.Use` and the Chat module |
| Reports: list, favourites, duplicate, delete, a report with its KPIs, charts and tables, and the report designer | `coworkee.reports`, `coworkee.report`, `coworkee.report-designer` | `Reports.View` and the Reporting module |
| Assistant: conversations, answers streamed as they arrive, confirmation of tools that change data | `coworkee.assistant` | `Ai.Chat` and the AI module |
| Web page: any page of the web app in a window, without app bar and menu (`?embed=1`) | `coworkee.web-page` | the BFF knows the web app |
| `entityApp({ entitySet, ... })`: one entity set as an app of its own; `liveType` reloads it on changes | `coworkee.entity.{set}` | its `requiredPermissions` |

### Administration (`adminApps`)

The administration apps get no desktop shortcut of their own. The app *Administration* lists them, grouped like the administration menu of the web app, and only appears if the user may open at least one of them. Each app needs the permission of its page in the Blazor app. Apps marked *system* only appear for users of the system tenant, like the host-only pages.

| Section | Apps (permission) |
|---|---|
| Identity | Users (`Identity.Users.View`; edit, roles, groups, permissions, password, lock, reset mail, sign out everywhere), Groups (`Identity.Groups.View`), Roles with their permissions (`Identity.Roles.View`), Applications and Scopes (`Identity.Clients.Manage`, system), API keys (`ApiKeys.Manage`) |
| System | Themes (`Themes.Manage`; the theme editor of the web app in a window when the BFF knows the web app, otherwise new from a built-in theme, palettes, logo, CSS, default, Keycloak sign-in page), Workflow designer (`Workflows.Elsa.Manage`; opens Elsa Studio in a browser tab), Backups, Services, Editions and Tenants with their features (each system), AI settings with a connection test (system) |
| Communication | Mail templates (`Mail.Templates.Manage`; the template editor of the web app in a window when the BFF knows the web app, otherwise subject and body with live preview and test mail), Mail campaigns with recipient preview, test, schedule and cancel, Recipient lists (`Mail.Campaigns.Send`), Mail log (`Mail.Log.View`), Mail settings with a connection test (`Settings.Manage`) |
| Localization | Languages (switch on/off, default), Translations with machine translation of the missing texts (`Localization.Manage`) |
| Monitoring | Audit log with the changed fields and the record's history (`Audit.View`), AI tool calls (`Ai.Audit`), API documentation (`ApiDocs.View`) |

To leave apps out, register only those you want. To replace one, register your own app with the same id after `defaultApps`. Your own apps are plain AirWorks apps (see the [AirWorks documentation](https://fgilde.github.io/AirWorks/)). A factory gets the `coworkee` object with the typed API client, `request`, the realtime hub, the translation function `t`, the user, the theme and `notify`:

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

For a list with create, edit, delete and row actions, one call is enough: `crudApp({ id, title, icon, permissions, load, columns, create, edit, remove, actions })`. The administration apps are built with it. It uses the dialogs `formDialog`, `confirmDialog` and `infoDialog`, which you can call yourself too.

In addition to the AirWorks app definition, a `CoworkeeApp` has these fields:

- `probe`: an API path that must answer a `GET` for the signed-in user before the app is added. This way the app of an optional module does not appear when the module is missing.
- `hostOnly`: only for users of the system tenant.
- `group`, `launcherGroup` and `shortcut`: for the launcher, see [App launcher](#app-launcher).

### Icons

The `icon` of an app is a name from the small AirWorks icon set (`fn-planning.png`, `ratio-product.png`, ...) or an address. That set has nothing for chat, notifications, keys, translations and so on. For these the package ships white [Material Symbols](https://fonts.google.com/icons) glyphs as `data:` URLs, sized for the tile like the AirWorks icons. You can use them in your own apps too (license of the glyphs: Apache 2.0):

```ts
import { icons } from '@coworkee/airworks';

const alertsApp = (coworkee: Coworkee): CoworkeeApp => ({
  id: 'shop.alerts', title: coworkee.t('Alerts'), icon: icons.notifications, accent: '#a3283d',
  render: ({ host }) => { host.textContent = 'No alerts'; },
});
```

Available are `inbox`, `web`, `chat`, `sparkles`, `smartToy`, `notifications`, `dataObject`, `adminPanel`, `manageAccounts`, `groups`, `roles`, `apps`, `checklist`, `key`, `language`, `translate`, `backup`, `dns`, `domain`, `history`, `drafts`, `campaign`, `contactMail`, `receiptLong`, `mail`, `build`, `table`, `description` and `dashboardCustomize`.

### Realtime

`coworkee.realtime` connects to the realtime hub of the app when you first subscribe (SignalR through the BFF). After a reconnect it subscribes to all topics again:

```ts
const stop = coworkee.realtime.subscribe('type:Order', ({ type, payload }) => reload());
```

The desktop itself follows the user's topic, so new notifications pop up and a session ended elsewhere is signed out. It also follows the permission topics, so apps appear and disappear at once when roles or grants change. Chat and presence, the notifications app and `entityApp({ liveType })` follow their topics while their window is open.

### Report designer

*New report* in Reports and *Edit* in an open report open the designer, for users who may change the report (`Reports.Manage`). It has:

- the widget palette of the web app: KPI, bar, horizontal, stacked, line, area, pie, donut, scatter, radar, treemap, heatmap, table, data table, pivot, text, image, web page
- a 12-column grid: drag a widget's title to move it, its corner to resize it
- a side panel per widget for the data: data source, grouping and series (with date buckets), values (count, sum, average, min, max, distinct count), columns and sorting, top, the date field of the report's date range, and an OData filter
- settings for the display in the same panel: number format, currency, target, comparison, curve over time, legend, values on the chart, cross filter, table view, markdown text, address of images and web pages
- the report settings: name, description, icon, automatic refresh and sharing (only me, roles, tenant; with `Reports.Share`)

Undo and redo cover every change. The viewer and the designer apply the report's date range to every widget with a date field.

### Pickers

Fields that pick users or groups (group members, a user's groups, the users of a mail campaign) search on the server and page through the results (`type: 'lookup'` in `formDialog`, `userLookup`/`groupLookup`), so they work with any number of users.

### Pages of the web app (`embedApp`)

You don't have to rebuild screens that depend heavily on Blazor, such as data tables with facets and query builder, or editors. `embedApp({ id, title, path })` shows a page of the web app in a window, and `openWebPage(coworkee, path)` opens one from code. The page runs in the embedded shell of `CoworkeeLayout` (`?embed=1`: no app bar, menu or assistant).

Under Aspire, `AddAirWorks` gives the AirWorks host the address of the web app (`Coworkee:Bff:WebAppUrl`, reported as `appUrl` of `/bff/user`) and allows it to frame the web app (`Coworkee:Bff:FrameAncestors` of the web host). Without that address these apps are left out.

The window signs in silently with the session the user has at the auth server. The button in its corner opens the page in a browser tab. Each such window starts the WebAssembly runtime of the web app, which takes about a second once the browser has cached it. The reasons and the alternatives are in `docs/airworks-concept.md` of the repository.

`embedOr(options, fallback)` uses the page of the web app if the BFF knows the web app, and otherwise the app `fallback`. The theme and mail template editors of `adminApps` are built that way. Elsa Studio is a separate host that does not let other origins frame it, so its app only opens a browser tab.

If the user has no session at the auth server, the window can only show the sign-in page if the auth server lets the AirWorks origin frame it. `Coworkee:Auth:FrameAncestors` (for example `["https://desk.example.com"]`) puts these origins into the `frame-ancestors` of the account pages instead of `'none'`. This is off unless you set it, because a framing page can put something on top of the page it frames (clickjacking). List only the AirWorks origin of your own deployment.

It only works if AirWorks, the web app and the auth server are on the same site (one domain with subdomains, or localhost), because browsers do not send the sign-in cookies to a frame of another site. Sign-in providers such as Google refuse to be framed; their buttons need the browser tab.

### App launcher

The start button opens either the start menu at the side (`menu`, the default) or a full-screen grid of large icons over the blurred desktop (`overlay`). In the grid, a search box at the top filters as you type, and Enter starts the first match. The arrow keys move between the apps; Esc or a click on the backdrop closes the grid. It works on phones too. The AirWorks host sets the launcher in its `appsettings.json`:

```json
{ "Coworkee": { "AirWorks": { "Launcher": "overlay" } } }
```

The BFF reports it as `launcher` of `/bff/user`, and `useCoworkee` passes it to AirWorks. `airWorks: { launcher: 'overlay' }` in code overrides it. Users can switch it under *Settings → General* of the desktop, and their choice overrides both.

`coworkee new --airworks --airworks-launcher overlay` writes the setting (in Studio: the card *AirWorks app launcher*, shown when *AirWorks client* is on). It needs AirWorks 0.6.0 (commit 9657ff3) or later.

The grid has a heading per group. Apps without a group come first.

- The apps of the administration are listed under *Administration* (`group` of a `CoworkeeApp` is their section in the *Administration* app).
- `launcherGroup` sets any other heading, e.g. the nav group of the page in the web app: `entityApp({ entitySet: 'Products', launcherGroup: coworkee.t('Catalog Management') })`. `embedApp` has it too.
- `shortcut: false` keeps a page off the first desktop.

Tab and Shift+Tab stay inside the launcher, and Esc returns the focus to the start button. A right click or a long press on an icon opens a menu with *Open* and *Add to desktop*. When you drag an icon, the launcher fades so that you can drop the icon on the desktop.

### Badges

With AirWorks 0.5 (`AirWorks.setBadge`), the inbox shows the number of open approvals and unread notifications, and the chat its unread messages. The numbers are on the tile, in the start menu and on the taskbar button. `coworkee.refreshBadges()` reads them again.

### File preview

The file preview uses the [MudBlazor.Extensions web components](https://www.mudex.org) in a frame of its own (`mudExFrame`). MudBlazor's page styles stay inside the frame and do not affect the desktop or your apps. Closing the window also releases the .NET runtime of the preview.

The frame page (`@coworkee/airworks/mudex-frame.html`) is served from the app's origin next to the bundle, so the component reads the file with the session cookie. The template hosts both: `mudex-webcomponents` is a dev dependency of `ClientApp`, the vite build copies it and the frame page (as `coworkee-frame.html`) to `wwwroot/mudex`, and the host serves the `.dat` files of the .NET runtime. In other setups, pass `mudExFrameUrl` to `useCoworkee`.

AirWorks stores the desktop (shortcuts, open windows, wallpaper) per browser in local storage.

## Write your own AirWorks app

The [demo app](https://github.com/fgilde/Coworkee/tree/master) has an AirWorks client next to its Blazor app, [`src/MyApp.AirWorks`](https://github.com/fgilde/Coworkee/tree/master/src/MyApp.AirWorks), set up exactly as `--airworks` generates it. In addition to the library's apps it has three hand-written ones in [`ClientApp/src/apps`](https://github.com/fgilde/Coworkee/tree/master/src/MyApp.AirWorks/ClientApp/src/apps), built on the demo's catalog and sales data:

| File | App | Shows |
|---|---|---|
| [`catalog.ts`](https://github.com/fgilde/Coworkee/blob/master/src/MyApp.AirWorks/ClientApp/src/apps/catalog.ts) | *Catalog*: products as cards with image, brand and price | OData with `odataPage`, permission, desktop search, opening another app, realtime refresh |
| [`product.ts`](https://github.com/fgilde/Coworkee/blob/master/src/MyApp.AirWorks/ClientApp/src/apps/product.ts) | Product window: image, details, *Change image* | the app's own REST endpoint typed with its SDK, intents, `coworkee.can`, a MudEx web component, a write |
| [`sales-dashboard.ts`](https://github.com/fgilde/Coworkee/blob/master/src/MyApp.AirWorks/ClientApp/src/apps/sales-dashboard.ts) | *Sales dashboard*: 100,000 orders per status and region | counts on the server (facets), realtime refresh with a pause |

![The catalog and a product window with the MudEx image preview](../assets/screenshots/airworks-catalog-product-dark.webp){ .shot }

### 1. Write the app

An app is a function that gets the `coworkee` object and returns an AirWorks app definition. The demo keeps each app in a file of its own:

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

`render` gets the window's element (`host`) and the window's context: `onClose` for cleaning up, `setTitle`, and `intent`/`onIntent`/`setState` for data passed to the window.

Icons are file names of the AirWorks icon set, which the template serves under `/icons/` (`ratio-product.png`, `ratio-graph.png`, `fn-dashboard.png`, ...). With the classes `cw-host`, `cw-app`, `cw-toolbar`, `cw-muted` and `cw-error` your app looks like the library's apps. Your own styles go into `ClientApp/src/styles.css` and use the theme's CSS variables (`--cw-primary`, `--cw-surface`, `--cw-text`, ...).

### 2. Register it

In `ClientApp/src/main.ts`, pass your apps to `register` after the library's:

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

Every visible app gets a desktop shortcut. `hidden: true` keeps an app out of the start menu, as for the product window, which only opens with a product.

### 3. Read data

Read OData entity sets with `odataPage` of `@coworkee/client`. The rows have the property names of the entity:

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

For the app's own endpoints use `coworkee.request`, which sends the session cookie and the CSRF header through the BFF. The demo types the answers with the DTOs of its generated TypeScript SDK (`sdk/typescript`), imported as types only:

```ts
import type { components } from '../../../../../sdk/typescript/src/schema';

type Product = components['schemas']['ProductDto'];

const product = await coworkee.request<Product>(`/api/v1/products/${encodeURIComponent(id)}`);
```

The library's own endpoints are already typed: `coworkee.api.GET('/api/v1/...')`.

### 4. Permissions

`requiredPermissions` hides an app from users who lack one of them: no shortcut, no start menu entry, no search hits. When a grant changes, the desktop shows or hides the app at once. For parts of an app, check `coworkee.can`. The API checks the permission again on every call:

```ts
${coworkee.can('Catalog.Products.Edit')
  ? `<label class="myapp-upload"><span>${esc(t('Change image'))}</span><input type="file" accept="image/*" hidden/></label>` : ''}
```

If you sign in as the demo user without roles, the desktop shows neither *Catalog* nor *Sales dashboard*.

### 5. Open another app with data

An app opens another one with an intent. The opened app reads the intent in `render`, or in `onIntent` if its window is already open. It stores it with `setState`, so the window comes back with the same data after a reload:

```ts
// catalog.ts
const open = (id?: string) => id && coworkee.airWorks.openApp(productAppId, { id });

// product.ts
onIntent(show);
void show(intent);
// in show: setTitle(product.name); setState({ id: product.id }, product.name);
```

### 6. Desktop search

`search` adds hits to the search of the desktop; choosing one opens the app with the hit's intent:

```ts
search: async (query) => (await loadProducts(query, 8)).items.map((product) => ({
  title: product.Name, description: product.Brand?.Name ?? '', icon: 'ratio-product.png', intent: { id: product.Id },
})),
```

The desktop search also includes the [global search](global-search.md) of the server. `useCoworkee` registers `globalSearchProvider`, which calls `GET /api/v1/search`. It opens reports, chats and files in their apps, and records of OData sets in the data app. To open a set's records in your own app, register the provider again with a target of your own (the same id replaces it):

```ts
airWorks.registerSearchProvider(globalSearchProvider(coworkee, (hit) =>
  hit.provider === 'products' ? { appId: 'myapp.product', intent: { id: hit.id! } } : defaultSearchTarget(hit)));
```

### 7. A MudEx web component

`mudExFrame` puts a [MudBlazor.Extensions web component](https://www.mudex.org) into a frame of its own (see [File preview](#file-preview)). The product window uses the file display for the product image; it accepts data URLs as well:

```ts
image.append(mudExFrame('mudex-file-display',
  { url: item.imageDataUrl, 'content-type': contentType, 'file-name': item.name, 'show-file-name': 'false' },
  { frameUrl: coworkee.mudExFrameUrl, dark: coworkee.mode === 'dark', title: item.name }));
```

### 8. Realtime

Entities with `[Realtime]` announce their changes on the topic `type:{Entity}` to everyone who may read them. Follow the topic while the window is open. `subscribe` returns the function that ends the subscription:

```ts
onClose(coworkee.realtime.subscribe(realtimeTopics.type('Product'), () => void show()));
```

When you save a new image in the product window, it shows up on the card in the catalog at once, also in other browsers.

### 9. Count on the server

The sales dashboard reads no rows. OData answers `$top=0&$count=true` with the total. With the `Prefer` header it also returns the facets that the entity declares with `[ProvideFacet]`, counted on the server over all 100,000 orders:

```ts
const page = await coworkee.request<FacetPage>('/odata/SalesOrders?$top=0&$count=true',
  { headers: { Prefer: 'odata.include-annotations="cn.facets"' } });
// page['@odata.count'], page['@cn.facets']: [{ field: 'Status', options: [{ label, count, meta: { color } }] }, ...]
```

![The sales dashboard of the demo app](../assets/screenshots/airworks-sales-dashboard-dark.webp){ .shot }

### 10. Texts

`coworkee.t` looks up the English text in the texts that the API serves for the user's language. These are the library's texts, the app's own (`Localization/*.json` embedded in a project of the app, in the demo `src/MyApp.Contracts/Localization/de.json`) and translations made under *Translations*. Placeholders work as in .NET:

```json
"Catalog": "Katalog",
"Sales dashboard": "Verkaufsübersicht",
"The image must be smaller than {0}.": "Das Bild muss kleiner als {0} sein."
```

```ts
coworkee.notify(t('The image must be smaller than {0}.', '1.5 MB'), 'error');
```

### 11. Build and run

`dotnet build` builds the client with npm (`tsc --noEmit` checks the types first). Start the app host and open *myapp-airworks* from the Aspire dashboard. While the host runs, `npm run build` in `ClientApp` is enough after a change, because the host serves `wwwroot` as it is.

The demo gets `@coworkee/client` and `@coworkee/airworks` from npm, in the version of the release it is built against (`0.0.1023`), not from the template's tarballs.

## The packages

| Package | Content |
|---|---|
| `@coworkee/client` | Types of the library API generated from its OpenAPI description, `createCoworkeeClient()` (openapi-fetch with the session cookie and the CSRF header, or a bearer token), `apiRequest`, `ApiError` with the problem details, `createRealtime()` (SignalR), `postNdjson` for streamed answers, BFF helpers, theme, texts and OData helpers. Works without a framework, see [SDKs](sdk.md). |
| `@coworkee/airworks` | `useCoworkee`, the apps above, `crudApp`, the dialogs and lookups, `renderEntityTable`, `renderWidget`, `mudExFrame`, the styles. Needs `@fgilde/airworks`. |

The sources are in `typescript/` of the library. The template ships both packages as tarballs, and a generated app uses them from `ClientApp/vendor` (`file:vendor/*.tgz`). `npm install` therefore needs no npm registry for them, so an app works right after a release and offline from the template. AirWorks itself comes from GitHub at a fixed commit.

Every release also publishes them to npm in the version of the release. npm has no fourth version part, so `a.b.c` stays and `a.b.c.d` becomes `a.b.(c*1000+d)` (release `0.0.1.21` is `0.0.1021` on npm).

To get them from npm, create the app with `coworkee new --airworks --airworks-packages npm` (Studio: *AirWorks packages*, `dotnet new coworkee --airworksPackages npm`). `ClientApp/package.json` then references exactly the version of the template. To switch an existing app, put that version into `ClientApp/package.json` and delete `ClientApp/vendor`.

`coworkee new --template-source <nupkg>` with a local build (`pwsh build/pack-local.ps1`) adds the folder of the template as package source `coworkee-local` to the app's `nuget.config`, so the app restores the Coworkee packages of the same build.
