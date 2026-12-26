# Theming

Themes are stored as data: palettes for light and dark mode, typography, border radius, drawer width and app bar height, shadows, logo, custom CSS, and the app's own options. Twenty-one built-in themes ship with the package (see [Built-in themes](#built-in-themes)). Besides their colors, they differ in fonts, radius, navigation width and behavior.

![Theme selection in the user settings](../assets/screenshots/themes.png){ .shot }

`Coworkee.Theming` (`CoworkeeThemingModule`, depends on the settings module) stores the themes in `cw.Themes` and seeds the built-in ones. Every app from the template has it. The client side (`ThemeService`, the editor, the theme picker) comes with `AddCoworkeeClient`.

## Managing themes

- *Administration > User interface > Themes* (`/cw/admin/themes`, permission `Themes.Manage`) shows a tile per theme: light and dark colors, name, published state, *Edit*, *Make default* and *Delete* (own themes only, after a confirmation).
    - *Edit* and *New theme* open a `MudExThemeEdit` with a live preview for the app's theme class (`CoworkeeTheme` unless the app has [its own](#the-apps-own-theme-class)). A new theme starts from one of the existing themes.
    - The switch *Users can choose it* decides at once whether users may pick the theme. Every tile has it, also those of built-in themes.
    - Saving a built-in theme changes it for the tenant. It keeps its name and id, so defaults and the users' choices stay. The tile then shows *changed* and a button that resets it to the built-in look. Built-in themes cannot be deleted.
