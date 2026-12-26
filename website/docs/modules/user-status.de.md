# Benutzerstatus

Alle in einem Mandanten sehen, wer da ist. Ein Punkt auf jedem Avatar (in der Chatliste, bei den Mitgliedern eines Chats, in Benutzerlisten, auf der Personenseite) zeigt *Online*, *Beschäftigt*, *Abwesend* oder *Offline*. Sein Tooltip ergänzt den Text und die Endzeit, die die Person angegeben hat. Der Status gehört zum [Realtime-Modul](realtime.md#anwesenheit): Jede Änderung erreicht die anderen Personen des Mandanten sofort und niemanden aus einem anderen Mandanten.

![Das Benutzermenü mit den Status, oben der eigene](../assets/screenshots/user-status-menu-light.webp){ .shot }

![Statuspunkte in der Chatliste und bei den Mitgliedern eines Chats](../assets/screenshots/user-status-chat-dark.webp){ .shot }

## Die Status

| Status | Kommt von | Punkt |
|---|---|---|
| *Offline* | kein offenes Fenster (keine Hub-Verbindung), oder die Person hat *Als offline anzeigen* gewählt | ein leerer Kreis |
| *Online* | mindestens ein offenes Fenster | grün |
| *Abwesend* | `AwayAfter` (5 Minuten) lang keine Eingabe in einem Fenster des Browsers, oder gewählt | gelb |
| *Beschäftigt* | gewählt; möchte nicht gestört werden | rot |

Offline hat immer Vorrang: Wer *Beschäftigt* gewählt und sein letztes Fenster geschlossen hat, ist offline. Ein gewählter Status hat Vorrang vor dem automatischen Abwesend: Wer *Beschäftigt* ist und nicht mehr tippt, bleibt beschäftigt.

Die Leerlaufzeit zählt über alle Fenster eines Browsers (sie teilen sie über `localStorage`). Setzt ein untätiges Fenster auf einem anderen Gerät jemanden auf abwesend, während er in einem aktiven arbeitet, nimmt das aktive Fenster das zurück.

## Einen Status wählen

Das Benutzermenü (`CoworkeeUserMenu`) zeigt oben deinen eigenen Status und darunter die Status zur Auswahl, *Als offline anzeigen* und *Statusmeldung festlegen*. Im Dialog gibst du einen Status an, einen Text mit bis zu 100 Zeichen (*In der Planung bis 15 Uhr*) und wann er endet: nie, nach 30 Minuten, nach 1, 2 oder 4 Stunden, am Ende des Tages oder zu einer Uhrzeit (eine heute schon vergangene Uhrzeit heißt morgen). Wählst du *Online*, werden Status, Text und Ende gelöscht.

Der Status wird pro Benutzer und Mandant gespeichert (`cw.UserStatuses`), ist also in jedem Fenster und auf jedem Gerät derselbe. Nach dem Abmelden bleibt er erhalten.

Ist die Endzeit erreicht, endet der Status für alle zugleich (jeder Browser zählt bis dahin herunter), und das eigene Fenster der Person entfernt ihn auf dem Server.

Mit *Als offline anzeigen* (`Coworkee:UserStatus:AllowAppearOffline`, standardmäßig an) sehen andere die Person als offline, und die Online-Liste lässt sie aus. Sie bekommt weiterhin Nachrichten, Anrufe und Benachrichtigungen. Ihr eigenes Menü zeigt, dass sie als offline erscheint.

## Nicht stören

Das gilt für jeden Status, der mit `doNotDisturb` registriert ist (eingebaut: *Beschäftigt*):

- **Anrufe klingeln nicht.** Ein Anruf in einem Direkt-Chat mit jemandem, der beschäftigt ist, endet sofort als verpasst. Der Anrufer sieht *{Name} ist beschäftigt* mit *Nachricht schreiben* und *Erneut anrufen*. Die beschäftigte Person findet *Verpasster Anruf* im Chat und bekommt eine stille Benachrichtigung. In einem Gruppenanruf klingelt es bei den Beschäftigten nicht, nur bei den anderen.
- **Benachrichtigungen kommen still an.** Sie werden wie immer gespeichert und in der Glocke aufgelistet, aber es gibt keine Snackbar, keine Push-Benachrichtigung auf dem Smartphone und kein Nachrichten-Pop-up im Chat. Das Benutzermenü weist unter dem Status darauf hin: *Anrufe klingeln nicht, Benachrichtigungen kommen lautlos*.

![Ein Anruf bei jemandem, der beschäftigt ist: Es klingelt nicht, der Anrufer kann stattdessen schreiben](../assets/screenshots/chat-call-busy-light.webp){ .shot }

## Eigene Status

Status werden im Code registriert. Eingebaut sind *Beschäftigt* (rot, nicht stören) und *Abwesend* (gelb); Online und Offline kommen von den Verbindungen und sind immer da. Du kannst eigene hinzufügen, einen eingebauten ändern, indem du ihn mit seinem Schlüssel erneut hinzufügst, oder einen entfernen:

```csharp
using Coworkee.Contracts.Realtime;
using Coworkee.Realtime.Status;

services.AddCoworkeeUserStatuses(s => s
    .Add("meeting", "In a meeting", "info", doNotDisturb: true)
    .Add("vacation", "On vacation", "#8e24aa")
    .Remove(UserStatusKeys.Away));   // niemand wird mehr automatisch abwesend
```

Die Bezeichnung ist Englisch und läuft im Browser durch `L[...]`, ihre Übersetzungen gehören also in die Sprachdateien der App. Die Farbe ist eine Theme-Farbe (`success`, `warning`, `error`, `info`, `primary`, ...) oder eine beliebige CSS-Farbe. Das Icon ist optionales SVG-Markup (`icon:`), das im Menü neben der Bezeichnung steht. Schlüssel haben höchstens 50 Zeichen; `online` und `offline` werden abgelehnt. Mehrere Module dürfen `AddCoworkeeUserStatuses` aufrufen. Ein gespeicherter Status, der nicht mehr registriert ist, wird als online angezeigt.

| Konfiguration | |
|---|---|
| `Coworkee:UserStatus:AwayAfter` | Leerlaufzeit bis *Abwesend*, Standard `00:05:00`; `00:00:00` schaltet das automatische Abwesend aus |
| `Coworkee:UserStatus:AllowAppearOffline` | Personen dürfen als offline erscheinen, Standard `true` |

## In eigenen Komponenten

`UserAvatar` zeigt den Punkt (`ShowPresence="false"` blendet ihn aus, wie bei Nachrichten-Avataren und Kacheln im Anruf). `Presence` (scoped) liefert den Status von allen und deinen eigenen:

```csharp
@inject Presence Presence

var status = await Presence.StatusAsync(userId);   // UserStatusView: Key, Label, Color, Icon, Text, Until, Css
Presence.Changed += id => ...;                       // der Status von jemandem hat sich geändert, auch wenn sein Ende erreicht ist
await Presence.SetAsync("busy", "Release review", DateTimeOffset.Now.AddHours(1));
if (Presence.DoNotDisturb) { ... }                    // der eigene Status möchte Ruhe
```

Für ein eigenes Menü verwendest du `UserStatusMenuItems`, die Menüeinträge des Benutzermenüs. Das automatische Abwesend startet mit `CoworkeeUserMenu` (`Presence.StartAsync(userId)`). Nutzt dein Layout dieses Menü nicht, rufe `StartAsync` selbst auf.

## API

| Endpunkt | |
|---|---|
| `GET /api/v1/realtime/status` | die Status zur Auswahl, `awayAfter`, `appearOffline` und der eigene Status (`UserStatusSetupDto`) |
| `PUT /api/v1/realtime/status` | `{ "status", "text", "until" }` wählt den eigenen Status; `null` oder `online` löscht ihn; `400` für einen unbekannten Status, einen Text über 100 Zeichen oder ein Ende in der Vergangenheit |
| `PUT /api/v1/realtime/status/away` | `{ "away" }` der Leerlaufzustand des Browsers |
| `GET /api/v1/realtime/presence/users` | alle des Mandanten, die online sind, mit Status, Text, Ende und Abwesend (`PresenceDto`); Personen, die als offline erscheinen, fehlen |
| `GET /api/v1/realtime/presence` | nur die IDs der Personen, die online sind |

Jeder angemeldete Benutzer darf seinen eigenen Status setzen; niemand kann den eines anderen setzen. Die Requests sind `SetUserStatusCommand`, `GetUserStatusQuery` und `GetPresenceQuery` (auch über MCP und den KI-Assistenten). `SetUserAwayCommand` steht dem Assistenten nicht als Tool zur Verfügung.

Änderungen werden als `presence.changed` (`PresenceDto`) an das Topic `tenant:presence` gesendet, das nur angemeldete Benutzer dieses Mandanten empfangen. Auf dem Server nutzt du `UserPresence` (scoped) mit `OfAsync(userId, tenantId)`, `VisibleAsync(tenantId)` und `DoNotDisturbAsync(userIds)`.

## Personenbezogene Daten

Der Export personenbezogener Daten hat einen Abschnitt `status` mit gewähltem Status, Text und Ende; das Löschen des Benutzers entfernt die Zeile.

## Aktualisieren

Wenn du auf eine Version mit Benutzerstatus aktualisierst, füge eine Migration für `cw.UserStatuses` und die Spalte `cw.ChatCallParticipants.Busy` hinzu (`coworkee migrations add UserStatus`). `PresenceDto` hat neue Member; `GET /api/v1/realtime/presence` liefert weiterhin IDs. Erzeuge OpenAPI-Snapshots und SDKs neu.
