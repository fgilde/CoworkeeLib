# Import and export

Users bring rows in from CSV, Excel or JSON files and take them out again, without you writing a parser or an upload page. Every imported row runs through your own command, so permissions, the tenant, validation and the audit log apply exactly as when someone fills in the form.

## Opt in per entity set

An entity set can be imported once you register how a row becomes a command. Sets without a registration stay export-only.

```csharp
// create and update: the id is null for new rows and the found row's id for updates
services.AddODataImport("Brands",
    (Guid? id, AddEditBrandRequest row) => new AddEditBrandCommand(id, row),
    id => new DeleteBrandsCommand([id]));   // optional: makes the last import undoable

// create only
services.AddODataImport("Notes", (AddNoteRequest row) => new AddNoteCommand(row));
services.AddODataImport<AddNoteCommand>("Notes");   // the command itself is the row
```

The row type's public properties with simple types (text, numbers, dates, `Guid`, `bool`, enums) are the fields a column can be mapped to. A field's label comes from `[Display]`, `[DisplayName]` or `[Description]`, otherwise from its name ("MadeAt" reads "Made at"). `[Required]` and `required` mark fields the wizard asks for.

A `Guid` property such as `BrandId` next to a navigation `Brand` of another OData set is a reference: the file may contain the brand's name instead of its id. The name comes from the first of `Name`, `Title`, `DisplayName`, `Code` and `Key`, otherwise the first text property.

The registration takes a hint the wizard shows above the file and below the result, for what a user should know before importing (`ImportTargetDto.Hint`, translated through the library texts). It is computed per request, so it can depend on the configuration:

```csharp
services.AddODataImport<AddEditBrandRequest, Result<Guid>>("Brands",
    (id, row) => new AddEditBrandCommand(id, row),
    id => new DeleteBrandsCommand([id]),
    hint: (services, ct) => Task.FromResult<string?>("Logos are not imported; upload them on the brand page."));
```

The wizard and the admin page offer a set's import only to users who may send its command: a `[RequiresPermission]` on the command the users lack hides the import (a permission the handler checks itself does not, the rows then fail one by one).

### Users

The library registers the import of `Users` (`Identity.Users.Manage`), so *Import* sits on the users list and the set on the admin page. A row has these fields; only `Email` is required:

| Field | |
|---|---|
| `Email` | the e-mail address |
| `UserName` | defaults to the e-mail address |
| `FirstName`, `LastName`, `PhoneNumber` | |
| `Street`, `ZipCode`, `City`, `Country` | the postal address |
| `IsActive` | `true` unless the file says otherwise |
| `Groups` | group names separated by `,` or `;`; a path (`Customer A/Hamburg`) where a name is not unique |
| `Roles` | role names separated by `,` or `;` |

```csv
Email;FirstName;LastName;City;Groups;Roles
anna@example.com;Anna;Berg;Hamburg;Customer A/Hamburg;Dispatcher
ben@example.com;Ben;Krause;Bremen;Sales;Dispatcher, Auditor
```