- Everyone can choose the built-in themes and the *published* ones. The tenant default applies until a user picks another theme (and light, dark or system mode) in the account settings or from the palette in the app bar.
- `CoworkeeTheme` derives from `MudTheme` and adds the options below. All of them are fields in the editor.
    - `ShowLogoInNav`, `ShowLogoInAppBar`: where the logo is shown. It keeps its proportions and takes the height of its place.
    - `ShowAppNameInAppBar` and `ShowAppNameInNav`: the app's name next to the logo in the app bar, and at the head of a navigation beside the app bar
    - `ShowNavFilter`, `CanPinNav`, `CanChangeNavExpandMode`, `NavSingleExpand` (until the user chooses)
    - `NavMiniMode`: the pinned, narrow navigation. `Links` shows every link as an icon; `GroupsOnClick`/`GroupsOnHover` show the first level, with the links of a group in a menu next to it.
    - `NavMiniDividers`: lines between the groups in `Links` mode
    - `NavBesideAppBar`: the navigation has the full height beside the app bar, with the app's name and menu button in its head, as in LeptonX
    - `Dense`, `StripedTables`, `IsPublished`, `Logo`
    - `SignInDesign`: the key of the [sign-in design](../security/sign-in-pages.md#designs-per-theme) the theme shows. The editor offers the named designs in a select; empty is the default design.
    - `CustomCss`: a stylesheet for the whole app, rendered after the theme
- `CustomCss` is edited with the CssRulesEditor. In *Rules* mode you see a list of rules (a selector and a style editor each, with move and delete buttons) and *Add rule*. In *Raw* mode you edit the whole stylesheet in a Monaco code editor (also full screen). At-rules, comments and nested CSS stay raw blocks in the rules list. The mode is remembered per browser. Saving from the rules list normalizes the CSS (one declaration per line); an empty stylesheet is stored as no value. You can also use CssRulesEditor on its own (Value, ValueChanged, Label, HelperText, ReadOnly).
- `CoworkeeLayout` adds a few rules for MudBlazor components to every app: tab badges (`MudTabPanel.BadgeData`) are placed inline after the tab text, so counts longer than one digit show in full and do not run into the next tab. Override the rules in `CustomCss` or the app's stylesheet (`.mud-tab .mud-tab-badge .mud-badge-wrapper`, `.mud-tab .mud-tab-badge .mud-badge`).
- `Dense` (on by default) makes the whole UI compact: tables, lists, menus, tree views, alerts, expansion panels and checkboxes render `Dense`, inputs and selects use `Margin.Dense`, chips `Size.Small`. Forms (`MudExObjectEdit`) and the navigation menu keep their normal size. Themes saved with the former `DenseTables` option keep their value.
- The library's components inherit `CoworkeeComponentBase`, which receives the theme's `Density` as cascading value (`Density.Dense`, `Density.Margin`, `Density.Size`). Your own components can do the same with `@inherits CoworkeeComponentBase` or `[CascadingParameter] Density Density { get; set; } = Density.Default;`. If a model has its own `IObjectMetaConfiguration<T>`, it replaces the dense object edit configuration for that model.
- `Logo` is SVG markup or an image data URL (PNG, JPEG, WebP or SVG, at most 512 KB; SVG is rejected when it contains scripts, event handlers or embedded documents). The editor shows it with `ThemeLogoEdit`: a preview, *Choose logo* (upload, the configured cloud drives, or *Choose from files* with the app's files) and *Use app logo*. Raster images larger than 512 px are shrunk in the browser first. The logo appears in the app bar, the navigation, setup, the about dialog and the account pages, and is the favicon while it is set.
- Without a theme logo, the app's own logo is shown: `options.AppLogo = "logo.svg"` in `AddCoworkeeClient` (`Coworkee:Auth:LogoUrl` for the account pages).
- On the server `ThemeLogo.TryRead(theme.Logo, out var bytes, out var contentType)` (`Coworkee.Contracts.Theming`) turns either form into bytes and content type, for example to write the logo to a file.
- Setup offers the theme as one of its steps.
- The auth server's account pages use the colors, font and logo of the theme the browser used last, or else of the default theme. You set their layout, media and texts on the page *Administration > Identity > Sign-in* (the Themes page links there). There is a default design, and there are named designs that a theme can choose with `SignInDesign`, see [Sign-in pages and designs](../security/sign-in-pages.md#designs-per-theme).
- The theme editor's fields come from MudEx object edit metadata. The library's `CoworkeeThemeEditMeta<TTheme>` configures the `Logo` and `CustomCss` fields.
- `ThemeService` in the client applies a theme at runtime (`Apply`, `Preview`, `SetMode`).

### The app's own theme class

An app keeps its own look settings in a class derived from `CoworkeeTheme`. You register it together with its editor configuration after `AddCoworkeeClient`. New apps get both from the template: `Theming/MyAppTheme.cs` (empty) and `ObjectEdit/MyAppThemeEditMeta.cs` in the client project.

```csharp
builder.Services.AddCoworkeeTheme<MyAppTheme, MyAppThemeEditMeta>();

public class MyAppTheme : CoworkeeTheme
{
    public bool ShowMapLegend { get; set; } = true;
}

public class MyAppThemeEditMeta(CoworkeeLocalizer l) : CoworkeeThemeEditMeta<MyAppTheme>(l)
{
    public override async Task ConfigureAsync(ObjectEditMeta<MyAppTheme> meta)
    {
        await base.ConfigureAsync(meta); // logo and custom CSS
        meta.Property(t => t.ShowMapLegend).WithLabel(L["Map legend"]);
    }
}
```

- Every theme is then a `MyAppTheme`: `ThemeService.Theme` (also the built-in default before a theme loads), the tiles and the editor of the Themes page, and new themes. Read it with `(MyAppTheme)ThemeService.Theme`.
- The class's properties are fields of the theme editor, also in its simple mode. They are stored in the theme's options next to `Dense` and the others. A theme that was saved before a property existed gets the class's default. Supported types: `string`, `string[]`, `bool`, `int`, `double`, enums, `MudColor`, their nullable forms and classes of those.
- `AddCoworkeeTheme<MyAppTheme>()` uses the library's editor configuration only.
- Without `AddCoworkeeTheme` everything stays `CoworkeeTheme`. To change only how the library's fields render, derive from `CoworkeeThemeEditMeta` and register it as `IObjectMetaConfiguration<CoworkeeTheme>` after `AddCoworkeeClient` (it replaces the library's).

## Built-in themes

Each theme has a light and a dark palette. The names only hint at what inspired them and none ships a logo; GitHub is named after the site it follows. The themes also differ in where the logo is shown: in the menu, in the header, in both or nowhere (`ShowLogoInNav`, `ShowLogoInAppBar`). LinkHub brings custom CSS for its pill buttons. The newer ones (from Octo on) meet WCAG AA contrast for text, buttons, app bar and navigation (`ThemeSeedTests`).

| Theme | Look | Headings / text | Radius |
|---|---|---|---|
| Ocean (default) | blue app bar, cyan accent | Segoe UI | 14 px |
| Coworkee | warm orange on paper | Inter | 6 px |
| Classic | MudBlazor purple | Roboto | 4 px |
| Forest | green, amber accent | Georgia / Segoe UI | 4 px |
| Sunset | pink, roomy | Trebuchet MS | 20 px |
| Midnight | indigo, violet accent | Cascadia Code / Inter | 8 px |
| High Contrast | black and white (yellow on black in dark), no shadows | Arial | 0 |
| Octo | neutral grays and blue, like a code hosting site | system font | 6 px |
| Code | editor look: compact, gray title bar, blue | Segoe UI, dense | 2 px |
| Arctic | cool polar blues and frost, dark app bar | Inter | 10 px |
| Vampire | purple and pink on a night background (cream by day) | Inter | 12 px |
| Solar | warm cream and deep teal, amber accent | Georgia / Segoe UI | 4 px |
| Atom | soft editor grays, blue and violet | Cascadia Code / Inter, dense | 6 px |
| Paper | plain white paper, flat (no shadows) | Georgia / Inter | 4 px |
| Aubergine | aubergine app bar (and navigation in dark mode), green accents | Lato | 8 px |
| GitHub | dark header, white pages, blue links, like GitHub; logo in the header only | system font | 6 px |
| LinkHub | link page look: lime and violet, pill buttons, roomy; logo above the menu only | Lato | 24 px |
| Terminal | green on black like a shell, monospace, square; no logo, flat | Cascadia Code, dense | 0 |
| Slate | dark sidebar next to light pages, indigo; logo above the menu only | Inter | 8 px |
| Ember | amber on charcoal, dark header; logo in the header only | Inter / Segoe UI | 6 px |
| Mint | fresh mint and teal, roomy; logo in the header only | Trebuchet MS / Lato | 12 px |

![Eight of the newer built-in themes in light mode](../assets/screenshots/themes-builtin-light.webp){ .shot }

![Eight of the newer built-in themes in dark mode](../assets/screenshots/themes-builtin-dark.webp){ .shot }

To pick one for a new app, use `coworkee new --theme Octo` (or `theme` in the spec) or the Branding page in Coworkee Studio. Later you can change the tenant's default under *Administration > User interface > Themes*.

## Loading screen

While the WebAssembly app loads, the web host shows a loading screen in the colors and with the logo of the tenant's default theme (before sign-in, the installation's default). The template's `App.razor` places it at the start of the body:

