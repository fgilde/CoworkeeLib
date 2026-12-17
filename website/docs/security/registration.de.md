# Registrierung und Anmelderegeln

Neue Benutzer registrieren sich selbst auf dem Auth-Server mit einem Assistenten. Er wird wie die übrigen Kontoseiten auf dem Server gerendert und braucht kein Skript:

1. **Konto**: E-Mail und Passwort (geprüft gegen die Passwortregeln), dazu die [Benutzerfelder](user-fields.md) dieses Schritts.
2. **Persönliche Daten**: Vor- und Nachname, Telefon und, wenn verlangt, die Postanschrift, dazu die Benutzerfelder der App, die die Registrierung abfragt (Firma, Land, Einwilligungen, ...). Der Schritt entfällt, wenn er nichts zeigt.
3. **Rolle**: nur wenn Rollen zur Registrierung angeboten werden; der Benutzer darf mehrere wählen.
4. **Dokumente** oder **Zusammenfassung**: alle Eingaben im Überblick, dazu ein Upload je Dokument-Slot, wenn Dokumente verlangt sind. Browser behalten eine gewählte Datei nicht über mehrere Seiten, darum kommen die Dokumente mit dem letzten Absenden.

Im Dokumentschritt ist jeder Slot eine Ablagefläche: sein Name (Pflichtdokumente mit * markiert), der Hinweis und seine Regel in Worten (*Bilder, PDF · bis 10 MB*). Der Benutzer zieht eine Datei darauf oder klickt, um eine zu wählen; die Fläche zeigt dann Dateiname, Größe, ein Symbol für den Typ und eine Schaltfläche zum Entfernen. Der Browser prüft die Datei sofort gegen die echten Regeln des Slots, auch Platzhalter, die das Attribut `accept` nicht ausdrücken kann (`application/vnd.openxmlformats-officedocument.*`), und die größte Datei, und sagt unter der Fläche, was nicht passt. Über der Schaltfläche zum Absenden listet ein Kasten die Pflichtdokumente, die noch fehlen; das Absenden bleibt gesperrt, bis sie da sind und jede Datei passt. Der Server prüft beim Absenden wie bisher noch einmal. Ohne Skript funktionieren die normalen Dateifelder wie gehabt.

Jeder Schritt prüft seine Felder, bevor der nächste öffnet; *Zurück* behält die Eingaben. Zwischen den Schritten reisen die Eingaben verschlüsselt (ASP.NET Core Data Protection, zwei Stunden) in einem versteckten Feld, der Server hält keine Sitzung. Das letzte Absenden prüft alle Schritte noch einmal.

Der letzte Schritt kann ein Captcha verlangen (Google reCAPTCHA, Cloudflare Turnstile, hCaptcha oder Friendly Captcha), gewählt auf der Seite *Anmeldung*: Der Server prüft es, bevor er validiert, scannt oder etwas anlegt, und der Browser behält das Formular (und die gewählten Dateien), solange das Widget ungelöst ist. Eine über einen Anmeldeanbieter abgeschlossene Registrierung überspringt es. Siehe [Captcha](captcha.md).

![Der letzte Schritt der Registrierung: die Zusammenfassung vor Create account](../assets/screenshots/registration-summary-light.webp){ .shot loading=lazy }

## Einstellungen, die Admins zur Laufzeit ändern

