# Coworkee.Widgets

Web components from Blazor: each component (code name widget) is a custom element that runs on any page, also on other sites, without MudBlazor.Extensions.

```csharp
// the widgets app (Program.cs)
var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.AddCoworkeeWidgets(w => w
    .Add<OrderList>("cw-order-list", o => o.Title("Orders").Emits<OrderSelected>())
    .Add<QuoteForm>("cw-quote", o => o.Anonymous(submitRequires: WidgetAuth.Login))
    .UseJson(WidgetJson.Default));
await builder.Build().RunCoworkeeWidgetsAsync();
```

A web component derives from `CoworkeeWidget`:

```razor
@inherits CoworkeeWidget
<div @ref="Root" class="cw-root cw-order-list">
    @foreach (var order in _orders) { <MudButton OnClick="() => Emit(new OrderSelected(order.Id))">@order.Number</MudButton> }
</div>
```

- `Api`: the app's API with the signed-in user's token or the page's publishable key.
- `Emit(e)` / `On<T>(handler)`: events between web components of the same `group` and to the page (`cw.on("order-selected", fn)`).
- `IsAnonymous`, `RequireLoginAsync()`, `L["Text"]` (the app's texts), `Culture`, `Theme`.
- `SubscribeAsync(topic, changed)`: realtime for signed-in web components through the app's hub (`IWidgetRealtime`), e.g.
  `RealtimeTopics.Type("Order")`; null without a sign-in. `OnSessionChangedAsync()` runs when the user signs in or out.
- `CaptchaTokenAsync()`: before an anonymous write, the token for the header `X-Captcha-Token` (null when no captcha is chosen); the provider's
  widget shows in a dialog over the page.
- `<CwAccessError Status="..." />`: the line for a refused key, 401 or 403 with a sign-in, as the library components show it.
- `<cw-overlay>` loads theme and texts once and hosts popovers, dialogs and snackbars.
- `WidgetManifestBuilder.Build(registry)` describes the web components for the loader and the developer portal.
- `AddCoworkeeWidgetComponents` renders the same web components inside an app (CMS pages); `wwwroot/cw-bus.js` is their event bus and captcha there (`wwwroot/cw-captcha.js`, the same dialog and solver the API inlines into `cw.js`).
- Set `<CoworkeeWidgetsApp>true</CoworkeeWidgetsApp>` in the widgets app: the build writes `wwwroot/css/widgets.css` (MudBlazor and the
  `CoworkeeWidgetCss` items scoped under `.cw-root`). The sample's cold load is 2,887 KB brotli (budget 3,000 KB), with two size settings on by default:
  - `CoworkeeWidgetsLazySignalR` marks the assemblies SignalR needs as lazy: they download with the first realtime subscription of a signed-in
    user. Some are general assemblies (`System.Threading.Channels`, `System.Net.WebSockets`, `System.Net.WebSockets.Client`,
    `System.Net.ServerSentEvents`, `Microsoft.Extensions.Features`). A component that uses one of them before a sign-in fails at run time with a
    missing assembly: set `<CoworkeeWidgetsLazySignalR>false</CoworkeeWidgetsLazySignalR>`, and all of them load at start (about 145 KB more).
  - `CoworkeeWidgetsTrimContracts` trims `Coworkee.Contracts` to what the web components use. A component that reaches its types through reflection
    (not through source-generated JSON) sets `<CoworkeeWidgetsTrimContracts>false</CoworkeeWidgetsTrimContracts>` (about 270 KB more).

Library components (`w.AddLibraryWidgets()`, namespace `Coworkee.Widgets.Library`):

```html
<cw-sign-in></cw-sign-in>
<cw-data-table set="Products" columns="Name,Price" filter="Price gt 5" group="shop"></cw-data-table>
<cw-record set="Products" fields="Name,Price" group="shop"></cw-record>
```

- `cw-data-table`: an OData set a page at a time, sortable; a click emits `row-selected` (`RowSelected` with the row's `Id`, read
  even when it is not a column); signed in, it reloads when the set's rows change.
- `cw-record`: one record (`id`), then the row a table of its group selects.
- `cw-sign-in`: the popup sign-in (`signed-in`), then the user's name and a sign-out.

Part of [Coworkee](https://framework.coworkee.de/), a modular application framework for .NET 10, Blazor and Aspire. Start a new app with web components from the CLI:

```bash
dotnet tool install -g Coworkee.Cli
coworkee new MyApp --widgets true
```

Or add the package to an existing one:

```bash
dotnet add package Coworkee.Widgets
```

## Documentation

- [Web components](https://framework.coworkee.de/web/web-components/)
- [IP and domain restrictions](https://framework.coworkee.de/security/ip-and-domain-restrictions/)
- [All packages](https://framework.coworkee.de/reference/packages/)
- [Getting started](https://framework.coworkee.de/getting-started/installation/)

Source: [github.com/fgilde/CoworkeeLib](https://github.com/fgilde/CoworkeeLib) · License: MIT
