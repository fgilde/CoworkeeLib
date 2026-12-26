# Smartphones, installierbare App und Push

Die Blazor-Shell bedienst du auf dem Smartphone genauso wie am Schreibtisch, und die App lässt sich wie eine native installieren. Push-Benachrichtigungen schalten Benutzer pro Gerät ein.

## Auf dem Smartphone

Unter 600 px Breite stellt sich das Layout von selbst um. Du musst nichts einstellen:

- **App-Leiste**: Sprache, Theme, Rechts-nach-links, Farbmodus und Info wandern in ein gemeinsames *Mehr*-Menü. Das Benutzermenü zeigt nur noch den Avatar.
- **Navigation**: ein Overlay, das geschlossen startet und sich nach jedem Klick schließt. Die angeheftete Mini-Leiste gibt es nur auf breiteren Bildschirmen.
- **Datentabellen**: Zeilen werden zu Karten. Die leere Zone „Spalte hierher ziehen“ verschwindet (Ziehen braucht ohnehin eine Maus), das Suchfeld nimmt die volle Breite und Facettenmenüs öffnen sich als Sheet von unten. Auf breiteren Bildschirmen bleibt die Spalte mit den Zeilenaktionen sichtbar, wenn du eine breite Tabelle seitlich scrollst.
- **Bearbeitungsformulare und Seitenblätter** füllen den Bildschirm, kleine Dialoge behalten einen Rand. Formulare sind auf schmalen Bildschirmen einspaltig.
- In **Seitenköpfen** stehen die Schaltflächen unter dem Titel.
- **Assistent**: Das Fenster füllt den ganzen Bildschirm.
- **Touch**: Auf Touchscreens sind Icon-Schaltflächen, Menüeinträge und Navigationslinks mindestens 44 px hoch.
- **Smartphones mit Notch**: App-Leiste, Inhalt, Navigation und Sheets bleiben innerhalb der Safe Areas. Dafür muss `viewport-fit=cover` im Viewport-Tag stehen. In der `App.razor` des Templates ist das so, in älteren Apps ergänzt du es:

```html
<meta name="viewport" content="width=device-width, initial-scale=1, viewport-fit=cover" />
```

Die Anmeldeseiten des Auth-Servers verhalten sich genauso: Auf dem Smartphone füllt das Formular den Bildschirm, Eingabefelder haben 16 px große Schrift, damit iOS nicht hineinzoomt, und Links und das Kästchen *Angemeldet bleiben* lassen sich gut treffen.

Für deine eigenen Seiten gelten diese Regeln auch, solange sie `PageHeader` und `CoworkeeDataTable` nutzen. In eigenen Komponenten bekommst du den Breakpoint über `IBrowserViewportService` von MudBlazor.

## Installierbare App

Eine Zeile im Head von `MyApp.Web/App.razor` macht die App zur Progressive Web App:

```razor title="MyApp.Web/App.razor"
<link rel="icon" href="coworkee-icon.svg" />
<Coworkee.Bff.Pwa.CoworkeePwa />
```

Die Komponente verlinkt das Web-Manifest und gibt der Titelleiste des Browsers die Farbe der App-Leiste aus dem Theme des Besuchers. Den Rest liefert `Coworkee.Bff`:

