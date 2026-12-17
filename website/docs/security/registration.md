# Registration and sign-in rules

New users register themselves on the auth server with a wizard. It is server-rendered like the other account pages and needs no script:

1. **Account**: email and password (checked against the password rules), plus the [user fields](user-fields.md) placed on this step.
2. **Personal data**: first and last name, phone and, when required, the postal address, plus the user fields of the app asked at registration (company, country, consents, ...). The step is skipped when it shows nothing.
3. **Role**: only when roles are offered for registration; the user may pick several.
4. **Documents** or **Summary**: the summary of everything entered, plus one upload per document slot when documents are required. Browsers cannot keep a chosen file across pages, so the documents come with the final submit.

In the documents step each slot is a drop zone: its name (required ones marked with *), the hint, and its rule in words (*Images, PDF · up to 10 MB*). The user drops a file on it or clicks to choose one; the zone then shows the file name, its size, an icon for the type and a button to remove it. The browser checks the file against the slot's real rules right away, including wildcards the `accept` attribute cannot express (`application/vnd.openxmlformats-officedocument.*`) and the largest size, and says under the zone what is wrong. Above the submit button a box lists the required documents still missing, and the submit stays blocked until they are there and every file fits. The server checks again on the submit, as before. Without script the native file fields work as they are.

Every step checks its fields before the next one opens; *Back* keeps what was entered. Between the steps the input travels encrypted (ASP.NET Core data protection, two hours) in a hidden field, so the server keeps no session. The last submit checks all steps again.

The last step can ask for a captcha (Google reCAPTCHA, Cloudflare Turnstile, hCaptcha or Friendly Captcha), chosen on the page *Sign-in*: the server checks it before it validates, scans or creates anything, and the browser keeps the form (and the chosen files) while the widget is unsolved. A sign-up completed with a sign-in provider skips it. See [Captcha](captcha.md).

![The last step of the registration: the summary before Create account](../assets/screenshots/registration-summary-light.webp){ .shot loading=lazy }

## Settings admins change at runtime

