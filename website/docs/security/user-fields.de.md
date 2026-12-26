# Benutzerfelder

Benutzerfelder sind die Daten eines Benutzerprofils neben E-Mail und Passwort. Dazu gehören die eingebauten Felder für Name, Telefon und Adresse und jedes Feld der App (Firma, Position, ein Land, ein Schalter für den Newsletter, eine Einwilligung in die Nutzungsbedingungen). Für jedes Feld gibt es eine Definition. Sie legt fest, was die Registrierung abfragt, was Benutzer und Administratoren sehen und welche Regeln ein Wert erfüllen muss. Felder kommen aus dem Code der App und von der Admin-Seite *Administration > Identität > Benutzerfelder*. Der Server prüft jeden Wert, egal wer ihn schickt.

## Typen

| Typ | Eingabe | Gespeichert als |
|---|---|---|
| `Text` | eine Zeile (höchstens 200 Zeichen, wenn nicht anders gesetzt) | `"Acme GmbH"` |
| `MultilineText` | mehrere Zeilen (2000) | `"Erste Zeile\nZweite Zeile"` |
| `Number` | Zahl, optional `Min`/`Max` | `42.5` |
| `Date` | Datumsauswahl | `"2026-12-13"` |
| `Boolean` | Schalter | `true` |
| `Choice` | einer der `Choices` (Wert und Beschriftung) | `"sales"` (der Wert) |
| `Country` | durchsuchbare Liste mit Flaggen | `"DE"` (ISO 3166-1 alpha-2) |
| `Phone` | Telefonfeld (50): Ziffern, Leerzeichen und `+ ( ) - / .` | `"+49 30 1234567"` |
| `Email` | E-Mail-Feld (256) | `"billing@example.com"` |
| `Url` | Adresse mit `http://` oder `https://` (500) | `"https://example.com"` |
| `Consent` | Kontrollkästchen mit Link zum Text | `{"accepted": true, "at": "2026-12-13T10:15:30Z", "version": 2}` |

Die Werte der App-Felder liegen in einer JSON-Spalte, `Users.Properties` (`null`, solange ein Benutzer keine Werte hat). Die eingebauten Felder behalten ihre Spalten.

## Eingebaute Felder

`firstName`, `lastName`, `phoneNumber`, `street`, `zipCode`, `city` und `country` sind ebenfalls Definitionen, mit denselben Beschriftungen, Längen (100, 100, 50, 200, 20, 100, 100) und Meldungen wie bisher. Vor- und Nachname fragt die Registrierung ab, im Profil dürfen sie leer bleiben. Die Adressfelder fragt sie nur ab, wenn `Registration:RequireAddress` an ist.

Administratoren können Beschriftung, Beschreibung, Reihenfolge, Registrierung, Schritt, Zugriff im Profil, Spalte und Claim dieser Felder ändern. Löschen können sie sie nicht, und auch den Typ können sie nicht ändern. Nur Code kann `country` zwischen `Text` und `Country` umstellen (dieselbe Spalte), für Apps, die ISO-Codes speichern.

## Felder im Code

Deklarier die Felder an einer Stelle, die beide Hosts laden, die API und der Auth-Server. Im Template ist das das Infrastrukturmodul. `AddUserFields` darf mehrfach aufgerufen werden.

```csharp
services.AddUserFields(fields => fields
    .BuiltIn("firstName").OnRegistration(UserFieldStep.Account)
    .BuiltIn("lastName").OnRegistration(UserFieldStep.Account)
    .Text("company", "Company").MaxLength(100).OnRegistration()
    .Text("jobTitle", "Job title").MaxLength(100).OnRegistration()
    .BuiltIn("country").Type(UserFieldType.Country).OnRegistration().Order(125)
    .BuiltIn("phoneNumber").OnRegistration().Order(126)
    .Choice<Department>("department").Profile(UserFieldProfile.ReadOnly).AdminColumn()
    .Consent("termsAgreed", "I agree to the [terms of use].", link: "/terms", version: 1).Required().OnRegistration()
    .Consent("marketingOpt", "I agree to receive marketing communication.").OnRegistration()
    .Text("costCenter").Profile(UserFieldProfile.Hidden).Claim("cost_center"));
```

```json
"Coworkee": { "Registration": { "NameEntry": "Single" } }
```

Diese Methoden definieren ein Feld:

- Jede Typ-Methode fügt ein Feld hinzu: `Text`, `MultilineText`, `Number`, `Date`, `Boolean`, `Choice(key, label, values)`, `Choice<TEnum>` mit den Namen und `[Display(Name)]`, `Country`, `Phone`, `Email`, `Url`, `Consent(key, label, link, version)`.
- `BuiltIn(key)` wählt ein eingebautes Feld.
- Die folgenden Modifikatoren ändern das zuletzt hinzugefügte oder gewählte Feld: `Label`, `Description`, `Order`, `Required`, `MaxLength`, `Range(min, max)`, `OnRegistration(step)`, `Profile(access)`, `AdminColumn`, `Claim`, `AskExistingUsers(bool)`, `Type`.