| Adresse | Was es ist |
|---|---|
| `/manifest.webmanifest` | Name der App, Farben und Logo aus dem Theme des Mandanten (das Logo des Themes, sonst das Icon der App). |
| `/service-worker.js` | Der Service Worker. Seine Version hängt von den statischen Dateien der App ab, jedes Deployment bringt also einen neuen. |
| `/bff/pwa/icon` | Das Icon: das Logo des Themes oder das eingestellte Icon. |
| `/bff/pwa/offline` | Die Seite, die ohne Netz erscheint, im Theme und in der Sprache des Benutzers. |
| `/bff/pwa/chat.webmanifest`, `/bff/pwa/chat-icon` | Der [Chat als eigene App](../modules/chat.md#der-chat-als-eigene-app): Seiten unter `/chat/app` verlinken stattdessen dieses Manifest, so lässt sich der Chat als zweite App installieren. |

Name und Icon kommen aus der Konfiguration; Aspire setzt beides aus `DisplayName` und `LogoUrl`:

```json title="appsettings.json der Web-App"
"Coworkee": { "Bff": { "Pwa": { "Name": "Mein Shop", "Icon": "/coworkee-icon.svg" } } }
```

`Icon` steht im Manifest mit der Größe `any`. Manche Plattformen installieren eine App nur, wenn sie PNG-Icons in bestimmten Größen hat (192 und 512 Pixel). Trag diese in `Icons` ein; das Manifest verwendet dann sie. Zu jedem gehören `Sizes` (Standard `any`), `Type` (standardmäßig aus der Endung) und `Purpose` (`any`, `maskable` oder `monochrome`), und es sind nur lokale Pfade erlaubt. Hat das Theme ein Logo, ist weiterhin dieses Logo das Icon.

```json
"Pwa": { "Icons": [ { "Src": "/icons/192.png", "Sizes": "192x192" }, { "Src": "/icons/512.png", "Sizes": "512x512", "Purpose": "maskable" } ] }
```

Das macht der Service Worker:

- Er speichert eine einzige statische Datei, die Offline-Seite, und zeigt sie, wenn eine Seite ohne Netz nicht lädt. Seine Framework-Dateien hält Blazor in einem eigenen Cache.
- Er behandelt nur Seitenaufrufe des Fensters, nicht die von Frames. So behält die Anfrage eines Frames die Fetch Metadata des Browsers (`Sec-Fetch-Dest: iframe`). Seiten, die nur in einem Frame antworten, prüfen sie, zum Beispiel die Vorschau *Als ich* des Entwicklerportals (`/bff/widgets/frame`).
- Alle anderen Anfragen gehen unverändert ans Netz: Anmeldung, `/bff`, `/api`, `/odata`, `/hubs`, Dateien und alles außer GET. Sitzungs-Cookie, `X-CSRF`-Header und Antiforgery funktionieren wie bisher, und keine Antwort der API landet in einem Cache.
- Eine neue Version wartet, bis der Benutzer zustimmt: Die App zeigt *Eine neue Version der App ist verfügbar* mit der Schaltfläche *Neu laden*.
- Bietet der Browser die Installation an, zeigt die App einmal pro Browser einen Hinweis, und im Benutzermenü bleibt der Eintrag *App installieren*.

Die App registriert den Worker nur auf Seiten, die ein Manifest verlinken; ohne die Komponente ändert sich also nichts. Das Template hat dafür die Option `pwa` (standardmäßig an, `coworkee new --pwa false` lässt sie weg).

## Push-Benachrichtigungen

Mit dem Notifications-Modul erreicht jede Benachrichtigung das Smartphone oder den Desktop des Benutzers auch als Push-Nachricht, selbst wenn die App geschlossen ist. Ein Klick auf die Nachricht öffnet den Link der Benachrichtigung in der App.

In der Entwicklung reicht eine Zeile im AppHost. Sie erzeugt beim ersten Start ein VAPID-Schlüsselpaar und legt es in den User Secrets des AppHosts ab (`Parameters:{name}-push-public-key` und `-push-private-key`):

```csharp title="MyApp.AppHost/AppHost.cs"
var app = builder.AddCoworkeeApp("myapp", options =>
{
    options.UsePush();
});
```

Das Template fügt diese Zeile ein, wenn `pwa` und `notifications` an sind. Ohne Aspire oder in Produktion bekommt jeder Dienst mit dem Notifications-Modul dasselbe Paar:

```json
"Coworkee": {
  "Notifications": {
    "Push": { "PublicKey": "<base64url>", "PrivateKey": "<base64url>", "Subject": "mailto:ops@example.com" }
  }
}
```

Der öffentliche Schlüssel ist der unkomprimierte P-256-Punkt, der private der 32-Byte-Skalar, beide base64url. `npx web-push generate-vapid-keys` gibt ein Paar in genau diesem Format aus. Behalte das Paar: Mit einem neuen bekommt kein abonniertes Gerät mehr Nachrichten, bis sein Benutzer Push wieder einschaltet. Ohne `Subject` bekommen die Push-Dienste `PublicAppUrl` als Kontakt. Die Seite *App-Einstellungen* zeigt das Paar nicht an.

Benutzer schalten Push pro Gerät auf der Benachrichtigungsseite ein und aus (oder im Reiter *Benachrichtigungen* der Kontoseite). Die Karte dort listet ihre Geräte auf, und sie können alte entfernen. Ohne Schlüssel bleibt die Karte verborgen.

Die API dahinter:

| Endpunkt | |
|---|---|
| `GET /api/v1/notifications/push` | Der öffentliche Schlüssel (null ohne Schlüssel) und die Geräte des Benutzers. |
| `PUT /api/v1/notifications/push` | Speichert das Abonnement des Browsers (`endpoint`, `p256dh`, `auth`, `device`). Meldet sich im selben Browser ein anderer Benutzer an, geht es auf ihn über. |
| `DELETE /api/v1/notifications/push/{id}` | Entfernt ein Gerät des Benutzers. |

Als Endpunkt gelten nur `https`-Adressen von Push-Diensten im Internet: keine IP-Adressen, keine Ports, keine lokalen Hostnamen.

Benachrichtigungen stellt ein Hintergrundjob zu, nachdem sie gespeichert sind. `INotifier` löst `NotificationCreated` über die Outbox aus, und `PushDeliveryJob` schickt Titel und Text in der Sprache des Benutzers mit dem Link der Benachrichtigung. Geräte, die der Push-Dienst nicht mehr kennt (404 oder 410), werden entfernt.

Die Bibliothek verschlüsselt die Nachricht (RFC 8291) und signiert das VAPID-Token (RFC 8292) mit der Kryptografie von .NET, ein weiteres Paket ist nicht nötig. Willst du über einen eigenen Dienst senden, registrierst du deinen `IPushSender`:

```csharp
builder.Services.AddSingleton<IPushSender, MyPushSender>();
```

!!! note "iPhone und iPad"
    Safari stellt Push ab iOS 16.4 nur Apps zu, die zum Home-Bildschirm hinzugefügt wurden (*Teilen*, dann *Zum Home-Bildschirm*).
