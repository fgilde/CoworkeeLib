# Registrierung und Anmelderegeln

Neue Benutzer registrieren sich selbst auf dem Auth-Server mit einem Assistenten. Er wird wie die übrigen Kontoseiten auf dem Server gerendert und braucht kein Skript. Er hat diese Schritte:

1. **Konto**: E-Mail und Passwort (geprüft gegen die Passwortregeln), dazu die [Benutzerfelder](user-fields.md) dieses Schritts.
2. **Persönliche Daten**: Vor- und Nachname, Telefon und, wenn verlangt, die Postanschrift, dazu die Benutzerfelder der App, die die Registrierung abfragt (Firma, Land, Einwilligungen, ...). Der Schritt entfällt, wenn er nichts zeigt.
3. **Rolle**: nur wenn Rollen zur Registrierung angeboten werden; der Benutzer darf mehrere wählen.
4. **Dokumente** oder **Zusammenfassung**: alle Eingaben im Überblick, dazu ein Upload je Dokument-Slot, wenn Dokumente verlangt sind. Browser behalten eine gewählte Datei nicht über mehrere Seiten, darum werden die Dokumente erst mit dem letzten Absenden geschickt.

Im Dokumentenschritt ist jeder Slot eine Ablagefläche. Sie zeigt seinen Namen (Pflichtdokumente mit * markiert), den Hinweis und die Regel in Worten (*Bilder, PDF · bis 10 MB*). Der Benutzer zieht eine Datei darauf oder klickt, um eine auszuwählen. Danach zeigt die Fläche Dateiname, Größe, ein Symbol für den Typ und eine Schaltfläche zum Entfernen.

Der Browser prüft die Datei sofort gegen die echten Regeln des Slots und sagt unter der Fläche, was nicht passt. Das gilt auch für die maximale Größe und für Platzhalter, die das Attribut `accept` nicht ausdrücken kann (`application/vnd.openxmlformats-officedocument.*`). Über der Schaltfläche zum Absenden führt ein Kasten die Pflichtdokumente auf, die noch fehlen. Das Absenden bleibt gesperrt, bis sie da sind und jede Datei passt. Der Server prüft beim Absenden wie bisher noch einmal alles. Ohne Skript funktionieren die normalen Dateifelder.

Jeder Schritt prüft seine Felder, bevor sich der nächste öffnet; *Zurück* behält die Eingaben. Zwischen den Schritten stehen die Eingaben verschlüsselt (ASP.NET Core Data Protection, zwei Stunden) in einem versteckten Feld, der Server braucht also keine Sitzung. Das letzte Absenden prüft alle Schritte noch einmal.

Der letzte Schritt kann ein Captcha verlangen (Google reCAPTCHA, Cloudflare Turnstile, hCaptcha, Friendly Captcha oder der selbst gehostete Proof of Work). Du wählst es auf der Seite *Anmeldung*. Der Server prüft es, bevor er validiert, scannt oder etwas anlegt, und der Browser behält das Formular (und die gewählten Dateien), solange das Widget ungelöst ist. Eine über einen Anmeldeanbieter abgeschlossene Registrierung überspringt es. Siehe [Captcha](captcha.md).

![Der letzte Schritt der Registrierung: die Zusammenfassung vor Create account](../assets/screenshots/registration-summary-light.webp){ .shot loading=lazy }

## Einstellungen, die Admins zur Laufzeit ändern

