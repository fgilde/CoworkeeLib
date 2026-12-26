# Record attachments

`CoworkeeAttachmentsModule` (package `Coworkee.Files`) attaches files to records in named slots: the certificate of a leave request, the CV of an applicant, the documents of an employee. The metadata is stored in the table `cw.RecordAttachments`, the content in the [blob storage](storage.md). The module does not depend on the [file manager](files.md) and has no folders or folder grants. Whoever may see a record may see its files.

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

The table `cw.RecordAttachments` comes with the module, so **add a migration** when you add it to an app.

| Registration | |
|---|---|
| `Slot(name, maxBytes, contentTypes...)` | one file; an upload replaces it (the old blob is deleted) |
| `MultiSlot(name, maxBytes, contentTypes...)` | any number of files |
| `WriteRequires(permission)` | uploads and deletes need this permission on top of seeing the record |
| `Authorize((services, access, ct) => ...)` | an extra check on reads (`access.Write == false`) and writes; all checks must pass |

`maxBytes` defaults to 10 MB. Without content types a slot accepts every type; `image/*` accepts every image type. The name in the address (`LeaveRequests`) is usually the name of the type's OData set. The entity needs an `Id` of type `Guid`; with any other key the app does not start.

## Who sees and changes the files

Read access (list, open, download) follows the record. If the type has an [OData set](../web/odata.md), only users who see the row through that set can read its files: the set's permission, the tenant, soft delete and every `IODataEntityFilter<T>` row filter apply. Without a set, users can read the files of every row in their own tenant. Everyone else gets 404, as if the record did not exist.

To write, a user needs read access, the `WriteRequires` permission and a pass from every `Authorize` check. If you set neither, everyone who sees the record may upload and delete.

## API

| Endpoint | |
|---|---|
| `GET /api/v1/attachments/{type}/{id}` | every slot the user may read, with its files, limits and `canWrite` |
| `GET /api/v1/attachments/{type}/{id}/{slot}` | one slot |
| `GET /api/v1/attachments/{type}/{id}/{slot}/{attachmentId}` | the content, inline in a sandbox; `?download=true` as download; answers HEAD |
| `POST /api/v1/attachments/{type}/{id}/{slot}?name=cv.pdf` | upload: the body is the file, its `Content-Type` the file's type |
| `DELETE /api/v1/attachments/{type}/{id}/{slot}/{attachmentId}` | delete the file and its blob |
| `POST /api/v1/attachments/{type}/{id}/{slot}/{attachmentId}/token` | a temporary link, see below |
| `GET /api/v1/attachments/token/{token}/{name}` | the file of a temporary link, without sign-in (rate limit `tokens`) |

The API answers 400 if a file is larger than the slot allows, has a type the slot does not accept, has an empty or path-like name, or is refused by a scanner.

You can create a short-lived anonymous link to one attachment with `POST /api/v1/attachments/{type}/{id}/{slot}/{attachmentId}/token`. Anyone who may read the record may do this. The answer is a `FileTokenDto`; its `Url` (`AttachmentUrls.Token`) serves the file without sign-in for five minutes, inline or, with `?download=true`, as attachment. In the client, call `IAttachmentsApi.CreateTokenAsync`. See [temporary links](files.md#temporary-links).

## In app code

`IRecordAttachments` does the same without access checks. Use it in handlers that check access themselves:

```csharp
var stored = await attachments.PutAsync("LeaveRequests", request.Id, "certificate", file.Name, file.ContentType, stream, ct);
var list = await attachments.ListAsync("LeaveRequests", request.Id, cancellationToken: ct);
await using var opened = await attachments.OpenAsync(list[0].Id, ct);
await attachments.DeleteAllAsync("LeaveRequests", request.Id, ct);
```

The calls take part in the caller's unit of work like any other change: `PutAsync` writes the blob and adds the row, `DeleteAsync`/`DeleteAllAsync` remove rows, and the pipeline saves after the command. Code outside a command saves with `IUnitOfWork`. Reads only return saved rows.

If the command fails, throws or never saves, the rows are not written, and the blobs written for them are deleted at the end of the scope. Blobs of removed or replaced rows are deleted only after the commit, so the files survive a rollback.

Every upload first goes through the [virus scan](storage.md#virus-scan) (`IVirusScanner`). If a file is infected or could not be checked, the API answers 400 with the reason.

For other checks of the content, implement `IAttachmentScanner`. It receives the name, type, size and buffered content of the upload and returns the reason for refusing the file, or null. All registered scanners run after the virus scan and before the blob is stored. They also check uploads to the [files](files.md) (`upload.EntityType == FileUploads.EntityType`).

```csharp
services.AddSingleton<IAttachmentScanner, PdfOnlyScanner>();
```

## Deleting with the record

A soft-deleted record keeps its files, so they are back when the record is restored. Once the row is gone for good (through the [retention](retention.md) target `soft-deleted` or a hard delete), the retention target `orphaned-attachments` deletes its files and their blobs. It leaves files younger than a day alone, because their record may still be in the making. If your app deletes a record for good and the files should go at once, call `DeleteAllAsync`.

## Realtime and personal data

When an attachment is added, replaced or deleted, a message goes out on the realtime topic `attachments:{entityType}:{entityId}` (`AttachmentTopics.Record`) after the commit. To follow the topic, a user needs read access to one of the record's slots, the same check as for the list endpoint.

The [personal data export](../security/privacy.md) has a section `attachments` that lists the files the user attached (record, slot, name, type, size, time), without the content. Erasing the user does not delete them: like other files, they belong to the tenant's records. The uploader is replaced by the erased-user placeholder (`PersonalDataSubject.ErasedUserId`).

## Client

`RecordAttachment` shows one slot. Files open in the file viewer (`MudExFileDisplay`) or can be downloaded. Users who may change the slot upload with `MudExUploadEdit`, which applies the slot's type and size limits, and delete after a confirmation. `ReadOnly` hides upload and delete; `Changed` reports the new list. The component follows the record's attachment topic, so files that others add or delete appear and disappear without a reload.

```razor
<RecordAttachment EntityType="LeaveRequests" EntityId="@request.Id" Slot="certificate" Label="@L["Medical certificate"]" />
```

`IAttachmentsApi` is the typed client it uses; `AttachmentUrls.Content(attachment, download)` returns the address of one file.

Uploads are buffered in a temporary file, because some providers need to know the length and the scanners need the content. The upload endpoint accepts requests up to the largest slot limit plus 64 KB; each slot then checks its own limit.
