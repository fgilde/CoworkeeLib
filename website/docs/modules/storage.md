# File storage

`Coworkee.Storage` (`CoworkeeStorageModule`) stores files under keys through `IBlobStorage`. You choose the provider in the configuration; the code stays the same. The [Files](files.md) module, [record attachments](attachments.md), chat files and backups keep their content here.

```csharp
await storage.PutAsync($"documents/{document.Id:N}", stream, contentType, ct);
await using var content = await storage.OpenReadAsync($"documents/{document.Id:N}", ct);   // null when missing
await storage.DeleteAsync($"documents/{document.Id:N}", ct);                               // missing blobs are ignored
```

| Member | |
|---|---|
| `PutAsync(key, stream, contentType)` | writes or overwrites a blob |
| `OpenReadAsync(key)` | a seekable stream with a known length, or `null` |
| `ExistsAsync(key)` | whether the blob exists |
| `DeleteAsync(key)` | removes it |
| `DeletePrefixAsync(prefix)` | removes every blob below `prefix/` |

## Keys

A key has up to 512 characters. It consists of segments of ASCII letters, digits, `-`, `_` and `.`, separated by single `/`; a segment is never `.` or `..`. Every provider checks this and throws an `ArgumentException` otherwise, so a key never leaves its folder. `BlobKeys.New(tenantId, clock)` returns a new key `{tenant}/{yyyy}/{MM}/{guid}`, the scheme the Files module uses.

## Providers

| `Coworkee:Storage:Provider` | Settings under `Coworkee:Storage` |
|---|---|
| `FileSystem` (default) | `FileSystem:Root` (`App_Data/blobs`) |
| `S3` | `S3:ServiceUrl` (MinIO and other S3 stores; empty uses AWS with the region), `Region` (`us-east-1`), `Bucket` (`coworkee`), `AccessKey`, `SecretKey`, `CreateBucket` (`true`: creates a missing bucket on the first write; turn it off where the credentials may not create buckets) |
| `AzureBlob` | `AzureBlob:ConnectionString` (`UseDevelopmentStorage=true`), `Container` (`coworkee`) |

With any other value the app does not start. Every service that reads or writes files needs the same provider and location. In a local run, the app host gives every service with `Coworkee.Storage` the same folder, `.data/blobs` next to `src` (`CoworkeeAppOptions.BlobRoot`). A deployment mounts the volume `{app}-files` and sets `FileSystem:Root` to `/home/app/blobs`.

## Links without a session

Some downloads must work without a session, for example from a mail. For these, `BlobLinks` creates signed tokens for a key that expire. Create one with `links.Create(key, TimeSpan.FromHours(1))` and resolve it in the endpoint that serves the file with `links.TryResolve(token, out var key)`. The tokens are protected with ASP.NET Core Data Protection, so every host that resolves them needs the shared key ring.