```razor
<Coworkee.Bff.CoworkeeLoadingScreen Logo="coworkee-icon.svg" />
```

- **Rendering.** The server renders the screen as static HTML, so the first paint already has the right colors. The data comes from `GET /api/v1/themes/loading-screen`, which anyone may call. It is cached per tenant for 30 seconds. The server waits at most 2 seconds and uses neutral colors when the API does not answer.
- **Theme and mode.** The layout remembers the user's color mode, the theme they applied and their language in the cookie `coworkee-loading` (`mode`, `theme`, `culture`). Light or dark follows the cookie, else the system preference. Signed-in visitors get the theme they chose (`?themeId=`). The API checks it: it has to be a built-in or published theme of their own tenant, with the same answer for everyone there. In all other cases, and for every anonymous visitor, the default is used.
- **Texts.** They come from `/api/v1/localization/texts/{culture}`, in the cookie's language, else the browser's (`Accept-Language`). That language is mapped to one of the app's active languages (`/api/v1/localization/languages`: `de-AT` becomes `de`, an inactive language English).
- **Requests.** The logo and the script are separate, cacheable requests (`/bff/loading-screen/logo?v={theme}-{revision}`, `/bff/loading-screen/script.js?v={hash}`). There is no inline script or event handler, so a Content-Security-Policy with `script-src 'self'` is enough. The page itself is sent with `Cache-Control: no-cache, no-store` because it contains the visitor's theme and language.
- **Progress.** The ring around the logo shows Blazor's real download progress (`--blazor-load-percentage`). While there is none (runtime from the cache, start-up), it spins.
- **Fading out.** `CoworkeeLayout` and `SetupLayout` fade the screen out once the theme is applied. They claim the screen with a hidden `[data-coworkee-loading-claim]` element. Without such a claim, e.g. in an app with its own layout or on a page without `CoworkeeLayout`, the screen fades out as soon as the app has rendered its first content. If your own layout applies a theme first, render the claim element yourself and call `window.coworkeeLoadingScreen.hide()`. A claimed screen hides itself 30 seconds after the download finished.
- **Failed start.** When the start fails, the screen at once becomes a message in the same design: *The app could not start.*, a hint, *Reload* and *Details* with the error (the last console error). Blazor's own `#blazor-error-ui` stays hidden while the message shows. Your app's code can call `window.coworkeeLoadingScreen.fail(detail)` itself. A start counts as failed when:
    - Blazor shows its error UI after a download or boot error, an unhandled exception or a circuit failure
    - a framework script does not load
    - an error or rejected promise of the framework goes unhandled