Setzt du keine Beschriftung, wird sie aus dem Schlüssel gebildet (aus `jobTitle` wird *Job title*). App-Felder bekommen die Reihenfolge 100, 110, 120 und so weiter, so wie sie deklariert sind. Beschriftungen und Beschreibungen sind Textschlüssel, ihre Übersetzungen gehören also in die Sprachdateien der App. Der Auth-Server nutzt sie, wenn die App ihre Texte dort registriert, wo beide Hosts sie laden (`CoworkeeTextsModule`, siehe [Lokalisierung](../modules/localization.md)).

Verletzt eine Deklaration eine Regel, startet die App nicht, und die Meldung nennt den Schlüssel. Das sind die Regeln:

- Schlüssel sind camelCase (`^[a-z][A-Za-z0-9]{1,49}$`), eindeutig auch gegenüber den eingebauten und nie eine Spalte der Benutzer (`email`, `userName`, `roles`, `properties`, ...).
- Ein Claim ist keiner der eigenen des Tokens.
- `Min` ist höchstens so groß wie `Max`.
- Ein Auswahlfeld hat Auswahlwerte.
- Die Version einer Einwilligung ist mindestens 1.

Deklariert eine App ihre Felder nur auf einem Host, fehlen sie auf dem anderen: Entweder führt die Admin-Seite sie nicht auf, oder die Registrierung fragt sie nicht ab.

## Registrierung und Pflichtfelder

