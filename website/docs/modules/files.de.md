# Dateien

`Coworkee.Files` speichert die Ordner und Dateien eines Mandanten im [Blob-Speicher](storage.md). Benutzer legen verschachtelte Ordner an, laden Dateien hoch und herunter, verschieben, benennen um und löschen sie und sehen fast jeden Dateityp in der Vorschau. Berechtigungen lassen sich pro Ordner vergeben.

Stell es dir als gemeinsames Laufwerk des Mandanten vor. Das Beispiel *Documents* des App-Templates ist etwas anderes: eine Liste typisierter Datensätze, jeder mit einem Besitzer und entweder privat oder öffentlich. Eine App kann beides nebeneinander haben. Kopiert dein Code eine gespeicherte Datei anderswohin, liest er sie mit `OpenFile` als aktueller Benutzer; die Ordnerberechtigungen gelten also. Für Dateien, die zu einem Datensatz gehören (eine Bescheinigung, ein Lebenslauf), nimmst du stattdessen [Anhänge an Datensätzen](attachments.md): Sie haben keine Ordner, und wer den Datensatz sehen darf, sieht sie.

```csharp
[DependsOn(typeof(CoworkeeFilesModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

- Die Seite `/files` (`Files.View`) nutzt `MudExFileManager`: ein Ordnerbaum, Dateien als Kacheln oder Liste, Drag-and-drop zum Verschieben und Hochladen. Ein Doppelklick öffnet die Datei in `MudExFileDisplay` in einem Seitenblatt.
- `Files.View` erlaubt das Lesen, `Files.Upload` das Hochladen und Anlegen von Ordnern, `Files.Manage` das Umbenennen, Verschieben und Löschen. Dateien, die sie selbst hochgeladen haben, dürfen Benutzer immer umbenennen, verschieben und löschen.
- Zugriff auf einzelne Ordner gibst du, indem du eine Rolle auf den Ressourcentyp `FileFolder` vergibst (`ResourcePermissionsPanel ResourceType="FileFolder"`). Die Freigabe gilt auch für alle Unterordner. Die oberste Ebene braucht eine globale Berechtigung; wer keine hat, sieht dort die für ihn freigegebenen Ordner.
- Globale Berechtigungen gelten nicht für den Baum *Registrations* mit den Registrierungsdokumenten. Ihn öffnet nur `Files.Registrations.View` (Administratoren), dazu die Freigabe, die jeder Benutzer auf seinen eigenen Ordner hat. Benutzer mit `Files.View` sehen *Registrations* auf der obersten Ebene, darin aber nur ihren eigenen Ordner. Die OData-Sets lassen den Baum aus.
- Einen Ordner zu löschen ist ein Soft Delete des Ordners und seines gesamten Inhalts. Die Blobs bleiben, bis das [Aufbewahrungsziel](retention.md) `deleted-files` die Zeilen samt Inhalt entfernt. Es hat keinen Standardwert, entfernt wird also erst etwas, wenn du eine Anzahl Tage einstellst. Jede Änderung steht im Audit-Log und geht über die Realtime-Topics `type:StoredFile` und `type:FileFolder` hinaus.
- Für Suche und Filter gibt es die OData-Sets `StoredFiles` und `FileFolders` (`Files.View`).
- Ein Upload ist der rohe Request-Body. Er wird in eine temporäre Datei und von dort in den Speicher gestreamt. Die Grenze ist `Coworkee:Files:MaxFileSize` (Bytes, Standard 2 GB). Setzt der Web-Host `Coworkee:Bff:MaxRequestBodySize`, begrenzt das weitergeleitete Uploads zusätzlich.
- Die `IAttachmentScanner` der [Anhänge an Datensätzen](attachments.md#im-app-code) prüfen auch diese Uploads. Sie bekommen `StoredFile` (`FileUploads.EntityType`) als `EntityType`, den Ordner als `EntityId` (die leere GUID für die oberste Ebene) und den Slot `files`. Eine abgelehnte Datei wird nie gespeichert, und die API antwortet mit 400 und der Begründung des Scanners. Chat-Dateien haben einen eigenen Hook (`IChatAttachmentScanner`). Registrierungsdokumente werden nicht geprüft.
- Der Export personenbezogener Daten führt die Uploads des Benutzers im Abschnitt `files` auf (nur Metadaten). Wird ein Benutzer gelöscht, bleiben die Dateien erhalten, mit dem Platzhalter für gelöschte Benutzer als hochladender Person. Seine Registrierungsdokumente werden samt Inhalt und Ordner gelöscht.

| Endpunkt | |
|---|---|
| `GET /api/v1/files/folders/content?folderId=` | Unterordner und Dateien, dazu `canUpload` und `canManage` für den Ordner |
| `POST /api/v1/files/folders` | anlegen: `{ "parentId": null, "name": "Docs" }` |
| `PUT /api/v1/files/folders/{id}/name` | Ordner umbenennen |
| `POST /api/v1/files?name=&folderId=` | hochladen: der Body ist die Datei, `Content-Type` ihr Typ |
| `GET /api/v1/files/{id}` | Metadaten: Name, Größe, Typ, Besitzer, Erstellungszeit |
| `PUT /api/v1/files/{id}/name` | Datei umbenennen |
| `POST /api/v1/files/move` | `{ "fileIds": [], "folderIds": [], "targetFolderId": null }` |
| `POST /api/v1/files/delete` | `{ "fileIds": [], "folderIds": [] }` |
| `GET /api/v1/files/{id}/content` | inline, mit `?download=true` als Anhang; auch `HEAD` |
| `PUT /api/v1/files/{id}/public` | `{ "isPublic": true }`, siehe [Öffentliche Dateien](#offentliche-dateien) |
| `GET /api/v1/files/public/{id}/{name}` | eine öffentliche Datei, ohne Anmeldung |
| `POST /api/v1/files/{id}/token` | ein temporärer Link, siehe [Temporäre Links](#temporare-links) |
| `GET /api/v1/files/token/{token}/{name}` | die Datei eines temporären Links, ohne Anmeldung |

Wird eine Datei inline ausgeliefert, hat die Antwort die Header `Content-Security-Policy: sandbox; default-src 'none'; ...` und `X-Content-Type-Options: nosniff`. Eine hochgeladene HTML- oder SVG-Datei lässt sich dadurch ansehen, führt aber kein Skript aus und lädt nichts nach. Liefern deine eigenen Endpunkte hochgeladene Inhalte aus, gib mit `BlobContentResult` (`Coworkee.AspNetCore.Http`) dieselbe Antwort zurück:

```csharp
return new BlobContentResult(content.Stream, content.ContentType, content.FileName, download: download == true);
```

Es streamt mit Range-Unterstützung und setzt immer `nosniff` und `Cache-Control: private, no-store`, inline zusätzlich die Sandbox-Policy. Für öffentliche Dateien siehe unten.

## Dateien in Formularen auswählen

```razor
<CoworkeeFilePicker @bind-Value="_logoId" Accept="image/*" Label="Logo" />
<CoworkeeFilePicker Multiple="true" @bind-Values="_attachmentIds" />
```

Die Schaltfläche öffnet ein Seitenblatt mit dem Dateimanager, in dem der Benutzer Dateien auswählt oder hochlädt. Du kannst die Komponente auch als Editor in `MudExObjectEdit` verwenden:

```csharp
meta.Property(p => p.LogoId).RenderWith<CoworkeeFilePicker, Guid?>(p => p.Value)
    .WithAdditionalAttribute(nameof(CoworkeeFilePicker.Accept), "image/*");
