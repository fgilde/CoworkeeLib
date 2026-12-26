# Retention

`Coworkee.Retention` decides how long data is kept. Modules report the kinds of data that grow without end (audit trail, outbox, logs, deleted records, files, tokens). A nightly job deletes what is older than the days set for each kind. On the admin page *Retention* (`/cw/admin/retention`) you set the days and delete on demand.

New apps include the module (template, CLI and Studio option `retention`, on by default). To add it by hand:

```csharp
[DependsOn(typeof(CoworkeeRetentionModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

The module depends on the settings and background jobs modules and brings the table `cw.RetentionRuns` (last run per kind of data): **add a migration** when you add it to an existing app.

## Kinds of data

Every kind of data is deleted across all tenants. An update of the library never starts deleting on its own: everything that was kept forever before is kept forever until someone sets days. There are only two exceptions. The webhook delivery log keeps its 30 days, and expired access tokens and attachments of records deleted for good are removed after a day (they are of no use to anyone).

| Key | Module | Data | Age by | Default |
|---|---|---|---|---|
| `audit` | Retention | audit trail (`cw.AuditEntries`) | `OccurredAt` | never |
| `snapshots` | Retention | older revisions of versioned entities (`cw.EntitySnapshots`), the newest of each entity stays | `CreatedAt` | never |
| `outbox` | Retention | processed outbox messages, pending ones stay | `ProcessedAt` | never |
| `access-tokens` | Retention | expired anonymous tokens: temporary file links, export downloads | `ExpiresAt` | 1 day |
| `security-events` | Retention | the [security log](auditing.md#security-log) (`cw.SecurityEvents`) | `At` | 365 days |
| `request-log` | Auditing | the [request log](auditing.md#request-log) (`cw.RequestLog`) | `At` | 30 days |
| `soft-deleted` | Retention | every soft deleted type of the model, except files | `DeletedAt` | never |
| `inbox` | EventBus | processed integration events (`cw.InboxMessages`) | `ProcessedAt` | never |
| `ai-tool-calls` | Ai | tool call audit | `At` | never |
| `ai-sessions` | Ai | assistant conversations with their messages | `UpdatedAt` | never |
| `webhook-deliveries` | Webhooks | delivery log without pending deliveries | `CreatedAt` | `LogRetentionDays` (30) |
| `mail-log` | Mailing | sent, failed and skipped mails | `QueuedAt` | never |
| `notifications` | Notifications | in-app notifications | `CreatedAt` | never |
| `data-transfer-jobs` | OData | finished imports and exports with their files | `FinishedAt` | never |
| `orphaned-attachments` | Files | [record attachments](attachments.md) whose record is gone for good, with their blobs | `CreatedAt` | 1 day |
| `deleted-files` | Files | soft deleted files with their blobs, then empty soft deleted folders | `DeletedAt` | never |
| `backups` | Backup | database backups with their zip, the newest backup always stays | `CreatedAt` | never |
| `auth-tokens` | AuthServer | what OpenIddict's prune removes: tokens that are neither valid nor inactive, belong to an invalid authorization or expired; authorizations without tokens that are invalid or ad hoc | creation | never |

- `audit`: entity history and restore read the audit trail. Older changes can no longer be shown or undone.
- `snapshots`: the version history and restore of versioned entities (mail templates, for example) read them; older versions can no longer be shown or restored.
- `soft-deleted`: every concrete soft deleted type of the model is processed, one after the other, also below a root that is not soft deleted. A table-per-hierarchy type deletes exactly its own rows. Some types cannot be deleted: a foreign key still holds them (a soft deleted owner whose children stay), or EF cannot bulk delete them (table per type). The run reports these as an error and continues with the next type. Types registered with `AddRetentionOwnedType<T>()` and their derived types are left out.
- `access-tokens`: the tokens of temporary [file and attachment links](files.md#temporary-links) and export downloads (`cw.AccessTokens`). Without the Retention module expired tokens are deleted whenever another token is redeemed.
- `deleted-files`: a blob that cannot be deleted does not stop the run; it is logged and named in the error of the run (the row is gone already).
- `auth-tokens`: OpenIddict's prune deletes 1000 rows per statement. The count leaves out authorizations that only lose their last tokens in the same prune.
- `data-transfer-jobs`: an import whose job is gone can no longer be undone.

New apps of the template start with technical defaults in `src/MyApp.Api/appsettings.json`: `outbox`, `inbox` and `auth-tokens` 14 days, `data-transfer-jobs` 30 days.

## Settings

Each kind of data has the Global setting `Retention.{key}.Days` (empty or `0`: keep everything; at most 36500). The settings live on the admin page *Retention*, not in the settings tabs. The default comes from the module or from the configuration:

```json
{
  "Coworkee": {
    "Settings": {
      "Defaults": {
        "Retention.audit.Days": "365",
        "Retention.mail-log.Days": "90"
      }
    }
  }
}
```

The webhook module still reads `Coworkee:Webhooks:LogRetentionDays` as default of `Retention.webhook-deliveries.Days`. Hosts without the Retention module keep the previous daily cleanup of the webhook log. With the module, that cleanup does nothing and the nightly retention job deletes instead.

## The admin page

*Monitoring → Retention*, for users of the system tenant with `Retention.Manage` (administrators get it like every other permission). One row per kind of data:

- **Keep (days)**: empty keeps everything; while typing, *Affected now* counts what these days would delete. *Save* stores every changed row.
- **Last run**: when it ran, how many rows it deleted, and its error if there was one. A row that is running shows a progress bar. The page asks for the run state every 2 seconds (`?counts=false`, no counting) and counts again once the run is done.
- **Delete now** only works with the saved days: while a row has unsaved changes, the button is off (*Save first*). It shows the number of rows and asks for confirmation (*Delete 12,480 entries older than 365 days?*), then runs in a background job. The log and the table record who started it.

The section *Retention* of the system status page (`/cw/admin/system-status`) shows the last run and the errors of every kind of data.

| Endpoint | |
|---|---|
| `GET /api/v1/retention` | kinds of data with days, default (after the configuration), affected rows, last run; `?counts=false` leaves the counts out |
| `GET /api/v1/retention/{key}/count?days=N` | rows older than `N` days (1 to 36500) |
| `PUT /api/v1/retention` | `{ "audit": 365, "mail-log": null }` stores the days (at most 36500; `null` or `0` keeps everything) |
| `POST /api/v1/retention/{key}/run` | body `{ "days": N }` (1 to 36500): `202` and a background job, `409` while the key runs |

All of them need `Retention.Manage` and the system tenant (`403` with `retention.system_only` otherwise).

## Your own kind of data

Implement `IRetentionTarget` and register it; it appears on the page and in the nightly run.

```csharp
internal sealed class SensorReadingRetention(CoworkeeDbContext db) : IRetentionTarget
{
    public string Key => "sensor-readings";