- `OnRegistration(step)` nimmt das Feld in die Registrierung auf, als Pflicht, wenn das Feld `Required()` ist, sonst optional. Andere Felder fragt sie nicht ab.
- `Required()` heißt, dass Benutzer das Feld nicht selbst leer lassen können. Im eigenen Profil können sie es nicht leeren. Eine Pflicht-Einwilligung lässt sich nicht widerrufen und wird bei der Anmeldung erneut abgefragt (siehe [Einwilligungen](#einwilligungen)). Für Administratoren und Importe gelten nur die Regeln von Typ und Format, da sie Benutzer ohne deren Angaben anlegen.

## Schritte und Platzierung

Ein Feld wird im Schritt *Konto* (mit E-Mail und Passwort) oder im Schritt *Persönliche Daten* (Standard) abgefragt. Im Kontoschritt stehen Felder mit einer Reihenfolge unter 0 über E-Mail und Passwort, die übrigen darunter. Verschiebst du Vor- und Nachname mit einer solchen Reihenfolge dorthin, steht der Name also zuerst. Der Schritt *Persönliche Daten* entfällt, wenn er nichts zeigt.

Eine Registrierung über einen Anmeldeanbieter hat keinen Kontoschritt. Ihre Felder wandern in den Schritt *Persönliche Daten* der [Vervollständigung](registration.md#externe-registrierung-vervollstandigen), die sich auch öffnet, wenn ein Pflichtfeld leer ist.

![Der Schritt Persönliche Daten mit den Feldern der App, einem Land und den Einwilligungen (Layout Card)](../assets/screenshots/register-user-fields.webp){ .shot loading=lazy }

`Registration:NameEntry` (`Separate` als Standard, `Single`) fragt den Namen in zwei Feldern ab oder in einem Feld *Vollständiger Name* (`autocomplete="name"`) an der Stelle des Vornamens. Der vollständige Name wird beim ersten Leerzeichen geteilt: Aus *Ada* wird der Vorname Ada ohne Nachname, aus *Ada van Dyk* werden Ada und van Dyk. Administratoren stellen es auf der Seite *Anmeldung*, Tab *Registrierung*, um.

![Der Schritt Konto mit Vollständiger Name (Layout Split)](../assets/screenshots/register-full-name.webp){ .shot loading=lazy }

## Profil und Verwaltung

`Profile(...)` legt fest, was Benutzer im eigenen Profil (Tab *Profil*) mit dem Feld tun können: `Editable` (Standard), `ReadOnly` oder `Hidden`. Verborgene Felder fehlen im eigenen Profil des Benutzers, sowohl auf der Seite als auch in `GET /api/v1/identity/me`.

Administratoren sehen und bearbeiten jedes Feld immer, auf der Benutzerseite und im Dialog *Neuer Benutzer*, unter *Weitere Angaben*. Eine Ausnahme sind Einwilligungen: Die sehen sie nur (*Akzeptiert am ... (Version 2)* oder *Nicht akzeptiert*). `AdminColumn()` fügt der Benutzertabelle eine Spalte hinzu; eingebaute Felder erscheinen in ihren eigenen Spalten.

![Weitere Angaben im eigenen Profil; die Kundennummer ist schreibgeschützt](../assets/screenshots/profile-user-fields.webp){ .shot loading=lazy }
![Weitere Angaben auf der Admin-Seite eines Benutzers, mit dem Stand jeder Einwilligung, dunkel](../assets/screenshots/user-detail-fields.webp){ .shot loading=lazy }

## Einwilligungen

Eine Einwilligung ist ein Kontrollkästchen mit Link: Der Teil der Beschriftung in eckigen Klammern wird zum Link auf `Link` (eine Adresse der App wie `/terms` oder eine absolute `https`-Adresse); ohne Klammern folgt ein Link *Text anzeigen*. Nur der Benutzer selbst kann eine Einwilligung geben oder widerrufen: bei der Registrierung, im Profil oder auf der Bestätigungsseite (siehe unten). Der Server speichert, ob, wann und in welcher Version der Benutzer zugestimmt hat, und ignoriert mitgeschickte Datumsangaben und Versionen. Anfragen von Administratoren, die eine Einwilligung enthalten, werden abgelehnt.

Eine Pflicht-Einwilligung ist offen, solange der Benutzer ihre aktuelle Version nicht akzeptiert hat. Erhöh die Version, wenn sich der Text ändert. Bei der nächsten interaktiven Anmeldung zeigt der Auth-Server dann die Seite `/Account/AcceptConsents` (*Bitte akzeptieren Sie die geänderten Bedingungen*), bevor die App Tokens bekommt, und der Benutzer akzeptiert oder meldet sich ab. Refresh-Tokens und *Anmelden als* werden nicht angehalten. Jede Änderung einer Einwilligung steht im Änderungsverlauf des Benutzers, der als Nachweis dient.

![Die Anmeldung hält an, bis der Benutzer den geänderten Bedingungen zustimmt (dunkel)](../assets/screenshots/accept-consents.webp){ .shot loading=lazy }

Mit `AskExistingUsers(false)` wird eine Pflicht-Einwilligung nur bei der Registrierung verlangt (und beim Vervollständigen einer externen Registrierung). Benutzer, die sich vorher registriert haben, auch importierte, kommen nicht auf die Bestätigungsseite, selbst wenn die Version erhöht wurde. Der Standard `true` fragt alle. Auf der Admin-Seite ist das der Schalter *Bestehende Benutzer fragen* unter *Immer Pflicht*; Administratoren können ihn auch für eine Einwilligung aus dem Code ändern.

![Der Schalter Bestehende Benutzer fragen im Dialog einer Einwilligung](../assets/screenshots/user-field-ask-existing-users.webp){ .shot loading=lazy }

```csharp
fields.Consent("termsAgreed", "I agree to the [terms of use].", link: "/terms").Required().OnRegistration().AskExistingUsers(false);
```

## Die Admin-Seite

*Administration > Identität > Benutzerfelder* (Seitenschlüssel `user-fields`) ist für die Administratoren des System-Mandanten mit *Einstellungen verwalten*, denn Benutzerfelder gelten für die ganze Installation. Die Seite führt jedes Feld in seiner Reihenfolge auf, mit Chips für Herkunft (eingebaut, Code, hier), Registrierung, Zugriff im Profil, Spalte, Claim und *Hier geändert*. Die Reihenfolge änderst du durch Ziehen oder mit *Nach oben* und *Nach unten*.

*Benutzerfeld hinzufügen* öffnet den Dialog mit den Typ-Kacheln. In seinen Abschnitten legst du die Grundlagen fest (Beschriftung, Schlüssel, Beschreibung), die Werte des Typs (Länge, Bereich, Auswahlwerte, Link und Version), Registrierung, Schritt, *Bestehende Benutzer fragen* einer Pflicht-Einwilligung, Profil, Spalte und Claim. Schlüssel und Typ stehen nach dem Speichern fest.

![Die Seite Benutzerfelder: eingebaute Felder, Felder aus dem Code, eines hier hinzugefügt, eines hier geändert](../assets/screenshots/user-fields-admin.webp){ .shot loading=lazy }
![Dieselbe Seite im Dunkelmodus](../assets/screenshots/user-fields-admin-dark.webp){ .shot loading=lazy }
![Ein auf der Seite hinzugefügtes Auswahlfeld mit seinen Werten](../assets/screenshots/user-field-dialog.webp){ .shot loading=lazy }

Bei Feldern aus dem Code und eingebauten Feldern sperrt der Dialog Schlüssel, Typ und das, was der Typ erlaubt; ein Punkt markiert, was vom Code abweicht. Nur diese Abweichungen werden gespeichert: Ein Wert, der dem im Code gleicht, speichert nichts, und *Auf die Werte des Codes zurücksetzen* entfernt die Zeile.

Auf der Seite hinzugefügte Felder lassen sich löschen. Sie werden dann archiviert: Sie verschwinden überall, behalten aber ihre Werte, und *Gelöschte Felder anzeigen* führt sie zum *Wiederherstellen* auf. *Gespeicherte Werte löschen* entfernt die Werte des Felds bei allen Benutzern (nach Eingabe des Schlüssels) und dann das Feld, sodass der Schlüssel wieder frei ist. Die Werte werden in Paketen über den Change Tracker entfernt, mit Änderungsverlauf und Echtzeit-Nachrichten, was bei sehr vielen Benutzern lange dauert.

![Ein Feld aus dem Code: gesperrte Teile und Punkte für das, was vom Code abweicht](../assets/screenshots/user-field-dialog-code.webp){ .shot loading=lazy }

Änderungen erreichen jede offene Seite sofort (Echtzeit) und den Auth-Server innerhalb von 15 Sekunden, mit Redis sofort.

## Werte in APIs, Export und Import

- `UserDto`, `UserDetailDto`, `ProfileDto`, `CreateUserRequest`, `UpdateUserRequest`, `UpdateProfileRequest` und `UserImportRow` enthalten `Properties` (`JsonObject`, nach Feldschlüssel). Nur die Schlüssel, die du schickst, werden geändert; `null` leert einen Wert. Jede Anfrage wird gegen die Definitionen geprüft, mit den Regeln ihres Bearbeiters (Registrierung, selbst, Administrator, Import).
- `GET /api/v1/identity/user-fields` liefert jedem angemeldeten Benutzer die aktiven Definitionen. Die Admin-Endpunkte darunter (`/admin`, `POST`, `PUT /{key}`, `PUT /order`, `DELETE /{key}/override`, `POST /{key}/archive`, `POST /{key}/restore`, `DELETE /{key}/values`) brauchen *Einstellungen verwalten* im System-Mandanten. Der TypeScript-Client kennt sie.
- Exporte und Importe von Benutzern haben eine Spalte je aktivem Feld, benannt nach seinem Schlüssel (der Export der Benutzertabelle verwendet die Beschriftung). Archivierte Felder werden nicht exportiert.
    - Zahlen, Datumswerte und Ja/Nein sind typisierte Zellen. Ein Land ist sein ISO-Code (der Import akzeptiert auch den Namen auf Englisch oder in der Sprache des Imports). Eine Einwilligung ist `Accepted on 2026-12-13 10:15:30 UTC, version 2` oder `Not accepted on ..., version 1`.
    - Eine leere Zelle leert einen Wert, lässt eine Einwilligung aber stehen. Eine Einwilligung wird nur aus der Form oben wiederhergestellt, mit einem Datum, das nicht in der Zukunft liegt, und einer bekannten Version, und der Eintrag im Änderungsverlauf nennt den importierenden Administrator.
    - Deine eigenen Datensätze bekommen solche Spalten mit `IODataDynamicColumns`.
- OData liefert `Properties` als Text; nach einem einzelnen Feld filtern oder sortieren kannst du nicht.

## Claims

`Claim("cost_center")` schreibt den Wert in Access- und ID-Token: Text unverändert, Zahlen im invarianten Format, Ja/Nein als `true`/`false`, eine Einwilligung als `true`, wenn sie in ihrer aktuellen Version akzeptiert ist. Ein leerer Wert fügt keinen Claim hinzu. Namen müssen zu `^[a-z][a-z0-9_]{1,49}$` passen und dürfen keiner der eigenen des Tokens sein (`sub`, `email`, `name`, `role`, `tenant`, `sid`, `scope`, `aud`, `iss`, `exp`, `iat`, `nbf`, `azp`, `amr`, `auth_time`, `nonce`, ...). Zwei Felder können sich nie einen Claim teilen.

!!! warning "Claims bearbeitbarer Felder"
    Ein Feld, das Benutzer im eigenen Profil bearbeiten können (`Editable`, der Standard), schreibt einen Wert ihrer Wahl in ihre Tokens. Stütz eine Autorisierung nie auf einen solchen Claim. Gib dem Feld `Profile(UserFieldProfile.ReadOnly)` oder `Hidden`, wenn eine API oder eine Policy es liest.

## Grenzen

- Die Werte eines Benutzers dürfen höchstens 16.384 Zeichen JSON umfassen (*Die Benutzerfelder enthalten zu viele Daten.*).
- Geprüft werden nur Werte, die sich ändern. Ein gespeicherter Wert, der nicht mehr passt (eine kürzere Länge, ein entfernter Auswahlwert), verhindert kein Speichern; er bleibt, bis er bearbeitet wird.
- Für Benutzerfelder gibt es keine Template-Option. Die eigene Registrierung von Keycloak fragt keines davon ab; die Vervollständigung und die Bestätigung der Einwilligungen gelten trotzdem.