Under **Administration > Settings > Accounts**, and together with the sign-in settings, the registration form and the look of the sign-in page on **Administration > Identity > Sign-in** (see [Sign-in pages](sign-in-pages.md#on-the-page-sign-in)):

| Setting | Default | Meaning |
|---|---|---|
| `Account.AllowRegistration` | `false` | shows the wizard and the *Create an account* link; lets external sign-ins create accounts |
| `Account.RegistrationRequiresActivation` | `true` | new accounts stay inactive until an administrator activates them; administrators get a notification (when `Coworkee.Notifications` runs in the auth host) |
| `Account.RegistrationRequiresEmailConfirmation` | `true` | the user confirms the address with the link in the mail before the first sign-in |
| `Auth.SignInMethods` | unset | the password and the [sign-in providers](sign-in-providers.md) the sign-in page offers; on the page *Sign-in*, tab *Methods*, see [Sign-in methods at runtime](#sign-in-methods-at-runtime) |
| `Auth.SkipToSingleProvider` | `false` | the sign-in page sends visitors straight to the provider when it is the only sign-in method |
| `Auth.LoginMode` | `External:Mode` (`Both`) | the former setting of the sign-in methods, read while `Auth.SignInMethods` is unset; defined only when a provider is in the configuration |

Defaults for a fresh installation come from configuration, for example `Coworkee:Settings:Defaults:Account.AllowRegistration = true`.

![After the registration: confirm the address, an administrator activates the account](../assets/screenshots/registration-activation-light.webp){ .shot loading=lazy }

![The confirmed address in German, dark: Ein Administrator schaltet neue Konten frei](../assets/screenshots/registration-confirmed-dark-de.webp){ .shot loading=lazy }

## Configuration

```json
"Coworkee": {
  "Registration": {
    "RequireAddress": true,
    "AllowedEmails": [ "*@example.com" ],
    "Password": { "RequiredLength": 8, "RequireUppercase": true, "RequireLowercase": true, "RequireDigit": true, "RequireNonAlphanumeric": false },
    "RequireDocuments": true,
    "Documents": [
      {
        "Name": "Passport", "Description": "A scan of your passport",
        "Names": { "de": "Reisepass" }, "Descriptions": { "de": "Ein Scan Ihres Reisepasses" },
        "ContentTypes": [ "image/*", "application/pdf" ], "MaxSize": 4000000
      },
      { "Name": "Certificate", "Required": false, "ContentTypes": [ "application/pdf" ] }
    ]
  }
}
```

| Setting | Meaning |
|---|---|
| `RequireAddress` | street, zip code, city and country are required in step 2 (the default of the built-in address fields; a change on the page *User fields* wins) |
| `NameEntry` | `Separate` (default): first and last name as two fields; `Single`: one field *Full name*, split at the first blank; also on the page *Sign-in*, tab *Registration* |
| `AllowedEmails` | patterns with `*` an address must match to register; empty allows all |
| `Password` | ASP.NET Core Identity's `PasswordOptions`; the defaults of the [password rule settings](clients.md#password-rules-and-lockout), which apply to every password, also the ones admins set |
| `RequireDocuments` | shows the document uploads |
| `Documents` | one slot per document: `Name`, `Description`, `Required` (default `true`), `ContentTypes` (wildcards like `image/*` or `application/vnd.openxmlformats-officedocument.*`, empty accepts all), `MaxSize` in bytes (empty or 0 for no limit); `Names` and `Descriptions` per language (`de-AT` before `de`) for what the user reads, `Name` and `Description` are the fallback and `Name` is what stores file the document under |

Admins edit the same values under **Settings > App settings > Registration**. Each document opens in a dialog with three sections: *Shown to the user* (name and hint, in every language), *Translations (optional)* (only for multilingual apps: a row per language, labeled *Translation for German* and so on, shown instead of the text above to users of that language) and *Upload* (required, accepted file types found by searching every known MIME type, or added as a whole group, largest file).

On the admin page **Sign-in** (tab *Registration*), the card *Documents at registration* holds the same values: the switch *Ask new users for documents* turns the step on, then the requested documents are a list of rules, one line each (*Passport · Required · Image, PDF document · up to 10 MB*). *Request a document* adds one and a click on a line edits it, both in a dialog with the name, the hint, the accepted file types (a list of chips, searched by name, extension or MIME type, or added as a group), the largest file in KB, MB or GB and the names in other languages. Nothing requested means the registration skips the step, even with the switch on. You upload nothing yourself here; you only say what new users have to upload.

## Roles offered in the registration

A role with **Offered in the registration** (on the role page, `RoleRequest.SelectableForRegistration`, null keeps the value, `SeedRole(..., SelectableForRegistration: true)`) appears in step 3. Sending a role that is not offered fails the step. System roles are never offered. Turning the flag on needs `Identity.Users.Manage` and every permission the role grants (`identity.role_offer_more_permissions` otherwise), so a role manager cannot hand strangers more than he holds himself; the same holds for *Given to new users* ([default roles](../features/identity.md#owners-default-group-and-default-role)). Besides the roles picked here, every registered account, also one created by an external sign-in, gets the default roles and joins the default group.

The flag is a column of `cw.Roles`. Apps with their own migrations add one after updating: `dotnet ef migrations add RoleSelectableForRegistration`.

## Where documents go

Before the account is created, every document goes through the [virus scan](../modules/storage.md#virus-scan) of the auth host: a finding (*"Passport" was refused: the virus scan found Eicar-Test-Signature.*) or a scanner that gave no verdict keeps the user on the documents step with the message. The auth server hands every file to an `IRegistrationDocumentStore` (in `Coworkee.Application.Registration`). It runs as the new user in the same unit of work that creates the account:

```csharp
public interface IRegistrationDocumentStore
{
    Task SaveAsync(RegistrationDocument document, CancellationToken cancellationToken);
}
```

- **`Coworkee.Files`** brings a default: the files land in *Registrations/{email}*. That folder has a single grant, for the new user through the role *Registration documents* (which may view files). Global file grants (`Files.View`, `Files.Manage`) do not reach the *Registrations* tree, neither in the file manager nor through OData; only the user and holders of `Files.Registrations.View` see it. Administrators have it like every permission; grant it to a role for others who check registrations.
- **Your own store** wins over the default when your module registers it later (`services.AddScoped<IRegistrationDocumentStore, MyStore>()`). An app with its own document module stores them there, for example as documents of the type *Registration*, owned by the user and not public.

The store has to live in the **auth server host**, where the registration runs; a store in the API host does not count. The auth host loads no `Coworkee.Files` on its own (it would bring the file api along), so it depends on `CoworkeeFileRegistrationDocumentsModule`: the store and the file tables, no endpoints. `CoworkeeFilesModule` depends on it as well, and the store is registered with `TryAdd`, so any store registered by the app wins.

```csharp
[DependsOn(typeof(MyAppInfrastructureModule), typeof(CoworkeeAuthServerModule), typeof(Coworkee.Files.CoworkeeFileRegistrationDocumentsModule))]
internal sealed class MyAppAuthModule : CoworkeeModule;
```

The app template does this in its auth host when it has `Coworkee.Files`; with samples the documents go to its *Documents* module instead (`MyAppRegistrationDocumentsModule`). The auth server shares the blob storage of the API (the files volume of a deployment), so the API serves the uploaded files. `coworkee update` points apps whose auth module lacks a store to this line.

Documents asked for without any store never stop the auth server (an admin turns them on while it runs): the registration skips the documents step and the auth server logs an error that names the missing `IRegistrationDocumentStore` and `CoworkeeFileRegistrationDocumentsModule`.

## Sign-in rules

```json
"Coworkee": {
  "Auth": {
    "External": { "Mode": "Both" },
    "Login": { "AllowUserName": true, "AllowedEmails": [ "*@example.com" ] }
  }
}
```

| Setting | Meaning |
|---|---|
| `External:Mode` | `Internal` shows only the password form, `External` only the provider buttons (and hides the registration), `Both` shows both; the default of the setting `Auth.LoginMode`, which counts while `Auth.SignInMethods` is unset |
| `Login:AllowUserName` | the password form takes the user name as well as the email |
| `Login:AllowedEmails` | patterns an address must match to sign in, with a password or externally; empty allows all |

Accounts whose email is not confirmed cannot sign in with a password. Inactive accounts (waiting for activation or deactivated) get neither a session nor tokens, with no sign-in method: password, passkey, sign-in provider, refresh token, API key or impersonation. The right password of an inactive account shows *This account is not active yet or was deactivated.*, a wrong one the usual *Email or password is not correct.*; the security log records the reason `Inactive`. Administrators find such accounts on **Administration > Users** (column *Active*) or through the link of the notification *New registration*, and activate them there; the user then gets a mail that the account is ready.

![Administration > Users: the new account waits with Active switched off (Ember, dark)](../assets/screenshots/registration-users-dark.webp){ .shot loading=lazy }

### Sign-in methods at runtime

The sign-in page offers the password and the sign-in providers that the setting `Auth.SignInMethods` (scope `Global`) names. Administrators switch them on **Administration > Identity > Sign-in**, tab *Methods*, which also adds, orders and tests the providers: see [Sign-in methods](sign-in-providers.md#sign-in-methods). The setting is always defined; it no longer shows on the generic settings page.

While `Auth.SignInMethods` is unset, the sign-in methods of before stay: the stored `Auth.LoginMode`, else `External:Mode`. So an upgraded app offers what it offered, until somebody saves the methods on the page *Sign-in*:

| `Auth.SignInMethods` | `Auth.LoginMode` (stored, else `External:Mode`) | The sign-in page offers |
|---|---|---|
| unset | `Internal` | the password |
| unset | `External` | every provider, no password |
| unset | `Both` | the password and every provider |
| empty | any | the password and every provider, also providers added later |
| `password,google` | any | exactly these |

A stored `Auth.LoginMode` that is no mode name falls back to `External:Mode`. `Auth.LoginMode` stays defined while a provider is in the configuration, now only on the page *Sign-in*; the host of the settings API need not be the auth server: it reads `External:Mode` and the display names of the providers from its configuration, never their secrets (the Aspire app host passes both, see [Keycloak](../hosting/aspire.md#keycloak)).

No selection leaves the page without a way in: the server refuses to store one without a working method, and a stored one whose methods all stopped working (a provider was removed) keeps the password on. Without any provider in force the sign-in page always shows the password form. Without the password as method there is no registration with a password and no passkeys; a provider's first sign-in can still create an account (see below).

`Auth.SkipToSingleProvider` (default `false`) sends visitors straight to the provider when a single provider is the only sign-in method; `/Account/Login?direct=0` still shows the page, see [Straight to the provider](sign-in-providers.md#sign-in-methods).

An admin who leaves only a provider on while that provider is down locks everybody out, and the stored setting would win over any configuration change. The operator's way back is `Coworkee:Auth:External:ModeOverride`: when set, it wins over `Auth.SignInMethods` and `Auth.LoginMode` (`Internal` the password, `External` every provider, `Both` both; still the password form without a provider). Set `Coworkee__Auth__External__ModeOverride=Both` (or `Internal`) as an environment variable of the auth server and restart it; after the setting is fixed, remove the override. Set it for the API as well (the host of the settings): the page *Sign-in* then shows the fixed mode and locks the switches, so nobody changes a value that has no effect.

## External sign-in and existing accounts

On an external sign-in the auth server looks for the user by the linked login, then by email, then creates one:

- **Joining by email** needs a verified address: the provider vouches for it (`email_verified: true` for OpenID Connect providers; GitHub and Spotify never do, personal Microsoft accounts always, work and school accounts and Entra ID with `xms_edov`, see the [types](sign-in-providers.md#types)), or the provider is configured with `TrustEmail` (`Coworkee:Auth:External:Providers:{scheme}:TrustEmail`, or the switch *Trust the email addresses* on the admin page). Otherwise users link the account themselves under [Linked accounts](sign-in-providers.md#linked-accounts). The Keycloak of the app host is trusted (`CoworkeeKeycloakOptions.TrustEmail`, default `true`), its realm belongs to the app.
- A local account whose own address is **not confirmed** is never joined: someone may have registered an address that is not theirs. The owner confirms it first.
- **New accounts** need `AutoProvision` and `Account.AllowRegistration`, and the address must match `Registration:AllowedEmails`. They follow `Account.RegistrationRequiresActivation`: an inactive account waits for an administrator, who gets a notification.

### Completing an external sign-up

When the provider does not deliver everything the registration asks for, a new user goes through a short completion step on the auth server before an account or a session exists. It is the wizard without the account step: the email comes from the provider, the names are filled in from it.

- **Personal data** when a field the registration requires is empty: the provider sent no first or last name, `RequireAddress` is on, or a required [user field](user-fields.md) of the app (fields of the account step are asked here too),
- **Role** when roles are offered for registration,
- **Documents** when `RequireDocuments` is on.

Without any of these the account is created right away as before. The step reads the login from the external cookie once and then carries it in the encrypted wizard state. The last submit creates the account with the linked login and a confirmed email; without activation the user is signed in and sent back to the app, otherwise the page says that an administrator activates the account.

## No anonymous pages

`CoworkeeClientOptions.AllowAnonymous = false` sends every visitor who is not signed in from every page of the layout straight to the sign-in, with the page as return address. The setup wizard and library pages marked `[AllowAnonymous]` stay reachable, such as a [CMS page](../modules/cms.md#access-rules) open to everyone (an app's own `[AllowAnonymous]` pages still send to the sign-in). The BFF and the API keep their own rules either way.

```csharp
builder.Services.AddCoworkeeClient(baseAddress, options => options.AllowAnonymous = false);
```

## Languages

The account pages, including the security pages under *Account/Manage* (change password, two-step verification), follow the browser language (`Accept-Language`). The English text is the key; `Texts/de.json` in `Coworkee.AuthServer` holds German. The document slots take their texts per language from `Names` and `Descriptions`.

The administrators' notification *New registration* is localizable: it is stored with the English texts as keys and the name and email as arguments, and every administrator reads it in the language of the app (`New registration` and `{0} ({1}) waits for activation.` in the app's texts).

## Updating

- `cw.Notifications` gets the column `Arguments` (`text[]`): `dotnet ef migrations add NotificationArguments`.
- Registration folders of `Coworkee.Files` are no longer visible with `Files.View` alone; roles that should see them need `Files.Registrations.View`.
