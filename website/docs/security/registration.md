# Registration and sign-in rules

New users register themselves on the auth server with a wizard. Like the other account pages it is rendered on the server and needs no script. It has these steps:

1. **Account**: email and password (checked against the password rules), plus the [user fields](user-fields.md) placed on this step.
2. **Personal data**: first and last name, phone and, when required, the postal address, plus the user fields of the app that the registration asks for (company, country, consents, ...). The step is skipped when it has nothing to show.
3. **Role**: only when roles are offered for registration; the user may pick several.
4. **Documents** or **Summary**: the summary of everything entered, plus one upload per document slot when documents are required. Browsers cannot keep a chosen file across pages, so the documents are sent with the final submit.

In the documents step each slot is a drop zone. It shows its name (required ones marked with *), the hint and the rule in words (*Images, PDF · up to 10 MB*). The user drops a file on it or clicks to choose one. The zone then shows the file name, its size, an icon for the type and a button to remove it.

The browser checks the file against the slot's real rules right away and says under the zone what is wrong. This includes wildcards that the `accept` attribute cannot express (`application/vnd.openxmlformats-officedocument.*`) and the largest size. Above the submit button a box lists the required documents that are still missing. The submit stays blocked until they are there and every file fits. On the submit the server checks everything again, as before. Without script the native file fields work as they are.

Every step checks its fields before the next one opens; *Back* keeps what was entered. Between the steps the input is kept in an encrypted hidden field (ASP.NET Core data protection, two hours), so the server needs no session. The last submit checks all steps again.

The last step can ask for a captcha (Google reCAPTCHA, Cloudflare Turnstile, hCaptcha, Friendly Captcha or the self-hosted proof of work). You choose it on the page *Sign-in*. The server checks it before it validates, scans or creates anything, and the browser keeps the form (and the chosen files) while the widget is unsolved. A sign-up completed with a sign-in provider skips it. See [Captcha](captcha.md).

![The last step of the registration: the summary before Create account](../assets/screenshots/registration-summary-light.webp){ .shot loading=lazy }

## Settings that admins change at runtime

