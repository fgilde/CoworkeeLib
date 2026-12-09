# Coworkee.Widgets.Testing

bUnit test context for Coworkee widgets.

```csharp
await using var ctx = new WidgetTestContext(w => w.Add<OrderList>("cw-order-list")) { Api = new HttpClient(fakeHandler) { BaseAddress = new("http://app/") } };
var cut = ctx.Render<OrderList>();
cut.Find("button").Click();
ctx.Emitted[0].Name.ShouldBe("order-selected");
await ctx.PublishAsync(new PortSelected("DEHAM"));
ctx.CompleteLogin("Ann", "token");
```

- `Anonymous` (default true): no key; false gives the widgets a publishable key.
- `LoginRequests`, `CompleteLogin`, `RefuseLogin`, `LogoutRequests`: the sign-in without a popup.
- `PushAsync(topic)`, `RealtimeSubscriptions`: realtime messages to signed-in widgets.
- `Culture`, `Theme`: the page's `data-culture` and `data-theme`. Set them, `Api` and `Anonymous` before the first `Render`.

Docs: https://fgilde.github.io/CoworkeeLib/
