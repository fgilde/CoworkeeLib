---
title: "Web components: Blazor widgets on any site"
description: "Web components of a Coworkee app: Blazor components as custom elements on other sites with one script tag, events, the app's theme and texts, publishable keys or the user's sign-in, anonymous use with rate limits and a captcha, CSS isolation and the developer portal page."
---

# Web components

A web component is a Blazor component of the app that runs as a custom element on any page, also on a site that is not the app: a shop, a customer portal, a CMS page, a plain HTML file. One script tag loads the components, and each tag (`<cw-data-table>`, `<myapp-product>`) becomes one of them. The page uses attributes and events to work with it.

The components read the app's API with a publishable key of the site or with the visitor's own sign-in. They use the app's theme and texts, and they keep their look even if the CSS of the page conflicts with theirs.

![A page that is not Coworkee, with aggressive CSS of its own, hosting a data table and a record of the app, light](../assets/screenshots/web-components-hostile-light.webp){ .shot loading=lazy }

There are three packages:

| Package | Where | What |
|---|---|---|
| `Coworkee.Widgets` | the components and the widgets app | `CoworkeeWidget`, the registry, the overlay (theme, texts, popovers), the library components, the CSS build step |
| `Coworkee.Widgets.Server` | the API | serves the widgets app and the loader `cw.js`, the manifest, the preview frame, the popup sign-in, the boot call, `AllowWidgetAnonymous` and the settings *Web components* |
| `Coworkee.Widgets.Testing` | tests | `WidgetTestContext` for bUnit |

In code the names are still `Widget*`; the user interface says *web components*.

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

The API project references both. Its module depends on `CoworkeeWidgetsServerModule` and calls `AddCoworkeeWidgetsHost(WidgetCatalog.Register)`. The app host calls `app.WithWidgets(api)` after `AddWeb` (see [Aspire](../hosting/aspire.md)).

