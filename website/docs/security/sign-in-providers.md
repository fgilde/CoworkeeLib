# Sign-in providers

Users can sign in with an account they already have: Google, Microsoft, Entra ID, Apple, LinkedIn, Auth0, GitHub, Spotify, Discord, Keycloak or any other OpenID Connect provider. Each sign-in provider gets a button on the sign-in page of the auth server. You can add providers in three places, and you can mix all three:

- in the **code** of the auth host (`AuthServerOptions.External`) or in its **configuration** (`Coworkee:Auth:External:Providers`),
- in the **Aspire app host** (`options.UseGoogleSignIn()` and similar methods), which passes the credentials as parameters,
- on the **admin page** *Administration > Identity > Sign-in*, at runtime and without a restart.

Sign-in providers apply to the whole installation, for every tenant. The [sign-in methods](#sign-in-methods) decide which of them the sign-in page offers next to the password.

## Types

| Type | Fields | Email address counts as verified | Package | Register the app |
|---|---|---|---|---|
| `OpenIdConnect` | `Authority`, `ClientId`, optional `ClientSecret`, `Scopes` | with `email_verified` | built in | [OpenID Connect](https://openid.net/developers/how-connect-works/) |
| `Keycloak` | like `OpenIdConnect` (`Authority` is `https://host/realms/{realm}`) | with `email_verified` | built in | [Keycloak](https://www.keycloak.org/docs/latest/server_admin/#_oidc_clients) |
| `Microsoft` | `ClientId`, `ClientSecret` | with `xms_edov`, and always for personal Microsoft accounts | built in | [Microsoft identity platform](https://learn.microsoft.com/entra/identity-platform/quickstart-register-app) |
| `EntraId` | `TenantId`, `ClientId`, `ClientSecret` | with `xms_edov` | built in | [Microsoft identity platform](https://learn.microsoft.com/entra/identity-platform/quickstart-register-app) |
| `Google` | `ClientId`, `ClientSecret` | with `email_verified` | built in | [Google](https://developers.google.com/identity/protocols/oauth2/openid-connect#appsetup) |
| `Apple` | `ClientId`, `TeamId`, `KeyId`, `PrivateKey` | with `email_verified` | `Coworkee.Auth.OAuth` | [Apple](https://developer.apple.com/help/account/configure-app-capabilities/configure-sign-in-with-apple-for-the-web) |
| `LinkedIn` | `ClientId`, `ClientSecret` | with `email_verified` | built in | [LinkedIn](https://learn.microsoft.com/linkedin/consumer/integrations/self-serve/sign-in-with-linkedin-v2) |
| `Auth0` | `Domain`, `ClientId`, `ClientSecret` | with `email_verified` | built in | [Auth0](https://auth0.com/docs/get-started/applications/application-settings) |
| `GitHub` | `ClientId`, `ClientSecret` | never | `Coworkee.Auth.OAuth` | [GitHub](https://docs.github.com/apps/oauth-apps/building-oauth-apps/creating-an-oauth-app) |
| `Spotify` | `ClientId`, `ClientSecret` | never | `Coworkee.Auth.OAuth` | [Spotify](https://developer.spotify.com/documentation/web-api/concepts/apps) |
| `Discord` | `ClientId`, `ClientSecret` | with Discord's `verified` | `Coworkee.Auth.OAuth` | [Discord](https://discord.com/developers/docs/topics/oauth2) |

You can set `TrustEmail` for every type. A provider with an empty required field is not offered; the auth server then logs *Sign-in provider {scheme} is not configured ({fields} empty); it is not offered.* once.

**The scheme** names a provider: in its callback address, in the setting of the sign-in methods and in the linked accounts of the users. It never changes after saving, since linked accounts refer to it.

- A scheme added on the admin page or in the app host is lower case, starts with a letter and has 2 to 50 letters, digits and hyphens.
- In the code and configuration you can use any scheme that worked before (`AzureAD`, `my_idp`, `corp.sso`). Only these are refused: an empty scheme, one with a comma or with blanks at its ends, `password`, and two schemes that differ only in case.
- The sign-in methods and the linked accounts ignore the case when they compare schemes, and the admin page stores schemes in lower case.
- `password` is reserved for the password.

**The callback address** that you register at the provider (redirect URI) is `https://<auth server>/signin-<scheme>`, for example `https://auth.example.com/signin-google`. The admin page shows it with a copy button.

**Scopes.** If you leave the default `openid profile email`, each type asks for what it needs: GitHub `read:user user:email`, Spotify `user-read-email`, Discord `identify email`, Apple `name email`. If you set other `Scopes`, they replace these.

**Verified addresses.** A first sign-in joins the account with the same email only when the provider vouches for the address (the column above) or the provider is configured with `TrustEmail`. Otherwise the sign-in with that address is refused. GitHub and Spotify never vouch for an address. Set `TrustEmail` only for providers you trust to check addresses, or let users link the account themselves under [Linked accounts](#linked-accounts). See [External sign-in and existing accounts](registration.md#external-sign-in-and-existing-accounts) for the whole rule.

## In code

`AuthServerOptions.External` has a helper per type. Each helper adds the provider under its scheme, sets the display name to the provider's name and returns the options, so you can chain the next one. For most types the scheme is the type name in lower case unless you give one; `AddOpenIdConnect`, `AddKeycloak` and `AddEntraId` take the scheme as their first parameter. With the last parameter you change anything else:

```csharp
// Program.cs of the auth host
builder.Services.Configure<AuthServerOptions>(o => o.External
    .AddGoogle(builder.Configuration["Google:ClientId"]!, builder.Configuration["Google:ClientSecret"]!)
    .AddEntraId("contoso", builder.Configuration["Contoso:TenantId"]!, builder.Configuration["Contoso:ClientId"]!, builder.Configuration["Contoso:ClientSecret"]!,
        p => p.DisplayName = "Contoso")
    .AddGitHub(builder.Configuration["GitHub:ClientId"]!, builder.Configuration["GitHub:ClientSecret"]!, configure: p => p.Order = 2));
```

| Helper | Parameters |
|---|---|
| `AddOpenIdConnect`, `AddKeycloak` | `scheme`, `authority`, `clientId`, `clientSecret` |
| `AddGoogle`, `AddMicrosoft`, `AddLinkedIn`, `AddGitHub`, `AddSpotify`, `AddDiscord` | `clientId`, `clientSecret`, `scheme` (default the type name) |
| `AddEntraId` | `scheme`, `tenantId`, `clientId`, `clientSecret` |
| `AddAuth0` | `domain`, `clientId`, `clientSecret`, `scheme` (default `auth0`) |
| `AddApple` | `clientId`, `teamId`, `keyId`, `privateKey` (PEM), `scheme` (default `apple`) |

Secrets come from the configuration, never from a file in the repository. In development they come from the user secrets of the auth host (`dotnet user-secrets init --project src/MyApp.Auth`, then `dotnet user-secrets set Google:ClientSecret <secret> --project src/MyApp.Auth`), in a deployment from environment variables or a secret store.

The auth server checks the providers from the code and the configuration at start. It stops with a message when an enabled provider

- has a scheme that breaks the rule above, or
- has a type whose package is missing (*… is of type GitHub, which needs the package Coworkee.Auth.OAuth*).

The check also runs after a configuration reload. In that case the auth server keeps the last valid providers and logs an error.

### Options of a provider

| `ExternalProviderOptions` | Meaning |
|---|---|
| `Type` | the type; empty means `OpenIdConnect`, as before there were types |
| `DisplayName` | the name on the button and among the linked accounts |
| `Authority` | issuer address of `OpenIdConnect` and `Keycloak` |
| `BrowserUrl` | the address browsers sign in at when the auth server reaches the provider under a different one (a container address as `Authority`) |
| `ClientId`, `ClientSecret` | the app registered at the provider |
| `TenantId` | Entra ID: the directory (tenant) id or domain |
| `Domain` | Auth0: the tenant domain, for example `example.eu.auth0.com` |
| `TeamId`, `KeyId`, `PrivateKey` | Apple: the developer team, the id of the signing key and the key (PEM); the auth server creates the client secret from them, and a new one when the key changes |
| `Scopes` | see above |
| `RequireHttpsMetadata` | `false` only for a provider on http in the same network |
| `TrustEmail` | treat the provider's addresses as verified |
| `Enabled` | `false` keeps the provider configured but leaves it out completely (no button, not in the admin list) |
| `Order` | position of the button; empty sorts last |
| `ButtonLabel` | text of the button; empty means *Sign in with* and the display name |
| `IconUrl` | an icon of your own (absolute https address); empty means the provider's icon |

## In the configuration

The same options as a section per scheme under `Coworkee:Auth:External:Providers`:

```json
"Coworkee": {
  "Auth": {
    "External": {
      "Providers": {
        "google": { "Type": "Google", "ClientId": "1234.apps.googleusercontent.com" },
        "contoso": { "Type": "EntraId", "DisplayName": "Contoso", "TenantId": "contoso.onmicrosoft.com", "ClientId": "8f0c..." }
      }
    }
  }
}
```

The secrets go into environment variables of the auth server (`Coworkee__Auth__External__Providers__google__ClientSecret`) or a secret store, not into `appsettings.json`.

## With the Aspire app host

The app host sets up the providers on the auth server and passes their credentials as parameters:

```csharp
using Coworkee.Contracts.Configuration; // ExternalProviderType
using Coworkee.Contracts.Theming;       // ProviderButtons

builder.AddCoworkeeApp("myapp", options =>
{
    options.UseGoogleSignIn();
    options.UseEntraIdSignIn(tenantId: "contoso.onmicrosoft.com");
    options.UseGitHubSignIn();
    options.UseSignInProvider(ExternalProviderType.Discord, "gamers", p => p.DisplayName = "Gamers' Discord");
    options.SignIn.ProviderButtons = ProviderButtons.IconAndText;
});
```

| Method | Parameters (`<scheme>` is the default name or the one given) |
|---|---|
| `UseGoogleSignIn`, `UseMicrosoftSignIn`, `UseLinkedInSignIn`, `UseGitHubSignIn`, `UseSpotifySignIn`, `UseDiscordSignIn` | `<scheme>-client-id`, secret `<scheme>-client-secret` |
| `UseEntraIdSignIn(scheme, tenantId)` | the same, and `<scheme>-tenant-id` unless `tenantId` is given |
| `UseAuth0SignIn(scheme, domain)` | the same, and `<scheme>-domain` unless `domain` is given |
| `UseAppleSignIn` | `<scheme>-client-id`, `<scheme>-team-id`, `<scheme>-key-id`, secret `<scheme>-private-key` |
| `UseSignInProvider(type, scheme, configure)` | as its type; `configure` sets `DisplayName`, `ButtonLabel` (the text of its button, empty means *Sign in with* and the name), `TenantId`, `Domain` and `TrustEmail`; throws for `OpenIdConnect` and `Keycloak` (Keycloak has `UseKeycloak`, other OpenID Connect providers go into the code or configuration of the auth server) |

Locally the parameters come from the user secrets of the app host:

```bash
dotnet user-secrets set "Parameters:google-client-id" "1234.apps.googleusercontent.com" --project src/MyApp.AppHost
dotnet user-secrets set "Parameters:google-client-secret" "<secret>" --project src/MyApp.AppHost
```

- **When you run the app**, the app host sets up a provider only when all its parameters are set. A provider without them stays off, and the app starts without asking for them.
- **When you deploy it** (Docker Compose, Kubernetes, Azure), every provider parameter is optional and you are never prompted for it. A provider whose parameters stay empty is not offered; fill them in the deployment (`.env`, `values.yaml`) to turn it on. On Azure Container Apps a secret needs a value. There a provider is only part of the deployment when all its parameters have values at `coworkee deploy azure`; set them and deploy again to turn it on.
- Only the auth server gets the values; the API gets none of them.
- Schemes are converted to lower case and checked as above; `keycloak` and `password` are already taken. Keycloak has its own [`UseKeycloak`](../hosting/aspire.md#keycloak), whose provider is of the type `Keycloak`.

`coworkee new Shop --sign-in-providers google,github` writes these lines into the app host, sets the buttons to icon and text (`--sign-in-provider-buttons IconOnly` or `Text` for another style) and, for Apple, GitHub, Spotify and Discord, adds the package `Coworkee.Auth.OAuth` (see the [CLI](../getting-started/cli.md)).

## On the admin page

The card *How users sign in* is on *Administration > Identity > Sign-in*, tab *Methods*. It lists the password and every sign-in provider. Administrators of the system tenant with `Settings.Manage` see the tab.

Each row shows the provider's icon, name, type and button label, a chip *From code* (with a lock) or *Added here*, and a switch that turns the provider on or off as a [sign-in method](#sign-in-methods). Drag a row by its handle to move its button (or use *Move up* and *Move down* in its menu); the order is saved at once. Changes by other administrators show in the list live.

![The card How users sign in: password, Keycloak from code, Google and GitHub added here, GitHub switched off](../assets/screenshots/sign-in-providers-admin.webp){ .shot loading=lazy }
![The same card in dark mode](../assets/screenshots/sign-in-providers-admin-dark.webp){ .shot loading=lazy }

*Add sign-in provider* shows the types as tiles; if the host lacks the package for a type, its tile says *Needs the package Coworkee.Auth.OAuth on the auth server*. The form then asks for the fields of the type and shows:

- the **callback URL** to register at the provider, with a copy button, and the link *Where do I register the app?* to the provider's guide,
- the **scheme**, prefilled with the type and fixed after saving,
- the **name** (list and linked accounts), the **button label** (empty is *Sign in with* and the name) and *Trust the email addresses*.

![Add sign-in provider: the types as tiles](../assets/screenshots/sign-in-provider-gallery.webp){ .shot loading=lazy }
![The form of an Entra ID provider with the callback URL to copy and the link to the guide](../assets/screenshots/sign-in-provider-form.webp){ .shot loading=lazy }

**Secrets** (client secret, Apple's private key) can be written but never read. After saving, the field shows `••••`, and the API only says that a secret is stored. If you leave the field empty, the stored secret is kept. When the type, the authority, the domain, the client id or the directory changes, you have to enter the secret again. Secrets are stored encrypted, with the key of the protected settings, and never logged.

Providers **from code** are locked; you change them in the code or configuration. Here you can only change their button label and their position. You can *Delete* only providers added here, and not if that would leave no way to sign in (*Keep at least one way to sign in.*).

**Test** (in the menu of a row and in the form of a saved provider) opens `<auth server>/Account/TestProvider?scheme=<scheme>` in a window. You sign in at the provider, and the page shows what it sent back: subject, email, whether the provider vouches for the address by the rule of its type (`TrustEmail` is not applied here), first and last name, or the provider's error.

The test signs nobody in, links and saves nothing, leaves the security log untouched and does not affect the administrator's own session. It also works for a provider that is switched off, so you can try one before you offer it. The menu offers *Test* when the API knows the auth server's address (`Coworkee:Account:PublicAuthUrl`, which the app host sets).

![The test window shows what the provider sent back](../assets/screenshots/sign-in-provider-test.webp){ .shot loading=lazy }

The page uses these endpoints (system tenant, `Settings.Manage`; not offered to the assistant or MCP, since they contain secrets):

| Endpoint | |
|---|---|
| `GET /api/v1/identity/sign-in-providers` | the providers, the types this host can add, the auth server's address and the sign-in methods in force |
| `POST /api/v1/identity/sign-in-providers` | add a provider (`SignInProviderRequest`) |
| `PUT /api/v1/identity/sign-in-providers/{id}` | change a provider added here; the scheme stays |
| `PUT /api/v1/identity/sign-in-providers/{id}/label` | the button label of any provider, also one from code |
| `PUT /api/v1/identity/sign-in-providers/order` | the order of all buttons |
| `DELETE /api/v1/identity/sign-in-providers/{id}` | remove a provider added here |

**How fast a change applies.** The auth server registers the providers as authentication schemes while it runs: an added, changed or removed provider takes effect within 15 seconds, without a restart. The providers from the code and configuration appear in the admin list once the auth server has started (it writes them into the table `cw.SignInProviders`, without their secrets). Until the migration that adds the table has run, the providers from the code keep working.

## Sign-in methods

The setting `Auth.SignInMethods` (scope `Global`) says what the sign-in page offers: `password` and the schemes of the providers, comma separated. The switches of the card change this setting; the changes apply when you save.

| Stored value | The sign-in page offers |
|---|---|
| unset | what the setting `Auth.LoginMode` (or `External:Mode`) said before, see [Sign-in methods at runtime](registration.md#sign-in-methods-at-runtime) |
| empty | the password and every provider, also providers added later (the page stores this while every switch is on) |
| `password,google` | exactly these |

Several rules make sure that nobody can lock everybody out:

- the card does not let you turn off the last switch,
- the server refuses a value with an unknown or malformed key, or one without a working method (*Keep at least one way to sign in.*), whichever host saves it,
- when none of the stored methods works any more (a provider was removed), the password stays on; the card warns *None of the chosen methods works, so the password stays on.* and the auth server logs it once,
- the operator's override `Coworkee:Auth:External:ModeOverride` still takes precedence over everything; the card then shows the fixed mode and locks the switches.

![None of the stored methods works: the card warns that the password stays on](../assets/screenshots/sign-in-methods-forced-warning.webp){ .shot loading=lazy }

If the password is not one of the methods, the sign-in page shows no password form, no registration and no passkeys.

**Straight to the provider.** When a single provider is the only sign-in method, the card offers *Go straight to the only sign-in provider* (`Auth.SkipToSingleProvider`, default off). The sign-in page then sends visitors to the provider at once. You can still see the page in the [preview](sign-in-pages.md#on-the-page-sign-in) and with `/Account/Login?direct=0`. The back link of the error page contains `direct=0`, so a failed sign-in does not end in a loop.

After signing out, the app goes to `/`, which asks for a sign-in. If the user still has a session at the provider, that session signs them straight back in, as is usual with single sign-on. To sign in as someone else, sign out at the provider as well, or open the sign-in page with `?direct=0`.

The settings reach the auth server through the settings cache: at once with Redis, otherwise within a minute.

## Buttons

Two options of the sign-in design decide how the buttons look:

| Option | Values |
|---|---|
| `ProviderButtons` | `IconAndText` (recommended), `IconOnly`, `Text` |
| `ProviderButtonColors` | `Neutral` (the theme's button), `Brand` (the provider's color; Google's button stays light, Spotify's text dark, as their rules require) |

If they are not set, the buttons stay as before: text only, without an icon, in the theme's style. The icons are compiled into the library, so nothing is loaded from another site; with `IconUrl` you give a provider an icon of your own. With `IconOnly` each button keeps its label as accessible name and tooltip.

![Icon and text, neutral, in the layout Card](../assets/screenshots/sign-in-buttons-icon-text.webp){ .shot loading=lazy }
![Icon only in the layout Spotlight, dark](../assets/screenshots/sign-in-buttons-icon-only.webp){ .shot loading=lazy }
![Brand colors in Card (light) and Split (dark)](../assets/screenshots/sign-in-buttons-brand.webp){ .shot loading=lazy }

```json
"Coworkee": { "Auth": { "Design": { "ProviderButtons": "IconAndText", "ProviderButtonColors": "Brand" } } }
```

The button style belongs to each design. You edit it on the tab *Appearance*, in the section *Buttons of the sign-in providers* of a design:

- what the buttons show: *As today*, *Icon and text*, *Icon only*, *Text only*
- their colors: *As today*, *Neutral*, *Brand colors*
- where they sit (`ProviderPlacement`): *Above the password form* or *Below the password form*, then after the line *Or sign in with*

*Change in Appearance* on the tab *Methods* takes you there and opens the active design at that section. A [named design](sign-in-pages.md#designs-per-theme) has its own button style: `ProviderButtons`, `ProviderButtonColors` and `ProviderPlacement` in its entry of `Design:Designs`. In the app host you set the style with `options.SignIn.ProviderButtons` and `options.SignIn.ProviderButtonColors`; apps from the template with sign-in providers start with `IconAndText`.

A sign-in page of your own renders the buttons with the partial `_Providers` (model `ProviderButtonsModel`), see [Sign-in pages](sign-in-pages.md#own-designs).

## Linked accounts

The account page of the auth server has *Linked accounts* (`/Account/Manage/LinkedAccounts`) while providers are offered or the user has linked accounts. There users see their linked accounts. They can link an account of every offered provider they have none of yet (*Link Google*), and unlink accounts. An account that is linked to another user is refused.

Unlinking requires that another way in remains: the password (while it is a sign-in method), another account of an offered provider, or a passkey. Otherwise the page says *This is your only way to sign in. Set a password or link another account first.* Accounts of providers that are no longer offered show as *no longer offered* and can be unlinked. The [security log](../modules/auditing.md#security-log) records linking and unlinking as `ExternalLoginLinked` and `ExternalLoginRemoved`.

![Linked accounts in dark mode](../assets/screenshots/linked-accounts.webp){ .shot loading=lazy }

This is also how you use providers whose addresses never count as verified (GitHub, Spotify): a user signed in with the password links the account here, and later signs in with it.

## The package Coworkee.Auth.OAuth

Apple, GitHub, Spotify and Discord use OAuth 2.0 with rules of their own. Their handlers come with the package `Coworkee.Auth.OAuth` (based on [AspNet.Security.OAuth](https://github.com/aspnet-contrib/AspNet.Security.OAuth.Providers)). The other types are built into the auth server.

Reference it in the project that both hosts share, and depend on `CoworkeeAuthOAuthModule` in the module that both hosts load. The auth server then signs users in with these providers, and the API's admin page offers their types. In the template these are the infrastructure project and its module:

```xml
<!-- src/MyApp.Infrastructure/MyApp.Infrastructure.csproj -->
<CoworkeePackage Include="Coworkee.Auth.OAuth" />
<!-- Directory.Packages.props -->
<PackageVersion Include="Coworkee.Auth.OAuth" Version="$(CoworkeeVersion)" />
```

```csharp
[DependsOn(typeof(MyAppApplicationModule), typeof(CoworkeeIdentityModule), typeof(Coworkee.Auth.OAuth.CoworkeeAuthOAuthModule))]
public sealed class MyAppInfrastructureModule : CoworkeeModule
```

The template option `signInProviders` does this when it lists `apple`, `github`, `spotify` or `discord`.

## Upgrading

- Add a migration for the new table `cw.SignInProviders`: `coworkee migrations add SignInProviders`.
- Nothing else changes by itself: the stored `Auth.LoginMode` keeps its meaning until somebody saves the sign-in methods, and the buttons look as before until the design sets `ProviderButtons` or `ProviderButtonColors`.
