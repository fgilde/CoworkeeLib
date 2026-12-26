# Anmeldeanbieter

Benutzer können sich mit einem Konto anmelden, das sie schon haben: Google, Microsoft, Entra ID, Apple, LinkedIn, Auth0, GitHub, Spotify, Discord, Keycloak oder jeder andere OpenID-Connect-Anbieter. Jeder Anmeldeanbieter bekommt eine Schaltfläche auf der Anmeldeseite des Auth-Servers. Du kannst Anbieter an drei Stellen anlegen und alle drei mischen:

- im **Code** des Auth-Hosts (`AuthServerOptions.External`) oder in seiner **Konfiguration** (`Coworkee:Auth:External:Providers`),
- im **Aspire-AppHost** (`options.UseGoogleSignIn()` und ähnliche Methoden), der die Zugangsdaten als Parameter weitergibt,
- auf der **Admin-Seite** *Administration > Identität > Anmeldung*, zur Laufzeit und ohne Neustart.

Anmeldeanbieter gelten für die ganze Installation, für jeden Mandanten. Welche davon die Anmeldeseite neben dem Passwort anbietet, bestimmen die [Anmeldemethoden](#anmeldemethoden).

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

Bei jedem Typ kannst du außerdem `TrustEmail` setzen. Ein Anbieter mit einem leeren Pflichtfeld wird nicht angeboten; der Auth-Server protokolliert dann einmal *Sign-in provider {scheme} is not configured ({fields} empty); it is not offered.*

**Das Schema** benennt einen Anbieter: in seiner Callback-Adresse, in der Einstellung der Anmeldemethoden und in den verknüpften Konten der Benutzer. Nach dem Speichern ändert es sich nie, denn verknüpfte Konten verweisen darauf.

- Ein Schema, das auf der Admin-Seite oder im AppHost angelegt wird, ist kleingeschrieben, beginnt mit einem Buchstaben und hat 2 bis 50 Buchstaben, Ziffern und Bindestriche.
- In Code und Konfiguration kannst du jedes Schema verwenden, das bisher funktioniert hat (`AzureAD`, `my_idp`, `corp.sso`). Abgelehnt werden nur ein leeres Schema, eines mit Komma oder mit Leerzeichen am Anfang oder Ende, `password` und zwei Schemata, die sich nur in der Groß- und Kleinschreibung unterscheiden.
- Anmeldemethoden und verknüpfte Konten vergleichen Schemata ohne Rücksicht auf Groß- und Kleinschreibung, und die Admin-Seite speichert sie kleingeschrieben.
- `password` ist für das Passwort reserviert.

**Die Callback-Adresse**, die du beim Anbieter einträgst (Redirect-URI), ist `https://<Auth-Server>/signin-<Schema>`, zum Beispiel `https://auth.example.com/signin-google`. Die Admin-Seite zeigt sie mit einer Schaltfläche zum Kopieren.

**Scopes.** Lässt du den Standard `openid profile email`, fragt jeder Typ nach dem, was er braucht: GitHub `read:user user:email`, Spotify `user-read-email`, Discord `identify email`, Apple `name email`. Setzt du andere `Scopes`, ersetzen sie diese.

**Bestätigte Adressen.** Eine erste Anmeldung wird nur dann mit dem Konto derselben E-Mail verknüpft, wenn der Anbieter für die Adresse bürgt (Spalte oben) oder mit `TrustEmail` konfiguriert ist. Sonst wird die Anmeldung mit dieser Adresse abgelehnt. GitHub und Spotify bürgen nie für eine Adresse. Setz `TrustEmail` nur für Anbieter, denen du die Prüfung der Adressen zutraust, oder lass Benutzer das Konto selbst unter [Verknüpfte Konten](#verknupfte-konten) verknüpfen. Die ganze Regel steht unter [Externe Anmeldung und bestehende Konten](registration.md#externe-anmeldung-und-bestehende-konten).

## Im Code

`AuthServerOptions.External` hat je Typ eine Hilfsmethode. Jede legt den Anbieter unter seinem Schema an, setzt den Anzeigenamen auf den Namen des Anbieters und gibt die Optionen zurück, sodass du den nächsten direkt anhängen kannst. Bei den meisten Typen ist das Schema der Typname in Kleinbuchstaben, wenn du keins angibst; bei `AddOpenIdConnect`, `AddKeycloak` und `AddEntraId` ist es der erste Parameter. Mit dem letzten Parameter änderst du alles Weitere:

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

Secrets kommen aus der Konfiguration, nie aus einer Datei im Repository. In der Entwicklung kommen sie aus den User Secrets des Auth-Hosts (`dotnet user-secrets init --project src/MyApp.Auth`, dann `dotnet user-secrets set Google:ClientSecret <Secret> --project src/MyApp.Auth`), in einem Deployment aus Umgebungsvariablen oder einem Secret-Speicher.

Der Auth-Server prüft die Anbieter aus Code und Konfiguration beim Start. Er hält mit einer Meldung an, wenn ein eingeschalteter Anbieter

- ein Schema hat, das die Regel oben verletzt, oder
- einen Typ hat, dessen Paket fehlt (*… is of type GitHub, which needs the package Coworkee.Auth.OAuth*).

Auch nach einem Neuladen der Konfiguration wird geprüft. In diesem Fall behält der Auth-Server die letzten gültigen Anbieter und protokolliert einen Fehler.

### Optionen eines Anbieters

| `ExternalProviderOptions` | Bedeutung |
|---|---|
| `Type` | der Typ; leer bedeutet `OpenIdConnect`, wie früher ohne Typen |
| `DisplayName` | der Name auf der Schaltfläche und unter den verknüpften Konten |
| `Authority` | Issuer-Adresse von `OpenIdConnect` und `Keycloak` |
| `BrowserUrl` | die Adresse, unter der Browser sich anmelden, wenn der Auth-Server den Anbieter unter einer anderen erreicht (eine Container-Adresse als `Authority`) |
| `ClientId`, `ClientSecret` | die beim Anbieter registrierte App |
| `TenantId` | Entra ID: die ID oder Domain des Verzeichnisses (Tenant) |
| `Domain` | Auth0: die Tenant-Domain, zum Beispiel `example.eu.auth0.com` |
| `TeamId`, `KeyId`, `PrivateKey` | Apple: das Entwicklerteam, die ID des Signaturschlüssels und der Schlüssel (PEM); der Auth-Server erzeugt daraus das Client-Secret, und ein neues, wenn sich der Schlüssel ändert |
| `Scopes` | siehe oben |
| `RequireHttpsMetadata` | `false` nur für einen Anbieter über http im selben Netz |
| `TrustEmail` | die Adressen des Anbieters gelten als bestätigt |
| `Enabled` | `false` lässt den Anbieter konfiguriert, aber ganz weg (keine Schaltfläche, nicht in der Admin-Liste) |
| `Order` | Position der Schaltfläche; leer kommt ans Ende |
| `ButtonLabel` | Text der Schaltfläche; leer bedeutet *Mit … anmelden* mit dem Anzeigenamen |
| `IconUrl` | ein eigenes Symbol (absolute https-Adresse); leer bedeutet das Symbol des Anbieters |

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

## Mit dem Aspire-AppHost

Der AppHost richtet die Anbieter am Auth-Server ein und gibt ihre Zugangsdaten als Parameter weiter:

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
| `UseSignInProvider(type, scheme, configure)` | wie sein Typ; `configure` setzt `DisplayName`, `ButtonLabel` (der Text seiner Schaltfläche, leer bedeutet *Mit {Name} anmelden*), `TenantId`, `Domain` und `TrustEmail`; löst eine Ausnahme aus bei `OpenIdConnect` und `Keycloak` (Keycloak hat `UseKeycloak`, andere OpenID-Connect-Anbieter gehören in Code oder Konfiguration des Auth-Servers) |

Lokal kommen die Parameter aus den User Secrets des AppHosts:

```bash
dotnet user-secrets set "Parameters:google-client-id" "1234.apps.googleusercontent.com" --project src/MyApp.AppHost
dotnet user-secrets set "Parameters:google-client-secret" "<Secret>" --project src/MyApp.AppHost
```

- **Wenn du die App startest**, richtet der AppHost einen Anbieter nur ein, wenn alle seine Parameter gesetzt sind. Ein Anbieter ohne sie bleibt aus, und die App startet, ohne danach zu fragen.
- **Wenn du sie deployst** (Docker Compose, Kubernetes, Azure), ist jeder Parameter eines Anbieters optional, und du wirst nie danach gefragt. Ein Anbieter, dessen Parameter leer bleiben, wird nicht angeboten; füll sie im Deployment aus (`.env`, `values.yaml`), um ihn einzuschalten. In Azure Container Apps braucht ein Secret einen Wert. Dort gehört ein Anbieter nur zum Deployment, wenn bei `coworkee deploy azure` alle seine Parameter Werte haben; setz sie und deploy erneut, um ihn einzuschalten.
- Nur der Auth-Server bekommt die Werte; die API bekommt keinen davon.
- Schemata werden in Kleinbuchstaben umgewandelt und wie oben geprüft; `keycloak` und `password` sind schon vergeben. Keycloak hat sein eigenes [`UseKeycloak`](../hosting/aspire.md#keycloak), dessen Anbieter vom Typ `Keycloak` ist.

`coworkee new Shop --sign-in-providers google,github` schreibt diese Zeilen in den AppHost, stellt die Schaltflächen auf Symbol und Text (`--sign-in-provider-buttons IconOnly` oder `Text` für einen anderen Stil) und nimmt für Apple, GitHub, Spotify und Discord das Paket `Coworkee.Auth.OAuth` dazu (siehe [CLI](../getting-started/cli.md)).

## Auf der Admin-Seite

Die Karte *Wie sich Benutzer anmelden* findest du unter *Administration > Identität > Anmeldung*, Reiter *Methoden*. Sie führt das Passwort und jeden Anmeldeanbieter auf. Den Reiter sehen Administratoren des System-Mandanten mit `Settings.Manage`.

Jede Zeile zeigt Symbol, Name, Typ und Beschriftung der Schaltfläche des Anbieters, einen Chip *Aus dem Code* (mit Schloss) oder *Hier hinzugefügt* und einen Schalter, der den Anbieter als [Anmeldemethode](#anmeldemethoden) ein- oder ausschaltet. Zieh eine Zeile am Griff, um ihre Schaltfläche zu verschieben (oder nimm *Nach oben* und *Nach unten* in ihrem Menü); die Reihenfolge wird sofort gespeichert. Änderungen anderer Administratoren erscheinen live in der Liste.

![Die Karte Wie sich Benutzer anmelden: Passwort, Keycloak aus dem Code, Google und GitHub hier hinzugefügt, GitHub ausgeschaltet](../assets/screenshots/sign-in-providers-admin.webp){ .shot loading=lazy }
![Dieselbe Karte im Dunkelmodus](../assets/screenshots/sign-in-providers-admin-dark.webp){ .shot loading=lazy }

*Anmeldeanbieter hinzufügen* zeigt die Typen als Kacheln; fehlt dem Host das Paket für einen Typ, steht auf seiner Kachel *Braucht das Paket Coworkee.Auth.OAuth auf dem Auth-Server*. Das Formular fragt dann nach den Feldern des Typs und zeigt:

- die **Callback-URL**, die du beim Anbieter einträgst, mit einer Schaltfläche zum Kopieren, und den Link *Wo registriere ich die App?* zur Anleitung des Anbieters,
- das **Schema**, mit dem Typ vorbelegt und nach dem Speichern fest,
- den **Namen** (Liste und verknüpfte Konten), die *Beschriftung der Schaltfläche* (leer bedeutet *Mit … anmelden* mit dem Namen) und *E-Mail-Adressen vertrauen*.

![Anmeldeanbieter hinzufügen: die Typen als Kacheln](../assets/screenshots/sign-in-provider-gallery.webp){ .shot loading=lazy }
![Das Formular eines Entra-ID-Anbieters mit der Callback-URL zum Kopieren und dem Link zur Anleitung](../assets/screenshots/sign-in-provider-form.webp){ .shot loading=lazy }

**Secrets** (Client-Secret, Apples privater Schlüssel) lassen sich schreiben, aber nie lesen. Nach dem Speichern zeigt das Feld `••••`, und die API sagt nur, dass ein Secret gespeichert ist. Lässt du das Feld leer, bleibt das gespeicherte Secret erhalten. Ändert sich der Typ, die Authority, die Domain, die Client-ID oder das Verzeichnis, musst du das Secret neu eingeben. Secrets werden verschlüsselt gespeichert, mit dem Schlüssel der geschützten Einstellungen, und nie protokolliert.

Anbieter **aus dem Code** sind gesperrt; du änderst sie im Code oder in der Konfiguration. Hier kannst du nur die Beschriftung und die Position ihrer Schaltfläche ändern. *Löschen* kannst du nur Anbieter, die hier hinzugefügt wurden, und nicht, wenn danach keine Möglichkeit zur Anmeldung bliebe (*Behalten Sie mindestens eine Möglichkeit, sich anzumelden.*).

**Testen** (im Menü einer Zeile und im Formular eines gespeicherten Anbieters) öffnet `<Auth-Server>/Account/TestProvider?scheme=<Schema>` in einem Fenster. Du meldest dich beim Anbieter an, und die Seite zeigt, was er zurückgeschickt hat: Subject, E-Mail, ob der Anbieter nach der Regel seines Typs für die Adresse bürgt (`TrustEmail` wird hier nicht angewandt), Vor- und Nachname, oder den Fehler des Anbieters.

Der Test meldet niemanden an, verknüpft und speichert nichts, lässt das Sicherheitsprotokoll unberührt und ändert nichts an der eigenen Sitzung des Administrators. Er funktioniert auch bei einem ausgeschalteten Anbieter, du kannst also einen ausprobieren, bevor du ihn anbietest. Das Menü bietet *Testen* an, wenn die API die Adresse des Auth-Servers kennt (`Coworkee:Account:PublicAuthUrl`, die der AppHost setzt).

![Das Testfenster zeigt, was der Anbieter zurückgeschickt hat](../assets/screenshots/sign-in-provider-test.webp){ .shot loading=lazy }

Die Seite nutzt diese Endpunkte (System-Mandant, `Settings.Manage`; dem Assistenten und MCP werden sie nicht angeboten, denn sie enthalten Secrets):

| Endpunkt | |
|---|---|
| `GET /api/v1/identity/sign-in-providers` | die Anbieter, die Typen, die dieser Host hinzufügen kann, die Adresse des Auth-Servers und die geltenden Anmeldemethoden |
| `POST /api/v1/identity/sign-in-providers` | einen Anbieter hinzufügen (`SignInProviderRequest`) |
| `PUT /api/v1/identity/sign-in-providers/{id}` | einen hier hinzugefügten Anbieter ändern; das Schema bleibt |
| `PUT /api/v1/identity/sign-in-providers/{id}/label` | die Beschriftung der Schaltfläche jedes Anbieters, auch eines aus dem Code |
| `PUT /api/v1/identity/sign-in-providers/order` | die Reihenfolge aller Schaltflächen |
| `DELETE /api/v1/identity/sign-in-providers/{id}` | einen hier hinzugefügten Anbieter entfernen |

**Wie schnell eine Änderung wirkt.** Der Auth-Server registriert die Anbieter im laufenden Betrieb als Authentifizierungsschemata: Ein hinzugefügter, geänderter oder entfernter Anbieter wirkt innerhalb von 15 Sekunden, ohne Neustart. Die Anbieter aus Code und Konfiguration erscheinen in der Admin-Liste, sobald der Auth-Server gestartet ist (er schreibt sie ohne ihre Secrets in die Tabelle `cw.SignInProviders`). Bis die Migration gelaufen ist, die die Tabelle anlegt, funktionieren die Anbieter aus dem Code weiter.

## Anmeldemethoden

Die Einstellung `Auth.SignInMethods` (Geltungsbereich `Global`) legt fest, was die Anmeldeseite anbietet: `password` und die Schemata der Anbieter, durch Kommas getrennt. Die Schalter der Karte ändern diese Einstellung; die Änderungen gelten, sobald du speicherst.

| Gespeicherter Wert | Die Anmeldeseite bietet an |
|---|---|
| nicht gesetzt | was die Einstellung `Auth.LoginMode` (oder `External:Mode`) bisher festgelegt hat, siehe [Anmeldemethoden zur Laufzeit](registration.md#anmeldemethoden-zur-laufzeit) |
| leer | das Passwort und jeden Anbieter, auch später hinzugefügte (das speichert die Seite, solange jeder Schalter an ist) |
| `password,google` | genau diese |

Mehrere Regeln sorgen dafür, dass niemand alle aussperren kann:

- in der Karte lässt sich der letzte Schalter nicht ausschalten,
- der Server lehnt einen Wert mit unbekanntem oder fehlerhaftem Schlüssel ab, ebenso einen ohne funktionierende Methode (*Behalten Sie mindestens eine Möglichkeit, sich anzumelden.*), egal welcher Host ihn speichert,
- funktioniert keine der gespeicherten Methoden mehr (ein Anbieter wurde entfernt), bleibt das Passwort an; die Karte warnt *Keine der gewählten Anmeldemethoden funktioniert, deshalb bleibt das Passwort an.*, und der Auth-Server protokolliert es einmal,
- die Vorgabe des Betreibers `Coworkee:Auth:External:ModeOverride` hat weiterhin Vorrang vor allem; die Karte zeigt dann den festgelegten Modus und sperrt die Schalter.

![Keine der gespeicherten Methoden funktioniert: die Karte warnt, dass das Passwort an bleibt](../assets/screenshots/sign-in-methods-forced-warning.webp){ .shot loading=lazy }

Gehört das Passwort nicht zu den Methoden, zeigt die Anmeldeseite kein Passwortformular, keine Registrierung und keine Passkeys.

**Direkt zum Anbieter.** Ist ein einzelner Anbieter die einzige Anmeldemethode, bietet die Karte *Direkt zum einzigen Anmeldeanbieter* an (`Auth.SkipToSingleProvider`, standardmäßig aus). Die Anmeldeseite schickt Besucher dann sofort zum Anbieter. Sehen kannst du die Seite weiterhin in der [Vorschau](sign-in-pages.md#auf-der-seite-anmeldung) und mit `/Account/Login?direct=0`. Der Zurück-Link der Fehlerseite enthält `direct=0`, damit eine gescheiterte Anmeldung nicht in einer Schleife endet.

Nach dem Abmelden geht die App auf `/`, und dort wird eine Anmeldung verlangt. Hat der Benutzer beim Anbieter noch eine Sitzung, meldet sie ihn sofort wieder an, wie es bei Single Sign-on üblich ist. Wer sich als jemand anderes anmelden will, meldet sich auch beim Anbieter ab oder öffnet die Anmeldeseite mit `?direct=0`.

Die Einstellungen erreichen den Auth-Server über den Einstellungs-Cache: mit Redis sofort, sonst innerhalb einer Minute.

## Schaltflächen

Zwei Optionen des Anmeldedesigns bestimmen, wie die Schaltflächen aussehen:

| Option | Werte |
|---|---|
| `ProviderButtons` | `IconAndText` (empfohlen), `IconOnly`, `Text` |
| `ProviderButtonColors` | `Neutral` (die Schaltfläche des Themes), `Brand` (die Farbe des Anbieters; Googles Schaltfläche bleibt hell, Spotifys Schrift dunkel, wie es ihre Regeln verlangen) |

Sind sie nicht gesetzt, bleiben die Schaltflächen wie bisher: nur Text, ohne Symbol, im Stil des Themes. Die Symbole sind in die Bibliothek einkompiliert, es wird also nichts von einer anderen Seite geladen; mit `IconUrl` gibst du einem Anbieter ein eigenes Symbol. Mit `IconOnly` behält jede Schaltfläche ihre Beschriftung als zugänglichen Namen und Tooltip.

![Symbol und Text, neutral, im Layout Card](../assets/screenshots/sign-in-buttons-icon-text.webp){ .shot loading=lazy }
![Nur Symbol im Layout Spotlight, dunkel](../assets/screenshots/sign-in-buttons-icon-only.webp){ .shot loading=lazy }
![Markenfarben in Card (hell) und Split (dunkel)](../assets/screenshots/sign-in-buttons-brand.webp){ .shot loading=lazy }

```json
"Coworkee": { "Auth": { "Design": { "ProviderButtons": "IconAndText", "ProviderButtonColors": "Brand" } } }
```

Der Stil der Schaltflächen gehört zu jedem Design. Du bearbeitest ihn im Reiter *Darstellung*, im Abschnitt *Schaltflächen der Anmeldeanbieter* eines Designs:

- was die Schaltflächen zeigen: *Wie bisher*, *Symbol und Text*, *Nur Symbol*, *Nur Text*
- ihre Farben: *Wie bisher*, *Neutral*, *Markenfarben*
- wo sie stehen (`ProviderPlacement`): *Über dem Passwortformular* oder *Unter dem Passwortformular*, dann nach der Zeile *Oder anmelden mit*

*Unter Darstellung ändern* im Reiter *Methoden* führt dorthin und öffnet das aktive Design bei diesem Abschnitt. Ein [benanntes Design](sign-in-pages.md#designs-je-theme) hat seinen eigenen Stil: `ProviderButtons`, `ProviderButtonColors` und `ProviderPlacement` in seinem Eintrag unter `Design:Designs`. Im AppHost setzt du den Stil mit `options.SignIn.ProviderButtons` und `options.SignIn.ProviderButtonColors`; Apps aus dem Template mit Anmeldeanbietern starten mit `IconAndText`.

Eine eigene Anmeldeseite rendert die Schaltflächen mit der Partial-View `_Providers` (Modell `ProviderButtonsModel`), siehe [Anmeldeseiten](sign-in-pages.md#eigene-designs).

## Verknüpfte Konten

Die Kontoseite des Auth-Servers hat den Bereich *Verknüpfte Konten* (`/Account/Manage/LinkedAccounts`), solange Anbieter angeboten werden oder der Benutzer verknüpfte Konten hat. Dort sehen Benutzer ihre verknüpften Konten. Sie können ein Konto jedes angebotenen Anbieters verknüpfen, von dem sie noch keins haben (*Google verknüpfen*), und Konten wieder trennen. Ein Konto, das mit einem anderen Benutzer verknüpft ist, wird abgelehnt.

Trennen geht nur, wenn ein anderer Weg zur Anmeldung bleibt: das Passwort (solange es eine Anmeldemethode ist), ein anderes Konto eines angebotenen Anbieters oder ein Passkey. Sonst sagt die Seite *Das ist Ihr einziger Weg zur Anmeldung. Legen Sie zuerst ein Passwort fest oder verknüpfen Sie ein anderes Konto.* Konten von Anbietern, die nicht mehr angeboten werden, erscheinen als *wird nicht mehr angeboten* und lassen sich trennen. Das [Sicherheitsprotokoll](../modules/auditing.md#sicherheitsprotokoll) hält Verknüpfen und Trennen als `ExternalLoginLinked` und `ExternalLoginRemoved` fest.

![Verknüpfte Konten im Dunkelmodus](../assets/screenshots/linked-accounts.webp){ .shot loading=lazy }

So nutzt du auch Anbieter, deren Adressen nie als bestätigt gelten (GitHub, Spotify): Ein Benutzer, der mit Passwort angemeldet ist, verknüpft das Konto hier und meldet sich später damit an.

## Das Paket Coworkee.Auth.OAuth

Apple, GitHub, Spotify und Discord verwenden OAuth 2.0 mit eigenen Regeln. Ihre Handler bringt das Paket `Coworkee.Auth.OAuth` mit (auf Basis von [AspNet.Security.OAuth](https://github.com/aspnet-contrib/AspNet.Security.OAuth.Providers)). Die anderen Typen sind in den Auth-Server eingebaut.

Referenziere es in dem Projekt, das beide Hosts teilen, und häng `CoworkeeAuthOAuthModule` an das Modul, das beide Hosts laden: Der Auth-Server meldet Benutzer dann mit diesen Anbietern an, und die Admin-Seite der API bietet ihre Typen an. Im Template sind das das Infrastrukturprojekt und sein Modul:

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
- Sonst ändert sich nichts von selbst: Das gespeicherte `Auth.LoginMode` behält seine Bedeutung, bis jemand die Anmeldemethoden speichert, und die Schaltflächen sehen aus wie bisher, bis das Design `ProviderButtons` oder `ProviderButtonColors` setzt.