With the samples on, the catalog has the library components and `myapp-product`, a product card that shows the row selected in a `cw-data-table set="Products"` of its group. With the CMS on too, the web client calls `AddCoworkeeCmsWidgets` (see [web components on CMS pages](#web-components-on-cms-pages)).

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
| `Add<T>(tag, options)` | registers `T` as custom element `tag`: ASCII lower case letters, digits and hyphens, a letter first and a hyphen inside, not an SVG or MathML name such as `font-face` (`WidgetRegistry.IsTag`); registering a tag twice throws |
| `Title`, `Group`, `Description` | how the [developer portal](#the-developer-portal-page) and the CMS list the component. Write them in English; they are shown through the app's localization, so add their translations to the app's language files (`MyApp.Contracts/Localization/<culture>.json`). The library's components have theirs in all shipped languages |
| `Anonymous(submitRequires)` | visitors without a key or sign-in may use it too; `submitRequires` (`WidgetAuth.Login`, `WidgetAuth.ApiKey`) says what sending its form needs. Without it a component needs a publishable key or a sign-in |
| `Emits<TEvent>()` | the component sends `TEvent`; the manifest lists its fields |
| `UseJson(context)` | the app's source-generated `JsonSerializerContext` for events and JSON attributes, combined with the library's, so that trimming does not remove them |

`[WidgetEvent("picked")]` on an event record sets the name of the event. Without it, the name is the type name in kebab case (`OrderSelected` → `order-selected`). `[WidgetCssPart("cw-order-list__row")]` on the component lists the classes a page may style.

`[WidgetFormat(...)]` on a string parameter says where its value comes from, so that the [developer portal](#the-developer-portal-page) and the CMS offer a picker instead of a text field:

- `WidgetFormats.ODataSet`: one of the OData sets the user may read.
- `WidgetFormats.ODataColumns + "set"`: properties of the set that the attribute `set` names, picked in order and written comma separated.
- `WidgetFormats.Languages`: languages switched on in the app, by their own names, picked in order and written as comma separated culture codes.

The manifest contains it as `format`. `cw-data-table` and `cw-record` use the first two, `cw-language-switch` the last.

```csharp
[Parameter, WidgetFormat(WidgetFormats.ODataSet)] public string? Set { get; set; }
[Parameter, WidgetFormat(WidgetFormats.ODataColumns + "set")] public string? Columns { get; set; }
```

### What `CoworkeeWidget` offers

| Member | |
|---|---|
| `Group` | the attribute `group`: components of a group exchange events; without the attribute the group is `default` |
| `Root` | the outermost element; events are dispatched from it |
| `Api` | an `HttpClient` for the app's API, with the signed-in user's token or the page's publishable key |
| `Emit(e)` | sends `e` as a DOM event on the element and to the components and page listeners of the group |
| `On<TEvent>(handler)` | calls the handler for `TEvent` of the group, then renders again. Register it in `OnInitialized`, or in `OnInitializedAsync` before its first `await`. The first render happens there and the bus subscribes with it, so registering later throws |
| `IsAnonymous` | true with neither a key nor a sign-in; show the anonymous view then |
| `RequireLoginAsync()` | returns true if the user is signed in, otherwise starts the sign-in. Call it from a click, because the loader opens a popup |
| `OnSessionChangedAsync()` | runs when a user signs in or out, or another user signs in; load your data again there |
| `SubscribeAsync(topic, changed)` | realtime for signed-in users, see [below](#realtime) |
| `CaptchaTokenAsync()` | the token of the web components captcha for an anonymous write, see [anonymous use](#anonymous-use) |
| `L["Text"]` | the app's texts in the page's language |
| `Culture`, `Theme` | the page's `data-culture` (a known culture, else English) and `data-theme` |

The bus starts after the first render, before your `OnAfterRenderAsync`; if you override that method, you don't have to call the base. `<CwAccessError Status="..." />` shows the same line as the library components for a refused key, a 401 or a 403, with a sign-in button.

## Embed on a page

```html
<script src="https://api.myapp.example/widgets/cw.js" data-key="pk_…" data-culture="de" data-theme="auto"></script>

<cw-data-table set="Products" columns="Name,Price" filter="Price gt 5" page-size="5" group="shop"></cw-data-table>
<cw-record set="Products" fields="Name,Price,Description" group="shop"></cw-record>
```

| Script attribute | |
|---|---|
| `data-key` | a [publishable key](#publishable-keys); without one the components are anonymous until the visitor signs in |
| `data-culture` | the language of texts, numbers and dates (`de`, `de-CH`); by default the browser's. A language the visitor chose ([`cw-language-switch`](#library-components), `cw.setCulture`) takes precedence while the app offers it. It is kept in the page's `localStorage` (`cw.culture`) and dropped if the app has switched that language off since |
| `data-theme` | `light` (default), `dark`, `auto` (follows the device), or the name of a built-in theme (`Midnight`, `Ocean`), shown in light mode; the first three use the app's current theme |
| `data-api` | the API's address (http or https), by default the script's origin |

The loader is about 17 KB (6 KB compressed). It reads the manifest, puts a skeleton into every empty component element and starts the widgets app once for all components of the page. It also renders tags that are added later and applies properties that were set before the app ran. A second `cw.js` of the same API is ignored; one of another API logs an error and loads nothing.

**Attributes** are the component's parameters in kebab case (`PageSize` → `page-size`):

- strings, numbers and keys (`Guid`, `product-id="1b4e28ba-…"`) as text; a number or key that cannot be read is left out (null for a nullable parameter);
- booleans by presence: `dense` is true, `dense="false"` false; an attribute that is missing keeps the component's default;
- enums by name (`sort="price"`, case does not matter);
- everything else as JSON (`columns='["Name","Price"]'`); malformed JSON sets the parameter to null and the element gets `cw-error="<attribute>"` until a valid value replaces it.

If you change an attribute at runtime, only that parameter is updated. If you remove it, the manifest's default applies again.

**Events** reach the page in two ways:

```js
// a DOM event on the element (bubbles, crosses shadow roots)
document.querySelector('cw-data-table').addEventListener('row-selected', e => console.log(e.detail.id));

// the bus of a group: listen, and drive the components like they drive each other
const off = cw.on('row-selected', detail => showOrder(detail.id), 'shop');
cw.emit('row-selected', { set: 'Products', id: '42', row: {} }, 'shop');
off();
```

`cw-rendered` fires on each element when its component has rendered for the first time. `cw.ready` resolves once the components have started. It rejects if the start fails, and names the file if one did not load (the manifest, `blazor.webassembly.js` or a script of the app): `cw.ready.catch(e => showFallback(e.message))`.

**Sign-in from the page**: Call `cw.login()` from a click, because the browser only opens a popup after a user gesture. It resolves with `{ name }` and rejects if the user closes the window or denies, or if the site may not sign in. `cw.login({ silent: true })` renews without asking, and `cw.logout()` signs out. The components follow both.

**Language from the page**: `cw.setCulture('de')` switches every component of the page without a reload. The components load the texts of the language and render again, with numbers and dates in its format. Only languages switched on in the app are accepted, in the form the app has them (`de-AT` finds `de`); any other rejects the promise and changes nothing.

The choice is kept in the page's `localStorage` and takes precedence over `data-culture` on the next load, as long as the app still offers it (otherwise it is removed and `data-culture` applies). `cw-culture-changed` fires on the document with `{ culture }`, also when `cw-language-switch` changed the language. If you call `cw.setCulture` before the components have started, they start in that language.

A site with a URL per language (`/de/…`, `/en/…`) listens to the event and navigates. The stored choice then matches the page the visitor lands on:

```js
document.addEventListener('cw-culture-changed', e => document.documentElement.lang = e.detail.culture);
languageButton.onclick = () => cw.setCulture('fr');   // resolves when the components show the new texts
// a site with a URL per language
document.addEventListener('cw-culture-changed', e => location.assign(`/${e.detail.culture}/`));
```

## Sign-in and access

A component can read data in one of three ways.

### Anonymous use

A component registered with `Anonymous()` works without a key or sign-in. It starts with one public call, `GET /api/v1/widgets/boot` (theme and texts), and only reads endpoints the app opens for it:

```csharp
app.MapCoworkeeApi("/api/v1/quotes")
   .MapPost("/", (QuoteRequest r, IDispatcher d, CancellationToken ct) => d.SendAsync(new RequestQuote(r), ct).ToHttpResult())
   .AllowWidgetAnonymous(captcha: true);
```

`AllowWidgetAnonymous` does the following:

- It allows anonymous callers and applies the CORS policy of the web components.
- It applies the rate limits `widgets` (60 a minute per IP address) and `widgetsOrigin` (600 a minute per site).
- It answers `403` with `widgets.origin_refused` for a site that may not use anonymous components, and with `widgets.address_refused` for an address outside the setting *Allowed IP ranges*.

Callers with a key or a token skip the site and address checks; the rules of their key apply. A request without an `Origin` header (not from a browser) passes the site check, but the IP ranges and rate limits still apply.

With `captcha: true` the endpoint also requires a captcha token in the header `X-Captcha-Token`. The captcha is the one chosen as *Captcha on web components* on the page Sign-in (setting `Captcha.Widgets`, off by default). A refused token gets a `400 captcha_failed`. The component asks for the token right before the write:

```csharp
var token = await CaptchaTokenAsync();   // null: no captcha chosen, closed, or refused
var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/quotes") { Content = JsonContent.Create(quote, MyJson.Default.QuoteRequest) };
if (token is not null) request.Headers.Add(WidgetCaptchaDto.Header, token);
using var response = await Api.SendAsync(request);
```

The provider's widget opens in a dialog over the page. The captcha providers are external services, see [Captcha](../security/captcha.md). The exception is the self-hosted [proof of work](../security/captcha.md#proof-of-work): the browser solves a puzzle in the dialog, and nothing is loaded from a third party.

### Publishable keys

Every visitor can read a publishable key (`pk_` and 64 hex characters) in the page, so it is limited by design:

- It only works from the origins listed on it.
- It only has the app's view permissions, and no permission of the library unless the app opts it in.
- It only reaches the app's endpoints, the OData sets and the web component endpoints. Requests without a permission check refuse it.

Users with `ApiKeys.CreatePublishable` create one in *My profile › API keys* with the kind *Publishable*, see [API keys](../security/api-keys.md#publishable-keys). Put it into the script's `data-key`; the components then send it with every call.

!!! warning "Check what a key reaches"
    Every endpoint a publishable key reaches runs as the key's owner, for anyone who copies the key from the page. The key adds no check to endpoints that do not dispatch a request, to MVC actions, and to handlers that return the results of inner requests without a permission. Guard these, or refuse `ICurrentUser.IsPublishableKey`. See [What a publishable key reaches runs as its owner](../security/api-keys.md#publishable-keys).

![The API keys of the profile with a publishable key: kind, sites, allowed IP ranges and the copy button, dark](../assets/screenshots/web-components-keys-dark.webp){ .shot loading=lazy }

### The user's sign-in

A component that shows personal data of the visitor (orders, settings) needs a sign-in, which opens in a popup. It starts with `RequireLoginAsync()` from a click, with `cw-sign-in`, or with `cw.login()` from the page.

1. The popup (`/widgets/login`, next to `cw.js`) asks the API whether the site may sign in. The site must be one of *Web component origins*, a site of an active publishable key of any tenant (whose owner and organisation are active), or the app's own. Otherwise the popup says *This site may not sign in to {app}* and stops. Note that a user of one tenant with `ApiKeys.CreatePublishable` can thereby allow a site for the users of every tenant. What protects those users is their own consent in step 3.
2. It signs in with code and PKCE at the auth server (public client `widgets`), first without a prompt, then with the sign-in page in the same window.
3. The first time per site it asks *{site} wants to use {app} as {user}* with *Allow* and *Deny*. The consent is stored for this user only. Nobody can consent for others, not even an administrator. Users see the sites they allowed in their profile under *Sites you allowed* and can revoke them there. A revoked site asks again at the next sign-in.
4. It sends the token only to that site's window and closes.

The site then holds the user's normal API token, in memory only, and the components act with the user's permissions. The consent text says exactly that. A sign-out (`cw.logout()`) drops the token. The popup sends `frame-ancestors 'none'`, so no page can put it into a frame and trick the user into clicking.

### Realtime

When a user is signed in, components reload when data changes, just as the app's pages do:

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

`SubscribeAsync` returns null without a sign-in, or if the host offers no realtime or the hub cannot be reached. A sign-out drops every topic, so subscribe again in `OnSessionChangedAsync`. A connection with a publishable key can only follow `type:` and `entity:` topics.

Through the loader, the components open a WebSocket to the hub with the token in the query (`access_token`, read only on the hub's path). The token is then part of request URLs, so keep `access_token` out of proxy and access logs. The SignalR assemblies are downloaded with the first subscription.

If your app sets `JwtBearerOptions.EventsType`, it replaces the events that Coworkee adds. It then has to read `access_token` for `/hubs/realtime` itself.

## Web component origins

You find these global settings under *Administration → Settings*, group *Web components*, or at the bottom of the page *Web components* of the developer portal (permission `Settings.Manage`):

| Setting | |
|---|---|
| **Web component origins** (`Widgets.Origins`) | the sites that may embed the components and sign in, one per line (`https://shop.example.com`) |
| **Only listed origins** (`Widgets.OnlyListedOrigins`) | off (default): anonymous components work on every site. On: only on the listed sites, the sites of active publishable keys and the app's own |
| **Allowed IP ranges** (`Widgets.AllowedIpRanges`) | the networks that may use anonymous components; empty: every address. See [IP and domain restrictions](../security/ip-and-domain-restrictions.md) |

CORS follows the settings and the sites of active publishable keys at once, without a restart. For *Only listed origins*, the sites of the publishable keys of all tenants count, because a browser's preflight contains no key. CORS itself opens no data: the key is checked on every request.

*Allowed IP ranges* does not apply to calls made with a publishable key; the key's own ranges do. The app's own origin is recognised by scheme and host, the port is not compared. The module builds the policy `WidgetCors.Anonymous`; if the app registers a policy with the same name, it is not used.

## Theme and the page's CSS

The overlay (`<cw-overlay>`, added by the loader) loads the theme and the texts once and hosts the popovers, dialogs and snackbars of all components. The root of each component has the theme as MudBlazor variables. To restyle the components, a page sets a few variables on `.cw-root` or on one component:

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

The CSS parts of each component (`cw-data-table__row`, `cw-record__label`) are stable class names. The isolation has limits: a page rule with an ID selector or `!important` can still affect the components, and MudBlazor's popover script applies to the whole page.

![The developer portal's detail page of cw-data-table: properties, preview with the hostile CSS switch, snippet, events and CSS hooks, dark](../assets/screenshots/web-components-detail-dark.webp){ .shot loading=lazy }

### The CSS build step

The widgets app writes `wwwroot/css/widgets.css` on build, without Node. The file contains a guard (`.cw-root{all:initial…}`), MudBlazor's stylesheet and the app's own component CSS. Every selector is scoped under `.cw-root`, and `rem` is converted to `px`, so the page's root font size cannot shrink the components. Add the app's stylesheets as items of the widgets app:

```xml title="MyApp.Widgets/MyApp.Widgets.csproj"
<ItemGroup>
  <CoworkeeWidgetCss Include="wwwroot/app-widgets.css" />
</ItemGroup>
```

CSS isolation files (`.razor.css`) are not loaded. Put component styles into these stylesheets instead. The manifest refers to MudBlazor's script with a path from the root (`/_content/MudBlazor/MudBlazor.min.js`), so the API must serve the packages' files there. In the hosted setup, `MapStaticAssets` of the API does that.

## Size and language

A cold load of the sample (library components, a picker, a list with a popover) is **2,887 KB brotli**. The end-to-end tests enforce a budget of 3,000 KB. A second visit comes from the browser cache. Two package properties of the widgets app keep the size down, both on by default:

| Property | |
|---|---|
| `CoworkeeWidgetsLazySignalR` | the SignalR assemblies are downloaded with the first realtime subscription, so a page whose visitors never sign in does not load them. Some are general assemblies (`System.Threading.Channels`, `System.Net.WebSockets`, `System.Net.WebSockets.Client`, `System.Net.ServerSentEvents`, `Microsoft.Extensions.Features`): a component that uses one of them before a sign-in fails with a missing assembly. With `false`, all of them load at the start (about 145 KB more) |
| `CoworkeeWidgetsTrimContracts` | trims `Coworkee.Contracts` to what the components use. Set `false` if a component reaches its types through reflection instead of source-generated JSON (about 270 KB more) |

The widgets app ships ICU (`InvariantGlobalization` false), because components format dates, numbers and units in the page's language. The runtime loads the ICU shard of the browser's language (EFIGS for English, French, Italian, German and Spanish). If your components show no culture-dependent values, you can set `<InvariantGlobalization>true</InvariantGlobalization>`. This saves about 600 KB, and every value is then shown in the invariant format.

If the language is switched at runtime (`cw.setCulture`) to one from another shard (Japanese after English), its texts show at once. Numbers and dates follow from the next load.

## Library components

`w.AddLibraryWidgets()` (namespace `Coworkee.Widgets.Library`) registers four:

| Tag | Attributes | Events | CSS parts |
|---|---|---|---|
| `cw-data-table` | `set` (required, an OData set), `columns` (comma separated; empty: every column), `filter` (`$filter`), `order-by` (`$orderby`), `page-size` (10), `dense`, `title` | `row-selected` (`set`, `id`, `row`) | `cw-data-table__title`, `__row`, `__pager` |
| `cw-record` | `set` (required), `id`, `fields` (comma separated), `hide-empty-values`, `layout` (`List`, `Grid`, `Groups`, `Tabs`), `groups` | | `cw-record__field`, `__label`, `__value`, `__grid`, `__groups`, `__group`, `__tabs`, `__tab` |
| `cw-sign-in` (anonymous) | `text` (default *Sign in*), `outlined` | `signed-in` (`name`) | `cw-sign-in__button` |
| `cw-language-switch` (anonymous) | `languages` (culture codes in their order, e.g. `de,en,fr`; empty: all), `outlined` | `culture-changed` (`culture`) | `cw-language-switch__button` |

The table reads a page at a time and sorts when you click a header. It emits `row-selected` with the row's `Id`, which is read even if it is not a column. The record component shows one record, and then the row that a table of its group and set selects. Both need a publishable key or a sign-in, and both reload live for signed-in users. A text key that consists only of digits is sent to OData as a number.

If the API does not know the set (404), the component shows *There is no data set …*. If the API refuses a column, filter or order (400), it shows *The data set … has no such column, or the filter or order is not valid*. For other failures it shows *The data could not be loaded*.

The language switch is a menu of the languages switched on in the app (*Administration → Languages*; the boot call returns them). Each language has its own name, and the current one is checked. `languages` narrows and orders them: only codes that are switched on show, and a code finds another form of the same language (`de` finds `de-DE`). With fewer than two languages to choose from, it renders nothing, like the app's own language menu.

A choice emits `culture-changed` and then switches every component of the page through `cw.setCulture` (the choice is kept, there is no reload, and `cw-culture-changed` fires on the document):

```html
<cw-language-switch languages="de,en,fr"></cw-language-switch>
```

![The language switch with its menu open on a foreign page, light](../assets/screenshots/web-components-language-switch-light.webp){ .shot loading=lazy }

Inside the app (a [CMS page](#web-components-on-cms-pages)), the same tag switches the app's language, as its language menu does. The choice is kept on the device and, when signed in, saved as the user's setting. The page then loads again in the new language, with its [translation](../modules/cms.md#languages) if it has one. A component of your own reads and switches the language through `IWidgetLanguages` (`Languages`, `Culture`, `UseAsync`, `Changed`). Every `CoworkeeWidget` renders again after a switch.

### Record layouts

`cw-record` has four layouts:

- `layout="List"` (the default) shows the fields one below the other.
- `layout="Grid"` puts them in cards, two per row on a wide screen.
- `layout="Groups"` shows an expansion panel per group.
- `layout="Tabs"` shows a tab per group.

You define the groups in `groups`, written as `Group A:Name,Price;Group B:Notes`. Columns that the record does not show are ignored, a column in two groups stays in the first, and the remaining fields follow in a last group *Other*. Without `groups` there is one group *Details*; `List` and `Grid` ignore `groups`. If a name or column contains `:` `;` `,` or `\`, put a backslash before it (`\:`). Groups with the same name are merged, and a name without a colon is a group without columns.

`fields` still chooses and orders the fields. `hide-empty-values` leaves out fields without a value (empty text, no entries), including their label.

```html
<cw-record set="Products" id="7" layout="Tabs" hide-empty-values
           groups="Basics:Name,Price;Logistics:Weight,Stock"></cw-record>
```

In the developer portal and the CMS dialog, you edit `groups` in a small builder: a name and the set's columns per group, with add and remove.

## Web components on CMS pages

HTML pages of the [CMS](../modules/cms.md#web-components-on-pages) render the registered tags as real components inside the app, with the app's own sign-in and realtime. An editor writes `<cw-data-table set="Products"></cw-data-table>` or uses *Insert web component*. The web client needs:

```csharp
builder.Services.AddCoworkeeCms(baseAddress);
builder.Services.AddCoworkeeCmsWidgets(baseAddress, WidgetCatalog.Register);   // with a reference to MyApp.Widgets.Components
```

![A CMS page with a data table and a record of the samples, rendered inside the app, light](../assets/screenshots/web-components-cms-page-light.webp){ .shot loading=lazy }

## The developer portal page

The [developer portal](developer-portal.md) lists the components at `/developer/web-components` (entry *Web components* of the navigation group API, shown while the API serves components). There is a card for each, grouped by `Group`, with the tag, the description, who may use it and *Configure*.

![The list of web components in the developer portal, grouped, with their access chips, light](../assets/screenshots/web-components-list-light.webp){ .shot loading=lazy }

On the detail page (`/developer/web-components/{tag}`) you can:

- edit the attributes in a form
- see the component live in a sandboxed frame, with switches for theme, language, a publishable key of the user and *Hostile CSS* (an aggressive stylesheet that tests the isolation)
- copy the HTML snippet, which contains only the changed attributes
- follow the events the component sends, and look up the CSS hooks

The page keys are `web-components` and `web-component`.

You pick the set and the columns of `cw-data-table` and `cw-record` from a list, like every parameter with a [`WidgetFormat`](#register-a-component). The sets are those the user may read. The columns are the properties of that set that `$select` accepts, without those hidden from the user. A value that is no longer offered stays chosen; another set clears the columns. The `languages` of `cw-language-switch` are picked the same way from the app's languages. `filter` and `order-by` stay text fields.

The preview runs in one of two modes:

| Mode | |
|---|---|
| *As me* (default when signed in) | the component runs with the user's sign-in and shows what that user may see. The details are below |
| *External site* | as on a foreign site: the frame is on the widgets' address, without a session, with the chosen publishable key or none |

In the mode *As me*, the app's backend serves the frame page on the app's own origin (`GET /bff/widgets/frame`, forwarded to `/widgets/frame?bff=1` without the session). It only works inside a frame of the app's own pages. Without `Sec-Fetch-Dest: iframe` and `Sec-Fetch-Site: same-origin` it answers 400, so another site cannot open it top level or as a popup. Browsers send these headers only to https and localhost.

The component calls the API through the backend's forwarders with the session cookie and the `X-CSRF` header, as the app itself does. No token reaches a script, the backend's rules (CSRF check, sign-out after a 401, impersonation) apply unchanged, and the loader's popup sign-in is off. The runtime files still come from the widgets' address. The user is the backend's (`/bff/user`).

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
| `Languages`, `CultureSwitches` | the languages switched on (default English and German) and the switches the components made, in order; the components render again after each switch |

Dispose the context with `await using`. The library's own end-to-end tests run the loader in Chromium on a foreign origin with a hostile stylesheet.

## Endpoints

| Endpoint | |
|---|---|
| `GET /widgets/cw.js`, `GET /widgets/manifest.json` | the loader and the components with their attributes, events and CSS parts (any origin) |
| `GET /widgets/_framework/…`, `GET /_content/…` | the files of the widgets app; every answer has `Access-Control-Allow-Origin: *`, even without an `Origin` in the request, because the browser uses its cached copy of a fingerprinted file for every page of the same site. The *As me* frame asks with `?cw-cors=1` and so has its own cache entry; it never gets copies that were cached without the header (up to 0.1.54) |
| `GET /widgets/frame?tag=&attrs=&key=&theme=&culture=&hostile=1&events=&bff=1` | the preview page of one component; only the app's own pages may frame it; `bff=1` (served by the backend at `/bff/widgets/frame`) calls the API through the app's backend with its cookie, without key or token |
| `GET /widgets/login?origin=&key=&silent=&culture=` | the popup sign-in |
| `GET /api/v1/widgets?columns=true` | base address, manifest and the OData sets the caller may read, with their entity types (`WidgetsInfoDto`; an anonymous caller gets only sets without a permission); with `columns=true` also the properties of each set that `$select` accepts from the caller (`Columns`) |
| `GET /api/v1/widgets/boot?culture=&theme=` | theme, texts and the languages switched on (`WidgetBootDto`), anonymous; a switch of language reads it again |
| `GET /api/v1/widgets/captcha` | the captcha's provider and public site key (for the proof of work its puzzle in `proofOfWork`), or nothing |
| `GET /api/v1/widgets/origins/check?origin=` | whether the site may sign in |
| `GET`, `PUT /api/v1/widgets/consents?origin=` | the signed-in user's own consent for a site |

Settings in the section `Coworkee:Widgets`:

| Key | |
|---|---|
| `PublicUrl` | the API's public address, see below |
| `BasePath` | `/widgets` by default |
| `AppOrigins` | the web app's origins; they count as the app's own |
| `ClientId` | `widgets` by default |
| `AppName` | the app's name on the sign-in popup |
| `Anonymous:PermitLimit` | 60 by default |
| `Anonymous:OriginPermitLimit` | 600 by default |

Without `PublicUrl`, the addresses in `GET /api/v1/widgets`, the snippets and the sign-in redirect come from the request (behind trusted proxies, its forwarded scheme and host, without a port). Where there is no request, as for the MCP server and jobs, they are relative: `/widgets/cw.js`, which works only on the app's own pages.

`app.WithWidgets(api)` writes these settings. It registers the redirect `/widgets/login` whatever `BasePath` says, and it sets `AppOrigins:0`, so add your own origins from index 1.

## Related

- [IP and domain restrictions](../security/ip-and-domain-restrictions.md)
- [API keys](../security/api-keys.md#publishable-keys)
- [Rate limiting](../security/rate-limiting.md#partitions-and-algorithms)
- [CMS pages](../modules/cms.md#web-components-on-pages)
- [Developer portal](developer-portal.md)
