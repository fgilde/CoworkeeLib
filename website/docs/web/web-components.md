---
title: "Web components: Blazor widgets on any site"
description: "Web components of a Coworkee app: Blazor components as custom elements on other sites with one script tag, events, the app's theme and texts, publishable keys or the user's sign-in, anonymous use with rate limits and a captcha, CSS isolation and the developer portal page."
---

# Web components

A web component is a Blazor component of the app that runs as a custom element on any page, also on a site that is not the app: a shop, a customer portal, a CMS page, a plain HTML file. One script tag loads them, each tag (`<cw-data-table>`, `<myapp-product>`) becomes the component, and the page talks to it through attributes and events. The components read the app's API with a publishable key of the site or with the visitor's own sign-in, take the app's theme and texts, and keep their look on a page whose CSS fights them.

![A page that is not Coworkee, with aggressive CSS of its own, hosting a data table and a record of the app, light](../assets/screenshots/web-components-hostile-light.webp){ .shot loading=lazy }

Three packages carry it:

| Package | Where | What |
|---|---|---|
| `Coworkee.Widgets` | the components and the widgets app | `CoworkeeWidget`, the registry, the overlay (theme, texts, popovers), the library components, the CSS build step |
| `Coworkee.Widgets.Server` | the API | serves the widgets app and the loader `cw.js`, the manifest, the preview frame, the popup sign-in, the boot call, `AllowWidgetAnonymous` and the settings *Web components* |
| `Coworkee.Widgets.Testing` | tests | `WidgetTestContext` for bUnit |

The code names stay `Widget*`; the user interface says *web components*.

## Turn it on

```bash
coworkee new MyApp --widgets true      # new app
coworkee add widgets                   # existing app
```

The option `widgets` (off by default; in Coworkee Studio the card *Web components* among the modules) adds two projects and wires them into the API and the app host:

| Project | |
|---|---|
| `MyApp.Widgets` | the widgets app: a Blazor WebAssembly app with `<CoworkeeWidgetsApp>true</CoworkeeWidgetsApp>` and `StaticWebAssetBasePath` `widgets`; the API serves its files under `/widgets` |
| `MyApp.Widgets.Components` | the app's components and the `WidgetCatalog` both sides register (no MudBlazor.Extensions, so the bundle stays small) |

