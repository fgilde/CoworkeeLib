# Dateiablage

`Coworkee.Storage` (`CoworkeeStorageModule`) speichert Dateien über `IBlobStorage` unter Schlüsseln. Den Anbieter wählst du in der Konfiguration, der Code bleibt gleich. Das Modul [Dateien](files.md), [Datensatz-Anhänge](attachments.md), Chat-Dateien und Backups legen ihre Inhalte hier ab.

```csharp
await storage.PutAsync($"documents/{document.Id:N}", stream, contentType, ct);
await using var content = await storage.OpenReadAsync($"documents/{document.Id:N}", ct);   // null, wenn sie fehlt
await storage.DeleteAsync($"documents/{document.Id:N}", ct);                               // fehlende Blobs werden ignoriert
```

| Member | |
|---|---|
| `PutAsync(key, stream, contentType)` | schreibt oder überschreibt einen Blob |
| `OpenReadAsync(key)` | ein Stream mit bekannter Länge und freier Positionierung (seekable), oder `null` |
| `ExistsAsync(key)` | ob der Blob existiert |
| `DeleteAsync(key)` | entfernt ihn |
| `DeletePrefixAsync(prefix)` | entfernt jeden Blob unter `prefix/` |

## Schlüssel

Ein Schlüssel hat bis zu 512 Zeichen. Er besteht aus Segmenten aus ASCII-Buchstaben, Ziffern, `-`, `_` und `.`, getrennt durch einzelne `/`; ein Segment ist nie `.` oder `..`. Jeder Anbieter prüft das und wirft sonst eine `ArgumentException`, ein Schlüssel verlässt also nie seinen Ordner. `BlobKeys.New(tenantId, clock)` liefert einen neuen Schlüssel `{tenant}/{yyyy}/{MM}/{guid}`, das Schema des Dateien-Moduls.

## Anbieter

| `Coworkee:Storage:Provider` | Einstellungen unter `Coworkee:Storage` |
|---|---|
| `FileSystem` (Standard) | `FileSystem:Root` (`App_Data/blobs`) |
| `S3` | `S3:ServiceUrl` (MinIO und andere S3-Speicher; leer verwendet AWS mit der Region), `Region` (`us-east-1`), `Bucket` (`coworkee`), `AccessKey`, `SecretKey`, `CreateBucket` (`true`: legt einen fehlenden Bucket beim ersten Schreiben an; schalte es aus, wenn die Zugangsdaten keine Buckets anlegen dürfen) |
| `AzureBlob` | `AzureBlob:ConnectionString` (`UseDevelopmentStorage=true`), `Container` (`coworkee`) |

Bei jedem anderen Wert startet die App nicht. Jeder Dienst, der Dateien liest oder schreibt, braucht denselben Anbieter und Speicherort. In einem lokalen Lauf gibt der AppHost jedem Dienst mit `Coworkee.Storage` denselben Ordner, `.data/blobs` neben `src` (`CoworkeeAppOptions.BlobRoot`). Ein Deployment hängt das Volume `{app}-files` ein und setzt `FileSystem:Root` auf `/home/app/blobs`.

## Links ohne Sitzung

Manche Downloads müssen ohne Sitzung funktionieren, etwa aus einer Mail. Dafür erzeugt `BlobLinks` signierte Tokens für einen Schlüssel, die ablaufen. Du erzeugst eines mit `links.Create(key, TimeSpan.FromHours(1))` und löst es im Endpunkt, der die Datei ausliefert, mit `links.TryResolve(token, out var key)` auf. Die Tokens sind mit ASP.NET Core Data Protection geschützt, jeder Host, der sie auflöst, braucht also den gemeinsamen Schlüsselring.

