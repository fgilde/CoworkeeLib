# Anmeldung und Keycloak

An der Anmeldung sind drei Hosts beteiligt:

```mermaid
sequenceDiagram
    participant B as Browser
    participant W as Web (BFF)
    participant A as Auth-Server
    participant K as Keycloak
    participant API as API
    B->>W: /bff/login
    W->>A: OpenID Connect, PKCE
    A-->>K: optional externer Login
    K-->>A: bestätigte E-Mail
    A-->>W: Code, Tokens
    W-->>B: Session-Cookie
    B->>W: /api/... mit Cookie
    W->>API: Bearer-Token
```

| Host | Paket | Aufgabe |
|---|---|---|
| Auth | `Coworkee.AuthServer` | OpenIddict-Server, Anmeldung, Registrierung, Passwort zurücksetzen, Bestätigung in zwei Schritten (2FA), Kontoseite, [Anmeldeanbieter](sign-in-providers.md) |
| Web | `Coworkee.Bff` | hält die Tokens auf dem Server, gibt dem Browser ein Cookie, leitet `/api`, `/odata`, `/openapi`, die API-Doku (`/api-docs`, `/swagger`, `/scalar`, `/redoc`), `/mcp` und die Präfixe aus `Coworkee:Bff:ForwardedPrefixes` weiter (`AddWeb` ergänzt `/hubs` und `/admin/jobs`) |
| API | `Coworkee.AspNetCore` | prüft Bearer-Tokens (`AddCoworkeeApiAuthentication`) |

Der Browser sieht nie ein Access-Token. Die Anmeldung samt Tokens liegt in einem Sitzungsspeicher auf dem Server (in Redis, wenn ein Connection-String `redis` gesetzt ist, sonst im Arbeitsspeicher), und das Cookie enthält nur einen Sitzungsschlüssel.

Anfragen des Clients enthalten den Header `X-CSRF: 1`, den `ApiClientBase` setzt. Fehlt er bei einem Schreibzugriff (POST, PUT, PATCH, DELETE) mit der Sitzung, lehnt der Web-Host die Anfrage mit `400` ab, und zwar auf jeder Route, die er an die API weiterleitet (`/api`, `/odata`, `/openapi`, die API-Doku). Schreibst du einen eigenen Client, der das Sitzungs-Cookie sendet, muss auch er den Header bei Schreibzugriffen mitschicken.

Diese Anfragen brauchen den Header nicht:

- Anfragen mit eigenem [API-Schlüssel](api-keys.md) (`X-Api-Key` oder `Authorization: Bearer cwk_…`). Der Web-Host leitet sie ohne das Token der Sitzung weiter, sie laufen also allein unter diesem Schlüssel.
- Anfragen an die Pfade aus `Coworkee:Bff:CsrfExemptPaths` (Abmeldelinks).
- Anfragen an die Präfixe aus `Coworkee:Bff:ForwardedPrefixes` (`/hubs`, `/admin/jobs`), deren Clients den Header nicht senden können. Hier hält `SameSite=Strict` am Cookie andere Seiten fern.

## Clients und Scopes

Der Auth-Server legt seine OpenID-Connect-Clients beim Start aus der Konfiguration an. Mit dem [AppHost](../hosting/aspire.md) musst du davon nichts selbst setzen. Ohne ihn sieht die Konfiguration so aus:

```json
"Coworkee": {
  "Auth": {
    "ApiScopes": { "myapp_api": "myapp_api" },
    "Clients": [{
      "ClientId": "myapp-web",
      "DisplayName": "MyApp",
      "Scopes": [ "myapp_api" ],
      "RedirectUris": [ "https://localhost:7300/signin-oidc" ],
      "PostLogoutRedirectUris": [ "https://localhost:7300/signout-callback-oidc" ]
    }]
  }
}
```

Ein Client kann außerdem diese Schlüssel haben:

