# Coworkee.Widgets.Testing

bUnit test context for Coworkee web components (`CoworkeeWidget`).

```csharp
await using var ctx = new WidgetTestContext(w => w.Add<OrderList>("cw-order-list")) { Api = new HttpClient(fakeHandler) { BaseAddress = new("http://app/") } };
var cut = ctx.Render<OrderList>();
cut.Find("button").Click();
ctx.Emitted[0].Name.ShouldBe("order-selected");
await ctx.PublishAsync(new PortSelected("DEHAM"));
ctx.CompleteLogin("Ann", "token");
```

- `Anonymous` (default true): no key; false gives the components a publishable key.
- `LoginRequests`, `CompleteLogin`, `RefuseLogin`, `LogoutRequests`: the sign-in without a popup.
- `PushAsync(topic)`, `RealtimeSubscriptions`: realtime messages to signed-in components.
- `Culture`, `Theme`: the page's `data-culture` and `data-theme`. Set them, `Api` and `Anonymous` before the first `Render`.

Part of [Coworkee](https://framework.coworkee.de/), a modular application framework for .NET 10, Blazor and Aspire. Start a new app with web components from the CLI:

```bash
dotnet tool install -g Coworkee.Cli
coworkee new MyApp --widgets true
```

Or add the package to an existing one:

```bash
dotnet add package Coworkee.Widgets.Testing
```

## Documentation

- [Web components](https://framework.coworkee.de/web/web-components/)
- [IP and domain restrictions](https://framework.coworkee.de/security/ip-and-domain-restrictions/)
- [All packages](https://framework.coworkee.de/reference/packages/)
- [Getting started](https://framework.coworkee.de/getting-started/installation/)

Source: [github.com/fgilde/CoworkeeLib](https://github.com/fgilde/CoworkeeLib) · License: MIT