- **Background.** You choose it with the setting *Loading screen* on the card *Sign-in page* (*Administration > Identity > Sign-in*). It is stored with the sign-in design (`Coworkee:Auth:Design:LoadingScreen`, `Animated`, `SignInMedia`, `Plain`); Aspire sets it with `options.SignIn.LoadingScreen`.
    - *Animated background* (default): soft moving shapes in the theme's colors
    - *Image or video of the sign-in page*: the media of the design the sign-in page shows for the theme, under a veil in the theme's colors. This is the design the theme names, else the active design, else the default design. If that design has no media, the default design's own are used. Without any media, or when they fail to load, the animation shows.
    - *Plain background*
- With `prefers-reduced-motion` nothing moves: no shapes, no pulse, a still video frame.
- The component's `Logo` is shown when the theme has none.

## Default theme and app themes

With `ThemingOptions` you pick the default theme of the installation and add themes of the app. An app theme is a built-in theme with other colors. It is seeded and maintained like the built-in ones: setup offers it, and each tenant can change it.

If you change `Primary` or `Secondary`, the theme gets a readable contrast text unless the palette names one. `Options`, `Layout`, `Typography` and `CustomCss` of an `AppTheme` replace single values of the base theme, e.g. `Options = new Dictionary<string, object> { ["NavBesideAppBar"] = true, ["NavMiniMode"] = "GroupsOnHover" }`.

```csharp title="MyApp.Infrastructure/MyAppInfrastructureModule.cs"
context.Services.Configure<ThemingOptions>(themes =>
{
    themes.DefaultTheme = "Shop";
    themes.Themes.Add(new AppTheme("Shop", "Ocean", new Dictionary<string, string> { ["Primary"] = "#0a7d5a", ["Secondary"] = "#ff8f00" }));
});
```

If `DefaultTheme` is unknown, Ocean stays the default. The host stops at start with a message if an app theme has the name of a built-in or another app theme, or is based on an unknown theme. The default applies until a tenant chooses its own theme (setup or *Make default*). `coworkee new --theme Forest --primary-color "#0a7d5a"` writes this for you.

## Settings, permission and endpoints