Du findest diese Einstellungen unter **Administration > Einstellungen > Accounts**. Auch die Seite **Administration > Identität > Anmeldung** enthält sie, zusammen mit den Anmeldeeinstellungen, dem Registrierungsformular und dem Aussehen der Anmeldeseite (siehe [Anmeldeseiten](sign-in-pages.md#auf-der-seite-anmeldung)):

| Einstellung | Standard | Bedeutung |
|---|---|---|
| `Account.AllowRegistration` | `false` | zeigt den Assistenten und den Link *Konto erstellen*; externe Anmeldungen dürfen Konten anlegen |
| `Account.RegistrationRequiresActivation` | `true` | neue Konten bleiben inaktiv, bis ein Administrator sie freischaltet; Administratoren werden benachrichtigt (wenn `Coworkee.Notifications` im Auth-Host läuft) |
| `Account.RegistrationRequiresEmailConfirmation` | `true` | der Benutzer bestätigt die Adresse mit dem Link aus der Mail vor der ersten Anmeldung |
| `Auth.SignInMethods` | nicht gesetzt | das Passwort und die [Anmeldeanbieter](sign-in-providers.md), die die Anmeldeseite anbietet; auf der Seite *Anmeldung*, Reiter *Methoden*, siehe [Anmeldemethoden zur Laufzeit](#anmeldemethoden-zur-laufzeit) |
| `Auth.SkipToSingleProvider` | `false` | die Anmeldeseite schickt Besucher direkt zum Anbieter, wenn er die einzige Anmeldemethode ist |
| `Auth.LoginMode` | `External:Mode` (`Both`) | die frühere Einstellung der Anmeldemethoden, verwendet, solange `Auth.SignInMethods` nicht gesetzt ist; sie ist nur definiert, wenn ein Anbieter in der Konfiguration steht |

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
| `RequireAddress` | Straße, PLZ, Ort und Land sind in Schritt 2 Pflicht (das ist der Standard der eingebauten Adressfelder; eine Änderung auf der Seite *Benutzerfelder* hat Vorrang) |
| `NameEntry` | `Separate` (Standard): Vor- und Nachname als zwei Felder; `Single`: ein Feld *Vollständiger Name*, beim ersten Leerzeichen geteilt; auch auf der Seite *Anmeldung*, Reiter *Registrierung* |
| `AllowedEmails` | Muster mit `*`; zu einem davon muss die Adresse passen, damit sich jemand registrieren kann; leer erlaubt alle |
| `Password` | die `PasswordOptions` von ASP.NET Core Identity; die Standards der [Passwortregel-Einstellungen](clients.md#passwortregeln-und-sperre), die für jedes Passwort gelten, auch für die von Admins gesetzten |
| `RequireDocuments` | zeigt die Dokument-Uploads |
| `Documents` | ein Slot je Dokument: `Name`, `Description`, `Required` (Standard `true`), `ContentTypes` (Platzhalter wie `image/*` oder `application/vnd.openxmlformats-officedocument.*`, leer erlaubt alle), `MaxSize` in Bytes (leer oder 0 ohne Grenze); `Names` und `Descriptions` je Sprache (`de-AT` vor `de`) für das, was der Benutzer liest. Fehlt eine Sprache, gelten `Name` und `Description`, und unter `Name` legen Stores das Dokument ab |

Admins bearbeiten dieselben Werte unter **Einstellungen > App-Einstellungen > Registrierung**. Jedes Dokument öffnet sich in einem Dialog mit drei Abschnitten:

- *Für den Benutzer sichtbar*: Name und Hinweis, in jeder Sprache.
- *Übersetzungen (optional)*: nur für mehrsprachige Apps. Es gibt eine Zeile je Sprache, beschriftet mit *Übersetzung für Deutsch* und so weiter; Benutzer dieser Sprache sehen sie statt des Texts darüber.
- *Hochladen*: ob das Dokument Pflicht ist, die erlaubten Dateitypen (per Suche über alle bekannten MIME-Typen oder als ganze Gruppe) und die größte Datei.

Auf der Admin-Seite **Anmeldung** (Reiter *Registrierung*) enthält die Karte *Dokumente bei der Registrierung* dieselben Werte. Der Schalter *Neue Benutzer nach Dokumenten fragen* schaltet den Schritt ein. Darunter stehen die angeforderten Dokumente als Liste von Regeln, eine Zeile je Dokument (*Reisepass · Pflicht · Bild, PDF-Dokument · bis 10 MB*).

*Dokument anfordern* fügt eines hinzu, ein Klick auf eine Zeile bearbeitet es. Beides öffnet einen Dialog mit Name, Hinweis, erlaubten Dateitypen (eine Liste von Chips, gesucht nach Name, Endung oder MIME-Typ oder als Gruppe hinzugefügt), größter Datei in KB, MB oder GB und den Namen in anderen Sprachen. Ist kein Dokument angefordert, überspringt die Registrierung den Schritt, auch bei eingeschaltetem Schalter. Du lädst hier selbst nichts hoch; du legst nur fest, was neue Benutzer hochladen müssen.

## Rollen in der Registrierung

Schritt 3 zeigt die Rollen mit **In der Registrierung angeboten** (auf der Rollenseite, `RoleRequest.SelectableForRegistration`, null behält den Wert, `SeedRole(..., SelectableForRegistration: true)`). Schickt jemand eine Rolle, die nicht angeboten wird, schlägt der Schritt fehl. Systemrollen werden nie angeboten.

Um das Kennzeichen einzuschalten, brauchst du `Identity.Users.Manage` und jede Berechtigung, die die Rolle gibt (sonst `identity.role_offer_more_permissions`). So kann ein Rollenverwalter Fremden nicht mehr geben, als er selbst hat. Dasselbe gilt für *Wird neuen Benutzern zugewiesen* ([Standardrollen](../features/identity.md#besitzer-standardgruppe-und-standardrolle)). Neben den hier gewählten Rollen bekommt jedes registrierte Konto die Standardrollen und tritt der Standardgruppe bei, auch eines aus einer externen Anmeldung.

Das Kennzeichen ist eine Spalte von `cw.Roles`. Apps mit eigenen Migrationen müssen nach dem Update eine anlegen: `dotnet ef migrations add RoleSelectableForRegistration`.

## Wohin die Dokumente gehen

Bevor das Konto angelegt wird, geht jedes Dokument durch den [Virenscan](../modules/storage.md#virenscan) des Auth-Hosts. Findet er etwas (*„Reisepass“ wurde abgelehnt: Der Virenscan hat Eicar-Test-Signature gefunden.*) oder liefert der Scanner kein Ergebnis, bleibt der Benutzer im Dokumentenschritt und sieht die Meldung.

Der Auth-Server gibt jede Datei an einen `IRegistrationDocumentStore` weiter (in `Coworkee.Application.Registration`). Er läuft als der neue Benutzer in derselben Unit of Work, die das Konto anlegt:

```csharp
public interface IRegistrationDocumentStore
{
    Task SaveAsync(RegistrationDocument document, CancellationToken cancellationToken);
}
```

- **`Coworkee.Files`** bringt einen Standard-Store mit, der die Dateien in *Registrations/{E-Mail}* ablegt. Der Ordner hat genau eine Freigabe, für den neuen Benutzer über die Rolle *Registration documents* (darf Dateien sehen). Globale Datei-Berechtigungen (`Files.View`, `Files.Manage`) gelten nicht für den Baum *Registrations*, weder in der Dateiverwaltung noch über OData; nur der Benutzer und Inhaber von `Files.Registrations.View` sehen ihn. Administratoren haben diese Berechtigung wie jede andere. Sollen auch andere Registrierungen prüfen, vergib sie an eine Rolle.
- **Ein eigener Store** ersetzt den Standard, wenn dein Modul ihn später registriert (`services.AddScoped<IRegistrationDocumentStore, MyStore>()`). Eine App mit eigenem Dokumentenmodul legt die Dokumente dort ab, zum Beispiel als Dokumente vom Typ *Registration*, im Besitz des Benutzers und nicht öffentlich.

Der Store muss im **Host des Auth-Servers** liegen, denn dort läuft die Registrierung; ein Store nur im API-Host zählt nicht. Der Auth-Host lädt `Coworkee.Files` nicht von selbst, weil das die Datei-API mitbringen würde. Stattdessen hängt er von `CoworkeeFileRegistrationDocumentsModule` ab, das den Store und die Datei-Tabellen enthält, aber keine Endpunkte. `CoworkeeFilesModule` hängt ebenfalls davon ab. Der Store wird mit `TryAdd` registriert, jeder Store der App hat also Vorrang.

```csharp
[DependsOn(typeof(MyAppInfrastructureModule), typeof(CoworkeeAuthServerModule), typeof(Coworkee.Files.CoworkeeFileRegistrationDocumentsModule))]
internal sealed class MyAppAuthModule : CoworkeeModule;
```

Das App-Template macht das in seinem Auth-Host, wenn es `Coworkee.Files` hat; mit Beispielen gehen die Dokumente stattdessen in sein Modul *Documents* (`MyAppRegistrationDocumentsModule`). Der Auth-Server teilt den Blob-Speicher der API (das Datei-Volume eines Deployments), die API liefert die hochgeladenen Dateien also aus. Hat das Auth-Modul einer App keinen Store, weist `coworkee update` auf diese Zeile hin.

Werden Dokumente angefordert, obwohl es gar keinen Store gibt, läuft der Auth-Server trotzdem (ein Admin kann sie im laufenden Betrieb einschalten). Die Registrierung überspringt dann den Dokumentenschritt, und der Auth-Server schreibt einen Fehler ins Log, der den fehlenden `IRegistrationDocumentStore` und `CoworkeeFileRegistrationDocumentsModule` nennt.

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
| `External:Mode` | `Internal` zeigt nur das Passwortformular, `External` nur die Schaltflächen der Anbieter (und blendet die Registrierung aus), `Both` beides; das ist der Standard der Einstellung `Auth.LoginMode`, die gilt, solange `Auth.SignInMethods` nicht gesetzt ist |
| `Login:AllowUserName` | das Passwortformular akzeptiert neben der E-Mail auch den Benutzernamen |
| `Login:AllowedEmails` | Muster; zu einem davon muss die Adresse passen, damit sich jemand anmelden kann, mit Passwort oder extern; leer erlaubt alle |

Konten mit unbestätigter E-Mail können sich nicht mit Passwort anmelden.

Inaktive Konten (sie warten auf Freischaltung oder wurden deaktiviert) bekommen weder eine Sitzung noch Tokens, egal mit welcher Anmeldemethode: Passwort, Passkey, Anmeldeanbieter, Refresh-Token, API-Schlüssel oder Anmelden als anderer Benutzer. Mit dem richtigen Passwort eines inaktiven Kontos sieht der Benutzer *Dieses Konto ist noch nicht freigeschaltet oder wurde deaktiviert.*, mit einem falschen das übliche *E-Mail oder Passwort ist nicht korrekt.* Das Sicherheitsprotokoll vermerkt den Grund `Inactive`.

Administratoren finden solche Konten unter **Administration > Benutzer** (Spalte *Aktiv*) oder über den Link der Benachrichtigung *Neue Registrierung* und schalten sie dort frei. Der Benutzer bekommt dann eine Mail, dass sein Konto bereit ist.

![Administration > Benutzer: das neue Konto wartet mit ausgeschaltetem Aktiv (Ember, dunkel)](../assets/screenshots/registration-users-dark.webp){ .shot loading=lazy }

### Anmeldemethoden zur Laufzeit

Die Anmeldeseite bietet das Passwort und die Anmeldeanbieter an, die die Einstellung `Auth.SignInMethods` (Geltungsbereich `Global`) nennt. Administratoren schalten sie ein und aus, und zwar unter **Administration > Identität > Anmeldung**, Reiter *Methoden*. Dort können sie auch Anbieter hinzufügen, ordnen und testen: siehe [Anmeldemethoden](sign-in-providers.md#anmeldemethoden). Die Einstellung ist immer definiert; auf der allgemeinen Einstellungsseite erscheint sie nicht mehr.

Solange `Auth.SignInMethods` nicht gesetzt ist, gelten die bisherigen Anmeldemethoden weiter: das gespeicherte `Auth.LoginMode`, sonst `External:Mode`. Eine aktualisierte App bietet also dasselbe an wie vorher, bis jemand die Methoden auf der Seite *Anmeldung* speichert:

| `Auth.SignInMethods` | `Auth.LoginMode` (gespeichert, sonst `External:Mode`) | Die Anmeldeseite bietet an |
|---|---|---|
| nicht gesetzt | `Internal` | das Passwort |
| nicht gesetzt | `External` | jeden Anbieter, kein Passwort |
| nicht gesetzt | `Both` | das Passwort und jeden Anbieter |
| leer | beliebig | das Passwort und jeden Anbieter, auch später hinzugefügte |
| `password,google` | beliebig | genau diese |

Ist ein gespeichertes `Auth.LoginMode` kein Name eines Modus, gilt `External:Mode`. `Auth.LoginMode` bleibt definiert, solange ein Anbieter in der Konfiguration steht, erscheint jetzt aber nur auf der Seite *Anmeldung*.

Der Host der Einstellungs-API muss nicht der Auth-Server sein. Er liest `External:Mode` und die Anzeigenamen der Anbieter aus seiner eigenen Konfiguration, aber nie deren Secrets (der Aspire-AppHost gibt beides weiter, siehe [Keycloak](../hosting/aspire.md#keycloak)).

Es bleibt immer ein Weg, sich anzumelden:

- Der Server speichert keine Auswahl ohne funktionierende Methode.
- Funktionieren alle Methoden einer gespeicherten Auswahl nicht mehr (ein Anbieter wurde entfernt), bleibt das Passwort an.
- Ohne geltenden Anbieter zeigt die Anmeldeseite immer das Passwortformular.

Gehört das Passwort nicht zu den Methoden, gibt es keine Registrierung mit Passwort und keine Passkeys. Die erste Anmeldung über einen Anbieter kann trotzdem ein Konto anlegen (siehe unten).

`Auth.SkipToSingleProvider` (Standard `false`) schickt Besucher direkt zum Anbieter, wenn ein einzelner Anbieter die einzige Anmeldemethode ist; `/Account/Login?direct=0` zeigt die Seite trotzdem, siehe [Direkt zum Anbieter](sign-in-providers.md#anmeldemethoden).

Lässt ein Admin nur einen Anbieter an und fällt dieser aus, kann sich niemand mehr anmelden, und der gespeicherte Wert hat Vorrang vor jeder Konfigurationsänderung. Für diesen Fall gibt es für Betreiber `Coworkee:Auth:External:ModeOverride`. Ist es gesetzt, hat es Vorrang vor `Auth.SignInMethods` und `Auth.LoginMode` (`Internal` das Passwort, `External` jeder Anbieter, `Both` beides; ohne Anbieter bleibt es beim Passwortformular).

Setz `Coworkee__Auth__External__ModeOverride=Both` (oder `Internal`) als Umgebungsvariable des Auth-Servers und starte ihn neu. Wenn du die Einstellung korrigiert hast, entfern den Override wieder. Setz ihn auch für die API (den Host der Einstellungen): Dann zeigt die Seite *Anmeldung* den festgelegten Modus und sperrt die Schalter, und niemand ändert einen Wert, der nichts bewirkt.

## Externe Anmeldung und bestehende Konten

Bei einer externen Anmeldung sucht der Auth-Server den Benutzer über den verknüpften Login, dann über die E-Mail. Findet er keinen, legt er einen an:

- **Verknüpfen über die E-Mail** braucht eine bestätigte Adresse. Entweder bürgt der Anbieter für sie (`email_verified: true` bei OpenID-Connect-Anbietern; GitHub und Spotify tun es nie, private Microsoft-Konten immer, Geschäfts- und Schulkonten und Entra ID mit `xms_edov`, siehe die [Typen](sign-in-providers.md#typen)), oder er ist mit `TrustEmail` konfiguriert (`Coworkee:Auth:External:Providers:{scheme}:TrustEmail` oder der Schalter *E-Mail-Adressen vertrauen* auf der Admin-Seite). Sonst verknüpfen Benutzer das Konto selbst unter [Verknüpfte Konten](sign-in-providers.md#verknupfte-konten). Das Keycloak des AppHosts gilt als vertrauenswürdig (`CoworkeeKeycloakOptions.TrustEmail`, Standard `true`), weil sein Realm zur App gehört.
- Ein lokales Konto, dessen eigene Adresse **nicht bestätigt** ist, wird nie verknüpft, denn jemand könnte eine fremde Adresse registriert haben. Der Inhaber muss sie zuerst bestätigen.
- **Neue Konten** brauchen `AutoProvision` und `Account.AllowRegistration`, und die Adresse muss zu `Registration:AllowedEmails` passen. Für sie gilt `Account.RegistrationRequiresActivation`: Ein inaktives Konto wartet auf einen Administrator, der benachrichtigt wird.

### Externe Registrierung vervollständigen

Liefert der Anbieter nicht alles, was die Registrierung verlangt, geht ein neuer Benutzer durch einen kurzen Schritt auf dem Auth-Server, bevor ein Konto oder eine Sitzung entsteht. Es ist der Assistent ohne den Kontoschritt. Die E-Mail kommt vom Anbieter, und die Namen sind mit dem vorbelegt, was er geschickt hat. Der Schritt fragt ab:

- **Persönliche Daten**, wenn ein Feld leer ist, das die Registrierung verlangt: wenn der Anbieter keinen Vor- oder Nachnamen geschickt hat, `RequireAddress` an ist oder ein Pflicht-[Benutzerfeld](user-fields.md) der App leer ist (auch die Felder des Kontoschritts gehören dazu),
- **Rolle**, wenn Rollen zur Registrierung angeboten werden,
- **Dokumente**, wenn `RequireDocuments` an ist.

Trifft nichts davon zu, wird das Konto wie bisher sofort angelegt. Der Schritt liest den Login einmal aus dem externen Cookie und hält ihn danach im verschlüsselten Zustand des Assistenten. Das letzte Absenden legt das Konto mit verknüpftem Login und bestätigter E-Mail an. Ist keine Freischaltung nötig, wird der Benutzer angemeldet und zurück zur App geschickt; sonst sagt die Seite, dass ein Administrator das Konto freischaltet.

## Keine anonymen Seiten

Mit `CoworkeeClientOptions.AllowAnonymous = false` werden nicht angemeldete Besucher von jeder Seite des Layouts direkt zur Anmeldung geschickt, mit der Seite als Rücksprungadresse. Der Setup-Assistent und Bibliotheksseiten mit `[AllowAnonymous]` bleiben erreichbar, etwa eine [CMS-Seite](../modules/cms.md#zugriffsregeln), die für alle offen ist (eigene `[AllowAnonymous]`-Seiten der App schicken Besucher weiterhin zur Anmeldung). Für BFF und API gelten in jedem Fall ihre eigenen Regeln.

```csharp
builder.Services.AddCoworkeeClient(baseAddress, options => options.AllowAnonymous = false);
```

## Sprachen

Die Kontoseiten, auch die Sicherheitsseiten unter *Account/Manage* (Passwort ändern, Bestätigung in zwei Schritten), folgen der Browsersprache (`Accept-Language`). Der englische Text ist der Schlüssel; `Texts/de.json` in `Coworkee.AuthServer` enthält die deutschen Texte. Die Dokument-Slots beziehen ihre Texte je Sprache aus `Names` und `Descriptions`.

Die Benachrichtigung *Neue Registrierung* an die Administratoren ist lokalisierbar: Sie wird mit den englischen Texten als Schlüssel und Name und E-Mail als Argumenten gespeichert, und jeder Administrator liest sie in der Sprache der App (`New registration` und `{0} ({1}) waits for activation.` in den Texten der App).

## Aktualisieren

- `cw.Notifications` bekommt die Spalte `Arguments` (`text[]`): `dotnet ef migrations add NotificationArguments`.
- Registrierungsordner von `Coworkee.Files` sind mit `Files.View` allein nicht mehr sichtbar; Rollen, die sie sehen sollen, brauchen `Files.Registrations.View`.
