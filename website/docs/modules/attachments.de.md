# Anhänge an Datensätzen

Mit `CoworkeeAttachmentsModule` (Paket `Coworkee.Files`) hängst du Dateien in benannten Slots an Datensätze: die Bescheinigung an einen Urlaubsantrag, den Lebenslauf an einen Bewerber, die Dokumente an einen Mitarbeiter. Die Metadaten liegen in der Tabelle `cw.RecordAttachments`, der Inhalt im [Blob-Speicher](storage.md). Das Modul ist unabhängig vom [Dateimanager](files.md) und kennt weder Ordner noch Ordnerfreigaben. Wer einen Datensatz sehen darf, darf auch seine Dateien sehen.

```csharp
[DependsOn(typeof(CoworkeeAttachmentsModule))]
public sealed class MyAppAbsencesModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context) =>
        context.Services.AddRecordAttachments<LeaveRequest>("LeaveRequests", a => a
            .Slot("certificate", 10 * 1024 * 1024, "application/pdf", "image/*")
            .MultiSlot("documents")
            .WriteRequires(AbsencesPermissions.LeaveRequests.Create));
}
```

Das Modul bringt die Tabelle `cw.RecordAttachments` mit. **Lege deshalb eine Migration an**, wenn du es in eine App aufnimmst.

| Registrierung | |
|---|---|
| `Slot(name, maxBytes, contentTypes...)` | eine Datei; ein Upload ersetzt sie (der alte Blob wird gelöscht) |
| `MultiSlot(name, maxBytes, contentTypes...)` | beliebig viele Dateien |
| `WriteRequires(permission)` | zum Hochladen und Löschen ist zusätzlich zum Zugriff auf den Datensatz diese Berechtigung nötig |
| `Authorize((services, access, ct) => ...)` | eine zusätzliche Prüfung beim Lesen (`access.Write == false`) und Schreiben; alle Prüfungen müssen bestanden sein |

`maxBytes` ist standardmäßig 10 MB. Ohne Inhaltstypen nimmt ein Slot jeden Typ an, mit `image/*` jeden Bildtyp. Der Name in der Adresse (`LeaveRequests`) ist meist der Name des OData-Sets des Typs. Die Entity braucht eine `Id` vom Typ `Guid`; mit einem anderen Schlüssel startet die App nicht.

## Wer die Dateien sieht und ändert

Der Lesezugriff (auflisten, öffnen, herunterladen) richtet sich nach dem Datensatz. Hat der Typ ein [OData-Set](../web/odata.md), können nur Benutzer die Dateien lesen, die die Zeile über dieses Set sehen: Es gelten die Berechtigung des Sets, der Mandant, Soft Delete und jeder Zeilenfilter `IODataEntityFilter<T>`. Ohne Set können Benutzer die Dateien aller Zeilen des eigenen Mandanten lesen. Alle anderen bekommen 404, als gäbe es den Datensatz nicht.

Zum Schreiben braucht ein Benutzer Lesezugriff und die Berechtigung aus `WriteRequires`, und alle `Authorize`-Prüfungen müssen bestanden sein. Setzt du beides nicht, darf jeder hochladen und löschen, der den Datensatz sieht.

## API

| Endpunkt | |
|---|---|
| `GET /api/v1/attachments/{type}/{id}` | jeder Slot, den der Benutzer lesen darf, mit Dateien, Grenzen und `canWrite` |
| `GET /api/v1/attachments/{type}/{id}/{slot}` | ein Slot |
| `GET /api/v1/attachments/{type}/{id}/{slot}/{attachmentId}` | der Inhalt, inline in einer Sandbox; `?download=true` als Download; antwortet auf HEAD |
| `POST /api/v1/attachments/{type}/{id}/{slot}?name=cv.pdf` | Upload: der Body ist die Datei, sein `Content-Type` der Typ der Datei |
| `DELETE /api/v1/attachments/{type}/{id}/{slot}/{attachmentId}` | Datei samt Blob löschen |
| `POST /api/v1/attachments/{type}/{id}/{slot}/{attachmentId}/token` | ein temporärer Link, siehe unten |
| `GET /api/v1/attachments/token/{token}/{name}` | die Datei eines temporären Links, ohne Anmeldung (Ratenlimit `tokens`) |

Die API antwortet mit 400, wenn eine Datei größer ist, als der Slot erlaubt, einen Typ hat, den der Slot nicht annimmt, einen leeren oder pfadartigen Namen hat oder von einem Scanner abgelehnt wird.

