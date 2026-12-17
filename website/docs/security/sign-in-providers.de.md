# Anmeldeanbieter

Benutzer melden sich mit einem Konto an, das sie schon haben: Google, Microsoft, Entra ID, Apple, LinkedIn, Auth0, GitHub, Spotify, Discord, Keycloak oder jeder andere OpenID-Connect-Anbieter. Jeder Anmeldeanbieter bekommt einen Button auf der Anmeldeseite des Auth-Servers. Ein Anbieter kommt aus einer von drei Quellen, und alle drei lassen sich mischen:

- aus dem **Code** des Auth-Hosts (`AuthServerOptions.External`) oder seiner **Konfiguration** (`Coworkee:Auth:External:Providers`),
- aus dem **Aspire-App-Host** (`options.UseGoogleSignIn()` und seine Geschwister), der die Zugangsdaten als Parameter weitergibt,
- von der **Admin-Seite** *Administration > Identität > Anmeldung*, zur Laufzeit und ohne Neustart.

Anmeldeanbieter gelten für die ganze Installation, für jeden Mandanten. Welche davon die Anmeldeseite neben dem Passwort anbietet, sind die [Anmeldemethoden](#anmeldemethoden).

## Typen

| Typ | Felder | E-Mail-Adresse gilt als bestätigt | Paket | App registrieren |
|---|---|---|---|---|
| `OpenIdConnect` | `Authority`, `ClientId`, optional `ClientSecret`, `Scopes` | mit `email_verified` | eingebaut | [OpenID Connect](https://openid.net/developers/how-connect-works/) |
| `Keycloak` | wie `OpenIdConnect` (`Authority` ist `https://host/realms/{realm}`) | mit `email_verified` | eingebaut | [Keycloak](https://www.keycloak.org/docs/latest/server_admin/#_oidc_clients) |
| `Microsoft` | `ClientId`, `ClientSecret` | mit `xms_edov`, und immer bei privaten Microsoft-Konten | eingebaut | [Microsoft Identity Platform](https://learn.microsoft.com/entra/identity-platform/quickstart-register-app) |
| `EntraId` | `TenantId`, `ClientId`, `ClientSecret` | mit `xms_edov` | eingebaut | [Microsoft Identity Platform](https://learn.microsoft.com/entra/identity-platform/quickstart-register-app) |
| `Google` | `ClientId`, `ClientSecret` | mit `email_verified` | eingebaut | [Google](https://developers.google.com/identity/protocols/oauth2/openid-connect#appsetup) |
| `Apple` | `ClientId`, `TeamId`, `KeyId`, `PrivateKey` | mit `email_verified` | `Coworkee.Auth.OAuth` | [Apple](https://developer.apple.com/help/account/configure-app-capabilities/configure-sign-in-with-apple-for-the-web) |
| `LinkedIn` | `ClientId`, `ClientSecret` | mit `email_verified` | eingebaut | [LinkedIn](https://learn.microsoft.com/linkedin/consumer/integrations/self-serve/sign-in-with-linkedin-v2) |
| `Auth0` | `Domain`, `ClientId`, `ClientSecret` | mit `email_verified` | eingebaut | [Auth0](https://auth0.com/docs/get-started/applications/application-settings) |
| `GitHub` | `ClientId`, `ClientSecret` | nie | `Coworkee.Auth.OAuth` | [GitHub](https://docs.github.com/apps/oauth-apps/building-oauth-apps/creating-an-oauth-app) |
| `Spotify` | `ClientId`, `ClientSecret` | nie | `Coworkee.Auth.OAuth` | [Spotify](https://developer.spotify.com/documentation/web-api/concepts/apps) |
| `Discord` | `ClientId`, `ClientSecret` | mit Discords `verified` | `Coworkee.Auth.OAuth` | [Discord](https://discord.com/developers/docs/topics/oauth2) |

Jeder Typ nimmt außerdem `TrustEmail`. Ein Anbieter, dessen Pflichtfeld leer ist, wird nicht angeboten; der Auth-Server protokolliert einmal *Sign-in provider {scheme} is not configured ({fields} empty); it is not offered.*

**Das Schema** benennt einen Anbieter: in seiner Callback-Adresse, in der Einstellung der Anmeldemethoden und in den verknüpften Konten der Benutzer. Ein Schema, das auf der Admin-Seite oder im App-Host angelegt wird, ist kleingeschrieben, beginnt mit einem Buchstaben und hat 2 bis 50 Buchstaben, Ziffern und Bindestriche. Code und Konfiguration dürfen jedes Schema verwenden, das bisher funktionierte (`AzureAD`, `my_idp`, `corp.sso`): abgelehnt werden nur ein leeres, eines mit Komma oder Leerzeichen an seinen Enden, `password` und zwei, die sich nur in der Schreibweise unterscheiden; Anmeldemethoden und verknüpfte Konten vergleichen Schemata ohne Rücksicht auf die Schreibweise, und die Admin-Seite speichert sie kleingeschrieben. `password` gehört dem Passwort. Nach dem Speichern ändert es sich nie, denn verknüpfte Konten verweisen darauf.

**Die Callback-Adresse**, die du beim Anbieter einträgst (Redirect-URI), ist `https://<Auth-Server>/signin-<Schema>`, zum Beispiel `https://auth.example.com/signin-google`. Die Admin-Seite zeigt sie mit einem Kopier-Button.

**Scopes.** Bleibt es beim Standard `openid profile email`, fragt jeder Typ nach dem, was er braucht: GitHub `read:user user:email`, Spotify `user-read-email`, Discord `identify email`, Apple `name email`. Andere `Scopes` ersetzen sie.

**Bestätigte Adressen.** Eine erste Anmeldung verknüpft sich nur dann mit dem Konto derselben E-Mail, wenn der Anbieter für die Adresse bürgt (Spalte oben) oder mit `TrustEmail` konfiguriert ist; sonst wird die Anmeldung dieser Adresse abgelehnt. GitHub und Spotify bürgen nie: Setz `TrustEmail` nur für Anbieter, denen du die Prüfung der Adressen zutraust, oder lass Benutzer das Konto selbst unter [Verknüpfte Konten](#verknupfte-konten) verknüpfen. Die ganze Regel steht unter [Externe Anmeldung und bestehende Konten](registration.md#externe-anmeldung-und-bestehende-konten).

## Im Code

`AuthServerOptions.External` hat je Typ eine Hilfsmethode. Jede legt den Anbieter unter seinem Schema an (bei den meisten Typen der Typname in Kleinbuchstaben, wenn keins angegeben ist; `AddOpenIdConnect`, `AddKeycloak` und `AddEntraId` nehmen das Schema als ersten Parameter), setzt den Anzeigenamen auf den Namen des Anbieters und gibt die Optionen für den nächsten zurück; der letzte Parameter ändert alles Weitere:

```csharp
// Program.cs des Auth-Hosts
builder.Services.Configure<AuthServerOptions>(o => o.External
    .AddGoogle(builder.Configuration["Google:ClientId"]!, builder.Configuration["Google:ClientSecret"]!)
    .AddEntraId("contoso", builder.Configuration["Contoso:TenantId"]!, builder.Configuration["Contoso:ClientId"]!, builder.Configuration["Contoso:ClientSecret"]!,
        p => p.DisplayName = "Contoso")
    .AddGitHub(builder.Configuration["GitHub:ClientId"]!, builder.Configuration["GitHub:ClientSecret"]!, configure: p => p.Order = 2));
```

| Hilfsmethode | Parameter |
|---|---|
| `AddOpenIdConnect`, `AddKeycloak` | `scheme`, `authority`, `clientId`, `clientSecret` |
| `AddGoogle`, `AddMicrosoft`, `AddLinkedIn`, `AddGitHub`, `AddSpotify`, `AddDiscord` | `clientId`, `clientSecret`, `scheme` (Standard der Typname) |
| `AddEntraId` | `scheme`, `tenantId`, `clientId`, `clientSecret` |
| `AddAuth0` | `domain`, `clientId`, `clientSecret`, `scheme` (Standard `auth0`) |
| `AddApple` | `clientId`, `teamId`, `keyId`, `privateKey` (PEM), `scheme` (Standard `apple`) |

Secrets kommen aus der Konfiguration, nie aus einer Datei im Repository: in der Entwicklung aus den User Secrets des Auth-Hosts (`dotnet user-secrets init --project src/MyApp.Auth`, dann `dotnet user-secrets set Google:ClientSecret <Secret> --project src/MyApp.Auth`), in einer Bereitstellung aus Umgebungsvariablen oder einem Secret-Speicher.

Der Auth-Server prüft die Anbieter aus Code und Konfiguration beim Start und hält mit einer Meldung an, wenn ein eingeschalteter ein Schema hat, das die Regel oben verletzt (auch nach einem Neuladen der Konfiguration, das dann die letzten gültigen Anbieter behält und einen Fehler protokolliert), oder einen Typ, dessen Paket fehlt (*… is of type GitHub, which needs the package Coworkee.Auth.OAuth*).

### Optionen eines Anbieters

| `ExternalProviderOptions` | Bedeutung |
|---|---|
| `Type` | der Typ; leer ist `OpenIdConnect`, wie vor den Typen |
| `DisplayName` | der Name auf dem Button und unter den verknüpften Konten |
| `Authority` | Issuer-Adresse von `OpenIdConnect` und `Keycloak` |
| `BrowserUrl` | die Adresse, unter der Browser sich anmelden, wenn der Auth-Server den Anbieter woanders erreicht (eine Container-Adresse als `Authority`) |
| `ClientId`, `ClientSecret` | die beim Anbieter registrierte App |
| `TenantId` | Entra ID: die ID oder Domain des Verzeichnisses (Tenant) |
| `Domain` | Auth0: die Tenant-Domain, zum Beispiel `example.eu.auth0.com` |
| `TeamId`, `KeyId`, `PrivateKey` | Apple: das Entwicklerteam, die ID des Signaturschlüssels und der Schlüssel (PEM); der Auth-Server bildet daraus das Client-Secret und bildet ein neues, wenn sich der Schlüssel ändert |
| `Scopes` | siehe oben |
| `RequireHttpsMetadata` | `false` nur für einen Anbieter über http im selben Netz |
| `TrustEmail` | die Adressen des Anbieters gelten als bestätigt |
| `Enabled` | `false` lässt den Anbieter konfiguriert, aber ganz weg (kein Button, nicht in der Admin-Liste) |
| `Order` | Position des Buttons; leer sortiert ans Ende |
| `ButtonLabel` | Text des Buttons; leer ist *Mit … anmelden* mit dem Anzeigenamen |
| `IconUrl` | ein eigenes Symbol (absolute https-Adresse); leer ist das Symbol des Anbieters |

## In der Konfiguration

Dieselben Optionen als Abschnitt je Schema unter `Coworkee:Auth:External:Providers`:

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

Die Secrets gehören in Umgebungsvariablen des Auth-Servers (`Coworkee__Auth__External__Providers__google__ClientSecret`) oder einen Secret-Speicher, nicht in `appsettings.json`.

## Mit dem Aspire-App-Host

Der App-Host richtet die Anbieter am Auth-Server ein und gibt ihre Zugangsdaten als Parameter weiter:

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

| Methode | Parameter (`<Schema>` ist der Standardname oder der angegebene) |
|---|---|
| `UseGoogleSignIn`, `UseMicrosoftSignIn`, `UseLinkedInSignIn`, `UseGitHubSignIn`, `UseSpotifySignIn`, `UseDiscordSignIn` | `<Schema>-client-id`, Secret `<Schema>-client-secret` |
| `UseEntraIdSignIn(scheme, tenantId)` | dieselben und `<Schema>-tenant-id`, wenn `tenantId` fehlt |
| `UseAuth0SignIn(scheme, domain)` | dieselben und `<Schema>-domain`, wenn `domain` fehlt |
| `UseAppleSignIn` | `<Schema>-client-id`, `<Schema>-team-id`, `<Schema>-key-id`, Secret `<Schema>-private-key` |
| `UseSignInProvider(type, scheme, configure)` | wie sein Typ; `configure` setzt `DisplayName`, `ButtonLabel` (der Text seiner Schaltfläche, leer ist *Mit {Name} anmelden*), `TenantId`, `Domain` und `TrustEmail`; wirft bei `OpenIdConnect` und `Keycloak` (Keycloak hat `UseKeycloak`, andere OpenID-Connect-Anbieter gehören in Code oder Konfiguration des Auth-Servers) |

Lokal kommen die Parameter aus den User Secrets des App-Hosts:

```bash
dotnet user-secrets set "Parameters:google-client-id" "1234.apps.googleusercontent.com" --project src/MyApp.AppHost
dotnet user-secrets set "Parameters:google-client-secret" "<Secret>" --project src/MyApp.AppHost
```

- **Beim Ausführen** richtet der App-Host einen Anbieter nur ein, wenn alle seine Parameter gesetzt sind; ein Anbieter ohne sie bleibt aus, und die App startet, ohne nachzufragen.
- **Bereitgestellt** (Docker Compose, Kubernetes, Azure) ist jeder Parameter eines Anbieters optional und wird nie abgefragt. Ein Anbieter, dessen Parameter leer bleiben, wird nicht angeboten; füll sie in der Bereitstellung (`.env`, `values.yaml`), um ihn einzuschalten. In Azure Container Apps braucht ein Secret einen Wert: dort gehört ein Anbieter nur zur Bereitstellung, wenn bei `coworkee deploy azure` alle seine Parameter Werte haben; setz sie und stell erneut bereit, um ihn einzuschalten.
- Nur der Auth-Server bekommt die Werte; die API bekommt keinen davon.
- Schemata werden kleingeschrieben und wie oben geprüft; `keycloak` und `password` sind vergeben. Keycloak hat sein eigenes [`UseKeycloak`](../hosting/aspire.md#keycloak), dessen Anbieter vom Typ `Keycloak` ist.

`coworkee new Shop --sign-in-providers google,github` schreibt diese Zeilen in den App-Host, stellt die Buttons auf Symbol und Text (`--sign-in-provider-buttons IconOnly` oder `Text` für einen anderen Stil) und nimmt für Apple, GitHub, Spotify und Discord das Paket `Coworkee.Auth.OAuth` dazu (siehe [CLI](../getting-started/cli.md)).

## Auf der Admin-Seite

*Administration > Identität > Anmeldung*, Tab *Methoden*, Karte *Wie sich Benutzer anmelden*, listet das Passwort und jeden Anmeldeanbieter. Den Tab sehen Administratoren des System-Mandanten mit `Settings.Manage`. Jede Zeile zeigt Symbol, Name, Typ und Button-Beschriftung des Anbieters, einen Chip *Aus dem Code* (mit Schloss) oder *Hier hinzugefügt* und einen Schalter, der den Anbieter als [Anmeldemethode](#anmeldemethoden) ein- oder ausschaltet. Zieh eine Zeile am Griff, um ihren Button zu verschieben (oder nimm *Nach oben* und *Nach unten* in ihrem Menü); die Reihenfolge wird sofort gespeichert. Die Liste folgt den Änderungen anderer Administratoren live.

![Die Karte Wie sich Benutzer anmelden: Passwort, Keycloak aus dem Code, Google und GitHub hier hinzugefügt, GitHub ausgeschaltet](../assets/screenshots/sign-in-providers-admin.webp){ .shot loading=lazy }
![Dieselbe Karte im Dunkelmodus](../assets/screenshots/sign-in-providers-admin-dark.webp){ .shot loading=lazy }

*Anmeldeanbieter hinzufügen* zeigt die Typen als Kacheln; ein Typ, für den dem Host das Paket fehlt, sagt *Braucht das Paket Coworkee.Auth.OAuth auf dem Auth-Server*. Das Formular fragt dann nach den Feldern des Typs und zeigt:

- die **Callback-URL**, die du beim Anbieter einträgst, mit Kopier-Button, und den Link *Wo registriere ich die App?* zur Anleitung des Anbieters,
- das **Schema**, mit dem Typ vorbelegt und nach dem Speichern fest,
- den **Namen** (Liste und verknüpfte Konten), die *Beschriftung der Schaltfläche* (leer ist *Mit … anmelden* mit dem Namen) und *E-Mail-Adressen vertrauen*.

![Anmeldeanbieter hinzufügen: die Typen als Kacheln](../assets/screenshots/sign-in-provider-gallery.webp){ .shot loading=lazy }
![Das Formular eines Entra-ID-Anbieters mit der Callback-URL zum Kopieren und dem Link zur Anleitung](../assets/screenshots/sign-in-provider-form.webp){ .shot loading=lazy }

**Secrets** (Client-Secret, Apples privater Schlüssel) werden geschrieben, nie gelesen: Nach dem Speichern zeigt das Feld `••••`, die Antwort der API sagt nur, dass eins gespeichert ist, und ein leeres Feld behält es. Ändert sich der Typ, die Authority, die Domain, die Client-ID oder das Verzeichnis, muss das Secret neu eingegeben werden. Sie werden verschlüsselt gespeichert, mit dem Schlüssel der geschützten Einstellungen, und nie protokolliert.

Anbieter **aus dem Code** sind gesperrt: Ändere sie im Code oder in der Konfiguration. Hier ändern sich nur ihre Button-Beschriftung und ihre Position. *Löschen* gibt es für hier hinzugefügte Anbieter; es wird abgelehnt, wenn danach keine Möglichkeit zur Anmeldung bliebe (*Behalten Sie mindestens eine Möglichkeit, sich anzumelden.*).

**Testen** (im Menü einer Zeile und im Formular eines gespeicherten Anbieters) öffnet `<Auth-Server>/Account/TestProvider?scheme=<Schema>` in einem Fenster: Du meldest dich beim Anbieter an, und die Seite zeigt, was er zurückgeschickt hat: Subject, E-Mail, ob der Anbieter nach der Regel seines Typs für die Adresse bürgt (`TrustEmail` wird hier nicht angewandt), Vor- und Nachname, oder den Fehler des Anbieters. Niemand wird angemeldet, nichts verknüpft oder gespeichert, das Sicherheitsprotokoll bleibt unberührt, und die eigene Sitzung des Administrators bleibt, wie sie ist. Das geht auch für einen ausgeschalteten Anbieter, so probierst du einen aus, bevor du ihn anbietest. Das Menü bietet *Testen* an, wenn die API die Adresse des Auth-Servers kennt (`Coworkee:Account:PublicAuthUrl`, die der App-Host setzt).

![Das Testfenster zeigt, was der Anbieter zurückgeschickt hat](../assets/screenshots/sign-in-provider-test.webp){ .shot loading=lazy }

Die Seite nutzt diese Endpunkte (System-Mandant, `Settings.Manage`; dem Assistenten und MCP nicht angeboten, denn sie tragen Secrets):

| Endpunkt | |
|---|---|
| `GET /api/v1/identity/sign-in-providers` | die Anbieter, die Typen, die dieser Host hinzufügen kann, die Adresse des Auth-Servers und die geltenden Anmeldemethoden |
| `POST /api/v1/identity/sign-in-providers` | einen Anbieter hinzufügen (`SignInProviderRequest`) |
| `PUT /api/v1/identity/sign-in-providers/{id}` | einen hier hinzugefügten Anbieter ändern; das Schema bleibt |
| `PUT /api/v1/identity/sign-in-providers/{id}/label` | die Button-Beschriftung jedes Anbieters, auch eines aus dem Code |
| `PUT /api/v1/identity/sign-in-providers/order` | die Reihenfolge aller Buttons |
| `DELETE /api/v1/identity/sign-in-providers/{id}` | einen hier hinzugefügten Anbieter entfernen |

**Wie schnell eine Änderung wirkt.** Der Auth-Server registriert die Anbieter im laufenden Betrieb als Authentifizierungsschemata: Ein hinzugefügter, geänderter oder entfernter Anbieter wirkt innerhalb von 15 Sekunden, ohne Neustart. Die Anbieter aus Code und Konfiguration erscheinen in der Admin-Liste, sobald der Auth-Server gestartet ist (er schreibt sie ohne ihre Secrets in die Tabelle `cw.SignInProviders`). Vor der Migration, die die Tabelle anlegt, funktionieren die Anbieter aus dem Code weiter.

## Anmeldemethoden

Die Einstellung `Auth.SignInMethods` (Geltungsbereich `Global`) sagt, was die Anmeldeseite anbietet: `password` und die Schemata der Anbieter, durch Kommas getrennt. Die Schalter der Karte schreiben sie; Änderungen an den Schaltern gelten mit dem Speichern.

| Gespeicherter Wert | Die Anmeldeseite bietet an |
|---|---|
| nicht gesetzt | was die Einstellung `Auth.LoginMode` (oder `External:Mode`) bisher sagte, siehe [Anmeldemethoden zur Laufzeit](registration.md#anmeldemethoden-zur-laufzeit) |
| leer | das Passwort und jeden Anbieter, auch später hinzugefügte (das speichert die Seite, solange jeder Schalter an ist) |
| `password,google` | genau diese |

Niemand kann alle aussperren:

- die Karte lässt den letzten Schalter nicht ausgehen,
- der Server lehnt einen Wert mit unbekanntem oder fehlerhaftem Schlüssel ab, ebenso einen ohne funktionierende Methode (*Behalten Sie mindestens eine Möglichkeit, sich anzumelden.*), egal welcher Host ihn speichert,
- funktioniert keine der gespeicherten Methoden mehr (ein Anbieter wurde entfernt), bleibt das Passwort an; die Karte warnt *Keine der gewählten Anmeldemethoden funktioniert, deshalb bleibt das Passwort an.*, und der Auth-Server protokolliert es einmal,
- die Vorgabe des Betreibers `Coworkee:Auth:External:ModeOverride` gewinnt weiterhin gegen alles; die Karte zeigt dann den festgelegten Modus und sperrt die Schalter.

![Keine der gespeicherten Methoden funktioniert: die Karte warnt, dass das Passwort an bleibt](../assets/screenshots/sign-in-methods-forced-warning.webp){ .shot loading=lazy }

Ohne das Passwort als Methode zeigt die Anmeldeseite kein Passwortformular, keine Registrierung und keine Passkeys.

**Direkt zum Anbieter.** Ist ein einzelner Anbieter die einzige Anmeldemethode, bietet die Karte *Direkt zum einzigen Anmeldeanbieter* an (`Auth.SkipToSingleProvider`, Standard aus): Die Anmeldeseite schickt Besucher dann sofort zum Anbieter. Die [Vorschau](sign-in-pages.md#auf-der-seite-anmeldung) zeigt weiterhin die Seite, und `/Account/Login?direct=0` zeigt sie auch; der Zurück-Link der Fehlerseite trägt `direct=0`, damit eine gescheiterte Anmeldung keine Schleife dreht. Nach dem Abmelden geht die App auf `/`, das nach einer Anmeldung fragt, und eine Sitzung, die der Benutzer beim Anbieter noch hat, meldet ihn sofort wieder an, wie es Single Sign-on tut. Wer sich als jemand anderes anmelden will, meldet sich auch beim Anbieter ab oder öffnet die Anmeldeseite mit `?direct=0`.

Die Einstellungen erreichen den Auth-Server über den Einstellungs-Cache: innerhalb einer Minute, mit Redis sofort.

## Buttons

Zwei Optionen des Anmeldedesigns bestimmen, wie die Buttons aussehen:

| Option | Werte |
|---|---|
| `ProviderButtons` | `IconAndText` (empfohlen), `IconOnly`, `Text` |
| `ProviderButtonColors` | `Neutral` (der Button des Themes), `Brand` (die Farbe des Anbieters; Googles Button bleibt hell, Spotifys Schrift dunkel, wie es ihre Regeln verlangen) |

Nicht gesetzt behalten beide die Buttons von vorher: nur Text, ohne Symbol, im Stil des Themes. Die Symbole sind in die Bibliothek einkompiliert, nichts lädt von einer anderen Seite; `IconUrl` eines Anbieters nimmt ein eigenes Symbol. Mit `IconOnly` behält jeder Button seine Button-Beschriftung als zugänglichen Namen und Tooltip.

![Symbol und Text, neutral, im Layout Card](../assets/screenshots/sign-in-buttons-icon-text.webp){ .shot loading=lazy }
![Nur Symbol im Layout Spotlight, dunkel](../assets/screenshots/sign-in-buttons-icon-only.webp){ .shot loading=lazy }
![Markenfarben in Card (hell) und Split (dunkel)](../assets/screenshots/sign-in-buttons-brand.webp){ .shot loading=lazy }

```json
"Coworkee": { "Auth": { "Design": { "ProviderButtons": "IconAndText", "ProviderButtonColors": "Brand" } } }
```

Der Button-Stil gehört zu jedem Design: Im Tab *Darstellung* bearbeitet ihn der Abschnitt *Schaltflächen der Anmeldeanbieter* eines Designs (*Wie bisher*, *Symbol und Text*, *Nur Symbol*, *Nur Text*; *Wie bisher*, *Neutral*, *Markenfarben*), ebenso, wo die Buttons stehen (`ProviderPlacement`: *Über dem Passwortformular* oder *Unter dem Passwortformular*, dann nach der Zeile *Oder anmelden mit*). Der Tab *Methoden* verweist mit *Unter Darstellung ändern* dorthin und öffnet das aktive Design bei diesem Abschnitt. Ein [benanntes Design](sign-in-pages.md#designs-je-theme) hat seinen eigenen Button-Stil: `ProviderButtons`, `ProviderButtonColors` und `ProviderPlacement` in seinem Eintrag unter `Design:Designs`. Der App-Host setzt sie mit `options.SignIn.ProviderButtons` und `options.SignIn.ProviderButtonColors`; Apps aus dem Template mit Anmeldeanbietern starten mit `IconAndText`.

Eine eigene Anmeldeseite rendert die Buttons mit der Partial-View `_Providers` (Modell `ProviderButtonsModel`), siehe [Anmeldeseiten](sign-in-pages.md#eigene-designs).

## Verknüpfte Konten

Die Kontoseite des Auth-Servers hat *Verknüpfte Konten* (`/Account/Manage/LinkedAccounts`), solange Anbieter angeboten werden oder der Benutzer verknüpfte Konten hat. Benutzer sehen ihre Konten, verknüpfen ein Konto jedes angebotenen Anbieters, von dem sie noch keins haben (*Google verknüpfen*), und trennen eins. Trennen braucht einen anderen Weg hinein: das Passwort (solange es eine Anmeldemethode ist), ein anderes Konto eines angebotenen Anbieters oder einen Passkey; sonst sagt die Seite *Das ist Ihr einziger Weg zur Anmeldung. Legen Sie zuerst ein Passwort fest oder verknüpfen Sie ein anderes Konto.* Ein Konto, das mit einem anderen Benutzer verknüpft ist, wird abgelehnt. Konten von Anbietern, die nicht mehr angeboten werden, erscheinen als *wird nicht mehr angeboten* und lassen sich trennen. Verknüpfen und Trennen landen im [Sicherheitsprotokoll](../modules/auditing.md#sicherheitsprotokoll) als `ExternalLoginLinked` und `ExternalLoginRemoved`.

![Verknüpfte Konten im Dunkelmodus](../assets/screenshots/linked-accounts.webp){ .shot loading=lazy }

Das ist auch der Weg für Anbieter, deren Adressen nie als bestätigt gelten (GitHub, Spotify): Ein Benutzer, der mit Passwort angemeldet ist, verknüpft das Konto hier und meldet sich später damit an.

## Das Paket Coworkee.Auth.OAuth

Apple, GitHub, Spotify und Discord sprechen OAuth 2.0 mit eigenen Regeln; ihre Handler bringt das Paket `Coworkee.Auth.OAuth` mit (auf Basis von [AspNet.Security.OAuth](https://github.com/aspnet-contrib/AspNet.Security.OAuth.Providers)). Die anderen Typen sind in den Auth-Server eingebaut.

Referenziere es in dem Projekt, das beide Hosts teilen, und häng `CoworkeeAuthOAuthModule` an das Modul, das beide Hosts laden: Der Auth-Server meldet mit diesen Anbietern an, die Admin-Seite der API bietet ihre Typen an. Im Template sind das das Infrastrukturprojekt und sein Modul:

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

Die Template-Option `signInProviders` erledigt das, wenn sie `apple`, `github`, `spotify` oder `discord` enthält.

## Aktualisieren

- Leg eine Migration für die neue Tabelle `cw.SignInProviders` an: `coworkee migrations add SignInProviders`.
- Sonst ändert sich nichts von selbst: Das gespeicherte `Auth.LoginMode` behält seine Bedeutung, bis jemand die Anmeldemethoden speichert, und die Buttons sehen aus wie bisher, bis das Design `ProviderButtons` oder `ProviderButtonColors` setzt.