You find these settings under **Administration > Settings > Accounts**. The page **Administration > Identity > Sign-in** has them too, together with the sign-in settings, the registration form and the look of the sign-in page (see [Sign-in pages](sign-in-pages.md#on-the-page-sign-in)):

| Setting | Default | Meaning |
|---|---|---|
| `Account.AllowRegistration` | `false` | shows the wizard and the *Create an account* link, and lets external sign-ins create accounts |
| `Account.RegistrationRequiresActivation` | `true` | new accounts stay inactive until an administrator activates them; administrators get a notification (when `Coworkee.Notifications` runs in the auth host) |
| `Account.RegistrationRequiresEmailConfirmation` | `true` | the user confirms the address with the link in the mail before the first sign-in |
| `Auth.SignInMethods` | unset | the password and the [sign-in providers](sign-in-providers.md) the sign-in page offers; on the page *Sign-in*, tab *Methods*, see [Sign-in methods at runtime](#sign-in-methods-at-runtime) |
| `Auth.SkipToSingleProvider` | `false` | the sign-in page sends visitors straight to the provider when it is the only sign-in method |
| `Auth.LoginMode` | `External:Mode` (`Both`) | the former setting of the sign-in methods, used while `Auth.SignInMethods` is unset; it is defined only when a provider is in the configuration |

The defaults for a new installation come from the configuration, for example `Coworkee:Settings:Defaults:Account.AllowRegistration = true`.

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
| `RequireAddress` | street, zip code, city and country are required in step 2 (this is the default of the built-in address fields; a change on the page *User fields* takes precedence) |
| `NameEntry` | `Separate` (default): first and last name as two fields; `Single`: one field *Full name*, split at the first blank; also on the page *Sign-in*, tab *Registration* |
| `AllowedEmails` | patterns with `*`; an address must match one of them to register; empty allows all |
| `Password` | ASP.NET Core Identity's `PasswordOptions`; the defaults of the [password rule settings](clients.md#password-rules-and-lockout), which apply to every password, also the ones admins set |
| `RequireDocuments` | shows the document uploads |
| `Documents` | one slot per document: `Name`, `Description`, `Required` (default `true`), `ContentTypes` (wildcards like `image/*` or `application/vnd.openxmlformats-officedocument.*`, empty accepts all), `MaxSize` in bytes (empty or 0 for no limit); `Names` and `Descriptions` per language (`de-AT` before `de`) for what the user reads. `Name` and `Description` are the fallback, and stores file the document under `Name` |

Admins edit the same values under **Settings > App settings > Registration**. Each document opens in a dialog with three sections:

- *Shown to the user*: name and hint, in every language.
- *Translations (optional)*: only for multilingual apps. There is one row per language, labeled *Translation for German* and so on; users of that language see it instead of the text above.
- *Upload*: whether the document is required, the accepted file types (found by searching every known MIME type, or added as a whole group) and the largest file.

On the admin page **Sign-in** (tab *Registration*), the card *Documents at registration* holds the same values. The switch *Ask new users for documents* turns the step on. Below it, the requested documents are a list of rules, one line each (*Passport · Required · Image, PDF document · up to 10 MB*).

*Request a document* adds one, and a click on a line edits it. Both open a dialog with the name, the hint, the accepted file types (a list of chips, searched by name, extension or MIME type, or added as a group), the largest file in KB, MB or GB and the names in other languages. If no document is requested, the registration skips the step, even with the switch on. You upload nothing yourself here; you only say what new users have to upload.

## Roles offered in the registration

Step 3 shows the roles with **Offered in the registration** (on the role page, `RoleRequest.SelectableForRegistration`, null keeps the value, `SeedRole(..., SelectableForRegistration: true)`). If someone sends a role that is not offered, the step fails. System roles are never offered.

To turn the flag on you need `Identity.Users.Manage` and every permission the role grants (otherwise `identity.role_offer_more_permissions`). That way a role manager cannot hand strangers more than they hold themselves. The same applies to *Given to new users* ([default roles](../features/identity.md#owners-default-group-and-default-role)). Besides the roles picked here, every registered account gets the default roles and joins the default group, also one created by an external sign-in.

The flag is a column of `cw.Roles`. Apps with their own migrations need to add one after updating: `dotnet ef migrations add RoleSelectableForRegistration`.

## Where documents go

Before the account is created, every document goes through the [virus scan](../modules/storage.md#virus-scan) of the auth host. If the scan finds something (*"Passport" was refused: the virus scan found Eicar-Test-Signature.*) or the scanner gives no verdict, the user stays on the documents step and sees the message.

The auth server passes every file to an `IRegistrationDocumentStore` (in `Coworkee.Application.Registration`). It runs as the new user in the same unit of work that creates the account:

```csharp
public interface IRegistrationDocumentStore
{
    Task SaveAsync(RegistrationDocument document, CancellationToken cancellationToken);
}
```

- **`Coworkee.Files`** comes with a default store that puts the files into *Registrations/{email}*. That folder has a single grant, for the new user through the role *Registration documents* (which may view files). Global file grants (`Files.View`, `Files.Manage`) do not reach the *Registrations* tree, neither in the file manager nor through OData; only the user and holders of `Files.Registrations.View` see it. Administrators have this permission like every other one. If others are to check registrations, grant it to a role.
- **Your own store** replaces the default when your module registers it later (`services.AddScoped<IRegistrationDocumentStore, MyStore>()`). An app with its own document module stores the documents there, for example as documents of the type *Registration*, owned by the user and not public.

The store has to live in the **auth server host**, because that is where the registration runs; a store in the API host does not count. The auth host does not load `Coworkee.Files` by itself, as that would bring the file api along. Instead it depends on `CoworkeeFileRegistrationDocumentsModule`, which contains the store and the file tables, but no endpoints. `CoworkeeFilesModule` depends on it as well. The store is registered with `TryAdd`, so any store registered by the app takes precedence.

```csharp
[DependsOn(typeof(MyAppInfrastructureModule), typeof(CoworkeeAuthServerModule), typeof(Coworkee.Files.CoworkeeFileRegistrationDocumentsModule))]
internal sealed class MyAppAuthModule : CoworkeeModule;
```

The app template does this in its auth host when it has `Coworkee.Files`; with samples the documents go to its *Documents* module instead (`MyAppRegistrationDocumentsModule`). The auth server shares the blob storage of the API (the files volume of a deployment), so the API serves the uploaded files. If the auth module of an app has no store, `coworkee update` points to this line.

If documents are requested but there is no store at all, the auth server still runs (an admin may turn them on while it is running). The registration then skips the documents step, and the auth server logs an error that names the missing `IRegistrationDocumentStore` and `CoworkeeFileRegistrationDocumentsModule`.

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
| `External:Mode` | `Internal` shows only the password form, `External` only the provider buttons (and hides the registration), `Both` shows both; this is the default of the setting `Auth.LoginMode`, which applies while `Auth.SignInMethods` is unset |
| `Login:AllowUserName` | the password form accepts the user name as well as the email |
| `Login:AllowedEmails` | patterns; an address must match one of them to sign in, with a password or externally; empty allows all |

Accounts whose email is not confirmed cannot sign in with a password.

Inactive accounts (waiting for activation or deactivated) get neither a session nor tokens, whatever the sign-in method: password, passkey, sign-in provider, refresh token, API key or impersonation. With the right password of an inactive account the user sees *This account is not active yet or was deactivated.*, with a wrong one the usual *Email or password is not correct.* The security log records the reason `Inactive`.

Administrators find such accounts on **Administration > Users** (column *Active*) or through the link of the notification *New registration*, and activate them there. The user then gets a mail that the account is ready.

![Administration > Users: the new account waits with Active switched off (Ember, dark)](../assets/screenshots/registration-users-dark.webp){ .shot loading=lazy }

### Sign-in methods at runtime

The sign-in page offers the password and the sign-in providers that the setting `Auth.SignInMethods` (scope `Global`) names. Administrators turn them on and off on **Administration > Identity > Sign-in**, tab *Methods*. That tab is also where they add, order and test the providers: see [Sign-in methods](sign-in-providers.md#sign-in-methods). The setting is always defined; it no longer shows on the generic settings page.

While `Auth.SignInMethods` is unset, the previous sign-in methods stay in force: the stored `Auth.LoginMode`, otherwise `External:Mode`. An upgraded app therefore offers what it offered before, until somebody saves the methods on the page *Sign-in*:

| `Auth.SignInMethods` | `Auth.LoginMode` (stored, else `External:Mode`) | The sign-in page offers |
|---|---|---|
| unset | `Internal` | the password |
| unset | `External` | every provider, no password |
| unset | `Both` | the password and every provider |
| empty | any | the password and every provider, also providers added later |
| `password,google` | any | exactly these |

If a stored `Auth.LoginMode` is not the name of a mode, `External:Mode` is used. `Auth.LoginMode` stays defined while a provider is in the configuration, but now shows only on the page *Sign-in*.

The host of the settings API need not be the auth server. It reads `External:Mode` and the display names of the providers from its own configuration, but never their secrets (the Aspire app host passes both, see [Keycloak](../hosting/aspire.md#keycloak)).

The page always keeps a way to sign in:

- The server refuses to store a selection without a working method.
- If all methods of a stored selection have stopped working (a provider was removed), the password stays on.
- Without any provider in force the sign-in page always shows the password form.

If the password is not one of the methods, there is no registration with a password and there are no passkeys. A provider's first sign-in can still create an account (see below).

`Auth.SkipToSingleProvider` (default `false`) sends visitors straight to the provider when a single provider is the only sign-in method; `/Account/Login?direct=0` still shows the page, see [Straight to the provider](sign-in-providers.md#sign-in-methods).

If an admin leaves only one provider on and that provider is down, nobody can sign in any more, and the stored setting takes precedence over any configuration change. For this case the operator has `Coworkee:Auth:External:ModeOverride`. When it is set, it takes precedence over `Auth.SignInMethods` and `Auth.LoginMode` (`Internal` the password, `External` every provider, `Both` both; without a provider it is still the password form).

Set `Coworkee__Auth__External__ModeOverride=Both` (or `Internal`) as an environment variable of the auth server and restart it. Remove the override after you have fixed the setting. Set it for the API as well (the host of the settings): the page *Sign-in* then shows the fixed mode and locks the switches, so nobody changes a value that has no effect.

## External sign-in and existing accounts

On an external sign-in the auth server looks for the user by the linked login, then by email. If there is none, it creates one:

- **Joining by email** needs a verified address. Either the provider vouches for it (`email_verified: true` for OpenID Connect providers; GitHub and Spotify never do, personal Microsoft accounts always, work and school accounts and Entra ID with `xms_edov`, see the [types](sign-in-providers.md#types)), or the provider is configured with `TrustEmail` (`Coworkee:Auth:External:Providers:{scheme}:TrustEmail`, or the switch *Trust the email addresses* on the admin page). Otherwise users link the account themselves under [Linked accounts](sign-in-providers.md#linked-accounts). The Keycloak of the app host is trusted (`CoworkeeKeycloakOptions.TrustEmail`, default `true`), because its realm belongs to the app.
- A local account whose own address is **not confirmed** is never joined, because someone may have registered an address that is not theirs. The owner has to confirm it first.
- **New accounts** need `AutoProvision` and `Account.AllowRegistration`, and the address must match `Registration:AllowedEmails`. They follow `Account.RegistrationRequiresActivation`: an inactive account waits for an administrator, who gets a notification.

### Completing an external sign-up

When the provider does not deliver everything the registration asks for, a new user goes through a short completion step on the auth server before an account or a session exists. It is the wizard without the account step. The email comes from the provider, and the names are prefilled with what it sent. The step asks for:

- **Personal data** when a field the registration requires is empty: if the provider sent no first or last name, `RequireAddress` is on, or a required [user field](user-fields.md) of the app is empty (this includes the fields of the account step),
- **Role** when roles are offered for registration,
- **Documents** when `RequireDocuments` is on.

If none of these apply, the account is created right away as before. The step reads the login from the external cookie once and then keeps it in the encrypted wizard state. The last submit creates the account with the linked login and a confirmed email. If no activation is needed, the user is signed in and sent back to the app; otherwise the page says that an administrator activates the account.

## No anonymous pages

With `CoworkeeClientOptions.AllowAnonymous = false`, visitors who are not signed in are sent from every page of the layout straight to the sign-in, with the page as return address. The setup wizard and library pages marked `[AllowAnonymous]` stay reachable, such as a [CMS page](../modules/cms.md#access-rules) open to everyone (an app's own `[AllowAnonymous]` pages still send visitors to the sign-in). The BFF and the API keep their own rules either way.

```csharp
builder.Services.AddCoworkeeClient(baseAddress, options => options.AllowAnonymous = false);
```

## Languages

The account pages, including the security pages under *Account/Manage* (change password, two-step verification), follow the browser language (`Accept-Language`). The English text is the key; `Texts/de.json` in `Coworkee.AuthServer` holds the German texts. The document slots take their texts per language from `Names` and `Descriptions`.

The administrators' notification *New registration* can be localized: it is stored with the English texts as keys and the name and email as arguments, and every administrator reads it in the language of the app (`New registration` and `{0} ({1}) waits for activation.` in the app's texts).

## Updating

- `cw.Notifications` gets the column `Arguments` (`text[]`): `dotnet ef migrations add NotificationArguments`.
- Registration folders of `Coworkee.Files` are no longer visible with `Files.View` alone; roles that should see them need `Files.Registrations.View`.
