# Coworkee.Widgets

Blazor widgets as web components: each widget is a custom element that runs on any page, also on other sites, without MudBlazor.Extensions.

```csharp
// the widgets app (Program.cs)
var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.AddCoworkeeWidgets(w => w
    .Add<OrderList>("cw-order-list", o => o.Title("Orders").Emits<OrderSelected>())
    .Add<QuoteForm>("cw-quote", o => o.Anonymous(submitRequires: WidgetAuth.Login))
    .UseJson(WidgetJson.Default));
await builder.Build().RunCoworkeeWidgetsAsync();
```

A widget derives from `CoworkeeWidget`:

```razor
@inherits CoworkeeWidget
<div @ref="Root" class="cw-root cw-order-list">
    @foreach (var order in _orders) { <MudButton OnClick="() => Emit(new OrderSelected(order.Id))">@order.Number</MudButton> }
</div>
```

- `Api`: the app's API with the signed-in user's token or the page's publishable key.
- `Emit(e)` / `On<T>(handler)`: events between widgets of the same `group` and to the page (`cw.on("order-selected", fn)`).
- `IsAnonymous`, `RequireLoginAsync()`, `L["Text"]` (the app's texts), `Culture`, `Theme`.
- `CaptchaTokenAsync()`: before an anonymous write, the token for the header `X-Captcha-Token` (null when no captcha is chosen); the provider's
  widget shows in a dialog over the page.
- `<cw-overlay>` loads theme and texts once and hosts popovers, dialogs and snackbars.
- `WidgetManifestBuilder.Build(registry)` describes the widgets for the loader and the developer portal.
- `AddCoworkeeWidgetComponents` renders the same widgets inside an app; `wwwroot/cw-bus.js` is their event bus there.
- Set `<CoworkeeWidgetsApp>true</CoworkeeWidgetsApp>` in the widgets app: the build writes `wwwroot/widgets.css` (MudBlazor and the
  `CoworkeeWidgetCss` items scoped under `.cw-root`).

Docs: https://fgilde.github.io/CoworkeeLib/
