# Passkeys

Benutzer können sich am Auth-Server mit einem Passkey (WebAuthn) statt mit dem Passwort anmelden. Sie verwenden dafür Fingerabdruck, Gesicht oder Bildschirmsperre eines Geräts, ein Smartphone in der Nähe oder einen Sicherheitsschlüssel. Ein Passkey gehört zu genau einem Origin, eine nachgemachte Seite kann ihn also nicht verwenden. Die WebAuthn-Zeremonien übernimmt ASP.NET Core Identity; von Coworkee kommen die Seiten, die Speicherung und die Verwaltung.

## Für Benutzer

- **Hinzufügen**: *Kontosicherheit › Passkeys* (`/Account/Manage/Passkeys`, in der App *Mein Profil › Sicherheit › Passkeys*) fügt einem bestehenden Konto einen Passkey hinzu. Zuerst geben Benutzer einen Namen ein; vorbelegt ist er mit Browser und Plattform (zum Beispiel `Chrome · Windows`). Ein Benutzer hat höchstens 20 Passkeys.
- **Liste**: zeigt den Namen, den Tag des Hinzufügens und ob der Passkey gesichert ist (von der Plattform synchronisiert, z. B. iCloud-Schlüsselbund oder Google Passwortmanager) oder nur auf einem Gerät liegt. Passkeys lassen sich umbenennen und entfernen.
- **Der letzte bleibt**: Wer weder Passwort noch externe Anmeldung hat, kann den letzten Passkey nicht entfernen, denn er ist dann der einzige Zugang.
- **Anmelden**: Die Anmeldeseite hat unter dem Passwortformular *Mit Passkey anmelden*, und das Adressfeld bietet die Passkeys des Browsers im Autofill an (Conditional UI, `autocomplete="username webauthn"`). In Browsern ohne WebAuthn erscheint beides nicht.

Eine Anmeldung per Passkey gilt als starke Anmeldung, deshalb folgt darauf keine Bestätigung in zwei Schritten, wie in ASP.NET Core Identity. Dafür muss das Gerät den Benutzer prüfen (Fingerabdruck, Gesicht, PIN): Die Anmeldung lehnt eine Assertion ohne Benutzerverifizierung ab, egal was konfiguriert ist.

Alles andere wird wie beim Passwort geprüft. Inaktive Konten, `Coworkee:Auth:Login:AllowedEmails`, die bestätigte Adresse und die Sperre führen zu denselben Antworten, und die Anmeldung vermerkt den letzten Login.

Eine Registrierung ohne Passwort ist nicht möglich; ein Passkey wird immer einem bestehenden Konto hinzugefügt.

Ist jemand anderes im Konto des Benutzers angemeldet ([Anmelden als](../features/identity.md#als-anderer-benutzer-anmelden)), antwortet die Passkey-Seite wie jede Kontoseite mit `403`. Wer in einem fremden Konto angemeldet ist, kann ihm also nie einen Zugang hinzufügen.

## Für Administratoren

Unter **Administration › Benutzer** zeigt der Anmeldebereich auf der Seite eines Benutzers *Passkeys: n* und *Alle entfernen*, zum Beispiel für den Fall, dass ein Gerät verloren ging. Das Entfernen braucht `Identity.Users.Manage`. Es erneuert den Security-Stamp und meldet den Benutzer damit überall ab. Anders als die eigene Seite des Benutzers entfernt es auch den letzten Passkey eines Kontos ohne Passwort; schick einem solchen Benutzer dann einen Passwort-Reset oder eine Einladung. Dasselbe geht über die API:

```http
POST /api/v1/identity/users/{id}/passkeys/reset
```

`UserDetailDto.PasskeyCount` und `ProfileDto.PasskeyCount` enthalten die Anzahl. Der Export der persönlichen Daten führt jeden Passkey mit Name, Datum und Sicherungsstatus auf, aber nie den öffentlichen Schlüssel. Wird ein Benutzer gelöscht, werden seine Passkeys mitgelöscht (Cascade).

## Abschalten

Die globale Einstellung `Account.Passkeys.Enabled` (Gruppe *Anmeldesicherheit*, Standard an) steuert Passkeys insgesamt. Ist sie aus, verschwinden Schaltfläche, Autofill, Kontoseite und der Eintrag in der App, und die Handler antworten mit `404`. Gespeicherte Passkeys bleiben erhalten und funktionieren wieder, sobald die Einstellung wieder an ist.

Passkeys hängen am Passwort als [Anmeldemethode](sign-in-providers.md#anmeldemethoden). Gehört das Passwort nicht dazu (nur Anmeldeanbieter wie Keycloak oder Google melden an), sind auch Passkeys aus; die Anbieter haben eigene.

## Konfiguration

`Coworkee:Auth:Passkeys` bindet die `IdentityPasskeyOptions` von ASP.NET Core Identity:

```json
"Coworkee": {
  "Auth": {
    "Passkeys": {
      "ServerDomain": "auth.example.com",
      "AuthenticatorTimeout": "00:05:00"
    }
  }
}
```

| Option | Bedeutung |
|---|---|
| `ServerDomain` | die Relying-Party-ID, also der Host, zu dem die Passkeys gehören. Ohne Angabe gilt der Host der Anfrage: `localhost` in der Entwicklung, `auth.example.com` in Produktion. Setz den Wert, wenn der Auth-Server hinter einem Proxy ohne Forwarded Headers läuft und Anfragen deshalb einen internen Host enthalten. Passkeys einer Domain funktionieren auf keiner anderen; behalte den Wert also bei, wenn der Server umzieht. |
| `AuthenticatorTimeout` | wie lange der Browser auf den Authenticator wartet (Standard 5 Minuten) |
| `UserVerificationRequirement` | `required` (Standard). `preferred` oder `discouraged` ändern nur, was vom Browser verlangt wird; die Anmeldung lehnt Passkeys, die den Benutzer nicht geprüft haben, trotzdem ab |
| `ResidentKeyRequirement` | `preferred` (Standard), `required` oder `discouraged` |
| `AttestationConveyancePreference`, `AuthenticatorAttachment` | werden an den Browser weitergegeben; eine Herstellerliste wird nicht geprüft |

Der Browser prüft den Origin der Seite gegen die Relying Party, der Server vergleicht ihn mit dem `Origin`-Header der Anfrage. Der Auth-Server hat immer einen eigenen Origin (Entwicklung `https://localhost:7302`).

## Skript und Content-Security-Policy

`passkey.js` (eingebettet, `/auth-assets/passkey.js`) übernimmt den Teil im Browser: Es holt die Optionen von der Seite, ruft `navigator.credentials.create` oder `get` auf und schickt das Ergebnis als Formularfeld. Kennt der Browser `PublicKeyCredential.parseCreationOptionsFromJSON` und `toJSON`, nutzt es sie; sonst kodiert es base64url selbst. Die Policy des Auth-Servers bleibt `script-src 'self'`.

## Upgrade

Passkeys liegen in der neuen Tabelle `cw.UserPasskeys` (Schlüssel `CredentialId`, `Data` als JSON, Cascade von `cw.Users`); bestehende Apps brauchen dafür eine Migration. Siehe [Änderungsprotokoll](../reference/changelog.md).