Mit `POST /api/v1/attachments/{type}/{id}/{slot}/{attachmentId}/token` erzeugst du einen kurzlebigen anonymen Link auf einen Anhang. Das darf jeder, der den Datensatz lesen darf. Die Antwort ist ein `FileTokenDto`; unter seiner `Url` (`AttachmentUrls.Token`) ist die Datei fünf Minuten lang ohne Anmeldung abrufbar, inline oder mit `?download=true` als Anhang. Im Client rufst du `IAttachmentsApi.CreateTokenAsync` auf. Siehe [Temporäre Links](files.md#temporare-links).

## Im App-Code

`IRecordAttachments` kann dasselbe, prüft aber keinen Zugriff. Nutze es in Handlern, die den Zugriff selbst prüfen:

```csharp
var stored = await attachments.PutAsync("LeaveRequests", request.Id, "certificate", file.Name, file.ContentType, stream, ct);
var list = await attachments.ListAsync("LeaveRequests", request.Id, cancellationToken: ct);
await using var opened = await attachments.OpenAsync(list[0].Id, ct);
await attachments.DeleteAllAsync("LeaveRequests", request.Id, ct);
```

Die Aufrufe gehören wie jede andere Änderung zur Unit of Work des Aufrufers: `PutAsync` schreibt den Blob und fügt die Zeile hinzu, `DeleteAsync`/`DeleteAllAsync` entfernen Zeilen, und die Pipeline speichert nach dem Command. Code außerhalb eines Commands speichert mit `IUnitOfWork`. Lesende Aufrufe liefern nur gespeicherte Zeilen.

Wenn der Command fehlschlägt, eine Exception wirft oder nie speichert, werden die Zeilen nicht geschrieben und die dafür angelegten Blobs am Ende des Scopes gelöscht. Blobs entfernter oder ersetzter Zeilen werden erst nach dem Commit gelöscht, bei einem Rollback bleiben die Dateien also erhalten.

Jeder Upload geht zuerst durch den [Virenscan](storage.md#virenscan) (`IVirusScanner`). Ist eine Datei infiziert oder konnte sie nicht geprüft werden, antwortet die API mit 400 und dem Grund.

Für weitere Prüfungen des Inhalts implementierst du `IAttachmentScanner`. Er bekommt Name, Typ, Größe und den gepufferten Inhalt des Uploads und gibt zurück, warum die Datei abgelehnt wird, oder null. Alle registrierten Scanner laufen nach dem Virenscan und bevor der Blob gespeichert wird. Sie prüfen auch Uploads in die [Dateien](files.md) (`upload.EntityType == FileUploads.EntityType`).

```csharp
services.AddSingleton<IAttachmentScanner, PdfOnlyScanner>();
```

## Löschen mit dem Datensatz

Ein weich gelöschter Datensatz behält seine Dateien; wird er wiederhergestellt, sind sie wieder da. Ist die Zeile endgültig weg (durch das [Aufbewahrungsziel](retention.md) `soft-deleted` oder ein hartes Löschen), löscht das Aufbewahrungsziel `orphaned-attachments` ihre Dateien samt Blobs. Dateien, die jünger als ein Tag sind, lässt es stehen, weil ihr Datensatz vielleicht gerade erst entsteht. Löscht deine App einen Datensatz endgültig und sollen die Dateien sofort weg, ruf `DeleteAllAsync` auf.

## Echtzeit und personenbezogene Daten

Wird ein Anhang hinzugefügt, ersetzt oder gelöscht, geht nach dem Commit eine Nachricht über das Realtime-Topic `attachments:{entityType}:{entityId}` (`AttachmentTopics.Record`). Abonnieren darf es, wer mindestens einen Slot des Datensatzes lesen darf; das ist dieselbe Prüfung wie beim Listen-Endpunkt.

Der [Export personenbezogener Daten](../security/privacy.md) hat einen Abschnitt `attachments`. Er führt die Dateien auf, die der Benutzer angehängt hat (Datensatz, Slot, Name, Typ, Größe, Zeit), ohne den Inhalt. Wird der Benutzer gelöscht, bleiben sie erhalten, denn wie andere Dateien gehören sie zu den Datensätzen des Mandanten. An die Stelle der hochladenden Person tritt der Platzhalter für gelöschte Benutzer (`PersonalDataSubject.ErasedUserId`).

## Client

`RecordAttachment` zeigt einen Slot. Die Dateien lassen sich im Dateibetrachter (`MudExFileDisplay`) öffnen oder herunterladen. Benutzer, die den Slot ändern dürfen, laden mit `MudExUploadEdit` hoch, das die Typ- und Größengrenzen des Slots anwendet, und löschen nach einer Rückfrage. `ReadOnly` blendet Upload und Löschen aus, `Changed` meldet die neue Liste. Die Komponente folgt dem Anhang-Topic des Datensatzes; was andere hinzufügen oder löschen, siehst du also ohne Neuladen.

```razor
<RecordAttachment EntityType="LeaveRequests" EntityId="@request.Id" Slot="certificate" Label="@L["Medical certificate"]" />
```

`IAttachmentsApi` ist der typisierte Client dahinter; `AttachmentUrls.Content(attachment, download)` liefert die Adresse einer Datei.

Uploads werden in einer temporären Datei gepuffert, weil manche Provider die Länge vorab brauchen und die Scanner den Inhalt. Der Upload-Endpunkt nimmt Anfragen bis zur größten Slot-Grenze plus 64 KB an; danach prüft jeder Slot seine eigene Grenze.