```

`IFilesApi` ist der typisierte Client. `FileUrls.FileUrl(navigation, id)` liefert die absolute Adresse, die `MudExFileDisplay` braucht; es lädt mit einem eigenen `HttpClient`, deshalb funktioniert eine relative Adresse nicht.

`FilePreviewDialog.ShowAsync(dialogs, file)` zeigt eine gespeicherte Datei in einem Seitenblatt. `FilePreviewDialog.ShowAsync(dialogs, url, contentType, name)` zeigt jeden anderen Inhalt der App über seine Adresse, zum Beispiel die Dokumente deines eigenen Moduls; eine relative Adresse wird dabei in eine absolute umgewandelt.

### Dateien anzeigen

Die Coworkee-Oberfläche zeigt jede Datei mit `MudExFileDisplay` aus MudEx an. Es hat für jeden Typ einen Viewer: Bilder, Video, Audio, PDF, Word, Excel, PowerPoint, OpenDocument, Code, Markdown, CSV, ZIP, E-Mails, 3D-Modelle und mehr. Dateimanager, Dateiauswahl und Chat (auch die Uploads dort) öffnen alle `FilePreviewDialog`. Ein kleines Bild in einer Liste, etwa ein Vorschaubild im Chat, öffnet den Viewer erst beim Klick. Mach es in deinen eigenen Seiten genauso: Ruf für eine gespeicherte Datei `FilePreviewDialog.ShowAsync` auf, statt ein eigenes `<img>`, `<iframe>` oder einen Download-Link zu schreiben.

Der Viewer lädt die Datei mit dem Sitzungs-Cookie von der eigenen Adresse der App. Die Berechtigungsprüfungen des Endpunkts gelten also (Chat-Dateien öffnen sich zum Beispiel nur für die Mitglieder). Private Dateien gehen nie an den Online-Office-Viewer von Microsoft; nur öffentliche Dateien dürfen ihn nutzen.

Manche Viewer laden ihr Skript von einem CDN (jsDelivr, esm.sh, unpkg), wenn sie einen Typ zum ersten Mal anzeigen, und der Karten-Viewer lädt Kacheln von OpenStreetMap. `UseCoworkeeSecurityHeaders` erlaubt diese Quellen, siehe [Sicherheits-Header der Web-App](../security/authentication.md#sicherheits-header-der-web-app).

## Öffentliche Dateien

Mit `PUT /api/v1/files/{id}/public` und `{ "isPublic": true }` machst du eine Datei öffentlich. Weil sie danach jeder lesen kann, ist dafür `Files.Manage` auf ihrem Ordner nötig, auch wenn man sie selbst hochgeladen hat.

Öffentliche Dateien sind ohne Anmeldung unter `GET /api/v1/files/public/{id}/{name}` abrufbar (`FileLinks.Public(id, name)`), auch über `/api` der Web-App. Sie unterstützen Range-Anfragen und werden mit `Cache-Control: public, max-age=300` ausgeliefert. Machst du eine Datei wieder privat, verschwindet sie also innerhalb von fünf Minuten aus den Browsern. `StoredFileDto.IsPublic` sagt dir, welche Dateien öffentlich sind. Die Vorschau einer öffentlichen Datei weist darauf hin und bietet *Privat machen* an.

Auf der Seite *Dateien* enthält die Leiste über dem Dateimanager die Aktionen für die ausgewählte Datei: *Öffentlich machen* (mit Rückfrage und nur mit `Files.Manage` auf dem Ordner), *Privat machen* und *Öffentlichen Link kopieren*. Öffentliche Dateien haben im Dateibereich einen Globus und in der Leiste einen Chip *Öffentlich*. Ordner können nicht öffentlich sein; jede Datei wird einzeln veröffentlicht. In deinen eigenen Seiten nutzt du `FilePublishing.SetPublicAsync`, `PublicLink` und `CopyPublicLinkAsync`.

`PublicFileChooser.ChooseAsync(...)` wählt eine Datei für Seiten aus, die jeder sehen kann. Es öffnet die Dateiauswahl, fragt nach, bevor es eine private Datei öffentlich macht, und gibt die absolute öffentliche Adresse zurück. Das Anmeldedesign nutzt es für sein Bild oder Video.

## Temporäre Links

Eine private Datei lässt sich für kurze Zeit ohne Anmeldung öffnen, zum Beispiel für einen Viewer oder einen nativen Download, der kein Cookie mitschickt. Wer die Datei öffnen darf, ruft `POST /api/v1/files/{id}/token` auf und bekommt `FileTokenDto(Token, Url, ExpiresAt)`. `GET` oder `HEAD` auf die `Url` (`/api/v1/files/token/{token}/{name}`, `FileLinks.Token(token, name)`) liefert die Datei dann inline, mit `?download=true` als Anhang. Der Link gilt fünf Minuten und lässt sich mehrfach nutzen, weil der Viewer mehrere Anfragen schickt. Das Token verrät nichts über die Datei, und die Datenbank speichert nur seinen Hash.

Auf der Seite *Dateien* kopiert *Temporären Link kopieren* einen solchen Link. In deinen eigenen Seiten nutzt du `IFilesApi.CreateTokenAsync` und `FilePublishing.CopyTemporaryLinkAsync`.

Die Tokens kommen von `IAccessTokens` (`Coworkee.Infrastructure.Tokens`, Tabelle `cw.AccessTokens`), das du auch für eigene anonyme Links nutzen kannst:

- `Issue(purpose, targetId, lifetime, singleUse)` legt ein Token in der Unit of Work an.
- `RedeemAsync(purpose, token)` liefert das Ziel sowie Mandant und Benutzer, die das Token ausgestellt haben. Ist das Token unbekannt, abgelaufen oder als Einmal-Token schon eingelöst, kommt null zurück.

Abgelaufene Tokens entfernt das Aufbewahrungsziel `access-tokens`. In Apps ohne das Modul Aufbewahrung werden sie einen Tag nach Ablauf entfernt, sobald ein anderes Token eingelöst wird.

Für die anonymen Routen gilt ein Ratenlimit pro Adresse (Policy `tokens`, 120 pro Minute). Das Token erscheint nie in Logs oder Traces, weder in der API noch im BFF, der die Links weiterleitet. Stattdessen steht dort `/token/***/` und `/downloads/***`:

- in den Logs von ASP.NET Core, HttpClient und YARP (Meldungen, Werte und Scopes wie `RequestPath`),
- in den Activities eingehender, weitergeleiteter und ausgehender Anfragen (`url.path`, `url.full`, `url.query` und ihre Namen).

`AddCoworkee` und `AddCoworkeeBff` schalten das ein. Für eigene Hosts und Logs gibt es `Coworkee.Core.Diagnostics.SecretPaths` (`Redact(string)`, `Redact(Activity)`, `AddSecretPathRedaction`). Die Activities maskiert ein Listener; der erste Aufruf registriert ihn, bevor beim Start des Hosts der OpenTelemetry-Provider entsteht.

Geheimnisse in Query-Strings werden genauso maskiert, zum Beispiel in den Request-Zeilen von `Microsoft.AspNetCore.Hosting.Diagnostics` (`GET /hubs/realtime?access_token=***`). Das betrifft die Werte von `access_token` (so schickt ein SignalR-WebSocket sein Token), `id_token`, `id_token_hint`, `refresh_token`, `token`, `code`, `code_verifier`, `client_secret`, `client_assertion` und `password`.

Ersetzt ein Host nach `AddCoworkee` die Logger-Factory, wie es manche Logging-Bibliotheken tun, geht die Maskierung verloren. Schalte die Request-Zeilen dann mit `"Logging": { "LogLevel": { "Microsoft.AspNetCore.Hosting.Diagnostics": "Warning" } }` ab.

## Cloud-Dateiauswahl

Jedes `MudExUploadEdit` der App kann Dateien auch aus Google Drive, OneDrive und Dropbox übernehmen: der Upload des Dateimanagers (auf der Seite Dateien und im Seitenblatt von `CoworkeeFilePicker`), der Dokument-Upload des Templates und die Upload-Felder deiner eigenen Seiten. Die Auswahl eines Anbieters erscheint, sobald seine Client-ID oder sein App-Key gesetzt ist.

Administratoren tragen die IDs unter **Einstellungen**, Reiter **System** (nur im System-Mandanten), Abschnitt **Cloud-Dateiauswahl** ein. Jeder Anbieter hat einen Schalter, so lässt sich seine Auswahl abschalten, ohne dass die ID verloren geht. Vorgaben kommen wie bei jeder Einstellung aus der Konfiguration:

```json title="appsettings.json"
{
  "Coworkee": {
    "Settings": {
      "Defaults": {
        "FilePickers.GoogleDrive.ClientId": "1234-abc.apps.googleusercontent.com",
        "FilePickers.OneDrive.ClientId": "00000000-0000-0000-0000-000000000000",
        "FilePickers.Dropbox.AppKey": "abcdefghijklmno"
      }
    }
  }
}
```

Jeder angemeldete Browser bekommt die IDs mit den Client-Einstellungen und wendet sie beim Laden der App an; eine geänderte ID wirkt also nach dem Neuladen. Die IDs kennzeichnen die App beim Anbieter und sind nicht geheim. Ein Client-Secret wird weder gebraucht noch gespeichert.

| Anbieter | Wo | Schritte |
|---|---|---|
| Google Drive | [Google Cloud Console](https://console.cloud.google.com/apis/credentials) | die [Google Picker API](https://console.cloud.google.com/apis/library/picker.googleapis.com) und die Google Drive API aktivieren, den OAuth-Zustimmungsbildschirm einrichten, dann **Anmeldedaten erstellen > OAuth-Client-ID** vom Typ *Webanwendung* mit der Adresse der App (`https://localhost:7300` in der Entwicklung) als autorisiertem JavaScript-Ursprung. Die Client-ID endet auf `.apps.googleusercontent.com`. [Picker-Anleitung](https://developers.google.com/drive/picker/guides/overview) |
| OneDrive | [App-Registrierungen in Microsoft Entra](https://entra.microsoft.com/#view/Microsoft_AAD_RegisteredApps/ApplicationsListBlade) | **Neue Registrierung** für Konten in beliebigen Mandanten und persönliche Microsoft-Konten, Plattform *Single-Page-Anwendung* mit der Adresse der App als Umleitungs-URI (die Auswahl kehrt zum Ursprung der Seite zurück). Die *Anwendungs-ID (Client)* ist die ID. [Anleitung zur Dateiauswahl](https://learn.microsoft.com/onedrive/developer/controls/file-pickers/) |
| Dropbox | [Dropbox App Console](https://www.dropbox.com/developers/apps) | **Create app** mit Scoped Access, dann die Domain der App (`localhost` in der Entwicklung) unter *Chooser / Saver / Embedder domains* eintragen. Der *App key* ist der Key. [Chooser-Anleitung](https://www.dropbox.com/developers/chooser) |

Die Dateiauswahl lädt ihre Skripte von den Anbietern (`apis.google.com`, `accounts.google.com`, `js.live.net`, `login.microsoftonline.com`, `onedrive.live.com`, `www.dropbox.com`). Die Content-Security-Policy von `UseCoworkeeSecurityHeaders` erlaubt keinen dieser Hosts. Ergänze sie für Skripte und Frames, wie in [Sicherheits-Header der Web-App](../security/authentication.md#sicherheits-header-der-web-app) beschrieben.

## Datenbank

Die Tabellen `cw.FileFolders` und `cw.StoredFiles` kommen mit dem Modell; lege in deiner App eine Migration an.