    public string Title => "Sensor readings";   // English text, also the localization key

    public string? Description => "Raw readings of the devices; the daily sums stay.";

    public int? DefaultDays => null;            // null: keep everything until set

    public Task<long> CountAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        Older(before).LongCountAsync(cancellationToken);

    public Task<long> DeleteAsync(DateTimeOffset before, CancellationToken cancellationToken) =>
        Older(before).OrderBy(r => r.At).ExecuteDeleteInBatchesAsync(cancellationToken);

    private IQueryable<SensorReading> Older(DateTimeOffset before) =>
        db.Set<SensorReading>().IgnoreQueryFilters().Where(r => r.At < before);
}

services.AddRetentionTarget<SensorReadingRetention>();
```

- Delete across all tenants: `IgnoreQueryFilters()`.
- `ExecuteDeleteInBatchesAsync` (`Coworkee.Infrastructure.Persistence`) deletes 1000 rows per statement, so no statement locks a large table for long. Like every `ExecuteDelete` it skips the change tracker: no audit entry, no realtime message.
- Rows with a blob: delete the row first, then the blob.
- If your target cleans up a soft deleted type itself, exclude the type from `soft-deleted` with `services.AddRetentionOwnedType<T>()`.
- If a target deleted some rows but could not delete others, it throws `RetentionIncompleteException(deleted, message)`; the run records both.

## Job and limits

`coworkee-retention` runs at `Coworkee:Retention:Cron` (default `41 2 * * *`, UTC). It processes the kinds of data that have days set, one after the other, each in its own scope. An error is written to the run and does not stop the others.

If a run crashed with its process, it is given up after two hours and another run can take over. Every claim has its own token, so if the first run finishes late after all, it never releases the claim of the run that took over.

- Days apply system-wide; you cannot set different days per tenant.
- There is no archive: deleted data is gone.
- The job history of Hangfire and the instances of Elsa have their own expiry and are not on the page; unsent chat attachments keep their hourly cleanup.