For files of the Files module and record attachments, use their [temporary links](files.md#temporary-links) instead: they check the user's access when they are created.

## Virus scan

Every upload is checked before it is stored: the [files](files.md), [record attachments](attachments.md), [chat](chat.md) files and the documents of the [registration](../security/registration.md). They call `IVirusScanner` of `Coworkee.Storage` (registered by `CoworkeeStorageModule` and the auth server). If your app accepts files itself, call it too:

```csharp
internal sealed class ImportInvoiceHandler(IVirusScanner scanner, IBlobStorage storage, ICurrentUser user, TimeProvider clock) : IHandler<ImportInvoice, Result>
{
    public async Task<Result> HandleAsync(ImportInvoice command, CancellationToken ct)
    {
        var scan = await scanner.ScanAsync(command.Content, command.FileName, ct);
        if (scan.RefusalFor(command.FileName) is { } refusal)
        {
            return Error.Validation("content", refusal);   // 400 with the reason
        }

        command.Content.Position = 0;
        await storage.PutAsync(BlobKeys.New(user.TenantId!.Value, clock), command.Content, command.ContentType, ct);
        return Result.Success();
    }
}
```

The default, `ClamAvVirusScanner`, streams the content to clamd (`INSTREAM` over TCP). Its address is the connection string `antivirus`:

| `ConnectionStrings:antivirus` | The upload |
|---|---|
| not set | is stored unscanned (`NotScanned`); the first upload logs at Information that no scanner is configured |
| set, clamd answers `OK` | is stored (`Clean`) |
| set, clamd finds something | is refused with the finding: *The file 'invoice.pdf' was refused: the virus scan found Eicar-Test-Signature.* (`Infected`, logged as warning) |
| set, clamd unreachable, an error (a file over clamd's limit) or any other answer | is refused: *The file 'invoice.pdf' could not be checked for viruses and was not stored. Try again in a few minutes.* (`Failed`, logged as error) |

The address is `tcp://host:3310`; `host:port` and a host alone (port 3310) work too. An app without the connection string keeps working without ClamAV; an app that sets it never stores a file unchecked. The endpoints answer 400 with the message. The registration shows it next to the document in the user's language.

`VirusScanResult` has `Outcome` (`Clean`, `NotScanned`, `Infected`, `Failed`) and `Detail` (the finding, for `Failed` the reason for the log); `Refused` is true for `Infected` and `Failed`, `RefusalFor(fileName)` is the message for the user or `null`.

### ClamAV in the app host

`options.UseAntivirus()` adds ClamAV. `coworkee add antivirus` writes the line into an existing app, `--antivirus` and the Studio card *Virus scan* into a new one:

```csharp
var app = builder.AddCoworkeeApp("myapp", options => options.UseAntivirus());
```

- A container `clamav` (`clamav/clamav:1.4`, clamd on TCP 3310) runs locally and is part of every deployment (`coworkee deploy`).
- Every service with `Coworkee.Storage` (api, auth server, workers; not the migrations) gets `ConnectionStrings:antivirus`. None waits for ClamAV.
- clamd accepts streams up to 2 GB, the limit of the Files module (`CLAMD_CONF_StreamMaxLength=2048M`; its default of 25 MB refused larger files). It reloads its signatures without a second copy in memory (`CLAMD_CONF_ConcurrentDatabaseReload=no`).
- Locally it scans with the signatures of the image and skips their download (`CLAMAV_NO_FRESHCLAMD=true`); a deployment updates them at every start.
- On Azure Container Apps (`coworkee deploy azure`) it gets 1.5 CPU and 3 GiB (the default 1 GiB is too small for the signatures), one replica and TCP ingress inside the environment only; the services reach it as `tcp://clamav:3310`.

After a start, clamd needs a minute or two to load its signatures and does not answer during that time. Uploads are then refused as *could not be checked*; everything else works.

To change more settings of the container, use `options.UseAntivirus(clamav => clamav.WithEnvironment("CLAMD_CONF_MaxScanSize", "4000M"))`. Without `AddCoworkeeApp`, `builder.AddClamAv()` adds the same container and `service.WithReference(clamav, "antivirus")` connects a service to it.

You can also use your own clamd instead of the container, on another host or as a managed service:

```csharp
// ConnectionStrings:antivirus of the app host, e.g. tcp://av.example.com:3310
options.UseAntivirus(builder.AddConnectionString("antivirus"));
```

Without the app host, set the connection string in the configuration of every host that accepts uploads (api and auth server):

```json
{ "ConnectionStrings": { "antivirus": "tcp://clamav.internal:3310" } }
```

### On the Services page

With `ConnectionStrings:antivirus`, the host has the health check `antivirus` (clamd's `VERSION`). The admin page **Services** shows it as the tile *ClamAV*:

- *Healthy* with the ClamAV version and the date of its signatures
- *Degraded* with the reason while clamd does not answer, also while it loads its signatures

It is never *Unhealthy*: `/health` of the api stays healthy, so neither Aspire nor Container Apps hold back or restart the api because of ClamAV. Your own health checks are shown there too if they have the tag `CoworkeeServicesOptions.HealthCheckTag`, see [Settings](settings.md#services).

The [System status](../features/blazor-ui.md#system-status) has an *Antivirus* card with the same information: reachable or not, version, signature database and its date. ClamAV has no web interface, so neither the card nor the Services page links to one.

### A scanner of your own

Register your own `IVirusScanner`; it replaces the default, whether it is registered before or after the modules:

```csharp
[RegisterAs(typeof(IVirusScanner), ServiceLifetime = ServiceLifetime.Singleton)]
internal sealed class CloudVirusScanner(IHttpClientFactory clients) : IVirusScanner
{
    public async Task<VirusScanResult> ScanAsync(Stream content, string fileName, CancellationToken ct)
    {
        using var response = await clients.CreateClient("scan").PostAsync("https://scan.example.com/v1/scan", new StreamContent(content), ct);
        if (!response.IsSuccessStatusCode)
        {
            return VirusScanResult.Failed($"the scan service answered {(int)response.StatusCode}");
        }

        var verdict = (await response.Content.ReadFromJsonAsync<Verdict>(ct))!;
        return verdict.Infected ? VirusScanResult.Infected(verdict.Name) : VirusScanResult.Clean;
    }

    private sealed record Verdict(bool Infected, string Name);
}
```

```csharp
// or in a module, replacing what is registered
context.Services.Replace(ServiceDescriptor.Singleton<IVirusScanner, CloudVirusScanner>());
```

The auth server scans registration documents with the `IVirusScanner` of its own host, so register your scanner in the auth host as well. `NotScanned` lets a file pass unscanned, `Failed` refuses it as not checked. For other checks of the content, keep using `IAttachmentScanner` ([record attachments](attachments.md#in-app-code), also for the files) and `IChatAttachmentScanner` ([chat](chat.md)); they run after the virus scan.