| Setting | Scopes | |
|---|---|---|
| `Theme.Mode` (*Color mode*) | system, tenant, user | `system` (default), `light` or `dark` |
| `Theme.Id` (*Theme*) | user | the theme the user picked; empty follows the tenant's default |
| `Theme.Gravatar` (*Gravatar pictures*) | system, tenant, user | `true` (default): people without an uploaded picture show their Gravatar; the browser sends a hash of their email address to gravatar.com (see [People](../ui/client.md#people)). `false`: initials, no request to gravatar.com |

The permission `Themes.Manage` (group *Themes*) covers the admin page and every change. Themes are `[Realtime]` entities: users with `Themes.Manage` see changes in their theme lists at once, and every open page of the tenant applies a changed theme or default at once (sent through the settings topics). Each saved theme keeps its versions.

| Endpoint | |
|---|---|
| `GET /api/v1/themes/current` | the default theme of the user's tenant (anonymous: of the system tenant), also during setup |
| `GET /api/v1/themes/built-in` | the built-in and app themes (anonymous, setup offers them) |
| `GET /api/v1/themes/loading-screen?themeId=` | colors, logo and texts of the [loading screen](#loading-screen) (anonymous) |
| `GET /api/v1/themes/` | the themes a signed-in user may choose (built-in, published, the default); with `Themes.Manage` all of the tenant |
| `POST /api/v1/themes/` | a new theme (`Themes.Manage`) |
| `POST /api/v1/themes/{id}/reset` | a changed built-in theme back to its built-in look (`Themes.Manage`) |
| `PUT /api/v1/themes/{id}/published` | `true` or `false`: whether users may choose the theme, built-in ones too (`Themes.Manage`) |
| `PUT /api/v1/themes/{id}`, `DELETE /api/v1/themes/{id}` | change or delete an own theme (`Themes.Manage`) |
| `POST /api/v1/themes/{id}/default` | make it the tenant's default (`Themes.Manage`) |
| `GET /api/v1/themes/keycloak`, `POST /api/v1/themes/keycloak/apply` | see [Keycloak sign-in page](#keycloak-sign-in-page) |

## Keycloak sign-in page

With `Coworkee:Keycloak:ThemeDirectory` (Keycloak's themes folder) and `ThemeName`, the API maintains a Keycloak login theme in the app's design. It uses:

- the colors of the system tenant's default theme for light and dark mode
- its logo (a raster image as a file next to the stylesheet, SVG embedded in it; without a logo `LogoUrl`)
- `AppName` above the form
- the layout and media of the sign-in design the default theme names, else of the default design (Keycloak cannot know the browser's theme)

Relative paths (`/media/welcome.mp4`) are resolved against `BaseUrl`. The API writes the theme at start, and a second after a theme change is committed or the sign-in design is saved. Each file is written next to the old one and then moved over it, so Keycloak never reads half a file. The Aspire app host fills in these settings and mounts the folder (see [Aspire app host](../hosting/aspire.md#sign-in-page-in-the-apps-design)).

The card *Keycloak sign-in page* on *Administration > User interface > Themes* shows when the theme was written last (or why it failed). *Apply to Keycloak* writes it at once. The card only appears when the API has a theme folder, and only for the system tenant (other tenants get `Configured: false` and a 403 on apply). Write errors go to the log of the API; the card only says that writing failed. The endpoints are `GET /api/v1/themes/keycloak` and `POST /api/v1/themes/keycloak/apply` (`Themes.Manage`). In code, the theme is written by `KeycloakLoginTheme.Write` in `Coworkee.Contracts.Theming`.

In production, share a volume between the API and Keycloak (the API's `ThemeDirectory`, Keycloak's `/opt/keycloak/themes`) and set the realm's login theme to the `ThemeName` once. Keycloak caches themes in production, so restart it after a change of the design. Or start it with `--spi-theme--cache-themes=false --spi-theme--cache-templates=false` if a few milliseconds per page are fine. Without `ThemeDirectory` nothing is written.

## Upgrading older apps

- If your app was created before the loading screen, add `<Coworkee.Bff.CoworkeeLoadingScreen Logo="..." />` as the first line of `<body>` in `MyApp.Web/App.razor`.
- If your app was created before the app's own theme class, you can add one: copy `Theming/MyAppTheme.cs` and `ObjectEdit/MyAppThemeEditMeta.cs` from a new app (or write them as above) into `MyApp.Web.Client` and call `builder.Services.AddCoworkeeTheme<MyAppTheme, MyAppThemeEditMeta>();` after `AddCoworkeeClient` in its `Program.cs`.
- The column `LogoSvg` of the theme table is now `Logo`: add a migration to an existing app (EF Core renames the column when you edit the generated migration to use `RenameColumn`).
