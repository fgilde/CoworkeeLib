# Sign-in pages and designs

The account pages of the auth server follow the app's theme. These are the pages for sign-in, registration, two-step verification, forgotten and new password, consent and sign-out, the app launcher and the account security pages.

They use the theme that the browser used last, otherwise the default theme of the system tenant. It provides the colors for light and dark mode, the font, the border radius, the logo and the sign-in design it names (see [Designs per theme](#designs-per-theme)). The app name comes from the configuration. The color mode setting also applies (`Theme.Mode`: system, light or dark, the user's or the installation's).

## Layouts

The library comes with seven layouts, each with a look of its own:

| Layout | Look |
|---|---|
| `Card` | a centered card. *Surface* `Glass` makes it frosted glass (translucent, blurred, a fine border and shadow; without a background over a soft gradient of the theme's primary and tertiary color; browsers without `backdrop-filter` get the plain surface). *Animation* `Aurora` lets soft fields of color drift behind it, in the colors of the page fill (otherwise in the theme's primary, secondary and tertiary color). |
| `Split` | full page: image, video or fill on one side, the form on the other |
| `Slide` (default) | a card with a colored panel next to the form. On the sign-in page the panel invites visitors to create an account (when registration is on); on the registration page it moves to the other side and links back to sign-in. Browsers with cross-document view transitions animate the move. |
| `Spotlight` | the page background fills the whole screen, the app name stands on it in big letters, and the form floats in a full-height panel at the left or right edge (24 px inset, rounded, solid or glass) that slides in. On phones the panel becomes a bottom sheet under the open background. |
| `Poster` | two columns without a card: the poster side shows the app name in huge letters, the sign-in title and subtitle of the default design as a claim and, optionally, an image or video; the form side is plain, with line inputs and round buttons. |
| `Stack` | the form card in front of two tilted cards (the second one offset) that show the panel fill or the image; between sign-in and registration the stack flips (view transition) and the cards lean the other way. *Tilt* sets the angle, 0 to 12 degrees (default 6). |
| `Minimal` | no card, no border: a large logo (*Logo size* small, medium or large) and the form directly on the page background; over an image or video the form gets a soft frosted backdrop so it stays readable. |

All seven work in light and dark mode, with registration, passkeys, sign-in providers and the texts, and also without the app name. On phones `Card` and `Slide` fill the screen like an app. A card over a background, with glass or with aurora keeps floating with a small margin, so that the background stays visible.

The pages work without script. A small script adds what a browser cannot do alone:

- a button that shows the password
- a hint while Caps Lock is on
- a *Last used* badge on the sign-in method chosen the last time (only when there are sign-in providers)
- only one submit per form

Passkeys need a second small script, `passkey.js`; without it their button stays hidden (see [Passkeys](passkeys.md)).

When the system asks for reduced motion, all animations stop (the entrance animations, the drifting fields, the shifting gradients and the flip), and videos stand still.

### Options per layout

Each layout shows only the options that make sense for it. They are the same in the admin card, in the Studio and in this table (`SignInLayoutOptions.For(layout)` in `Coworkee.Contracts.Theming`):

| Layout | Background 1 | Background 2 | Side | Surface | Animation | Darken | Tilt | Logo size |
|---|---|---|---|---|---|---|---|---|
| `Card` | page background | - | - | yes | yes | yes | - | - |
| `Split` | form side | media side | image side | - | - | - | - | - |
| `Slide` | page background | panel | panel side | - | - | yes | - | - |
| `Spotlight` | page background | - | panel side | yes | yes | yes | - | - |
| `Poster` | form side | poster | poster side | - | - | - | - | - |
| `Stack` | page background | cards behind | - | - | yes | yes | yes | - |
| `Minimal` | page background | - | - | - | yes | yes | - | yes |
| own layout | page background | panel | image side | yes | yes | yes | - | - |

The pages ignore what a layout does not show, so a value stored for another layout does no harm.

### Backgrounds: files, colors and gradients

A background can be one of four things:

- the background of the theme (nothing is set)
- an image or video (background 1: `BackgroundUrl`, background 2: `MediaUrl`)
- a color or a gradient (`PageFill`, `PanelFill`), which is used when the file of the same background is empty

A fill is either `Color` or `Gradient`:

```json
"PageFill": { "Color": "#0f2027" },
"PanelFill": {
  "Gradient": {
    "Kind": "Linear",
    "Angle": 135,
    "Animated": true,
    "Stops": [
      { "Color": "primary", "Position": 0 },
      { "Color": "#ffc371", "Position": 100 }
    ]
  }
}
```

- `Kind`: `Linear`, `Radial` or `Conic`; `Angle` 0 to 359 degrees (direction of a linear gradient, start of a conic one); `Animated` shifts the gradient slowly.
- A gradient has up to 8 stops with `Position` 0 to 100.
- Colors: `#rgb`, `#rrggbb`, `#rrggbbaa`, `rgb()`, `rgba()`, `hsl()` or `hsla()` with numbers only, or a theme color `primary`, `secondary`, `tertiary`, `background` or `surface`, which follows the theme (light, dark, another theme).

Fills end up in the page's styles. The auth server, the preview and the Keycloak theme therefore rebuild them from checked parts only (`SignInFills`): any other color is dropped, numbers are clamped, extra stops are ignored, and a gradient with one valid stop becomes that color. Text that sits directly on a fill (the minimal form, the poster's form side, the spotlight caption, panels) turns light or dark depending on the brightness of the fill's colors.

On the page *Sign-in* you choose for each background between *Theme default*, *Image or video*, *Color* and *Gradient*.

The gradient control shows a large live preview and the stops as handles on a track. A click on the track adds a stop with the color at that point. You can drag a handle or move it with the arrow keys (with Shift in steps of 10), and *Delete* removes it (two always stay). The selected stop has a color field, the theme colors and its position. You can also set the kind, the angle (with a dial) and *Animated*, or start from one of a few presets.

**Former layouts Glass and Aurora.** They are now options of `Card`. A stored design with `Layout` `Glass` is read as `Card` with `Surface` `Glass` (its image or video becomes the page background when it has none), and `Aurora` as `Card` with `Animation` `Aurora`. The auth server, the preview, the Keycloak theme and the admin card all read it that way, and saving the page stores the new form. The constants `SignInLayouts.Glass` and `SignInLayouts.Aurora` still exist but are marked obsolete. If the auth host has its own view `Pages/_DesignGlass.cshtml` or `_DesignAurora.cshtml`, that view still takes precedence.

**Page background.** `Design:BackgroundUrl` (or `PageFill`) puts an image, video or fill behind the whole page, independently of background 2. It covers the page and stays fixed while the page scrolls. You can darken it with `Design:BackgroundDim` where the layout offers that. `Card`, `Slide`, `Stack` and `Spotlight` show it around their form; `Split` and `Poster` show it behind the form side (`Split` then puts the form on a separate card so it stays readable). On phones `Card` and `Slide` without a background fill the screen. Your own layouts get the background as well, since `_Layout.cshtml` renders it. If the value is not set, the pages look as before.

## Configuration

The design applies to the whole installation unless a theme names one of the named designs (see [Designs per theme](#designs-per-theme)). You set the starting point in the configuration:

```json
"Coworkee": {
  "Auth": {
    "Design": {
      "Layout": "Split",
      "MediaUrl": "/media/welcome.mp4",
      "MediaSide": "Right",
      "BackgroundUrl": "/media/sky.jpg",
      "BackgroundDim": 30,
      "ShowAppName": true,
      "Texts": {
        "Title": "Welcome",
        "Titles": { "de": "Willkommen" },
        "Notice": "Maintenance on Sunday from 8 to 10 pm."
      }
    },
    "AllowDesignChanges": true
  }
}
```

| Option | Meaning |
|---|---|
| `Design:Layout` | `Card`, `Split`, `Slide`, `Spotlight`, `Poster`, `Stack`, `Minimal` or the name of your own layout; for unknown names `Slide` is used, the former `Glass` and `Aurora` are read as `Card` (see above) |
| `Design:MediaUrl` | an image, or a video for `.mp4`, `.webm`, `.ogg`, `.ogv` and `.mov`; a path on the auth server or an `http(s)` address, whose origin is added to `img-src` and `media-src` of the content security policy |
| `Design:MediaSide` | `Left` or `Right`: the image side of `Split` and the poster side of `Poster` (default left), the panel side of `Slide` and `Spotlight` (default right); with `Slide` the panel of the registration page sits on the other side |
| `Design:BackgroundUrl` | an image or video behind the whole page in every layout, same rules as `MediaUrl` (path or `http(s)` address, its origin is added to the policy); empty keeps the theme's background |
| `Design:BackgroundDim` | darkens background 1, `0` to `90` percent (default `0`), in the layouts that offer it |
| `Design:PageFill`, `Design:PanelFill` | background 1 and 2 as color or gradient, used when `BackgroundUrl` or `MediaUrl` is empty; see [Backgrounds](#backgrounds-files-colors-and-gradients) |
| `Design:Surface` | `Solid` (default) or `Glass` for `Card` and `Spotlight` |
| `Design:Animation` | `None` (default) or `Aurora`: drifting color fields behind the form |
| `Design:Tilt` | tilt of the cards behind the form in `Stack`, `0` to `12` degrees (default `6`) |
| `Design:LogoSize` | `Small`, `Medium` (default) or `Large` in `Minimal` |
| `Design:ProviderButtons`, `Design:ProviderButtonColors` | what the buttons of the [sign-in providers](sign-in-providers.md#buttons) show (`IconAndText`, `IconOnly`, `Text`) and how they are colored (`Neutral`, `Brand`); empty keeps the previous text buttons |
| `Design:LoadingScreen` | background of the app's [loading screen](../modules/theming.md#loading-screen): `Animated`, `SignInMedia` (the image or video above) or `Plain` |
| `Design:ShowAppName` | `true` (default) shows the app name next to the logo and on the media panel of `Split` and `Slide`; `false` shows only the logo |
| `Design:Texts:Title`, `Subtitle`, `Notice` | your own heading, a line under it and a notice above the form of the sign-in page, for every language; empty keeps the built-in heading *Sign in* and shows neither line nor notice |
| `Design:Texts:Titles`, `Subtitles`, `Notices` | the same per language (`"de"`, `"de-AT"`): the visitor's language (`de-AT`, then `de`) takes precedence over the text for every language |
| `Design:BackgroundVideoUrl`, `FieldStyle`, `Font`, `FontUrl`, `Corners`, `LogoUrl`, `CardLogoUrl`, `CardLogoDarkUrl`, `LogoPlacement`, `Accent`, `LanguageSwitch`, `ProviderPlacement` | the look blocks, see [Look blocks](#look-blocks); empty keeps the previous look |
| `Design:Designs` | further, named designs that themes can choose, each with `Key`, `Name` and the look values `Layout`, `MediaUrl`, `MediaSide`, `BackgroundUrl`, `BackgroundDim`, `PageFill`, `PanelFill`, `Surface`, `Animation`, `Tilt`, `LogoSize`, `ProviderButtons`, `ProviderButtonColors`, `CardWidth` and the look blocks; see [Designs per theme](#designs-per-theme) |
| `Design:ActiveDesign` | the `Key` of the named design that is shown for every theme that names none; if it is empty or the key no longer exists, the default design is shown; see [The active design](#the-active-design) |
| `AllowDesignChanges` | `true` (default) lets administrators change the design on the page *Sign-in*; `false` keeps the configuration. Set it for the service that hosts the API, where the change is saved. |

The Aspire app host sets the same values with `options.SignIn` and serves media given as a path from the web app, see [Aspire app host](../hosting/aspire.md).

## Look blocks

Besides the layout and the backgrounds a design has these blocks. Each one is empty by default. An empty block keeps the look the pages had before the block existed, so a stored design without them looks the same as before.

| Block | Values | Empty | Keycloak sign-in page |
|---|---|---|---|
| `BackgroundVideoUrl` | a video (`.mp4`, `.webm`, `.ogg`): a path or an `http(s)` address; it plays muted and in a loop over background 1, whose image is used as its first frame (poster); visitors who ask for less motion (`prefers-reduced-motion`) see the image only, and their browser does not load the video | no video | yes |
| `FieldStyle` | `Stacked` (the label above the field), `Floating` (small, inside the field at the top), `Inline` (a column left of the field, filled fields without border; one column on small screens) | above the field | no |
| `Font` | `Inter`, `Montserrat`, `Roboto`, `Open Sans`, `Lato`, `Poppins`, `Source Sans 3`, `Nunito`; the files come with the pages, see [Fonts](#fonts) | the theme's font | yes |
| `FontUrl` | your own font file (`.woff2`, `.woff`, `.ttf`, `.otf`), path or `https` address; it takes precedence over `Font` | none | no, Keycloak keeps `Font` |
| `Corners` | `Round` (the theme's radius), `Soft` (4 pixels), `Square` (none), for cards, fields and buttons | the theme's radius | yes |
| `LogoUrl` | the design's own logo instead of the theme's, on the account pages only | the theme's logo | yes |
| `CardLogoUrl` | a second logo or wordmark inside the form, above the title | none | yes |
| `CardLogoDarkUrl` | the card logo in dark mode, for when the normal one is too dark there (admin: *Card logo for dark mode*, offered once there is a card logo) | the card logo in both modes | yes |
| `LogoPlacement` | `Card` (above the form) or `PageTopLeft` (top left of the page, outside the form) | above the form | no |
| `Accent` | one color `#rrggbb` for buttons and links in light and dark mode instead of the theme's primary color; the text on it turns white or black, whichever has the higher contrast. Links and text in the accent get a lighter value in dark mode when the accent is too dark there (mixed with white until it reaches 4.5:1 against a dark card, `SignInAccent.ReadableOnDark`); buttons are still filled with the accent | the theme's colors | yes |
| `LanguageSwitch` | `Hidden`, `Globe` (a globe that opens the list) or `List` (a row of links), see [Language switch](#language-switch) | no choice | no |
| `ProviderPlacement` | `Above` or `Below` the password form; below shows the line *Or sign in with* first | above the password form | no |
| `CardWidth` | width of the card that holds the form in pixels, `360` to `760` (clamped), e.g. `520` for labels beside the fields; the page gets it as the CSS variable `--card-width`, which the built-in layouts use for the card, the stack, the Spotlight panel and the form column. Narrow screens and the wide pages (760 pixels) stay as they are; in a template of your own you can use the variable where you like | the width of the layout (420 pixels; Stack 440, Spotlight 480, Minimal 380) | no |

The auth server checks every block like a saved design before it renders it. An unknown value is dropped. An address must be a path or an `http(s)` address (an external origin is added to the content security policy), a font file must be a path or an `https` address, and an accent must be `#rrggbb`.

![Card logo for dark mode in the section Logo of the editor](../assets/screenshots/sign-in-card-logo-dark.webp){ .shot loading=lazy }
![Dark mode with the accent #002c61: the links stay readable, the card logo switches to its dark-mode file](../assets/screenshots/sign-in-dark-accent.webp){ .shot loading=lazy }

Not every layout or [template](#templates) shows every block. The admin editor shows only what the chosen layout uses (`SignInBlockSets.For(layout, templates)`, a set of `SignInBlocks`). All built-in layouts have these blocks: the page background, the video, both logos, the font, corners, field style, accent, language switch and the provider buttons. The panel, surface, animation, darkening, tilt and logo size depend on the layout, see [Options per layout](#options-per-layout).

![Labels beside the fields (Inline) in the layout Slide, font Source Sans 3](../assets/screenshots/sign-in-block-inline-fields.webp){ .shot loading=lazy }

![A card 520 pixels wide (CardWidth) with labels beside the fields, layout Card, font Poppins](../assets/screenshots/sign-in-card-width-page.webp){ .shot loading=lazy }

![The width of the card in the section Card of the editor](../assets/screenshots/sign-in-card-width.webp){ .shot loading=lazy }
![Labels inside the fields (Floating) in the layout Stack, dark](../assets/screenshots/sign-in-block-floating-fields.webp){ .shot loading=lazy }
![A background video with the logo at the top left of the page](../assets/screenshots/sign-in-block-video-top-left-logo.webp){ .shot loading=lazy }

### Fonts

The eight fonts come with the library (package `Coworkee.Theming`, licensed under the SIL Open Font License; the licences are in the package under `Fonts/LICENSES`). The auth server serves them itself under `/auth-assets/fonts/{file}`, so no request goes to a font service. The Keycloak theme gets the files of the chosen font in its own resources.

For your own font, `FontUrl` can point to two places:

- **A path** loads from the auth server. It therefore only works for a path that the auth host serves: an endpoint of its own, or a file of its `wwwroot`, which it serves only with registered [templates](#templates).
- **An address on another site** (a public file link, a file of the web app) is fetched by the auth server and served under `/auth-assets/fonts/own/{file}`. The reason is that browsers load a font from another origin only when that site allows it (CORS), and public file links and the web app's files do not. This way the policy needs no `font-src`.

These rules apply when the auth server fetches a font:

- It fetches only the `FontUrl` of a configured design (the default design and the named ones), over `https`, at most 10 MB, and only a woff2, woff, TrueType or OpenType file (recognized by its first bytes).
- It fetches each file only once at a time; requests that arrive meanwhile wait for that fetch. It gives up after 15 seconds and keeps a loaded file for an hour.
- If it cannot load a file, the system font is used, with one warning in the log, and it tries again after a minute.
- The fetch is a request from the auth host to the font's site, so a locked-down network has to let it through.

The preview of an unsaved design loads a new address directly (its origin is then added to `font-src` for the preview). There the font shows only if its site allows it; after saving it shows in any case.

![The font picker of the editor with the eight fonts](../assets/screenshots/sign-in-block-fonts.webp){ .shot loading=lazy }

### Language switch

`LanguageSwitch` offers the app's enabled languages (the [Languages](../modules/localization.md) page), each named in its own language. For this the auth host has to load `CoworkeeTextsModule` (the template's infrastructure module does, see [Localization](../modules/localization.md)); otherwise the switch offers the languages the auth server has texts for. The list is cached for one minute.

Choosing a language calls `GET /Account/Language?culture={culture}&returnUrl={path}`, which sets the culture cookie and goes back to the page. It accepts only offered languages and returns only to local paths. Templates show the switch through the partial `_Brand`.

The switch is a plain link without script. It reloads the page, so a form the visitor has started is empty again in the new language. In the admin's preview its links do nothing (they would set the admin's own language).

![The language globe opened: only the app's languages](../assets/screenshots/sign-in-language-globe.webp){ .shot loading=lazy }

## The active design

`ActiveDesign` names the design that is shown for every theme that names none of its own. On the page *Sign-in* you set it with *Make active* in the menu of a design; the gallery marks it *Active*. If you delete the active design, the choice is cleared and the default design shows again. Without `ActiveDesign` nothing changes: themes that name no design show the default design as before.

`SignInDesign.For(key)` returns the look of the design `key`, otherwise of the active design, with the texts, the app name and the loading screen of the default design. While `ActiveDesign` is empty, it returns the same as before.

## Designs per theme

The values above are the **default design**. `Design:Designs` adds named designs, and a theme names the one it uses: in the theme editor (*Sign-in design*, default *Default design*), or in the theme's options as `SignInDesign` with the design's key.

A named design has its own look (layout, both backgrounds, side, the layout's options and the style of the provider buttons). The texts, *Show the app name* and the loading screen always come from the default design, so a notice reaches everyone whichever theme they use.

```json
"Coworkee": {
  "Auth": {
    "Design": {
      "Layout": "Slide",
      "Designs": [
        { "Key": "frost", "Name": "Frost", "Layout": "Card", "Surface": "Glass", "BackgroundUrl": "/media/sea.mp4" },
        { "Key": "night", "Name": "Night", "Layout": "Spotlight", "PageFill": { "Gradient": { "Kind": "Radial", "Stops": [ { "Color": "#845ec2", "Position": 0 }, { "Color": "#1b1035", "Position": 80 } ] } } }
      ]
    }
  }
}
```

```csharp
// a theme of the app that shows the design "night"
builder.Services.Configure<ThemingOptions>(o => o.Themes.Add(new AppTheme("Night", "Ocean", new Dictionary<string, string> { ["Primary"] = "#5e35b1" })
{
    Options = new Dictionary<string, object> { [SignInDesign.ThemeOption] = "night" },
}));
```

A sign-in page shows the first of these designs that exists:

1. the design named by the theme that this browser used last. The web app remembers the applied theme in its cookie `coworkee-loading` and names it in the authorization request (`coworkee_theme`). The auth server keeps it in its own cookie `coworkee-theme` (HttpOnly, SameSite Lax, one year) for every account page of that browser. Only a built-in or published theme of the system tenant counts; with any other id, or none, the next rule applies. The colors, font and logo of that theme are used as well.
2. the design named by the default theme of the system tenant
3. the [active design](#the-active-design)
4. the default design; it also shows when a theme names a design that no longer exists and no design is active

The Keycloak sign-in page cannot know the browser's theme: it shows the design that the default theme names, otherwise the active design. An existing configuration without `Designs` looks exactly as before, so you don't have to change anything.

![Keycloak's sign-in page with the font, corners, accent and card logo of the design](../assets/screenshots/keycloak-theme-blocks.webp){ .shot loading=lazy }

## Texts

The texts change the sign-in page only (`/Account/Login`); the other account pages keep their headings. They are plain text: the page encodes them, so markup shows as typed and cannot inject anything. A line break in the notice is kept. The language is the one the auth server picks for the request (the browser's language or `?ui-culture=de`).

The Keycloak login theme gets the texts too: its script sets them as text on Keycloak's sign-in page, in the language of that page. If the app name is switched off, the theme leaves Keycloak's header text empty. A stored design without the new values looks as before.

## On the page Sign-in

*Administration > Identity > Sign-in* (`/cw/admin/sign-in`, page key `sign-in`) brings the whole sign-in and registration configuration together in tabs, with one card per topic. It is just another view of the same sources: nothing is stored differently, and you can still see and edit every value under *Settings*:

| Tab | Controls | Source |
|---|---|---|
| *Methods* | the password and every sign-in provider with a switch each, their order, *Add sign-in provider*, *Edit*, *Test* and *Delete*; *Go straight to the only sign-in provider*; the switch *Passkeys*; a hint that the style of the provider buttons belongs to the design, with *Change in Appearance* (opens the active design at its section *Buttons of the sign-in providers*; see [Sign-in providers](sign-in-providers.md#on-the-admin-page)) | settings `Auth.SignInMethods`, `Auth.SkipToSingleProvider`, `Account.Passkeys.Enabled`; the providers through the sign-in providers API |
| *Registration* | switches for self registration, activation, email confirmation and the address; the card *Name entry* (*First and last name* or *Full name*); the card *User fields* with *Edit user fields*, which opens the page [User fields](user-fields.md#the-admin-page); allowed emails as chips; the documents as a list (name, hint, required, accepted file types, largest file, translations) | the settings `Account.AllowRegistration`, `Account.RegistrationRequiresActivation`, `Account.RegistrationRequiresEmailConfirmation` and the part `Registration` of the app settings (`NameEntry` among them) |
| *Security* | password rules (length and number of different characters, expiry in days, history as a number of passwords, four switches), lockout (attempts, minutes), sessions (sessions per user, what happens beyond the limit), *More settings* | the setting groups *Sign-in security* and *Accounts* |
| *Captcha* | the captcha of the sign-in, of the registration and of the forms of anonymous web components (*None* or a provider each), *Let forms pass while the captcha cannot be checked*, the provider configurations with their dialog and test (system administrators only), see [Captcha](captcha.md) | the settings `Captcha.SignIn`, `Captcha.Registration`, `Captcha.Widgets`, `Captcha.FailOpen`; the providers through the captcha API |
| *Appearance* | the gallery *Sign-in designs*, below it the editor of the selected design with the live preview beside it, both described below | the app configuration section `Coworkee:Auth:Design` |
| *Texts* | *Show the app name*; title, subtitle and notice for every language and, after picking a language, for that language (the text for every language shows as placeholder); the live preview of the active design beside them | `ShowAppName` and `Texts` of the same section |

One save bar saves all tabs. It sits in the tab bar, which stays in view, and shows *Unsaved changes* while something differs from what was loaded. *Discard* restores what was loaded. *Save* sends only what changed, in the same form the generic pages use:

- the changed settings in one call
- the app settings with their part `Registration` replaced and all other parts as they were loaded
- the design as a whole

If one part fails, it reports its error and keeps its changes; the others are saved.

The page arranges the settings it knows. Any other setting of the two groups (one of the app's own, *Act within one role*) shows under *More settings* with a control for its type (switch, number, select, text). That control is the component `SettingField`, which you can use in your app's pages as well. A setting the app does not define does not show.

- When the operator fixes the mode with `Coworkee:Auth:External:ModeOverride`, *Methods* names the fixed mode in a hint and locks the switches (set the variable for the API too, which serves the settings).
- Locked parts of the app settings show read-only (*Set in the configuration*), hidden ones not at all.
- The documents need a document store (the Files module or the app's own). If the app defines no file permission, the list is read-only with a hint.

The page needs `Settings.Manage`, and the menu shows it to the system tenant. Other tenants get only the tab *Security* with their own session settings, and no app configuration. Changes by others show at once: a saved setting or configuration value reloads its part of the page, unless that part holds unsaved changes. *Administration > Themes* links to the page.

*Preview* in the bar above the tabs works on every tab. It opens the sign-in page with the active design as it is now, saved or not.

The gallery *Sign-in designs* shows the default design and the named ones as tiles. A tile has the thumbnail of the layout in the current theme's colors (a [template](#templates) shows its own picture), the name, the chips *Active* and *Template*, and the themes that show the design.

The menu of a tile offers *Edit*, *Preview*, *Duplicate*, *Rename* (a dialog; the key that themes store stays), *Make active* and *Delete*. *Delete* asks first and names the themes that use the design; deleting the active design clears the choice. *Add design* starts a named design (a glass card). Its arrow offers *Start from a template*: *Blank card* or one of the registered templates.

Theme changes by others show on the page at once. Like every other change on the page, your changes to the designs are only stored with the save bar.

![The gallery: the default design, Harbor (active), Dusk and a design from the template Lighthouse](../assets/screenshots/sign-in-designs-gallery.webp){ .shot loading=lazy }
![The gallery in dark mode](../assets/screenshots/sign-in-designs-gallery-dark.webp){ .shot loading=lazy }
![Add design: start from a blank card or a template](../assets/screenshots/sign-in-template-picker.webp){ .shot loading=lazy }

In the editor below you edit the selected design in sections that open and close (several can be open at once):

- *Layout*: a thumbnail per built-in layout and per template, then the side
- *Background*: background 1 with *Theme default*, *Image or video*, *Color* and *Gradient*, the background video, darkening and aurora
- *Panel*: background 2, tilt
- *Logo*: own logo, position, card logo and its version for dark mode, logo size
- *Card*: surface, corners, width
- *Text and fields*: the font (*Theme font*, one of the eight fonts by name, or *Own file…*; the preview shows each in its own typeface) and the field labels
- *Accent color*
- *Buttons of the sign-in providers*: content, colors and position
- *Language*: none, *Globe with a menu* or *Row of links*
- *Loading screen*, only for the default design (see [loading screen](../modules/theming.md#loading-screen))

You only see what the chosen layout or template shows ([Look blocks](#look-blocks)). A choice that keeps the previous look (the first of each row) stores nothing.

With the file buttons in the address fields you pick from the app's files, filtered by kind (images, videos, fonts). A private file is made public first (after a question). The field gets its absolute public address, which the auth server, Keycloak and the loading screen can load without sign-in.

The save bar stores the values as the app configuration section `Coworkee:Auth:Design` (table `cw.ConfigurationEntries`, see [App configuration](../modules/settings.md)). *Restore defaults* drops them after a question, so the configured values apply again.

![The editor with the section Text and fields open and the live preview beside](../assets/screenshots/sign-in-design-editor.webp){ .shot loading=lazy }
![The editor of the design Dusk in dark mode](../assets/screenshots/sign-in-design-editor-dark.webp){ .shot loading=lazy }

The live preview shows the real account pages of the auth server in a frame, with the design as it is now. It sits beside the editor from a width of 1280 pixels, and below it on smaller screens, where you open it with *Show preview*. You can choose:

- the page: *Sign in*, *Register* (marked when self registration is off; the page still shows), *Forgot password* or *Providers only*
- the size: *Desktop* or *Phone* (390 × 780 pixels)
- the color mode: *As set*, *Light* or *Dark*

*Open large* shows the same page in a full screen dialog. A change reaches the frame after a pause of 400 milliseconds, so it does not reload at every key you type. A named design shows with the texts of the default design.

The frame loads `/bff/sign-in-preview?design={json}&page={register|forgot|external}&mode={light|dark}`, which redirects it to the auth server's `/Account/Preview` (`/Account/Preview/Register`, `/Account/Preview/ForgotPassword`). That address renders the page with the given design after the same checks as a saved one. The registration preview shows the first step even while registration is closed, and posting a preview form gets a 404.

The address only responds to a `GET` that the browser marks as a frame load (`Sec-Fetch-Dest: iframe`), and only the origins of registered clients may frame it (`frame-ancestors`). A link or another site therefore cannot show a crafted design under the auth server's address. The frame runs without forms (`sandbox`), nobody signs in there, and the admin's own session stays as it is. For the preview, the web app's policy allows the auth server's origin in `frame-src`.

If you use Keycloak for the sign-in, the preview still shows the page of the Coworkee auth server, which Keycloak does not have. In that case the Keycloak card applies the design.

![The live preview set to Phone](../assets/screenshots/sign-in-design-editor-phone.webp){ .shot loading=lazy }

The card is visible to administrators of the system tenant who may manage settings (`Settings.Manage`), because the section applies to every tenant. It stays hidden for everyone else and while `AllowDesignChanges` is off.

**How fast the auth server follows.** The auth server reads the design from its configuration on every request. It sees a change as soon as its database configuration source reloads: `AddCoworkeeDatabaseConfiguration` checks every 15 seconds by default (the auth host of the template adds it). A host in the same process as the API sees the change at once. Colors, font, logo and the design key of the themes the pages may show are cached for one minute.

You control the card with the client options:

```csharp
builder.Services.AddCoworkeeClient(baseAddress, options =>
{
    options.AllowSignInDesign = false;        // hides the card
    options.SignInLayouts.Add("Ribbon");      // offers an own layout
});
```

Your own layout gets a generic thumbnail with its name. If a theme was saved with the former per-theme value (`SignIn` in the theme options), that value is ignored; give the theme a named design instead.

## Own designs

The layouts are Razor layouts next to the pages of the library: `Pages/_DesignCard.cshtml`, `Pages/_DesignSplit.cshtml`, `Pages/_DesignSlide.cshtml`, `Pages/_DesignSpotlight.cshtml`, `Pages/_DesignPoster.cshtml`, `Pages/_DesignStack.cshtml` and `Pages/_DesignMinimal.cshtml`, all inside `Pages/_Layout.cshtml`, which renders the head, the theme variables, the style sheet and the script. As with every Razor class library, a view of the auth host at the same path takes precedence:

- **Own layout**: add `Pages/_DesignRibbon.cshtml` to the auth host and set `Design:Layout` to `Ribbon` (or choose it on the page *Sign-in*).
- **Replace a built-in one**: add `Pages/_DesignCard.cshtml` to the auth host.
- **Own registration steps**: `Pages/Account/_RegisterAccount.cshtml` and `_RegisterProfile.cshtml` in the auth host replace the steps; they render the [user fields](user-fields.md) of their step with the partial `_UserFields` (`await Html.RenderPartialAsync("_UserFields", new UserFieldsView(Model, Model.FieldsOn(RegistrationSteps.Profile), true))`), which writes the built-in fields with the same markup as before, followed by the app's fields.
- **Replace everything**: add `Pages/_Layout.cshtml`; you are then responsible for the style sheet and the script as well. For the view transitions between the account pages copy two things from the library's `_Layout.cshtml`:
    - the inline opt-in `<style>@@view-transition { navigation: auto; }</style>` in `<head>` (in `auth.css` it came too late for Chromium, which then skipped the transition with an error)
    - `data-account="@Url.Content("~/Account/")"` on `<body>` (`auth.js` skips the transition into any other page of the server, such as the form_post answer that sends the sign-in on to the app)

```cshtml
@* Pages/_DesignRibbon.cshtml in the auth host *@
@addTagHelper *, Microsoft.AspNetCore.Mvc.TagHelpers
@inject Coworkee.AuthServer.AuthBrandingProvider Branding
@{
  Layout = "_Layout";
  ViewData["Design"] = "Ribbon";
  var brand = await Branding.GetAsync(Context.RequestAborted);
}
<div class="ribbon">
  <main class="panel">
    <partial name="_Brand" model="brand" />
    @RenderBody()
  </main>
</div>
<style>
  body.layout-ribbon { display: grid; place-items: center; background: radial-gradient(circle at top, var(--signal), var(--paper) 60%); }
  .ribbon .panel { padding: 40px; background: var(--surface); border-radius: calc(var(--radius) * 3); }
</style>
```

`AuthBranding` contains the app name, the logo, the theme's CSS and the resolved `Design`; the partial `_Media` renders its image or video. The page model is `ViewContext.ViewData.Model` (`LoginModel`, `RegisterModel`, ...), so a layout can tell the pages apart.

If you write your own `Pages/Account/Login.cshtml`, render the buttons of the sign-in providers with the partial `_Providers` inside its form, as the library's page does: `<partial name="_Providers" model="Coworkee.AuthServer.ProviderButtonsModel.For(Model.OfferedProviders, design, (text, name) => T(text, name))" />`. Here `design` is `(await BrandingProvider.GetAsync(HttpContext.RequestAborted)).Design`. Like the library's page, yours needs `@using static Coworkee.AuthServer.AuthTexts` (for `T`; the library's `Pages/_ViewImports.cshtml` brings it) and `@inject Coworkee.AuthServer.AuthBrandingProvider BrandingProvider`. The buttons follow `ProviderButtons` and `ProviderButtonColors`.

The style sheet defines these variables, which the theme fills: `--paper`, `--surface`, `--ink`, `--ink-2`, `--rule`, `--signal`, `--on-signal`, `--accent`, `--tertiary`, `--error`, `--success`, `--radius` and `--font`. `_Layout.cshtml` adds the fills as `--page-fill` and `--panel-fill` on `<body>` (with the classes `has-background`, `page-dark`/`page-light`, `panel-dark`/`panel-light`), and `AuthBranding.Options` tells you what the layout shows. The content security policy allows inline styles, but scripts only from the auth server itself.

## Templates

A template is a layout of your own that the admin page offers like a built-in one, with a name, a picture and the blocks it supports. You register it in a module that both the auth server and the api load (the infrastructure module of an app from the template):

```csharp
// MyApp.Infrastructure/MyAppInfrastructureModule.cs
services.AddSignInTemplate(
    name: "Harbor",                                   // the design's Layout, the view Pages/_DesignHarbor.cshtml
    displayName: "Harbor",
    description: "The form on a sail over the harbor photo.",
    thumbnail: "/harbor/thumbnail.png",               // a path on the auth server or an https address
    baseLayout: SignInLayouts.Card,                   // what Keycloak and the admin tiles show; a missing view shows the default layout
    supports: SignInBlockSets.WithBrand);             // the default; or e.g. SignInBlocks.Font | SignInBlocks.CardLogo
```

The view is in the auth host at `Pages/_DesignHarbor.cshtml`. Put its styles and pictures into the auth host's `wwwroot`. The auth server serves that folder (`UseStaticFiles`) only while at least one template is registered; an app without templates serves no static files.

The view renders inside the shared frame `_Layout` (page background, video, aurora, fonts, corners, accent, field style, provider buttons). Put the partial `_Brand` where the logo goes; it renders the logo, the card logo and the language switch as the design sets them:

```cshtml
@* Pages/_DesignHarbor.cshtml in the auth host *@
@addTagHelper *, Microsoft.AspNetCore.Mvc.TagHelpers
@inject Coworkee.AuthServer.AuthBrandingProvider BrandingProvider
@{
  Layout = "_Layout";
  ViewData["Design"] = "Harbor";
  var brand = await BrandingProvider.GetAsync(Context.RequestAborted);
}
<link rel="stylesheet" href="/harbor/harbor.css" />
<div class="harbor">
  <main class="harbor-sail panel">
    <partial name="_Brand" model="brand" />
    @RenderBody()
  </main>
  <p class="harbor-caption">@brand.AppName</p>
</div>
```

```css
/* wwwroot/harbor/harbor.css */
body.layout-harbor { display: grid; place-items: center; min-height: 100vh; }
.harbor { display: grid; gap: 16px; justify-items: center; }
.harbor-sail { width: min(420px, 92vw); padding: 36px 32px; background: var(--surface); border-radius: calc(var(--radius) * 3) calc(var(--radius) * 3) calc(var(--radius) * 3) 0; }
.harbor-caption { color: var(--ink-2); font: 600 0.85rem/1 var(--font); letter-spacing: 0.2em; text-transform: uppercase; }
```

This is what happens with a registered template:

- The admin page lists the template with its picture, the chip *Template* and its description. The editor shows only the blocks in `supports` (default `SignInBlockSets.WithBrand`: the shared ones plus card logo and language switch), and so do the pages. If a design still has a value for another block, neither the page nor Keycloak's theme uses it.
- `GET /api/v1/themes/sign-in-templates` lists the templates (`SignInTemplateDto`: `Name`, `DisplayName`, `Description`, `ThumbnailUrl`, `BaseLayout`, `Supports` as a list of block names such as `["Font","CardLogo"]`); it needs `Settings.Manage` and makes a thumbnail path absolute with the auth server's public address.
- The app does not start with a bad registration. This is the case for a name that is not made of letters and digits starting with a letter (at most 41), the name of a built-in or former layout, a name used twice, an unknown base layout, or a thumbnail that is neither a path nor an `https` address.
- If a registered template has no view, a warning is logged when the auth server starts, and its pages use the default layout.
- If a design names a template that the app no longer registers, the default layout is shown. The admin page marks its tile *Template missing* and says so in the editor's *Layout* section.
- Keycloak's sign-in page has no templates: it gets the template's `BaseLayout` with those blocks of the design that the template supports.