The API project references both, its module depends on `CoworkeeWidgetsServerModule` and calls `AddCoworkeeWidgetsHost(WidgetCatalog.Register)`; the app host calls `app.WithWidgets(api)` after `AddWeb` (see [Aspire](../hosting/aspire.md)). With the samples on, the catalog has the library components and `myapp-product`, a product card that follows the row a `cw-data-table set="Products"` of its group selects. With the CMS on too, the web client calls `AddCoworkeeCmsWidgets` (see [web components on CMS pages](#web-components-on-cms-pages)).

## Register a component

A component derives from `CoworkeeWidget` and renders its outermost element with `@ref="Root"` and the class `cw-root`:

```razor title="MyApp.Widgets.Components/OrderList.razor"
@inherits CoworkeeWidget
<div @ref="Root" class="cw-root cw-order-list">
    <CwAccessError Status="_status" />
    @foreach (var order in _orders)
    {
        <MudButton OnClick="() => Emit(new OrderSelected(order.Id))">@order.Number</MudButton>
    }
</div>

@code {
    private List<OrderDto> _orders = [];
    private HttpStatusCode? _status;

    [Parameter, Description("Rows per page")] public int PageSize { get; set; } = 10;
    [Parameter] public bool Dense { get; set; }

    protected override void OnInitialized() => On<CustomerSelected>(e => LoadAsync(e.Id));

    private async Task LoadAsync(Guid customer)
    {
        using var response = await Api.GetAsync($"api/v1/orders?customer={customer}&take={PageSize}");
        _status = response.IsSuccessStatusCode ? null : response.StatusCode;
        _orders = response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync(MyJson.Default.ListOrderDto) ?? [] : [];
    }
}
```

The catalog registers each component under its tag, once for the widgets app and once for the API's manifest:

```csharp title="MyApp.Widgets.Components/WidgetCatalog.cs"
public static class WidgetCatalog
{
    public static void Register(WidgetRegistry w) => w
        .AddLibraryWidgets()
        .Add<OrderList>("myapp-order-list", o => o.Title("Orders").Group("Sales")
            .Description("The orders of a customer; a click selects one.").Emits<OrderSelected>())
        .Add<QuoteForm>("myapp-quote", o => o.Anonymous(submitRequires: WidgetAuth.Login).Title("Quote"))
        .UseJson(MyJson.Default);
}
```

```csharp title="MyApp.Widgets/Program.cs"
var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.AddCoworkeeWidgets(WidgetCatalog.Register);
await builder.Build().RunCoworkeeWidgetsAsync();
```

| `WidgetRegistry` / `WidgetOptionsBuilder` | |
|---|---|
| `Add<T>(tag, options)` | registers `T` as custom element `tag`: ASCII lower case letters, digits and hyphens, a letter first and a hyphen inside, not an SVG or MathML name such as `font-face` (`WidgetRegistry.IsTag`); a second registration of the tag throws |
| `Title`, `Group`, `Description` | how the [developer portal](#the-developer-portal-page) and the CMS list the component; English texts, shown through the app's localization, so add their translations to the app's language files (`MyApp.Contracts/Localization/<culture>.json`). The library's components bring theirs in all shipped languages |
| `Anonymous(submitRequires)` | visitors without key or sign-in may use it too; `submitRequires` (`WidgetAuth.Login`, `WidgetAuth.ApiKey`) says what sending its form needs. Without it a component needs a publishable key or a sign-in |
| `Emits<TEvent>()` | the component sends `TEvent`; the manifest lists its fields |
| `UseJson(context)` | the app's source-generated `JsonSerializerContext` for events and JSON attributes, combined with the library's, so they survive trimming |

`[WidgetEvent("picked")]` on an event record names the event; without it the kebab-cased type name is the name (`OrderSelected` → `order-selected`). `[WidgetCssPart("cw-order-list__row")]` on the component lists the classes a page may style.

`[WidgetFormat(...)]` on a string parameter says where its value comes from, so the [developer portal](#the-developer-portal-page) and the CMS offer a picker instead of a text field: `WidgetFormats.ODataSet` (one of the OData sets the user may read) and `WidgetFormats.ODataColumns + "set"` (properties of the set the attribute `set` names, picked in order and written comma separated) and `WidgetFormats.Languages` (languages switched on in the app, by their own names, picked in order and written as comma separated culture codes). The manifest carries it as `format`; `cw-data-table` and `cw-record` use the first two, `cw-language-switch` the last.

```csharp
[Parameter, WidgetFormat(WidgetFormats.ODataSet)] public string? Set { get; set; }
[Parameter, WidgetFormat(WidgetFormats.ODataColumns + "set")] public string? Columns { get; set; }
```

### What `CoworkeeWidget` offers

| Member | |
|---|---|
| `Group` | the attribute `group`: components of a group talk to each other, no group is `default` |
| `Root` | the outermost element; events are dispatched from it |
| `Api` | an `HttpClient` for the app's API, with the signed-in user's token or the page's publishable key |
| `Emit(e)` | sends `e` as a DOM event on the element and to the components and page listeners of the group |
| `On<TEvent>(handler)` | calls the handler for `TEvent` of the group, then renders again; register in `OnInitialized`, or in `OnInitializedAsync` before its first `await` (the first render happens there; later throws, the bus has subscribed by then) |
| `IsAnonymous` | neither a key nor a sign-in: show the anonymous view |
| `RequireLoginAsync()` | true when signed in, else signs in (from a click: the loader opens a popup) |
| `OnSessionChangedAsync()` | runs when a user signs in, out, or another user signs in; read again there |
| `SubscribeAsync(topic, changed)` | realtime for signed-in users, see [below](#realtime) |
| `CaptchaTokenAsync()` | the token of the web components captcha for an anonymous write, see [anonymous use](#anonymous-use) |
| `L["Text"]` | the app's texts in the page's language |
| `Culture`, `Theme` | the page's `data-culture` (a known culture, else English) and `data-theme` |

The bus starts after the first render, before your `OnAfterRenderAsync`; an override needs no call to the base. `<CwAccessError Status="..." />` shows the line the library components show for a refused key, a 401 or a 403, with a sign-in button.

## Embed on a page

```html
<script src="https://api.myapp.example/widgets/cw.js" data-key="pk_…" data-culture="de" data-theme="auto"></script>

<cw-data-table set="Products" columns="Name,Price" filter="Price gt 5" page-size="5" group="shop"></cw-data-table>
<cw-record set="Products" fields="Name,Price,Description" group="shop"></cw-record>
```

| Script attribute | |
|---|---|
| `data-key` | a [publishable key](#publishable-keys); without one the components are anonymous until the visitor signs in |
| `data-culture` | the language of texts, numbers and dates (`de`, `de-CH`); default the browser's. A language the visitor chose ([`cw-language-switch`](#library-components), `cw.setCulture`) wins while the app offers it: it is kept in the page's `localStorage` (`cw.culture`); a stored language the app switched off since is dropped |
| `data-theme` | `light` (default), `dark`, `auto` (follows the device), or the name of a built-in theme (`Midnight`, `Ocean`), shown light; the modes use the app's current theme |
| `data-api` | the API's address (http or https), default the script's origin |

The loader is about 17 KB (6 KB compressed). It reads the manifest, puts a skeleton into every empty component element, boots the widgets app once for all components of the page, and also renders tags added later and properties set before the app ran. A second `cw.js` of the same API is ignored; one of another API logs an error and loads nothing.

**Attributes** are the component's parameters in kebab case (`PageSize` → `page-size`):

- strings, numbers and keys (`Guid`, `product-id="1b4e28ba-…"`) as text; a number or key that does not read is left out (null for a nullable parameter);
- booleans by presence: `dense` is true, `dense="false"` false; an attribute that is missing keeps the component's default;
- enums by name (`sort="price"`, case does not matter);
- everything else as JSON (`columns='["Name","Price"]'`); malformed JSON sets the parameter to null and the element gets `cw-error="<attribute>"` until a valid value replaces it.

Changing an attribute at runtime pushes only that parameter; removing it brings back the manifest's default.

**Events** reach the page two ways:

```js
// a DOM event on the element (bubbles, crosses shadow roots)
document.querySelector('cw-data-table').addEventListener('row-selected', e => console.log(e.detail.id));

// the bus of a group: listen, and drive the components like they drive each other
const off = cw.on('row-selected', detail => showOrder(detail.id), 'shop');
cw.emit('row-selected', { set: 'Products', id: '42', row: {} }, 'shop');
off();
```

`cw-rendered` fires on each element when its component rendered the first time. `cw.ready` resolves once the components started and rejects when the start fails, naming the file when one did not load (the manifest, `blazor.webassembly.js` or a script of the app): `cw.ready.catch(e => showFallback(e.message))`.

**Sign-in from the page**: `cw.login()` (from a click: a popup needs the user's gesture) resolves with `{ name }` and rejects when the user closes the window, denies, or the site may not sign in; `cw.login({ silent: true })` renews without asking; `cw.logout()` signs out. The components follow both.

**Language from the page**: `cw.setCulture('de')` switches every component of the page without a reload: they load the texts of the language and render again, numbers and dates in its format. Only languages switched on in the app are taken, in the form the app has them (`de-AT` finds `de`); another one rejects the promise and changes nothing. The choice is kept in the page's `localStorage` and wins over `data-culture` on the next load while the app still offers it (else it is removed and `data-culture` applies); `cw-culture-changed` fires on the document with `{ culture }`, also when `cw-language-switch` switched. A call before the components started is kept: they start in that language. A site that has a URL per language (`/de/…`, `/en/…`) listens to the event and navigates; the stored choice then matches the page it lands on:

```js
document.addEventListener('cw-culture-changed', e => document.documentElement.lang = e.detail.culture);
languageButton.onclick = () => cw.setCulture('fr');   // resolves when the components show the new texts
// a site with a URL per language
document.addEventListener('cw-culture-changed', e => location.assign(`/${e.detail.culture}/`));
```

## Sign-in and access

A component reaches data one of three ways.

### Anonymous use

A component registered with `Anonymous()` works without key or sign-in. It boots with one public call, `GET /api/v1/widgets/boot` (theme and texts), and reads only endpoints the app opens for it:

```csharp
app.MapCoworkeeApi("/api/v1/quotes")
   .MapPost("/", (QuoteRequest r, IDispatcher d, CancellationToken ct) => d.SendAsync(new RequestQuote(r), ct).ToHttpResult())
   .AllowWidgetAnonymous(captcha: true);
```

`AllowWidgetAnonymous` allows anonymous callers, applies the CORS policy of the web components and the rate limits `widgets` (60 a minute per IP address) and `widgetsOrigin` (600 a minute per site), and answers `403` with `widgets.origin_refused` for a site that may not use anonymous components and `widgets.address_refused` for an address outside the setting *Allowed IP ranges*. Callers with a key or a token skip the site and address checks; the rules of their key apply. A request without an `Origin` header (no browser) passes the site check; the IP ranges and rate limits still apply.

With `captcha: true` the endpoint also wants the token of the captcha chosen as *Captcha on web components* on the page Sign-in (setting `Captcha.Widgets`, off by default) in the header `X-Captcha-Token`; a refused token answers `400 captcha_failed`. The component asks for it right before the write:

```csharp
var token = await CaptchaTokenAsync();   // null: no captcha chosen, closed, or refused
var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/quotes") { Content = JsonContent.Create(quote, MyJson.Default.QuoteRequest) };
if (token is not null) request.Headers.Add(WidgetCaptchaDto.Header, token);
using var response = await Api.SendAsync(request);
```

The provider's widget shows in a dialog over the page. The captcha providers are external services, see [Captcha](../security/captcha.md); the self-hosted [proof of work](../security/captcha.md#proof-of-work) is not: the browser solves a puzzle in the dialog, and nothing comes from a third party.

### Publishable keys

A publishable key (`pk_` and 64 hex characters) sits in the page for every visitor, so it is limited by design: it works only from the origins listed on it, carries only the app's view permissions (no permission of the library unless the app opts it in) and reaches only the app's endpoints, the OData sets and the web component endpoints; requests without a permission check refuse it. Users with `ApiKeys.CreatePublishable` create one in *My profile › API keys* with the kind *Publishable*, see [API keys](../security/api-keys.md#publishable-keys). The page's `data-key` sends it with every call of the components.

!!! warning "Audit what a key reaches"
    Every endpoint a publishable key reaches runs as the key's owner, for anyone who copies the key from the page. Endpoints that do not dispatch a request, MVC actions and handlers that return the results of inner requests without a permission get no check from the key: guard them or refuse `ICurrentUser.IsPublishableKey`. See [What a publishable key reaches runs as its owner](../security/api-keys.md#publishable-keys).

![The API keys of the profile with a publishable key: kind, sites, allowed IP ranges and the copy button, dark](../assets/screenshots/web-components-keys-dark.webp){ .shot loading=lazy }

### The user's sign-in

A component that needs the visitor himself (his orders, his settings) signs in through a popup: `RequireLoginAsync()` from a click, `cw-sign-in`, or `cw.login()` from the page.

1. The popup (`/widgets/login`, next to `cw.js`) asks the API whether the site may sign in: it must be one of *Web component origins*, a site of an active publishable key of any tenant (whose owner and organisation are active), or the app's own. So a user of one tenant with `ApiKeys.CreatePublishable` makes a site eligible for the users of every tenant; their own consent in step 3 is what protects them. Otherwise it says *This site may not sign in to {app}* and stops.
2. It signs in with code and PKCE at the auth server (public client `widgets`), first without a prompt, then with the sign-in page in the same window.
3. The first time per site it asks *{site} wants to use {app} as {user}* with *Allow* and *Deny*. The consent is stored for this user only; nobody consents for others, an administrator neither. Users see the sites they allowed in their profile under *Sites you allowed* and revoke them there; a revoked site asks again at the next sign-in.
4. It posts the token to that site's window only and closes.

The site then holds the user's normal API token, in memory only, and the components act with the user's permissions; that is what the consent text says. A sign-out (`cw.logout()`) drops it. The popup sends `frame-ancestors 'none'`, so no page can frame and click it.

### Realtime

Signed-in components reload when data changes, as the app's pages do:

```csharp
private IAsyncDisposable? _live;

protected override async Task OnAfterRenderAsync(bool firstRender)
{
    if (firstRender) _live = await SubscribeAsync(RealtimeTopics.Type("Order"), LoadAsync);
}

protected override async Task OnSessionChangedAsync()
{
    if (_live is not null) await _live.DisposeAsync();
    _live = await SubscribeAsync(RealtimeTopics.Type("Order"), LoadAsync);
    await LoadAsync();
}
```

`SubscribeAsync` is null without a sign-in, when the host offers no realtime or the hub cannot be reached; a sign-out drops every topic, so subscribe again in `OnSessionChangedAsync`. A connection with a publishable key follows only `type:` and `entity:` topics. Through the loader the components open a WebSocket to the hub with the token in the query (`access_token`, read only on the hub's path; the token then stands in request URLs, so keep `access_token` out of proxy and access logs); the SignalR assemblies download with the first subscription. An app that sets `JwtBearerOptions.EventsType` replaces the events Coworkee chains, so it reads `access_token` for `/hubs/realtime` itself.

## Web component origins

*Administration → Settings*, group *Web components*, or the bottom of the page *Web components* of the developer portal (global settings, `Settings.Manage`):

| Setting | |
|---|---|
| **Web component origins** (`Widgets.Origins`) | the sites that may embed the components and sign in, one per line (`https://shop.example.com`) |
| **Only listed origins** (`Widgets.OnlyListedOrigins`) | off (default): anonymous components work on every site. On: only on the listed sites, the sites of active publishable keys and the app's own |
| **Allowed IP ranges** (`Widgets.AllowedIpRanges`) | the networks anonymous components answer; empty: every address. See [IP and domain restrictions](../security/ip-and-domain-restrictions.md) |

CORS follows the settings and the sites of active publishable keys at once, without a restart. The sites of publishable keys of all tenants count for *Only listed origins*, because a browser's preflight carries no key; CORS grants no data, the key itself is checked on every request. *Allowed IP ranges* does not protect calls made with a publishable key: the key's own ranges apply. The app's own origin is recognised by scheme and host; the port is not compared. The policy `WidgetCors.Anonymous` is built by the module; a policy of the same name an app registers is not used.

## Theme and the page's CSS

The overlay (`<cw-overlay>`, added by the loader) loads the theme and the texts once and hosts the popovers, dialogs and snackbars of all components. Each component's root carries the theme as MudBlazor variables, so a page restyles them with a few variables on `.cw-root` or on one component:

```css
cw-data-table .cw-root { --cw-primary: #0f766e; --cw-radius: 12px; --cw-font: "Inter", sans-serif; }
.cw-data-table__title { letter-spacing: .02em; }
```

| Variable | Sets |
|---|---|
| `--cw-primary` | the primary color (`--mud-palette-primary`) |
| `--cw-radius` | the corner radius (`--mud-default-borderradius`) |
| `--cw-font` | every typography family of the theme |
| `--mud-palette-*` | any other color of the MudBlazor palette |

The CSS parts each component lists (`cw-data-table__row`, `cw-record__label`) are stable class names. The isolation has limits: a page rule with an ID selector or `!important` can still reach in, and MudBlazor's popover script is global to the page.

![The developer portal's detail page of cw-data-table: properties, preview with the hostile CSS switch, snippet, events and CSS hooks, dark](../assets/screenshots/web-components-detail-dark.webp){ .shot loading=lazy }

### The CSS build step

The widgets app writes `wwwroot/css/widgets.css` on build, without Node: a guard (`.cw-root{all:initial…}`), MudBlazor's stylesheet and the app's own component CSS, every selector scoped under `.cw-root` and `rem` turned into `px` (the page's root font size cannot shrink the components). Add the app's stylesheets as items of the widgets app:

```xml title="MyApp.Widgets/MyApp.Widgets.csproj"
<ItemGroup>
  <CoworkeeWidgetCss Include="wwwroot/app-widgets.css" />
</ItemGroup>
```

CSS isolation files (`.razor.css`) are not loaded; put component styles into these stylesheets instead. The manifest names MudBlazor's script root-relative (`/_content/MudBlazor/MudBlazor.min.js`), so the API serves the packages' files at its root; `MapStaticAssets` of the API does that in the hosted setup.

## Size and language

A cold load of the sample (library components, a picker, a list with a popover) is **2,887 KB brotli**, within the budget of 3,000 KB the end-to-end tests hold; a second visit comes from the browser cache. Two package properties of the widgets app keep it there, both on by default:

| Property | |
|---|---|
| `CoworkeeWidgetsLazySignalR` | the SignalR assemblies download with the first realtime subscription, so a page whose visitors never sign in does not load them. Some are general assemblies (`System.Threading.Channels`, `System.Net.WebSockets`, `System.Net.WebSockets.Client`, `System.Net.ServerSentEvents`, `Microsoft.Extensions.Features`): a component that uses one of them before a sign-in fails with a missing assembly; set `false` and all of them load at start (about 145 KB more) |
| `CoworkeeWidgetsTrimContracts` | trims `Coworkee.Contracts` to what the components use. A component that reaches its types through reflection instead of source-generated JSON sets `false` (about 270 KB more) |

The widgets app ships ICU (`InvariantGlobalization` false), because components format dates, numbers and units in the page's language; the runtime loads the ICU shard of the browser's language (EFIGS for English, French, Italian, German and Spanish). An app whose components show no culture-dependent values may set `<InvariantGlobalization>true</InvariantGlobalization>`: about 600 KB less, every value then in the invariant format. A switch of language at runtime (`cw.setCulture`) to a language of another shard (Japanese after English) shows its texts at once; numbers and dates follow from the next load.

## Library components

`w.AddLibraryWidgets()` (namespace `Coworkee.Widgets.Library`) registers four:

| Tag | Attributes | Events | CSS parts |
|---|---|---|---|
| `cw-data-table` | `set` (required, an OData set), `columns` (comma separated; empty: every column), `filter` (`$filter`), `order-by` (`$orderby`), `page-size` (10), `dense`, `title` | `row-selected` (`set`, `id`, `row`) | `cw-data-table__title`, `__row`, `__pager` |
| `cw-record` | `set` (required), `id`, `fields` (comma separated), `hide-empty-values`, `layout` (`List`, `Grid`, `Groups`, `Tabs`), `groups` | | `cw-record__field`, `__label`, `__value`, `__grid`, `__groups`, `__group`, `__tabs`, `__tab` |
| `cw-sign-in` (anonymous) | `text` (default *Sign in*), `outlined` | `signed-in` (`name`) | `cw-sign-in__button` |
| `cw-language-switch` (anonymous) | `languages` (culture codes in their order, e.g. `de,en,fr`; empty: all), `outlined` | `culture-changed` (`culture`) | `cw-language-switch__button` |

The table reads a page at a time, sorts by a click on a header and emits `row-selected` with the row's `Id`, read even when it is not a column. The record shows one record and then the row a table of its group and set selects. Both need a publishable key or a sign-in, and reload live for signed-in users. A text key of digits only goes to OData as a number. A set the API does not know (404) shows *There is no data set …*, a column, filter or order it refuses (400) *The data set … has no such column, or the filter or order is not valid*; other failures *The data could not be loaded*.

The language switch is a menu of the languages switched on in the app (*Administration → Languages*; the boot call brings them), each in its own name, the current one checked. `languages` narrows and orders them: only codes switched on show, and a code finds another form of the same language (`de` finds `de-DE`). With fewer than two to choose from it renders nothing, as the app's own language menu. A choice emits `culture-changed`, then switches every component of the page through `cw.setCulture` (kept, no reload, `cw-culture-changed` on the document):

```html
<cw-language-switch languages="de,en,fr"></cw-language-switch>
```

![The language switch with its menu open on a foreign page, light](../assets/screenshots/web-components-language-switch-light.webp){ .shot loading=lazy }

Inside the app (a [CMS page](#web-components-on-cms-pages)) the same tag switches the app's language as its language menu does: kept on the device, saved as the user's setting when signed in, and the page loads again in the new language, with its [translation](../modules/cms.md#languages) when it has one. A component of your own reads and switches the language through `IWidgetLanguages` (`Languages`, `Culture`, `UseAsync`, `Changed`); every `CoworkeeWidget` renders again after a switch.

### Record layouts

`cw-record` shows its fields one under the other (`layout="List"`, the default). `layout="Grid"` puts them in cards, two per row on a wide screen. `layout="Groups"` shows an expansion panel per group, `layout="Tabs"` a tab per group. The groups come from `groups`, written `Group A:Name,Price;Group B:Notes`: columns the record does not show are ignored, a column in two groups stays in the first, the other fields follow in a last group *Other*. Without `groups` there is one group *Details*; `List` and `Grid` ignore `groups`. A name or column with `:` `;` `,` or `\` is written with a backslash before it (`\:`); groups of the same name merge, a name without a colon is a group without columns. `fields` still chooses and orders the fields. `hide-empty-values` leaves out fields without a value (empty text, no entries) with label and value.

```html
<cw-record set="Products" id="7" layout="Tabs" hide-empty-values
           groups="Basics:Name,Price;Logistics:Weight,Stock"></cw-record>
```

In the developer portal and the CMS dialog, `groups` is a small builder: a name and the set's columns per group, with add and remove.

## Web components on CMS pages

HTML pages of the [CMS](../modules/cms.md#web-components-on-pages) render the registered tags as the real components inside the app, with the app's own sign-in and realtime: an editor writes `<cw-data-table set="Products"></cw-data-table>` or uses *Insert web component*. The web client needs:

```csharp
builder.Services.AddCoworkeeCms(baseAddress);
builder.Services.AddCoworkeeCmsWidgets(baseAddress, WidgetCatalog.Register);   // with a reference to MyApp.Widgets.Components
```

![A CMS page with a data table and a record of the samples, rendered inside the app, light](../assets/screenshots/web-components-cms-page-light.webp){ .shot loading=lazy }

## The developer portal page

The [developer portal](developer-portal.md) lists the components at `/developer/web-components` (entry *Web components* of the navigation group API, shown while the API serves components): cards grouped by `Group`, with the tag, description, who may use it and *Configure*.

![The list of web components in the developer portal, grouped, with their access chips, light](../assets/screenshots/web-components-list-light.webp){ .shot loading=lazy }

The detail page (`/developer/web-components/{tag}`) edits the attributes in a form, shows the component live in a sandboxed frame with switches for theme, language, a publishable key of the user and *Hostile CSS* (an aggressive stylesheet that proves the isolation), writes the HTML snippet with only the changed attributes, logs the events the component sends and lists the CSS hooks. Page keys `web-components` and `web-component`.

The set and the columns of `cw-data-table` and `cw-record` (every parameter with a [`WidgetFormat`](#register-a-component)) are picked: the set from those the user may read, the columns from that set's properties as `$select` takes them, without the properties hidden from the user; a value no longer offered stays chosen, another set clears the columns. `filter` and `order-by` stay text. The `languages` of `cw-language-switch` are picked the same way from the app's languages.

The preview runs in one of two modes:

| Mode | |
|---|---|
| *As me* (default when signed in) | the component runs with the user's sign-in and shows what he may see. The app's backend serves the same frame page on the app's own origin (`GET /bff/widgets/frame`, forwarded to `/widgets/frame?bff=1` without the session; only inside a frame of the app's own pages: without `Sec-Fetch-Dest: iframe` and `Sec-Fetch-Site: same-origin` it answers 400, so another site cannot open it top level or as a popup; browsers send these headers to https and localhost only), and the component calls the API through the backend's forwarders with the session cookie and the `X-CSRF` header, as the app itself does: no token reaches a script, the backend's rules (CSRF check, sign-out after a 401, impersonation) apply unchanged, and the loader's popup sign-in is off. The runtime files still come from the widgets' address. The user is the backend's (`/bff/user`) |
| *External site* | as a foreign site sees it: the frame on the widgets' address, no session, the chosen publishable key or none |

*Open externally in a new tab* opens the external frame on its own, without the portal around it.

## Testing

```csharp
await using var ctx = new WidgetTestContext(WidgetCatalog.Register)
{
    Api = new HttpClient(new StubHandler()) { BaseAddress = new("http://app/") },
    Anonymous = false,           // the components get a publishable key
    Culture = "de",
};
var cut = ctx.Render<OrderList>(p => p.Add(w => w.Group, "sales"));
cut.Find("button").Click();
ctx.Emitted[0].Name.ShouldBe("order-selected");

await ctx.PublishAsync(new CustomerSelected(id), "sales");
ctx.CompleteLogin("Ann", "token");
await ctx.PushAsync(RealtimeTopics.Type("Order"));
```

| `WidgetTestContext` | |
|---|---|
| `Api`, `Anonymous`, `Culture`, `Theme` | the component's HTTP client, no key (default) or a publishable key, the page's language and theme; set them before the first `Render`. Without `Api` every call answers 404 |
| `Emitted` | the events sent, with name, group and detail |
| `PublishAsync(e, group)` | an event of the group to the components that listen |
| `LoginRequests`, `CompleteLogin`, `RefuseLogin`, `LogoutRequests` | the sign-in without a popup |
| `PushAsync(topic)`, `RealtimeSubscriptions` | realtime messages to signed-in components |
| `Languages`, `CultureSwitches` | the languages switched on (default English and German) and the switches the components made, in order; each one renders them again |

Dispose it with `await using`. The library's own end-to-end tests run the loader in Chromium on a foreign origin with a hostile stylesheet.

## Endpoints

| Endpoint | |
|---|---|
| `GET /widgets/cw.js`, `GET /widgets/manifest.json` | the loader and the components with their attributes, events and CSS parts (any origin) |
| `GET /widgets/_framework/…`, `GET /_content/…` | the files of the widgets app; every answer carries `Access-Control-Allow-Origin: *`, also to a request without `Origin`, because the browser hands its cached copy of a fingerprinted file to every page of the same site; the *As me* frame asks with `?cw-cors=1`, a cache entry of its own, so copies cached without the header (up to 0.1.54) are never handed to it |
| `GET /widgets/frame?tag=&attrs=&key=&theme=&culture=&hostile=1&events=&bff=1` | the preview page of one component; only the app's own pages may frame it; `bff=1` (served by the backend at `/bff/widgets/frame`) calls the API through the app's backend with its cookie, without key or token |
| `GET /widgets/login?origin=&key=&silent=&culture=` | the popup sign-in |
| `GET /api/v1/widgets?columns=true` | base address, manifest and the OData sets the caller may read, with their entity types (`WidgetsInfoDto`; an anonymous caller gets only sets without a permission); with `columns=true` also each set's properties `$select` takes from the caller (`Columns`) |
| `GET /api/v1/widgets/boot?culture=&theme=` | theme, texts and the languages switched on (`WidgetBootDto`), anonymous; a switch of language reads it again |
| `GET /api/v1/widgets/captcha` | the captcha's provider and public site key (for the proof of work its puzzle in `proofOfWork`), or nothing |
| `GET /api/v1/widgets/origins/check?origin=` | may the site sign in |
| `GET`, `PUT /api/v1/widgets/consents?origin=` | the signed-in user's own consent for a site |

Section `Coworkee:Widgets`: `PublicUrl` (the API's public address; without it the addresses in `GET /api/v1/widgets`, the snippets and the sign-in redirect come from the request (behind trusted proxies its forwarded scheme and host, without a port), and where there is none, as for the MCP server and jobs, they are relative: `/widgets/cw.js`, which works only on the app's own pages), `BasePath` (`/widgets`), `AppOrigins` (the web app's origins, they count as the app's own), `ClientId` (`widgets`), `AppName` (on the sign-in popup), `Anonymous:PermitLimit` (60) and `Anonymous:OriginPermitLimit` (600). `app.WithWidgets(api)` writes them; it registers the redirect `/widgets/login` whatever `BasePath` says, and sets `AppOrigins:0`, so add own origins from index 1.

## Related

- [IP and domain restrictions](../security/ip-and-domain-restrictions.md)
- [API keys](../security/api-keys.md#publishable-keys)
- [Rate limiting](../security/rate-limiting.md#partitions-and-algorithms)
- [CMS pages](../modules/cms.md#web-components-on-pages)
- [Developer portal](developer-portal.md)