| Schlüssel | Bedeutung |
|---|---|
| `ClientSecret` | macht ihn zu einem vertraulichen Client |
| `ClientUri`, `LogoUrl`, `Description`, `ShowInLauncher` (Standard `true`) | seine Kachel im [App-Launcher](clients.md#app-launcher) |
| `SystemAdministratorsOnly` | dort melden sich nur Administratoren des System-Mandanten an, für Tools, die die Daten aller Mandanten sehen |
| `AllowImpersonation` | erlaubt Sitzungen, in denen jemand als ein anderer Benutzer angemeldet ist ([Anmelden als](../features/identity.md#als-anderer-benutzer-anmelden)); alle anderen Clients antworten mit `access_denied`. `AddWeb` setzt es für den Web-Client |

Außerhalb der Entwicklung musst du `SigningCertificate` und `EncryptionCertificate` konfigurieren, jeweils als PKCS#12-Datei (`Path`) oder mit deren Inhalt als Base64 (`Base64`, etwa aus einem Secret), und jeweils mit `Password`. Alle Instanzen verwenden dieselben.

### Optionen des Auth-Servers

| `Coworkee:Auth:` | Standard | Bedeutung |
|---|---|---|
| `DisplayName`, `LogoUrl` | `Coworkee` | App-Name und Ersatzlogo der Kontoseiten ([Branding](clients.md#branding-der-kontoseiten)) |
| `Issuer` | die Adresse der Anfrage | öffentliche Basisadresse, die Tokens als Aussteller nennen; hinter einem Proxy oder mit mehreren Instanzen setzen |
| `DynamicBackchannel` | `false` | nur mit `Issuer`: Das Discovery-Dokument nennt die Endpunkte für Token, Schlüssel und User-Info unter der angefragten Adresse, die für Anmelden und Abmelden unter dem Issuer. So erreichen Tools in Containern den Server unter einem anderen Namen als der Browser |
| `AccessTokenLifetime` | 15 Minuten | Lebensdauer der Access-Tokens; so lange bleiben auch Tokens einer beendeten Sitzung als anderer Benutzer gültig |
| `MaxImpersonationDuration` | 8 Stunden | Höchstdauer einer Sitzung über *Anmelden als* |
| `FrameAncestors` | keine | Origins derselben Site, die die Kontoseiten einbetten dürfen (AirWorks-Fenster) |
| `AllowHttp` | `false` | stellt die Endpunkte über unverschlüsseltes http bereit (Tests, ein TLS-Proxy davor) |
| `DevelopmentCertificates` | `false` | nutzt die Entwicklungszertifikate des Rechners auch außerhalb von Development |
| `Design`, `AllowDesignChanges` | | die [Anmeldeseiten](sign-in-pages.md#konfiguration) |
| `Passkeys` | | die [Passkey-Optionen](passkeys.md#konfiguration) |
| `External`, `Login` | | die [Anmeldeanbieter](sign-in-providers.md) und die [Anmelderegeln](registration.md#anmelderegeln) |

## Externer Login mit Keycloak

Benutzer können sich mit jedem OpenID-Connect-Anbieter anmelden, ebenso mit Google, Microsoft, Entra ID, Apple, LinkedIn, Auth0, GitHub, Spotify und Discord. [Anmeldeanbieter](sign-in-providers.md) beschreibt jeden Typ, die Hilfsmethoden im Code, die Aspire-Methoden und die Admin-Seite, auf der Administratoren Anbieter zur Laufzeit hinzufügen. In der Konfiguration ist jeder Anbieter ein Abschnitt unter `Coworkee:Auth:External:Providers`:

```json
"Coworkee": {
  "Auth": {
    "External": {
      "Mode": "Both",
      "AutoProvision": true,
      "Providers": {
        "keycloak": {
          "Type": "Keycloak",
          "DisplayName": "Keycloak",
          "Authority": "https://keycloak.example.com/realms/myapp",
          "ClientId": "myapp-auth",
          "ClientSecret": "..."
        }
      }
    }
  }
}
```

| Einstellung | Bedeutung |
|---|---|
| `Type` | `OpenIdConnect` (Standard), `Keycloak`, `Microsoft`, `EntraId`, `Google`, `Apple`, `LinkedIn`, `Auth0`, `GitHub`, `Spotify`, `Discord`, siehe [Anmeldeanbieter](sign-in-providers.md#typen) |
| `Mode` | `Internal` nur Passwort, `External` nur Anbieter, `Both` (Standard); bestimmt die Anmeldemethoden, solange die Einstellung `Auth.SignInMethods` nicht gesetzt ist ([Anmeldemethoden](sign-in-providers.md#anmeldemethoden)) |
| `AutoProvision` | legt beim ersten externen Login ein Konto an, wenn es noch keines mit dieser E-Mail-Adresse gibt |
| `Scopes` | Standard `openid profile email` |
| `RequireHttpsMetadata` | `false` nur für ein lokales Keycloak über http |
| `TrustEmail` | die Adressen des Anbieters gelten auch ohne `email_verified` als bestätigt (für einen Anbieter, den du selbst betreibst) |
| `BrowserUrl` | die Adresse, unter der Browser sich anmelden, wenn der Auth-Server den Anbieter unter einer anderen erreicht (eine Container-Adresse als `Authority`) |
| `ModeOverride` | unter `External`: hat Vorrang vor den Einstellungen `Auth.SignInMethods` und `Auth.LoginMode`; damit kommt der Betreiber wieder hinein, wenn sich niemand mehr anmelden kann ([Anmeldemethoden zur Laufzeit](registration.md#anmeldemethoden-zur-laufzeit)) |

Bei der Anmeldung sucht der Auth-Server zuerst nach dem verknüpften externen Login, dann nach einem Konto mit derselben E-Mail-Adresse. Findet er beides nicht, legt er ein neues Konto an.

Die Verknüpfung über die E-Mail-Adresse setzt voraus, dass der Anbieter für die Adresse bürgt (`email_verified` bei OpenID-Connect-Anbietern; die Regel jedes Typs steht in der [Tabelle der Typen](sign-in-providers.md#typen)) oder mit `TrustEmail` konfiguriert ist. Sonst wird die Anmeldung abgelehnt. Für neue Benutzer gelten die [Registrierungseinstellungen](registration.md); sie starten ohne Rollen.

Lokal startet `options.UseKeycloak()` im AppHost ein Keycloak mit einem Realm für die App und konfiguriert all das, auch den Anbieter vom Typ `Keycloak`.

![Keycloak-Anmeldeseite für den Realm der App](../assets/screenshots/keycloak.png){ .shot }

## Setup-Assistent oder Seed

Eine neue Installation braucht einen Mandanten und einen ersten Administrator. Du kannst sie auf zwei Wegen anlegen.

**Assistent.** Die API antwortet mit `503 setup_required`, bis das Setup erledigt ist. So lange zeigt der Blazor-Client die Setup-Seite. Sie führt einige Prüfungen aus und fragt nach Mandant, Administrator und Theme.

Die Setup-Seite erscheint immer dann, wenn die Datenbank kein eingerichtetes System enthält:

- Die Datenbank ist leer, und es gibt keinen Seed (kein `AddCoworkeeIdentitySeed` oder eine Template-App mit abgeschalteten Demo-Benutzern).
- Ein Deployment hat keinen ersten Administrator (`<APP>_ADMIN_EMAIL` und `_ADMIN_PASSWORD` sind leer).

Apps, die mit Demo-Benutzern erzeugt wurden, werden von ihren Migrationen eingerichtet; dort erscheint sie nie.

Die Seite fragt nach dem Setup-Token. Hier findest du es:

- **Lokaler Lauf** (`coworkee run`, Visual Studio, Coworkee Studio): Der AppHost gibt allen Diensten dasselbe Token (sein eigenes `Coworkee:SetupToken`, sonst bei jedem Lauf ein neues). Solange das System nicht eingerichtet ist, gibt er `Setup token of <app>: <token> - open https://.../setup?token=...` in seiner Konsole aus und schreibt dieselbe Zeile ins Log der API. Im Aspire-Dashboard bekommt die Web-Ressource einen Link *Setup* (mit Token) und die API die Eigenschaft *Setup token*. Coworkee Studio zeigt das Token mit einer Schaltfläche zum Kopieren in der Lauf-Karte der Seite Erstellen und unter *Meine Apps*.
- **Deployment**: Das Token ist der Parameter `<app>-setup-token`. `coworkee deploy` trägt es in `.env` ein (`<APP>_SETUP_TOKEN`) und zeigt es am Ende an, wenn kein Administrator gesetzt ist.
- **Ohne beides**: Die API erzeugt beim Start ein Token und schreibt es in ihr Log (`System is not set up yet. Setup token: ...`). Du kannst `Coworkee:SetupToken` auch selbst setzen.

Ist die Setup-Seite noch in einem anderen Tab offen, wechselt sie zur App, sobald das Setup erledigt ist: Sie prüft das erneut, wenn der Tab den Fokus bekommt und wenn ein anderer Tab fertig wird. Ist das System eingerichtet, erscheint der Assistent nie wieder (`/setup` führt zu `/`).

**Seed.** `AddCoworkeeIdentitySeed` im Migrationsdienst legt beim ersten Start alles an, der Assistent erscheint also nie. So macht es das Template.

```csharp
public static void Configure(IdentitySeedOptions seed)
{
    seed.TenantName = "MyApp";
    seed.Roles.Add(new SeedRole("Brand Manager", "Maintains brands", [CatalogPermissions.Brands.View, CatalogPermissions.Brands.Edit]));
    seed.Users.Add(new SeedUser("admin@example.com", password, "Ada", "Admin", IsAdmin: true));
    seed.Users.Add(new SeedUser("brands@example.com", password) { Roles = ["Brand Manager"] });
}
```

Nach dem Seed und bei jedem späteren Lauf führen die Migrationen die [Seed-Contributors](../fundamentals/persistence.md#seed-contributors) der App aus. Wird ein System im Assistenten eingerichtet, führt die API die mandantenbezogenen Contributors der Module sofort aus, im Hintergrund nach dem Commit. Die Contributors des Migrationsprojekts und der Rollenabgleich von `SyncRolesInDeployments` folgen beim nächsten Migrationslauf.

## Kontofunktionen

Die Registrierung ist standardmäßig aus. Die Einstellung `Account.AllowRegistration` schaltet sie ein; bei Apps aus dem Template legt der Seed sie eingeschaltet an (`--registration false` lässt sie aus). [Registrierung und Anmelderegeln](registration.md) beschreibt Assistent, Freischaltung, erlaubte Adressen, Dokumente und Anmelderegeln, [Anmeldeseiten und Designs](sign-in-pages.md) Layout, Theme und Medien der Kontoseiten.

Passwort, Bestätigung in zwei Schritten und [Passkeys](passkeys.md) ändern Benutzer auf der Kontoseite des Auth-Servers, die im Benutzermenü verlinkt ist. Das Passwort lässt sich auch über die API ändern ([Das eigene Passwort ändern](clients.md#das-eigene-passwort-andern)).

Die E-Mail-Adresse ändern sie in der App unter *Mein Profil › Sicherheit*. Nach Eingabe des aktuellen Passworts bekommt die neue Adresse einen Bestätigungslink und die alte einen Hinweis. Die alte Adresse gilt, bis der Link geöffnet wird. Nutzt schon ein anderes Konto die neue Adresse, wird kein Link verschickt, die Antwort bleibt aber gleich. So erfährt niemand, welche Adressen es gibt.

Auf der Seite eines Benutzers bearbeiten Administratoren alles, was zu ihm gehört:

- Benutzername, Namen, Telefon, Adresse, Sprache, aktiv, E-Mail bestätigt, Rollen, Gruppen und das Bild
- die E-Mail-Adresse selbst (sofort, entweder bestätigt oder mit Bestätigungsmail; die alte Adresse bekommt einen Hinweis)
- das Passwort (setzen oder Link zum Zurücksetzen senden) und eine Einladung für Benutzer ohne Passwort
- Sperre, Zurücksetzen der Bestätigung in zwei Schritten und externe Anmeldungen

Neue Benutzer legst du in einem Dialog an. Sie werden entweder per Mail eingeladen, ein Passwort zu wählen, oder bekommen ein Startpasswort.

Administratoren verwalten in der App außerdem weitere Clients und Scopes, beenden Sitzungen sofort und legen Passwortregeln fest: siehe [Clients, Sitzungen und Passwortregeln](clients.md).

Das [Sicherheitsprotokoll](../modules/auditing.md#sicherheitsprotokoll) hält jede Anmeldung (auch eine fehlgeschlagene, mit Grund), Abmeldung und Sperre fest, ebenso jede Änderung an Passwort, Adresse, Bestätigung in zwei Schritten, Passkeys, Schlüsseln, Rollen und Berechtigungen. Die Benutzerseite verlinkt auf die Einträge des Benutzers.

## Sicherheits-Header der Web-App

`app.UseCoworkeeSecurityHeaders()` (vor `UseStaticFiles` und `MapCoworkeeBff`) schickt mit jeder Antwort des Web-Hosts eine Content-Security-Policy, `X-Content-Type-Options: nosniff` und `Referrer-Policy: strict-origin-when-cross-origin`. Die Policy ist auf den Blazor-WebAssembly-Client zugeschnitten:

| Direktive | Quellen | Warum |
|---|---|---|
| `script-src` | `'self' 'wasm-unsafe-eval' 'unsafe-eval'` und die CDNs der Datei-Viewer | WebAssembly, und BlazorJS von MudBlazor.Extensions wertet Skript-Strings aus |
| `style-src` | `'self' 'unsafe-inline'` und die CDNs der Datei-Viewer | MudBlazor positioniert mit Inline-Styles |
| `img-src` | `'self' data: blob: https:` | Vorschauen, Logos und Credits anderer Hosts, die Kacheln des Karten-Viewers |
| `media-src`, `frame-src`, `object-src` | `'self' data: blob:` | `MudExFileDisplay` zeigt Video und Audio, PDFs und andere Dateien in `object` oder `iframe` |
| `connect-src` | `'self'` und die CDNs der Datei-Viewer | der Browser spricht mit diesem Host, der API und Hubs weiterleitet, und lädt Viewer-Module |
| `frame-ancestors` | `'self'` und `Coworkee:Bff:FrameAncestors` | der AirWorks-Host darf die Seiten einbetten |
| `default-src`, `base-uri`, `form-action` | `'self'` | alles andere darf nur von diesem Host kommen |
| `font-src` | `'self' data:` | Schriften, die die App selbst ausliefert |
| `worker-src` | `'self' blob:` | der Service Worker der installierbaren App und Worker aus Blob-URLs |

In `Coworkee:Bff:SecurityHeaders:FileViewerCdns` stehen die CDNs der Datei-Viewer (`https://cdn.jsdelivr.net`, `https://esm.sh`, `https://unpkg.com`). `MudExFileDisplay` lädt von dort die Viewer vieler Typen, wenn es einen zum ersten Mal zeigt (Word, Excel, PowerPoint, Karten, 3D-Modelle, HEIC, PSD, Parquet, ...). So wird jede Datei ohne weitere Einrichtung angezeigt. Der Preis dafür sind Skripte von Dritten. Willst du in deiner App keine, leer die Liste; dann fehlt die Vorschau dieser Typen (Bilder, Video, Audio, PDF und Text funktionieren weiter):

```csharp
app.UseCoworkeeSecurityHeaders(headers => headers.FileViewerCdns.Clear());
```

Der Inline-`onerror`-Fallback von `MudExFileDisplay` ist nicht erlaubt. Sein Skript ist bei jedem Viewer anders, deshalb deckt ihn kein Hash ab. Ohne ihn fehlt nur diese Fallback-Meldung.

In Development erlaubt `connect-src` zusätzlich `http://localhost:*`, `ws://localhost:*` und `wss://localhost:*` (Browser Link und Hot Reload). Antworten mit eigener Policy (hochgeladene Dateien, auch wenn der Web-Host sie von der API weiterleitet, und das Logo des Ladebildschirms) behalten diese und bekommen keine zweite.

Administratoren können Einträge der Navigation und der App-Leiste so einstellen, dass sie [eine andere Website im Layout öffnen](../ui/client.md#wie-ein-eintrag-offnet). Für angemeldete Benutzer erlauben Seiten (HTML-Antworten) in `frame-src` auch die Origins dieser Einträge: das Schema, den Host in ASCII (Punycode) und einen Port, wenn er nicht der Standard-Port ist, sonst nichts von der Adresse.

Der Web-Host liest die Einträge mit dem Token des Besuchers aus den Client-Einstellungen der API und behält sie 30 Sekunden lang für alle. Eine geänderte Navigation gilt also für Seiten, die danach geladen werden. Eine vorher geladene Seite behält die alte Liste, bis sie neu geladen wird (ihre Rahmenseite bietet das an). Ersetzt du die Policy, kommen die Origins nur hinzu, wenn deine Policy eine `frame-src`-Direktive hat.

Weitere Quellen für eine Direktive trägst du in `Coworkee:Bff:SecurityHeaders:Sources` oder im Callback ein. `ContentSecurityPolicy` ersetzt die ganze Policy (frame-ancestors musst du dann selbst setzen), `ReferrerPolicy` die Referrer-Policy:

```csharp
app.UseCoworkeeSecurityHeaders(headers =>
{
    // die Cloud-Auswahl des Files-Moduls
    // ergänzt die konfigurierten Quellen, denn auch der AppHost trägt dort welche ein (den LiveKit-Server der Chat-Anrufe in connect-src)
    headers.Sources.TryAdd("script-src", []);
    headers.Sources["script-src"].AddRange(["https://apis.google.com", "https://js.live.net", "https://www.dropbox.com"]);
    headers.Sources.TryAdd("frame-src", []);
    headers.Sources["frame-src"].AddRange(["https://accounts.google.com", "https://docs.google.com", "https://onedrive.live.com", "https://login.microsoftonline.com", "https://www.dropbox.com"]);
});
```

```json
"Coworkee": { "Bff": { "SecurityHeaders": { "Sources": { "frame-src": [ "https://view.officeapps.live.com" ] } } } }
```

Das [Head-Skript](../modules/settings.md#head-skript) (ein Tag-Manager, Analytics) läuft unter dieser Policy. Das Layout führt Inline-JavaScript über `eval` aus, und das erlaubt `'unsafe-eval'` bereits. Einträge brauchst du nur für die Hosts, von denen das Skript lädt, an die es sendet und die es einbettet (`img-src` erlaubt schon jede https-Adresse). Für Google Tag Manager zum Beispiel:

```json
"Coworkee": { "Bff": { "SecurityHeaders": { "Sources": {
  "script-src": [ "https://www.googletagmanager.com" ],
  "connect-src": [ "https://*.google-analytics.com", "https://*.analytics.google.com", "https://*.googletagmanager.com" ],
  "frame-src": [ "https://www.googletagmanager.com" ]
} } } }
```

Setzt du eine eigene `ContentSecurityPolicy` ohne `'unsafe-eval'`, laufen Inline-Head-Skripte nicht.

Uploads werden durch den Web-Host gestreamt. Seine weitergeleiteten Routen nehmen Bodys jeder Größe an, auch über Kestrels Grenze von etwa 30 MB hinaus, und die API prüft ihre eigene Grenze pro Endpunkt (`Coworkee:Files:MaxFileSize`, die Einstellung `Chat.MaxAttachmentMb`). `Coworkee:Bff:MaxRequestBodySize` (Bytes) begrenzt, was der Web-Host weiterleitet.