Unter **Administration > Einstellungen > Accounts**, und zusammen mit den Anmeldeeinstellungen, dem Registrierungsformular und dem Aussehen der Anmeldeseite auf **Administration > Identität > Anmeldung** (siehe [Anmeldeseiten](sign-in-pages.md#auf-der-seite-anmeldung)):

| Einstellung | Standard | Bedeutung |
|---|---|---|
| `Account.AllowRegistration` | `false` | zeigt den Assistenten und den Link *Konto erstellen*; externe Anmeldungen dürfen Konten anlegen |
| `Account.RegistrationRequiresActivation` | `true` | neue Konten bleiben inaktiv, bis ein Administrator sie freischaltet; Administratoren werden benachrichtigt (wenn `Coworkee.Notifications` im Auth-Host läuft) |
| `Account.RegistrationRequiresEmailConfirmation` | `true` | der Benutzer bestätigt die Adresse mit dem Link aus der Mail vor der ersten Anmeldung |
| `Auth.SignInMethods` | nicht gesetzt | das Passwort und die [Anmeldeanbieter](sign-in-providers.md), die die Anmeldeseite anbietet; auf der Seite *Anmeldung*, Tab *Methoden*, siehe [Anmeldemethoden zur Laufzeit](#anmeldemethoden-zur-laufzeit) |
| `Auth.SkipToSingleProvider` | `false` | die Anmeldeseite schickt Besucher direkt zum Anbieter, wenn er die einzige Anmeldemethode ist |
| `Auth.LoginMode` | `External:Mode` (`Both`) | die frühere Einstellung der Anmeldemethoden, gelesen, solange `Auth.SignInMethods` nicht gesetzt ist; nur definiert, wenn ein Anbieter in der Konfiguration steht |

Standardwerte für eine neue Installation kommen aus der Konfiguration, zum Beispiel `Coworkee:Settings:Defaults:Account.AllowRegistration = true`.

![Nach der Registrierung: Adresse bestätigen, ein Administrator schaltet das Konto frei](../assets/screenshots/registration-activation-light.webp){ .shot loading=lazy }

![Die bestätigte Adresse auf Deutsch, dunkel: Ein Administrator schaltet neue Konten frei](../assets/screenshots/registration-confirmed-dark-de.webp){ .shot loading=lazy }

## Konfiguration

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

| Einstellung | Bedeutung |
|---|---|
| `RequireAddress` | Straße, PLZ, Ort und Land sind in Schritt 2 Pflicht (der Standard der eingebauten Adressfelder; eine Änderung auf der Seite *Benutzerfelder* geht vor) |
| `NameEntry` | `Separate` (Standard): Vor- und Nachname als zwei Felder; `Single`: ein Feld *Vollständiger Name*, beim ersten Leerzeichen geteilt; auch auf der Seite *Anmeldung*, Reiter *Registrierung* |
| `AllowedEmails` | Muster mit `*`, zu denen eine Adresse passen muss, um sich zu registrieren; leer erlaubt alle |
| `Password` | die `PasswordOptions` von ASP.NET Core Identity; die Standards der [Passwortregel-Einstellungen](clients.md#passwortregeln-und-sperre), die für jedes Passwort gelten, auch für die von Admins gesetzten |
| `RequireDocuments` | zeigt die Dokument-Uploads |
| `Documents` | ein Slot je Dokument: `Name`, `Description`, `Required` (Standard `true`), `ContentTypes` (Platzhalter wie `image/*` oder `application/vnd.openxmlformats-officedocument.*`, leer nimmt alle), `MaxSize` in Bytes (leer oder 0 ohne Grenze); `Names` und `Descriptions` je Sprache (`de-AT` vor `de`) für das, was der Benutzer liest, `Name` und `Description` sind der Rückfall, und unter `Name` legen Stores das Dokument ab |

Admins bearbeiten dieselben Werte unter **Einstellungen > App-Einstellungen > Registrierung**. Jedes Dokument öffnet sich in einem Dialog mit drei Abschnitten: *Für den Benutzer sichtbar* (Name und Hinweis, in jeder Sprache), *Übersetzungen (optional)* (nur für mehrsprachige Apps: eine Zeile je Sprache, beschriftet mit *Übersetzung für Deutsch* usw., die Benutzern dieser Sprache statt des obigen Texts angezeigt wird) und *Upload* (Pflicht, erlaubte Dateitypen per Suche über alle bekannten MIME-Typen oder als ganze Gruppe, größte Datei).

Auf der Admin-Seite **Anmeldung** (Tab *Registrierung*) hält die Karte *Dokumente bei der Registrierung* dieselben Werte: Der Schalter *Neue Benutzer nach Dokumenten fragen* schaltet den Schritt ein, danach sind die angeforderten Dokumente eine Liste von Regeln, eine Zeile je Dokument (*Reisepass · Pflicht · Bild, PDF-Dokument · bis 10 MB*). *Dokument anfordern* fügt eines hinzu, ein Klick auf eine Zeile bearbeitet es, beides in einem Dialog mit Name, Hinweis, erlaubten Dateitypen (eine Liste von Chips, gesucht nach Name, Endung oder MIME-Typ oder als Gruppe hinzugefügt), größter Datei in KB, MB oder GB und den Namen in anderen Sprachen. Ist nichts angefordert, überspringt die Registrierung den Schritt, auch mit eingeschaltetem Schalter. Du lädst hier selbst nichts hoch; du legst nur fest, was neue Benutzer hochladen müssen.

## Rollen in der Registrierung

Eine Rolle mit **In der Registrierung angeboten** (auf der Rollenseite, `RoleRequest.SelectableForRegistration`, null behält den Wert, `SeedRole(..., SelectableForRegistration: true)`) erscheint in Schritt 3. Wer eine nicht angebotene Rolle schickt, bleibt mit einem Fehler im Schritt stehen. Systemrollen werden nie angeboten. Wer das Kennzeichen einschaltet, braucht `Identity.Users.Manage` und jede Berechtigung, die die Rolle gibt (sonst `identity.role_offer_more_permissions`), damit ein Rollenverwalter Fremden nicht mehr geben kann, als er selbst hat; dasselbe gilt für *Wird neuen Benutzern zugewiesen* ([Standardrollen](../features/identity.md#besitzer-standardgruppe-und-standardrolle)). Neben den hier gewählten Rollen bekommt jedes registrierte Konto, auch eines aus einer externen Anmeldung, die Standardrollen und tritt der Standardgruppe bei.

Das Kennzeichen ist eine Spalte von `cw.Roles`. Apps mit eigenen Migrationen legen nach dem Update eine an: `dotnet ef migrations add RoleSelectableForRegistration`.

## Wohin die Dokumente gehen

Bevor das Konto entsteht, geht jedes Dokument durch den [Virenscan](../modules/storage.md#virenscan) des Auth-Hosts: Ein Fund (*„Reisepass“ wurde abgelehnt: Der Virenscan hat Eicar-Test-Signature gefunden.*) oder ein Scanner ohne Urteil hält den Benutzer mit der Meldung im Dokumenten-Schritt. Der Auth-Server gibt jede Datei an einen `IRegistrationDocumentStore` (in `Coworkee.Application.Registration`). Er läuft als der neue Benutzer in derselben Arbeitseinheit, die das Konto anlegt:

```csharp
public interface IRegistrationDocumentStore
{
    Task SaveAsync(RegistrationDocument document, CancellationToken cancellationToken);
}
```

- **`Coworkee.Files`** bringt einen Standard mit: die Dateien landen in *Registrations/{E-Mail}*. Der Ordner hat genau eine Freigabe, für den neuen Benutzer über die Rolle *Registration documents* (darf Dateien sehen). Globale Datei-Berechtigungen (`Files.View`, `Files.Manage`) reichen nicht in den Baum *Registrations*, weder in der Dateiverwaltung noch über OData; nur der Benutzer und Inhaber von `Files.Registrations.View` sehen ihn. Administratoren haben sie wie jede Berechtigung; für andere, die Registrierungen prüfen, vergib sie an eine Rolle.
- **Ein eigener Store** gewinnt gegen den Standard, wenn dein Modul ihn später registriert (`services.AddScoped<IRegistrationDocumentStore, MyStore>()`). Eine App mit eigenem Dokumentenmodul legt sie dort ab, zum Beispiel als Dokumente vom Typ *Registration*, im Besitz des Benutzers und nicht öffentlich.

Der Store muss im **Host des Auth-Servers** liegen, dort läuft die Registrierung; ein Store nur im API-Host zählt nicht. Der Auth-Host lädt `Coworkee.Files` nicht von selbst (es brächte die Datei-API mit), deshalb hängt er von `CoworkeeFileRegistrationDocumentsModule` ab: Store und Datei-Tabellen, keine Endpunkte. `CoworkeeFilesModule` hängt ebenfalls davon ab, und der Store wird mit `TryAdd` registriert, jeder Store der App gewinnt also.

```csharp
[DependsOn(typeof(MyAppInfrastructureModule), typeof(CoworkeeAuthServerModule), typeof(Coworkee.Files.CoworkeeFileRegistrationDocumentsModule))]
internal sealed class MyAppAuthModule : CoworkeeModule;
```

Die App-Vorlage macht das in ihrem Auth-Host, wenn sie `Coworkee.Files` hat; mit Beispielen gehen die Dokumente stattdessen in ihr Modul *Documents* (`MyAppRegistrationDocumentsModule`). Der Auth-Server teilt den Blob-Speicher der API (das Datei-Volume einer Bereitstellung), die API liefert die hochgeladenen Dateien also aus. `coworkee update` weist Apps, deren Auth-Modul keinen Store hat, auf diese Zeile hin.

Angeforderte Dokumente ohne jeden Store halten den Auth-Server nie an (ein Admin schaltet sie ein, während er läuft): Die Registrierung überspringt den Dokumentschritt, und der Auth-Server schreibt einen Fehler ins Log, der den fehlenden `IRegistrationDocumentStore` und `CoworkeeFileRegistrationDocumentsModule` nennt.

## Anmelderegeln

```json
"Coworkee": {
  "Auth": {
    "External": { "Mode": "Both" },
    "Login": { "AllowUserName": true, "AllowedEmails": [ "*@example.com" ] }
  }
}
```

| Einstellung | Bedeutung |
|---|---|
| `External:Mode` | `Internal` zeigt nur das Passwortformular, `External` nur die Anbieter-Buttons (und blendet die Registrierung aus), `Both` beides; der Standard der Einstellung `Auth.LoginMode`, die gilt, solange `Auth.SignInMethods` nicht gesetzt ist |
| `Login:AllowUserName` | das Passwortformular nimmt neben der E-Mail auch den Benutzernamen |
| `Login:AllowedEmails` | Muster, zu denen eine Adresse passen muss, um sich anzumelden, mit Passwort oder extern; leer erlaubt alle |

Konten mit unbestätigter E-Mail können sich nicht mit Passwort anmelden. Inaktive Konten (wartend auf Freischaltung oder deaktiviert) bekommen weder eine Sitzung noch Tokens, mit keiner Anmeldemethode: Passwort, Passkey, Anmeldeanbieter, Refresh-Token, API-Schlüssel oder Anmelden als anderer Benutzer. Das richtige Passwort eines inaktiven Kontos zeigt *Dieses Konto ist noch nicht freigeschaltet oder wurde deaktiviert.*, ein falsches das übliche *E-Mail oder Passwort ist nicht korrekt.*; das Sicherheitsprotokoll vermerkt den Grund `Inactive`. Administratoren finden solche Konten unter **Administration > Benutzer** (Spalte *Aktiv*) oder über den Link der Benachrichtigung *Neue Registrierung* und schalten sie dort frei; der Benutzer bekommt dann eine Mail, dass sein Konto bereit ist.

![Administration > Benutzer: das neue Konto wartet mit ausgeschaltetem Aktiv (Ember, dunkel)](../assets/screenshots/registration-users-dark.webp){ .shot loading=lazy }

### Anmeldemethoden zur Laufzeit

Die Anmeldeseite bietet das Passwort und die Anmeldeanbieter an, die die Einstellung `Auth.SignInMethods` (Geltungsbereich `Global`) nennt. Administratoren schalten sie unter **Administration > Identität > Anmeldung**, Tab *Methoden*, wo sie auch Anbieter hinzufügen, ordnen und testen: siehe [Anmeldemethoden](sign-in-providers.md#anmeldemethoden). Die Einstellung ist immer definiert; auf der allgemeinen Einstellungsseite erscheint sie nicht mehr.

Solange `Auth.SignInMethods` nicht gesetzt ist, bleiben die Anmeldemethoden von vorher: das gespeicherte `Auth.LoginMode`, sonst `External:Mode`. Eine aktualisierte App bietet also an, was sie anbot, bis jemand die Methoden auf der Seite *Anmeldung* speichert:

| `Auth.SignInMethods` | `Auth.LoginMode` (gespeichert, sonst `External:Mode`) | Die Anmeldeseite bietet an |
|---|---|---|
| nicht gesetzt | `Internal` | das Passwort |
| nicht gesetzt | `External` | jeden Anbieter, kein Passwort |
| nicht gesetzt | `Both` | das Passwort und jeden Anbieter |
| leer | beliebig | das Passwort und jeden Anbieter, auch später hinzugefügte |
| `password,google` | beliebig | genau diese |

Ein gespeichertes `Auth.LoginMode`, das kein Modusname ist, fällt auf `External:Mode` zurück. `Auth.LoginMode` bleibt definiert, solange ein Anbieter in der Konfiguration steht, jetzt nur auf der Seite *Anmeldung*; der Host der Einstellungs-API muss nicht der Auth-Server sein: Er liest `External:Mode` und die Anzeigenamen der Anbieter aus seiner Konfiguration, nie deren Secrets (der Aspire-App-Host gibt beides weiter, siehe [Keycloak](../hosting/aspire.md#keycloak)).

Keine Auswahl lässt die Seite ohne Weg hinein: Der Server speichert keine ohne funktionierende Methode, und eine gespeicherte, deren Methoden alle nicht mehr funktionieren (ein Anbieter wurde entfernt), lässt das Passwort an. Ohne geltenden Anbieter zeigt die Anmeldeseite immer das Passwortformular. Ohne das Passwort als Methode gibt es keine Registrierung mit Passwort und keine Passkeys; die erste Anmeldung über einen Anbieter kann trotzdem ein Konto anlegen (siehe unten).

`Auth.SkipToSingleProvider` (Standard `false`) schickt Besucher direkt zum Anbieter, wenn ein einzelner Anbieter die einzige Anmeldemethode ist; `/Account/Login?direct=0` zeigt die Seite trotzdem, siehe [Direkt zum Anbieter](sign-in-providers.md#anmeldemethoden).

Lässt ein Admin nur einen Anbieter an, während dieser ausfällt, kommt niemand mehr hinein, und der gespeicherte Wert gewinnt gegen jede Konfigurationsänderung. Der Rückweg für Betreiber ist `Coworkee:Auth:External:ModeOverride`: Ist er gesetzt, gewinnt er gegen `Auth.SignInMethods` und `Auth.LoginMode` (`Internal` das Passwort, `External` jeder Anbieter, `Both` beides; ohne Anbieter bleibt es beim Passwortformular). Setz `Coworkee__Auth__External__ModeOverride=Both` (oder `Internal`) als Umgebungsvariable des Auth-Servers und starte ihn neu; nach der Korrektur der Einstellung entfernst du den Override wieder. Setz ihn auch für die API (den Host der Einstellungen): Dann zeigt die Seite *Anmeldung* den festgelegten Modus und sperrt die Schalter, und niemand ändert einen Wert, der nichts bewirkt.

## Externe Anmeldung und bestehende Konten

Bei einer externen Anmeldung sucht der Auth-Server den Benutzer über den verknüpften Login, dann über die E-Mail, dann legt er einen an:

- **Verknüpfen über die E-Mail** braucht eine bestätigte Adresse: der Anbieter bürgt für sie (`email_verified: true` bei OpenID-Connect-Anbietern; GitHub und Spotify tun es nie, private Microsoft-Konten immer, Geschäfts- und Schulkonten und Entra ID mit `xms_edov`, siehe die [Typen](sign-in-providers.md#typen)), oder er ist mit `TrustEmail` konfiguriert (`Coworkee:Auth:External:Providers:{scheme}:TrustEmail` oder der Schalter *E-Mail-Adressen vertrauen* auf der Admin-Seite). Sonst verknüpfen Benutzer das Konto selbst unter [Verknüpfte Konten](sign-in-providers.md#verknupfte-konten). Das Keycloak des App-Hosts gilt als vertrauenswürdig (`CoworkeeKeycloakOptions.TrustEmail`, Standard `true`), sein Realm gehört zur App.
- Ein lokales Konto, dessen eigene Adresse **nicht bestätigt** ist, wird nie verknüpft: jemand könnte eine fremde Adresse registriert haben. Der Inhaber bestätigt sie zuerst.
- **Neue Konten** brauchen `AutoProvision` und `Account.AllowRegistration`, und die Adresse muss zu `Registration:AllowedEmails` passen. Sie folgen `Account.RegistrationRequiresActivation`: ein inaktives Konto wartet auf einen Administrator, der benachrichtigt wird.

### Externe Registrierung vervollständigen

Liefert der Anbieter nicht alles, was die Registrierung verlangt, geht ein neuer Benutzer durch einen kurzen Schritt auf dem Auth-Server, bevor ein Konto oder eine Sitzung entsteht. Es ist der Assistent ohne den Kontoschritt: die E-Mail kommt vom Anbieter, die Namen werden daraus vorbelegt.

- **Persönliche Daten**, wenn ein Feld leer ist, das die Registrierung verlangt: der Anbieter hat keinen Vor- oder Nachnamen geschickt, `RequireAddress` ist an, oder ein Pflicht-[Benutzerfeld](user-fields.md) der App (Felder des Kontoschritts werden hier ebenfalls abgefragt),
- **Rolle**, wenn Rollen zur Registrierung angeboten werden,
- **Dokumente**, wenn `RequireDocuments` an ist.

Trifft nichts davon zu, entsteht das Konto wie bisher sofort. Der Schritt liest den Login einmal aus dem externen Cookie und trägt ihn dann im verschlüsselten Zustand des Assistenten. Das letzte Absenden legt das Konto mit verknüpftem Login und bestätigter E-Mail an; ohne Freischaltung wird der Benutzer angemeldet und zurück zur App geschickt, sonst sagt die Seite, dass ein Administrator das Konto freischaltet.

## Keine anonymen Seiten

`CoworkeeClientOptions.AllowAnonymous = false` schickt jeden nicht angemeldeten Besucher von jeder Seite des Layouts direkt zur Anmeldung, mit der Seite als Rücksprungadresse. Der Einrichtungsassistent und Bibliotheksseiten mit `[AllowAnonymous]` bleiben erreichbar, etwa eine [CMS-Seite](../modules/cms.md#zugriffsregeln), die für alle offen ist (eigene `[AllowAnonymous]`-Seiten der App schicken weiterhin zur Anmeldung). BFF und API behalten ihre eigenen Regeln.

```csharp
builder.Services.AddCoworkeeClient(baseAddress, options => options.AllowAnonymous = false);
```

## Sprachen

Die Kontoseiten, auch die Sicherheitsseiten unter *Account/Manage* (Passwort ändern, Bestätigung in zwei Schritten), folgen der Browsersprache (`Accept-Language`). Der englische Text ist der Schlüssel; `Texts/de.json` in `Coworkee.AuthServer` enthält Deutsch. Die Dokument-Slots nehmen ihre Texte je Sprache aus `Names` und `Descriptions`.

Die Benachrichtigung *Neue Registrierung* an die Administratoren ist lokalisierbar: sie wird mit den englischen Texten als Schlüssel und Name und E-Mail als Argumenten gespeichert, und jeder Administrator liest sie in der Sprache der App (`New registration` und `{0} ({1}) waits for activation.` in den Texten der App).

## Aktualisieren

- `cw.Notifications` bekommt die Spalte `Arguments` (`text[]`): `dotnet ef migrations add NotificationArguments`.
- Registrierungsordner von `Coworkee.Files` sind mit `Files.View` allein nicht mehr sichtbar; Rollen, die sie sehen sollen, brauchen `Files.Registrations.View`.