Für Dateien des Dateien-Moduls und für Datensatz-Anhänge verwende stattdessen deren [temporäre Links](files.md#temporare-links): Sie prüfen beim Erzeugen den Zugriff des Benutzers.

## Virenscan

Jeder Upload wird geprüft, bevor er gespeichert wird: die [Dateien](files.md), [Datensatz-Anhänge](attachments.md), Dateien im [Chat](chat.md) und die Dokumente der [Registrierung](../security/registration.md). Sie rufen `IVirusScanner` aus `Coworkee.Storage` auf (registriert von `CoworkeeStorageModule` und dem Auth-Server). Nimmt deine App selbst Dateien an, rufe ihn ebenfalls auf:

```csharp
internal sealed class ImportInvoiceHandler(IVirusScanner scanner, IBlobStorage storage, ICurrentUser user, TimeProvider clock) : IHandler<ImportInvoice, Result>
{
    public async Task<Result> HandleAsync(ImportInvoice command, CancellationToken ct)
    {
        var scan = await scanner.ScanAsync(command.Content, command.FileName, ct);
        if (scan.RefusalFor(command.FileName) is { } refusal)
        {
            return Error.Validation("content", refusal);   // 400 mit dem Grund
        }

        command.Content.Position = 0;
        await storage.PutAsync(BlobKeys.New(user.TenantId!.Value, clock), command.Content, command.ContentType, ct);
        return Result.Success();
    }
}
```

Der Standard, `ClamAvVirusScanner`, schickt den Inhalt als Stream an clamd (`INSTREAM` über TCP). Dessen Adresse ist der Connection-String `antivirus`:

| `ConnectionStrings:antivirus` | Der Upload |
|---|---|
| nicht gesetzt | wird ungeprüft gespeichert (`NotScanned`); der erste Upload loggt mit dem Level Information, dass kein Scanner eingerichtet ist |
| gesetzt, clamd antwortet `OK` | wird gespeichert (`Clean`) |
| gesetzt, clamd findet etwas | wird mit dem Fund abgelehnt: *The file 'invoice.pdf' was refused: the virus scan found Eicar-Test-Signature.* (`Infected`, als Warnung geloggt) |
| gesetzt, clamd nicht erreichbar, ein Fehler (eine Datei über der Grenze von clamd) oder eine andere Antwort | wird abgelehnt: *The file 'invoice.pdf' could not be checked for viruses and was not stored. Try again in a few minutes.* (`Failed`, als Fehler geloggt) |

Die Adresse ist `tcp://host:3310`; `host:port` und ein Host allein (Port 3310) gehen auch. Eine App ohne den Connection-String läuft ohne ClamAV weiter; eine App, die ihn setzt, speichert nie eine ungeprüfte Datei. Die Endpunkte antworten mit 400 und der Meldung. Die Registrierung zeigt sie am Dokument in der Sprache des Benutzers.

`VirusScanResult` hat `Outcome` (`Clean`, `NotScanned`, `Infected`, `Failed`) und `Detail` (den Fund, bei `Failed` den Grund fürs Log); `Refused` ist bei `Infected` und `Failed` wahr, `RefusalFor(fileName)` ist die Meldung für den Benutzer oder `null`.

### ClamAV im AppHost

`options.UseAntivirus()` fügt ClamAV hinzu. `coworkee add antivirus` schreibt die Zeile in eine bestehende App, `--antivirus` und die Studio-Karte *Virenscan* in eine neue:

```csharp
var app = builder.AddCoworkeeApp("myapp", options => options.UseAntivirus());
```

- Ein Container `clamav` (`clamav/clamav:1.4`, clamd auf TCP 3310) läuft lokal und gehört zu jedem Deployment (`coworkee deploy`).
- Jeder Dienst mit `Coworkee.Storage` (API, Auth-Server, Worker; nicht die Migrationen) bekommt `ConnectionStrings:antivirus`. Keiner wartet auf ClamAV.
- clamd nimmt Streams bis 2 GB an, die Grenze des Dateien-Moduls (`CLAMD_CONF_StreamMaxLength=2048M`; sein Standard von 25 MB lehnte größere Dateien ab). Seine Signaturen lädt er ohne zweite Kopie im Speicher neu (`CLAMD_CONF_ConcurrentDatabaseReload=no`).
- Lokal prüft er mit den Signaturen des Images und lädt keine neuen herunter (`CLAMAV_NO_FRESHCLAMD=true`); ein Deployment aktualisiert sie bei jedem Start.
- Auf Azure Container Apps (`coworkee deploy azure`) bekommt er 1,5 CPU und 3 GiB (der Standard von 1 GiB reicht für die Signaturen nicht), ein Replikat und TCP-Ingress nur innerhalb der Umgebung; die Dienste erreichen ihn als `tcp://clamav:3310`.

Nach einem Start braucht clamd ein bis zwei Minuten, um seine Signaturen zu laden, und antwortet in dieser Zeit nicht. Uploads werden dann als *nicht prüfbar* abgelehnt, alles andere läuft.

Weitere Einstellungen des Containers änderst du mit `options.UseAntivirus(clamav => clamav.WithEnvironment("CLAMD_CONF_MaxScanSize", "4000M"))`. Ohne `AddCoworkeeApp` fügt `builder.AddClamAv()` denselben Container hinzu, und `service.WithReference(clamav, "antivirus")` verbindet einen Dienst damit.

Du kannst statt des Containers auch einen eigenen clamd verwenden, auf einem anderen Host oder als verwalteten Dienst:

```csharp
// ConnectionStrings:antivirus des AppHosts, z. B. tcp://av.example.com:3310
options.UseAntivirus(builder.AddConnectionString("antivirus"));
```

Ohne AppHost setzt du den Connection-String in der Konfiguration jedes Hosts, der Uploads annimmt (API und Auth-Server):

```json
{ "ConnectionStrings": { "antivirus": "tcp://clamav.internal:3310" } }
```

### Auf der Seite Dienste

Mit `ConnectionStrings:antivirus` hat der Host den Health Check `antivirus` (`VERSION` von clamd). Die Admin-Seite **Dienste** zeigt ihn als Kachel *ClamAV*:

- *Läuft* mit der ClamAV-Version und dem Datum der Signaturen
- *Eingeschränkt* mit dem Grund, solange clamd nicht antwortet, auch während er seine Signaturen lädt

Er ist nie *Gestört*: `/health` der API meldet weiter, dass sie läuft, deshalb halten weder Aspire noch Container Apps die API wegen ClamAV zurück oder starten sie neu. Auch eigene Health Checks erscheinen dort, wenn sie den Tag `CoworkeeServicesOptions.HealthCheckTag` haben, siehe [Einstellungen](settings.md#dienste).

Der [Systemstatus](../features/blazor-ui.md#systemstatus) hat eine Karte *Virenschutz* mit denselben Angaben: erreichbar oder nicht, Version, Signaturdatenbank und ihr Datum. ClamAV hat keine Weboberfläche, deshalb verlinken weder die Karte noch die Seite Dienste auf eine.

### Ein eigener Scanner

Registriere einen eigenen `IVirusScanner`; er ersetzt den Standard, egal ob er vor oder nach den Modulen registriert wird:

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
// oder in einem Modul; ersetzt, was registriert ist
context.Services.Replace(ServiceDescriptor.Singleton<IVirusScanner, CloudVirusScanner>());
```

Der Auth-Server prüft Registrierungsdokumente mit dem `IVirusScanner` seines eigenen Hosts, registriere deinen Scanner also auch im Auth-Host. `NotScanned` lässt eine Datei ungeprüft durch, `Failed` lehnt sie als nicht geprüft ab. Für andere Prüfungen des Inhalts nutzt du weiterhin `IAttachmentScanner` ([Datensatz-Anhänge](attachments.md#im-app-code), auch für die Dateien) und `IChatAttachmentScanner` ([Chat](chat.md)); sie laufen nach dem Virenscan.
