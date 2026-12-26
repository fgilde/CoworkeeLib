# Replacing components

You can replace every component of the shell with your own: register the replacement, and it renders wherever the original would. You need no fork and no copied layout.

```csharp
builder.Services.ReplaceComponent<CoworkeeUserMenu, MyUserMenu>();
```

```razor title="MyUserMenu.razor"
<MudMenu Icon="@Icons.Material.Outlined.AccountCircle" Color="Color.Inherit">
    <MudMenuItem Href="/profile">Profile</MudMenuItem>
    <MudMenuItem Href="/help">Help</MudMenuItem>
    <MudMenuItem Href="/bff/logout">Sign out</MudMenuItem>
</MudMenu>
```

The replacement receives the parameters the original would get, so it has to declare them (`[Parameter]` properties with the same names). If you want to keep the original and only change a little, derive from it. Replacements that lead back to themselves are rejected at startup.

## Layout parts

The layout is split into parts, so you don't have to replace the whole:

| Component | Part |
|---|---|
| `CoworkeeLayout` | the whole page frame |
| `CoworkeeAppShell` | startup and providers without the chrome, see [A layout of your own](#a-layout-of-your-own) |
| `CoworkeeAppBar` | top bar |
| `CoworkeeBrand` | logo and title in the top bar |
| `CoworkeeNavMenu` | navigation drawer content |
| `CoworkeeNavLink` | a single menu entry |
| `CoworkeeUserMenu` | user menu |
| `NotificationBell` | notifications |
| `ThemeMenu` | theme quick switch with color swatches and the color mode |
| `LanguageMenu` | language switch with flags |
| `AboutDialog` | about dialog |

Pages work the same way: replace `Profile` with your own profile page, and every link to the profile opens yours.

## A layout of your own

Replacing parts is not enough for an app that must not look like the admin app at all, such as a customer portal next to the internal app. In that case write your own layout and put `CoworkeeAppShell` around it. `CoworkeeLayout` itself is just the admin chrome inside this shell. Apart from that chrome, the shell does everything `CoworkeeLayout` does:

- setup check and sign-in redirect (`AllowAnonymous`)
- user preferences, theme, language and head script
- the MudBlazor providers (theme, dialogs, popovers, snackbars)
- the session guard (impersonation ended, signed out elsewhere)
- live settings
- hiding the loading screen

```razor title="AppLayout.razor"
@inherits LayoutComponentBase
<CoworkeeAppShell Theme="PortalTheme.Value" DarkMode="false">
    <div class="portal">
        <PortalSidebar />
        <main>@Body</main>
    </div>
</CoworkeeAppShell>
```

| Parameter | |
|---|---|
| `ChildContent` | your layout; it gets the shell as `context` (`context.Dark`, `context.ToggleDarkAsync()`) |
| `Theme` | a fixed `MudTheme` instead of the tenant's Coworkee theme (Administration, Themes); its custom CSS and logo (favicon) then do not apply |
| `DarkMode` | `true`/`false` fixes the colour mode, `null` (default) follows the user's choice or the system |

Several layouts, for example a main layout and an admin layout, share one shell when they name the same outer layout (`@layout AppLayout`). Theme, providers and the started state then survive a switch between them. Combine this with `Pages.Only()` (below) so that none of the library's pages can be reached in such an app.

## About dialog

The about dialog slides in from the right and renders the sections of `options.About.Sections` in order: `AboutHeader` (logo or monogram, title, version), `AboutCredits` (the libraries with logo and running version), `AboutLinks` (the app's `AboutLinks`) and `AboutFooter` (runtime and gilde.org mark). Sections are plain components, so you can remove, insert or swap them. The credits are a list too.

```csharp
builder.Services.AddCoworkeeClient(baseAddress, options =>
{
    options.About.Sections.Remove(typeof(AboutCredits));
    options.About.Sections.Insert(1, typeof(LicenseSection));
    options.About.Credits.Add(new AboutCredit("MyLib", "https://example.org", Icons.Material.Outlined.Extension, AboutVersion.Of(typeof(MyLib).Assembly)));
});
```

For a completely different dialog, replace it: `builder.Services.ReplaceComponent<AboutDialog, MyAbout>();`. `MyAbout` is an ordinary `MudDialog`.

## Pages of the library

The library's admin pages live under their own prefix: `/cw/admin/users`, `/cw/admin/settings` and so on. `/admin` stays free for your own admin pages, and a library update can never claim an address your app already uses. The other pages (`/files`, `/chat`, `/people/{id}`, `/profile`, `/settings`, `/notifications`, `/assistant`, `/workflows/approvals`, `/search`, `/data/export-schedules`, `/reports`, with CMS pages `/pages/{slug}`) keep their short addresses.

```csharp
builder.Services.AddCoworkeeClient(baseAddress, options =>
{
    options.PagePrefix = "/cw";                        // the default; "" keeps the old /admin/... addresses
    options.Pages.Replace<MyUsers>("users")              // your component at the library's address, with the same parameters
        .Replace("user", "/team/{Id}")                // links and old addresses go to your own page
        .Disable("backups");                            // menu entry and address are gone
});
```

A separate app that must not reach the administration (a customer frontend) keeps only the pages it lists and turns off all others. `Only()` without keys keeps none:

```csharp
options.Pages.Only("profile");   // only the library's profile page; /cw/admin/... and the rest find nothing, their links and menu entries go
options.Pages.Only();            // no library page at all
```

If you leave the library's assembly out of the router's `AdditionalAssemblies` (and out of `AddAdditionalAssemblies` of the host), the catch-all route is gone as well. Then even the address of a kept page finds nothing, and the router shows its `NotFound`.

Old addresses keep working: `/admin/users/…` in a bookmark, a mail or a push notification redirects to the current address. The menu, the command palette and the links between the pages all use the same registry (`CoworkeePages.Href(path)`), so a page you replace or turn off is replaced or gone everywhere. Links from the server (notifications, mails) use the old address, and the client resolves it.

How it works: one catch-all page of the library (`CoworkeePageHost`, route `/{*Path}`) renders the library pages. Pages of your app always take precedence, so your own `/admin/ai` page never clashes with the library. For an unknown address the router's `NotFoundPage` appears if you set one, otherwise a short "Not found." in the layout.

A library page may end its route with a catch-all parameter (`{*Slug}`, the rest of the address with its slashes, e.g. `pages/{*Slug}` of the CMS). Such routes are matched after all others, so `pages/new` of another page never becomes the slug `new`.

Keys: `users`, `user`, `user-fields`, `groups`, `roles`, `role`, `custom-permissions`, `clients`, `scopes`, `api-keys`, `sessions`, `settings`, `sign-in`, `ai-settings`, `ai-tool-calls`, `audit`, `security-log`, `request-log`, `backups`, `data-transfer`, `export-schedules`, `editions`, `languages`, `translations`, `mail-settings`, `mail-templates`, `mail-template`, `mail-campaigns`, `mail-log`, `send-notification`, `retention`, `rate-limits`, `services`, `system-status`, `environment`, `tenants`, `themes`, `header`, `navigation`, `dialog-options`, `webhooks`, `alerts`, `approvals`, `elsa-workflows`, `assistant`, `chat`, `chat-app` (the [chat on its own](../modules/chat.md#the-chat-as-an-app-of-its-own) at `/chat/app`), `person`, `files`, `notifications`, `profile`, `search`, `user-settings`, `developer` (the [developer portal](../web/developer-portal.md) at `/developer` and `/api-docs`; turned off, the entries *Overview*, *Reference* and *SDKs* of the navigation group *API* go too), `web-components` (the web components of the portal at `/developer/web-components`, with the setting *Web component origins* for those who manage settings; its entry in the group *API* shows while the API serves web components), `web-component` (one web component at `/developer/web-components/{tag}`: attributes, live preview, HTML, events), `view` (a page of the server or another site of a navigation entry in a frame inside the layout, `/view?entry=<key>`, see [How an entry opens](client.md#how-an-entry-opens)), and with reporting `reports`, `report`, `report-new`, `report-subscriptions`, `report-data`, with client entities `local-copies`, with dynamic entities `dynamic-list`, `dynamic-record`, `dynamic-schemas`, `dynamic-schema`, `dynamic-value-lists`, `dynamic-mappings`, with external APIs `external-apis`, with CMS pages `cms-page`, `cms-pages`, `cms-page-new`, `cms-page-edit`, with document templates `pdf-templates`, `pdf-template`. With an unknown key the app does not start.

### A people profile of your own

The *Profile* entry of every avatar menu and the `@` mentions of the chat lead to the person page (`/people/{id}`, key `person`). If your app has its own people profile, such as an HR app with employee records, send them there:

```csharp
options.Pages.Replace("person", "/hr/people/{Id}");   // links go to your page; {Id} is the user id
```

Your page receives the user id and looks up its own record. If your page should live at `/people/{id}` itself, give it that route (`@page "/people/{Id:guid}"`): pages of the app take precedence over the library's, and the links stay as they are. `options.Pages.Replace<MyPerson>("person")` renders your component at the library's address instead.

## When to replace and when to contribute

Use the contribution points where they fit: `INavigationContributor` for menu entries, `IAppBarContributor` for the top bar, `NavigationMenuOptions` to hide or order. Replace a component when you need different markup or behavior.