- **Matching**: *Find rows by* `Email` or `UserName` (or any other field); both match regardless of case. E-mail addresses and user names are unique in the whole installation, so a row whose address belongs to a user of another tenant fails instead of creating a second account; that user is never changed.
- **Updates** never change the e-mail address (the row fails), keep columns that are not mapped and only add groups and roles: a membership or role the file does not mention stays.
- **Passwords** are not imported. A new active user gets the invitation mail to choose his password, when a mail server is set up; otherwise the wizard says so before and after the import, and the administrator sets the passwords or sends a reset later. Inactive users and dry runs mail nobody.
- **Permissions** are those of *New user* and the user's page: roles and groups the importer may not hand out (an administrator role, a role with permissions he does not hold, groups outside his reach) and users he may not manage fail as rows and write nothing. New users land in the importer's tenant and get the [default roles and group](../features/identity.md#owners-default-group-and-default-role).
- **Undo** deletes the users the last import created, with their personal data, like *Delete user*; updated users keep their new values.

![The columns step of a user import: Email, names, city, groups and roles matched to their fields](../assets/screenshots/import-users-columns-light.webp){ .shot loading=lazy }

![The result of the import without a mail server: two new users and the hint that they get no invitation, dark (Code)](../assets/screenshots/import-users-result-dark.webp){ .shot loading=lazy }

Roles have no import: a role is a set of permissions, which a file cannot express safely.

## The wizard

`CoworkeeDataTable` shows an *Import* button with `Importable="true"`. It opens a side sheet in four steps:

1. **File**: CSV, TSV, TXT, Excel (`.xlsx`) or JSON up to 20 MB. For text files the wizard detects encoding (byte order mark, otherwise UTF-8 or Windows-1252), separator and whether the first row is a header, and you can correct each of them.
2. **Columns**: every column gets a suggested field, matched by name, label or the label in the user's language. You choose *add new rows*, *update existing rows* or *update or add*; the last two need a key column, for example the id or the name. For text files you set the language of numbers and dates (`1.234,50` and `15.01.2026` in `de-DE`). A mapping can be saved under a name per entity set and loaded again for the next file of the same supplier.
3. **Check**: the first 200 rows run through conversion, key lookup and the FluentValidation validators of the commands, without writing anything. You see what each row would do and why a row fails.
4. **Import**: a *dry run* checks every row in the background, then *Import* writes them. Both run as a background job; the progress arrives live over the user's realtime topic. Failed rows can be downloaded as CSV with an extra *Error* column, fixed and imported again. *Undo import* deletes the rows the user's last import of that set created (updated rows keep their new values).

With [document extraction](../modules/extraction.md#importing-from-pdfs-and-pictures) the first step also takes PDFs and pictures, for users with `Extraction.Run` while an AI model is configured: the AI reads the records of the document (a delivery note, a price list, a scanned table) with the fields of the entity set as schema, they become the rows with the fields' labels as column names, and the wizard goes on with the columns step as for a CSV file. `ImportTargetDto.DocumentExtensions` lists the extensions the user may upload; it is `null` without the module.

Updates start from the stored row: columns you did not map keep their values.

**Computed fields.** Under *Computed fields* in the columns step a field gets a formula over the cells of the row instead of a column, in the [formula language](../modules/dynamic-entities.md#formulas) (the package `Coworkee.Formulas`, no dynamic entities needed): `round({Price} * 1.19, 2)`, `{First} & ' ' & {Last}`, `if({Qty} > 0, {Qty}, 1)`. A cell is named by the letters and digits of its header (`Unit price (EUR)` is `{UnitpriceEUR}`) or by its place (`{Column1}`, `{Column2}`, ...). A cell that reads as a number (in the file's language for text files) is a number, else a text; a code with a leading zero (`007`) stays a text. The result goes through the same conversion as a column value, so a failing formula fails its row with the field's name. The formula input is the [formula editor](../modules/dynamic-entities.md#formulas): it completes the cell names after `{` and the functions, checks the names and opens the field explorer. A field is filled either by a column or by a formula. `ImportSettings.Expressions` (a list of `MappingRule(Target, Formula)`) carries them; a saved mapping keeps them beside the columns (stored in its column JSON under `=<Field>`, so profiles saved before stay as they are).

Values are read like this:

| Type | Accepted |
|---|---|
| Numbers | in the chosen language for text files, invariant for Excel and JSON; whole numbers refuse fractions |
| Dates | ISO first (`2026-01-15`), then the chosen language |
| Booleans | `true/false`, `yes/no`, `y/n`, `1/0`, `x`, `on/off` and *yes*/*no* in the user's language |
| Enums | name, number, label (`[Display]`/`[Description]`) or its translation |
| References | id or display text, only rows the user may read |

## Admin page

*Administration → System → Import and export* (`/admin/data-transfer`, permission `DataTransfer.Use`) is the place for sets without a list page of their own and for whole sets. On top it says what can be done here, then come tiles for every set the user may read, grouped: *System* for the library's sets (users, groups, ...), then the app's sets by the navigation group of their list page (*Logistics*), the rest under *App data*, each group alphabetical. A search field narrows the tiles. Each tile shows the set's title ([its display name, else its name in words](../modules/pdf.md#values-and-names)) and its icon from the navigation, the badges *Import* and *Export* and these buttons:

- **Import…** (sets with an import the user may run) opens the import wizard.
- **Export…** opens a dialog: file format (*PDF*, *Word* and *HTML* with the document templates and then the template), the columns (all by default), an optional file name, then *Export* runs the export with progress. *Schedule…* (with `DataTransfer.ExportSchedules`) opens the schedule dialog with format, columns and file name filled in. For filters and sorting, export from the list itself.
- **Open list** goes to the set's list page, when the navigation has one.

![The admin page: what can be done here, the search and the tiles of the System group with their badges and buttons](../assets/screenshots/data-transfer-light.webp){ .shot loading=lazy }

![The same page in the dark Midnight theme](../assets/screenshots/data-transfer-dark.webp){ .shot loading=lazy }

![The export dialog of the products: Word as format, a file name, eleven of seventeen columns, *Schedule…* next to *Export* (Forest)](../assets/screenshots/data-transfer-export-dialog-light.webp){ .shot loading=lazy }

Below the tiles the user's imports and exports are listed with their progress, the result files, the failed rows and the undo. Without any readable set the page says that an administrator can give the permission. `GET /api/v1/data/sets` returns the tiles (`DataTransferSetDto`: set, `Title`, `System`, `CanImport`, the fields), `IDataTransferApi.GetSetsAsync` in the client.

## Export

The export menu of a table writes the current view: search, facets, column filters, sort and the visible columns. Excel, CSV, JSON and, with the [document templates](../modules/pdf.md), PDF, Word and HTML come from the server:

```http
GET /api/v1/data/Products/export?format=csv&columns=Name,Rate&$filter=Rate gt 10&$orderby=Name
```

The query takes the list's `$filter`, `$search` and `$orderby` and these parameters of its own:

| Parameter | |
|---|---|
| `format` | `xlsx` (the default, also for an unknown value), `csv` or `json`. Excel has a bold, frozen header row with filters; CSV writes dates as ISO 8601 and numbers invariant; JSON writes enums by name. `pdf`, `docx` and `html` render the rows with a [list template](../modules/pdf.md#list-templates) of the tenant; without the module (or, for `pdf`, without a PDF renderer) they answer `400`. |
| `columns` | the fields in order, comma-separated, each with an optional header after a colon: `columns=Name:Product,Rate:Rate (%),Category`. CSV and Excel head the column with it, JSON keeps the field names as keys; without a header the field name heads it. A backslash escapes a comma or colon in a header (`Weight:Weight\, kg`); `ExportColumns.Format` and `ExportColumns.Parse` (`Coworkee.Contracts.Data`) write and read the value. Fields match regardless of case; unknown fields and fields the user may not read are left out. Without `columns` the export has every column of the set: its own properties of simple types and the [computed properties](odata.md#computed-properties) with `Exported`. |
| `route` | the OData route whose names the query uses, e.g. `route=rt/odata` for a route added with `AddCoworkeeODataRoute` (camel case, aliases such as `creationTime`): `$filter`, `$orderby` and `columns` are read in its names, and the columns are named as the route names them. Without it the names of `/odata`; an unknown route answers `400`. The set's permission, hidden and protected properties, row filters and groups apply as on the route. |
| `template` | with `format=pdf`, `docx` or `html` the key of the list template (`template=Catalog.PriceList`); without it the library's `Data.List` |
| `fileName` | the name of the file without or with the extension of the format (`fileName=Products of the week`); characters a file name cannot hold are dropped, at most 200 are kept. Without it the set's name. |

Mailed and scheduled exports keep all of them with their query; the stream takes them too.

Up to `Coworkee:OData:BackgroundExportRows` rows (default 10 000) the file comes right back. Larger exports answer `202 Accepted` with a job; the user gets a notice with a *Download* button when the file is ready. `Coworkee:OData:MaxExportRows` (default 100 000) caps every export: further rows are not written. Permissions, entity filters and hidden properties apply as in the list.

### Progress stream and one-time download

`GET /api/v1/data/{set}/export/stream` takes the same query and answers `application/x-ndjson`, one `DataExportProgress` per line: `counting`, `reading` (0-80 %, every 500 rows), `writing`, then `ready` with `url` (`api/v1/data/downloads/{token}`, relative to the API), `fileName` and `jobId`, or `failed` with a message, or `cancelled`. Every line carries the `jobId`, and the first one (`counting`) is sent at once, so a client can cancel before anything else arrives; `reading` and `writing` lines also carry `rows` (read so far) and `total` (rows of the export).

The link needs no sign-in, so a native `<a download>` works; it opens the file once and only for five minutes (`IAccessTokens`, see [files](../modules/files.md#temporary-links)). The export runs without the request's cancellation: when the client leaves before `ready`, it is written all the same and mailed to the user. Either way the user's job list keeps the file. `IDataTransferApi.StreamExportAsync` reads the lines in the Blazor client.

More rows than `BackgroundExportRows` go to the export job, and the stream follows it with the same `jobId`: the job saves its progress every second (`Total` and `Processed` of the job), which the stream sends as `reading` and `writing` lines, and when the file is written the stream ends with `ready` and the one-time link, or with `failed` or `cancelled`. When the client leaves meanwhile, the job mails the file to the export's owner once it is written (`DataTransferJob.MailOwner`), or the stream does when the job was done already; nobody else gets it. Servers before 0.0.1.50 ended such a stream with `queued`.

The export menu of `CoworkeeDataTable` uses the stream for Excel, CSV and JSON: a dialog shows the phase, the rows (*500 of 2000 rows*) and the percent, and saves the file through the one-time link when it is ready (`FileDownloader.DownloadUrlAsync`, named `ExportFileName` plus the extension). *Cancel* cancels the export on the server; pressed before the first line arrived, it waits for the job id that line carries. `429` (too many exports), `400` (invalid query), a `failed` line (its message, for example *The export took too long.*) and a lost connection are shown as errors. `ExportProgressDialog.ShowAsync(dialogs, title, set, query, fileName)` runs the same dialog for own buttons; `ExportQueries.Of` builds the query.

### Cancelling an export

`POST /api/v1/data/jobs/{id}/cancel` (`IDataTransferApi.CancelJobAsync`) cancels a running or queued export of the user: the job becomes `Cancelled`, which frees its slot of `MaxConcurrentExports` at once, and the export stops without a file and without mail; the stream ends with a `cancelled` line. The job row is the source of truth: the instance that takes the request stops the export at once, another instance running it notices within two seconds, and a queued export never starts. A finished job comes back unchanged; another user's job answers `404`, like `GET /api/v1/data/jobs/{id}`.

### Limits and stale exports

A user has at most `Coworkee:OData:MaxConcurrentExports` (default 2) exports running or queued; another stream, background export (`GET .../export` above `BackgroundExportRows`) or mailed export answers `429`. The check and the new job happen under a lock per user, so parallel requests cannot pass it together. A streamed export is cancelled after `Coworkee:OData:ExportTimeout` (default 30 minutes) and its job fails. Exports running longer than that plus five minutes since they started (`StartedAt`; a server stopped while writing them) and exports queued for a day without starting fail: the job `coworkee-stale-exports` sweeps them every five minutes, and a user's own ones also when he starts the next export, so none stays running for ever. Time in the queue does not count towards the timeout.

Every change of an export's status applies only from the status it is expected in (`Status` is a concurrency token): running to queued (the handoff of a large stream), queued to running, running to completed or failed, and running or queued to cancelled; the stale sweep fails each job on its own the same way. When a change loses, the export follows what happened first: after a cancel it ends quietly (the stream with `cancelled`), after the sweep it ends failed, and in both cases nothing is handed to the queue, written or mailed. A finished status is never overwritten, and an export job runs only a job that is still queued. The export job mails only after its completed status is saved; when that mail fails, the job stays completed with a message saying so.

### Mailed and scheduled exports

`POST /api/v1/data/{set}/export/mail` with `MailExportRequest(Query, Recipients, FileName)` writes the export as a background job and mails it to the user and the recipients (`202` with the job). Recipients other than the user need `DataTransfer.ExportSchedules`; at most 20 recipients, each a plain e-mail address, else `400`.

Scheduled exports (`DataTransfer.ExportSchedules` plus the set's own permission) mail a list on a schedule: `ExportSchedule` (table `cw.ExportSchedules`) keeps the set, the query string verbatim (`$filter`, `$search`, `$orderby`, `columns`, `format`), a name, a file name, further recipients, the selected groups and a `ReportSchedule`: daily, weekly on a weekday or monthly on a day or on the first to fourth or last weekday (`Week`), every n-th period (`Every`), at a time of a time zone. The job `coworkee-export-schedules` (every five minutes) runs each due schedule as its owner, so the owner's permissions, row filters and groups decide what the file holds; each run is a job of the owner with the file, and errors stay on the schedule (`LastError`). A run sends nothing once the owner is deactivated or has lost `DataTransfer.ExportSchedules` or the set's permission; the reason is the schedule's `LastError`. A schedule or background export saved with selected groups lists only those the owner still has access to; when none is left it fails instead of listing every group.

| Call | Purpose |
|---|---|
| `GET /api/v1/data/export-schedules?entitySet=` | the user's schedules |
| `POST /api/v1/data/export-schedules`, `PUT .../{id}` | create or change one (`SaveExportScheduleRequest`); the query passes the set's query guard at once (readable properties, navigations, no parameter aliases): 403 or 400 |
| `DELETE /api/v1/data/export-schedules/{id}` | delete one |
| `POST /api/v1/data/export-schedules/{id}/run` | send it now; the schedule stays |

The export menu of a table offers *Schedule export* to holders of the permission; the page *Scheduled exports* (`/data/export-schedules`, key `export-schedules`) lists them with *Send now*, edit and delete. The mail is the template `Data.Export` (Mailing module, 23 languages); files above 10 MB are not attached, the mail then points to the app. Without the Mailing module nothing is mailed (`IExportMailer`). With the document templates the dialog offers *PDF*, *Word* and *HTML* as file format and then the *Template*; the template stays in the query string (`format=docx&template=...`), and a schedule as PDF cannot be saved while no PDF renderer is configured. App values such as a currency stay in the query string; the app reads them itself.

## Personal data

The [personal data export](../security/privacy.md) has a section `dataTransfers`: the user's jobs (files listed with name and size, not included), his scheduled exports and the schedules of others that mail him. Erasing the user deletes his jobs with their files (a running export stops) and his schedules, and removes his address from the recipients of the other schedules of his tenant.

## HTTP API

| Call | Purpose |
|---|---|
| `GET /api/v1/data/sets` | the sets the user may read, with `CanImport` and their fields (the admin page) |
| `GET /api/v1/data/imports`, `GET /api/v1/data/{set}/import` | the importable sets with their fields, one of them |
| `POST /api/v1/data/{set}/import/file` | upload (multipart, field `file`), answers the detected columns |
| `POST /api/v1/data/imports/{id}/sheet` | read the upload again with another separator, encoding or header |
| `POST /api/v1/data/imports/{id}/preview` | check the first rows with `ImportSettings` |
| `POST /api/v1/data/imports/{id}/start` | run the import or a dry run (`dryRun: true`) as a job |
| `POST /api/v1/data/imports/{id}/undo` | undo the last import |
| `GET/POST /api/v1/data/{set}/import/profiles`, `DELETE /api/v1/data/import-profiles/{id}` | saved mappings |
| `GET /api/v1/data/jobs?entitySet=`, `GET /api/v1/data/jobs/{id}`, `GET /api/v1/data/jobs/{id}/file` | the user's jobs and their files |
| `GET /api/v1/data/{set}/export` | the export: the file, or `202` with the job above `BackgroundExportRows` |
| `GET /api/v1/data/{set}/export/stream`, `GET /api/v1/data/downloads/{token}` | export with progress lines, its one-time download (no sign-in) |
| `POST /api/v1/data/jobs/{id}/cancel` | cancel a running or queued export of the user (no file, no mail, the slot is free) |
| `POST /api/v1/data/{set}/export/mail` | export as job, mailed |
| `/api/v1/data/export-schedules` | scheduled exports, see [above](#mailed-and-scheduled-exports) |
| `POST /api/v1/data/{set}/import` | one-step import of earlier versions: columns named like the fields, new rows only |

**Status:** uploads and result files are kept in the job row in the database, which suits files of a few MB. Key and reference lookups run one query per row and new text. Undo deletes created rows only.
