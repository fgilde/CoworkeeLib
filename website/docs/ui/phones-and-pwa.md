# Phones, installable app and push

You use the Blazor shell on a phone the same way as on a desktop, and the app can be installed like a native one. Users can switch on push notifications per device.

## On a phone

Below 600 px width the layout changes by itself. You don't have to configure anything:

- **App bar**: language, theme, right to left, colour mode and about move into one *More* menu. The user menu shows only the avatar.
- **Navigation**: an overlay that starts closed and closes after each click. The pinned mini strip only exists on wider screens.
- **Data tables**: rows become cards. The empty "drag a column here" zone is hidden (dragging needs a mouse anyway), the search field takes the full width, and facet menus open as a sheet from the bottom. On wider screens the column with the row actions stays visible while you scroll a wide table sideways.
- **Edit forms and side sheets** fill the screen, small dialogs keep a margin. Forms use one column on narrow screens.
- **Page headers** put their buttons below the title.
- **Assistant**: the window covers the whole screen.
- **Touch**: on touch screens icon buttons, menu entries and navigation links are at least 44 px high.
- **Notched phones**: app bar, content, navigation and sheets stay within the safe areas. This needs `viewport-fit=cover` in the viewport tag. The template's `App.razor` has it; add it to older apps:

```html
<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover" />
```

The sign-in pages of the auth server do the same: on a phone the form fills the screen, input fields use 16 px text so that iOS does not zoom in, and links and the *Stay signed in* box are easy to hit.

Your own pages follow these rules too, as long as they use `PageHeader` and `CoworkeeDataTable`. In your own components you get the breakpoint from MudBlazor's `IBrowserViewportService`.

## Installable app

One line in the head of `MyApp.Web/App.razor` turns the app into a Progressive Web App:

```razor title="MyApp.Web/App.razor"
<link rel="icon" href="coworkee-icon.svg" />
<Coworkee.Bff.Pwa.CoworkeePwa />
```

The component links the web manifest and colours the browser's title bar like the app bar of the visitor's theme. `Coworkee.Bff` serves the rest:

| Address | What it is |
|---|---|
| `/manifest.webmanifest` | Name of the app, colours and logo of the tenant's theme (the theme's logo, else the app's icon). |
| `/service-worker.js` | The service worker. Its version depends on the app's static files, so every deployment brings a new one. |
| `/bff/pwa/icon` | The icon: the theme's logo or the configured icon. |
| `/bff/pwa/offline` | The page shown when there is no network, in the user's theme and language. |
| `/bff/pwa/chat.webmanifest`, `/bff/pwa/chat-icon` | The [chat as an app of its own](../modules/chat.md#the-chat-as-an-app-of-its-own): pages below `/chat/app` link this manifest instead, so the chat installs as a second app. |

Name and icon come from the configuration; Aspire sets both from `DisplayName` and `LogoUrl`:

```json title="appsettings.json of the web app"
"Coworkee": { "Bff": { "Pwa": { "Name": "My Shop", "Icon": "/coworkee-icon.svg" } } }
```

`Icon` is listed in the manifest with the size `any`. Some platforms only install an app that has PNG icons of certain sizes (192 and 512 pixels). List those in `Icons`; the manifest then uses them instead. Each one has `Sizes` (default `any`), `Type` (default from the extension) and `Purpose` (`any`, `maskable` or `monochrome`), and only local paths are allowed. If the theme has a logo, that logo is still the icon.

```json
"Pwa": { "Icons": [ { "Src": "/icons/192.png", "Sizes": "192x192" }, { "Src": "/icons/512.png", "Sizes": "512x512", "Purpose": "maskable" } ] }
```

This is what the service worker does:

- It stores a single static file, the offline page, and shows it when a page cannot load without a network. Blazor keeps its framework files in its own cache.
- It handles only page loads of the window, not those of frames. That way a frame's request keeps the browser's Fetch Metadata (`Sec-Fetch-Dest: iframe`). Pages that only answer inside a frame check it, for example the developer portal's *As me* preview (`/bff/widgets/frame`).
- Every other request goes to the network unchanged: sign-in, `/bff`, `/api`, `/odata`, `/hubs`, files and everything that is not a GET. The session cookie, the `X-CSRF` header and antiforgery work as before, and no API response ends up in a cache.
- A new version waits until the user agrees: the app shows *A new version of the app is available* with a *Reload* button.
- When the browser offers the installation, the app shows a hint once per browser, and the user menu keeps an *Install app* entry.

The app registers the worker only on pages that link a manifest, so without the component nothing changes. The template has the option `pwa` (on by default, `coworkee new --pwa false` leaves it out).

## Push notifications

With the Notifications module, every notification can also reach the user's phone or desktop as a push message, even when the app is closed. A click on the message opens the notification's link in the app.

In development, one line in the app host is enough. On the first start it creates a VAPID key pair and stores it in the user secrets of the app host (`Parameters:{name}-push-public-key` and `-push-private-key`):

```csharp title="MyApp.AppHost/AppHost.cs"
var app = builder.AddCoworkeeApp("myapp", options =>
{
    options.UsePush();
});
```

The template adds this line when `pwa` and `notifications` are on. Without Aspire, or in production, give every service with the Notifications module the same pair:

```json
"Coworkee": {
  "Notifications": {
    "Push": { "PublicKey": "<base64url>", "PrivateKey": "<base64url>", "Subject": "mailto:ops@example.com" }
  }
}
```

The public key is the uncompressed P-256 point, the private key the 32-byte scalar, both base64url. `npx web-push generate-vapid-keys` prints a pair in this format. Keep the pair: with a new one, no subscribed device gets messages any more until its user switches push on again. Without `Subject`, the push services get `PublicAppUrl` as the contact. The *App settings* page does not show the pair.

Users switch push on and off per device on the notifications page (or on the *Notifications* tab of the account page). The card there lists their devices, and they can remove old ones. Without keys the card stays hidden.

The API behind it:

| Endpoint | |
|---|---|
| `GET /api/v1/notifications/push` | The public key (null without keys) and the user's devices. |
| `PUT /api/v1/notifications/push` | Saves the browser's subscription (`endpoint`, `p256dh`, `auth`, `device`). If another user signs in on the same browser, the subscription moves to that user. |
| `DELETE /api/v1/notifications/push/{id}` | Removes a device of the user. |

Only `https` addresses of push services on the internet are accepted as endpoints: no IP addresses, no ports, no local host names.

Notifications are delivered by a background job after they have been saved. `INotifier` raises `NotificationCreated` through the outbox, and `PushDeliveryJob` sends title and body in the user's language with the link of the notification. Devices that the push service no longer knows (404 or 410) are removed.

The library encrypts the payload (RFC 8291) and signs the VAPID token (RFC 8292) with .NET's own cryptography, so it needs no extra package. To send through a service of your own, register your `IPushSender`:

```csharp
builder.Services.AddSingleton<IPushSender, MyPushSender>();
```

!!! note "iPhone and iPad"
    Safari delivers push only to apps that have been added to the home screen (*Share*, then *Add to Home Screen*), from iOS 16.4 on.
