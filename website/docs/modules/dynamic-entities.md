# Dynamic entities

With `Coworkee.DynamicEntities` (server) and `Coworkee.Client.Blazor.DynamicEntities` (client), administrators define new kinds of records while the app runs: customers, moves, cases, devices. They do this in a **schema** with groups and typed properties. Once published, a schema is an entity set like one written in C#. It has:

- its own table, permissions, tenants and audit trail
- OData with filters, sorting, facets and export, plus import and realtime
- a list page, an edit dialog and a page per record

Schemas have versions, and records keep the version they were saved with. A record can also **belong to** another one, as a move belongs to its customer. The owner's page then shows what belongs to it.

Use it for data that the app's users shape themselves and that would otherwise have to wait for a release. Data with logic of its own (workflows, calculations in code, integrations) is better kept in compiled entities. Both can exist side by side, and code can read and write dynamic records through [a typed API](#developer-api).

![The schemas of an app: title, key, entity set, version, records, from code](../assets/screenshots/dynamic-entities-schemas-light.webp){ .shot loading=lazy }

## Turning it on

- **New app:** `coworkee new MyApp --dynamic-entities`. It needs the [files](files.md), which are on by default; *Everything* includes it. With samples (the default), the app also gets the [demo schemas](#the-demo-content).
- **Existing app:** `coworkee add files dynamicEntities`, or `coworkee add dynamicEntities` if the files are already on. This adds the packages, the module, the client registration, the router assembly and the migration `AddDynamicEntities`.
- **By hand:**

```csharp
// API and migrations: tables, endpoints, permissions, the runtime that turns published schemas into entity sets
[DependsOn(typeof(CoworkeeDynamicEntitiesModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

```csharp
// WebAssembly client: lists under /data/{Set}, the record pages, the schema admin pages, navigation entries
builder.Services.AddCoworkeeDynamicEntities(baseAddress);
```

Add `typeof(Coworkee.Client.Blazor.DynamicEntities.DynamicEntitiesClientExtensions).Assembly` to the router's assemblies (in `Routes.razor` and in `AddAdditionalAssemblies` of the web host). Then create a migration. It adds the core tables `cw.DynamicSchemas`, `cw.DynamicSchemaVersions`, `cw.DynamicEntityStates`, `cw.DynamicSchemaJobs`, `cw.DynamicValueLists`, `cw.DynamicListValues` and `cw.DynamicConstants`. The tables of the records are not part of migrations: they are created and changed in the database schema `dyn` when a schema is published.

## Schemas, properties and groups

*Administration → System → Schemas* (`DynamicEntities.Schemas.Manage`, host only) lists the schemas with title, key, entity set, version and number of records. A chip marks drafts, archived schemas and schemas from code. Here you create, import, export, archive and restore schemas, and delete archived ones for good.

Schemas are defined once per installation; their records belong to each tenant. "Host only" applies to the API as well: every request on schemas, value lists, constants, reference pictures and mappings (`[HostOnly]`) answers `403 auth.host_only` to users of other tenants, including their administrators.

*New schema* only asks for the title. The key is derived from it as a name in PascalCase (`Moving customer` → `MovingCustomer`, umlauts as ae/oe/ue), and the entity set as the plural of the key (`MovingCustomers`). You can change both in the dialog before the schema is created. The entity set can still be changed while the schema is a draft.

![New schema: the title, with the key and the list name derived from it](../assets/screenshots/dynamic-entities-new-schema-light.webp){ .shot loading=lazy }

A schema has:

- a **key** (`Move`), which is also the name of its record type and of its permissions
- an **entity set** (`Moves`), the OData set and the address `/data/Moves`
- titles per language and an icon
- a display template (`{{Number}} - {{Customer.Name}}`), the text that stands for a record in references, lookups and titles
- a grouping style for the edit dialog and the record page: one line, tabs or dock panels
- a permission mode and, if needed, the tenants it is limited to
- a setting for whether it appears in the navigation

![The editor of a schema from code: the notice, the state bar, groups with their properties](../assets/screenshots/dynamic-entities-editor-light.webp){ .shot loading=lazy }

Properties are arranged in groups; you can drag them within a group and from one to another. For each property you can set:

- name (fixed once published), type, titles and descriptions per language, group
- required (blocks saving or only warns), default value, unique, indexed
- minimum, maximum, length, pattern
- whether it is shown in the list and in the dialog, facet (off, values, range), searchable
- sensitive (masked in the audit trail), an optional read and write permission
- a [formula](#formulas) that computes the value

![The property dialog: name, type, titles, rules](../assets/screenshots/dynamic-entities-property-dark.webp){ .shot loading=lazy }

| Type | Member of the record type | Column |
|---|---|---|
| Text | `string` | text, 450 characters (`MaxLength` limits values, not the column) |
| LongText | `string` | text without limit |
| Email, Url, Phone | `string` | 320, 2,000 and 50 characters, the format is checked |
| Choice | `string` | 100 characters; the choices and their titles per language live in the schema |
| Number | `decimal?` | decimal (28, 8) |
| Integer | `long?` | bigint |
| Money | `decimal?` amount and `string` `<Name>Currency` | decimal (28, 8) and 3 characters |
| Date | `DateOnly?` | date |
| DateTime | `DateTimeOffset?` | timestamp with time zone |
| Boolean | `bool?` | boolean |
| Reference | `Guid?` `<Name>Id`, plus the navigation `<Name>` when the target is a schema | uuid; none for "belongs to" (the key is `OwnerId`) |
| ValueList | `Guid?`, the id of the [value](#value-lists) | uuid |
| TimeSeries | `string`, JSON `{"2026-01": 1200}` ([time series](#time-series)) | text without limit |
| Files | none | none |

Every column is nullable, because required values, ranges and patterns are rules of the record's version and not of the database. A renamed property keeps its column. If a property gets a new type, a new column is added (`<Name>_2`), and the publish can convert the values.

## Versions

Changes are first stored in a **draft**. The state bar says whether there are any, whether only cosmetic changes went live, or whether the draft has to be published.

- **Cosmetic changes** (titles, descriptions, order, groups, display options) change the current version at once. They create no new type and no new columns.
- **Publish** first shows a preview. It lists the changes by kind, the new columns, the number of records and any problems that block the publish, such as duplicates for a property that is now *unique*. For each property with a new type it shows how many values can be converted, with samples of those that cannot; the switch *Convert values* turns the conversion on. Publishing then writes the next version and changes the table in one transaction. Every replica gets the new entity set without a restart, and open lists of the set show the new columns within seconds.
- **Records keep their version.** A record saved with version 1 opens with the properties of version 1 until it is **raised**. For this, the record page has *Raise version* with a preview of what changes. A record that belongs to another one is raised together with its owner, and so is everything below a record. If the new version refuses a record, for example because a new required value is missing, the record stays on its version and says why.
- The **Versions** tab shows every version with author, time and note, compared with the one before.
- **Remove unused columns** (menu) drops the columns that no version in use needs any more, because their property was removed and no record has an old version. It asks for confirmation and runs as a job.
- **Archive** hides a schema and its records from users; *Restore* brings both back.
- **Delete for good** (menu, or the notice of an archived schema) removes an archived schema with the records of every tenant, see [below](#deleting-a-schema-for-good).

![The publish preview: changes, new columns, records](../assets/screenshots/dynamic-entities-publish-light.webp){ .shot loading=lazy }

![Versions compared with the one before](../assets/screenshots/dynamic-entities-versions-dark.webp){ .shot loading=lazy }

Raising records, converting values and removing columns run as jobs (`cw.DynamicSchemaJobs`), which you find in the *Jobs* tab of the schema.

### Deleting a schema for good

The dialog counts the records, their files and the records that belong to them. It offers *Export definition* first (definition and versions; you export the records from the list) and asks you to type the key again.

If something still needs the schema, the dialog lists it instead:

- another schema that refers to it, in any version or in its draft
- a mapping or an API binding that names its list
- the code of the app that declares it
- a job on its records that is waiting or running

The deletion runs as a job (the *Jobs* tab, kind *Delete for good*). In one transaction it removes the table, the files, the versions, the documents waiting for an import, the reference pictures, the data filters and scheduled exports of its list and the grants of its permissions. It writes an audit entry with the counts for each tenant that lost records or files, and for the tenant that deleted the schema. The audit trail of the schema and its records stays. Lists and navigation update at once in every client.

REST: `GET /api/v1/dynamic-schemas/{key}/deletion` and `DELETE /api/v1/dynamic-schemas/{key}?confirm={key}` (the answer is the job), both with `DynamicEntities.Schemas.Manage`. If a module of yours stores the name of an entity set, register an `IEntitySetUsage` (Coworkee.OData), so that the set is not deleted while the module still uses it.

![Delete for good: the number of records to be deleted and the mapping that still needs the schema](../assets/screenshots/dynamic-entities-delete-schema-light.webp){ .shot loading=lazy }

## References and "belongs to"

A Reference property points to a schema or to a compiled entity set that is registered for OData (users, for instance). In the edit dialog you search for the target by its title; lists show the title. If the target is a schema, the record type has a navigation property, so `$expand=Customer` and `{{Customer.Name}}` in a display template work. If the target is a compiled set, only the key is stored, and the title is looked up (`GET /api/v1/dynamic/lookup/{target}`).

You can mark one reference of a schema as **belongs to**. This has the following effects:

- The owner's page shows a tab for each schema that belongs to it. The tab has the normal table, filtered to this owner, and records created there get the owner set.
- Deleting the owner also deletes (softly) what belongs to it, at every level.
- A child always has the version that goes with its owner: raising the owner raises its children.
- With the permission mode **Owner**, the child schema has no permissions of its own. Whoever sees an owner sees its children, Edit on the owner allows editing them, and the data filters of the owner apply.

Schemas that refer to the record with a plain reference get a tab too. Its title consists of the set and the property (*Moves (Helper)*).

![A customer with its moves in a tab, and Raise version](../assets/screenshots/dynamic-entities-detail-light.webp){ .shot loading=lazy }

## Value lists

A **value list** is a set of values that users choose from in a property and that formulas can read: countries with their VAT rate, move types with a price per m³, cost centres. *Administration → System → Value lists* (`DynamicEntities.Schemas.Manage`, host only) has two tabs: one for the lists with their values and one for the [constants](#constants).

- A list has a **key** (`Countries`: a capital letter, then letters and digits), titles per language and **attributes**. Properties refer to the list by its key, which never changes. An attribute has a name and a type (text, number, date, yes/no) and can have a different value per period. It can be marked as *match key*, which identifies a value in later imports, and can have a *target property*.
- A **value** has a label (the name that imports and the API use), titles per language, aliases (other names by which an import finds it), a validity period and an order. For each attribute it has one value, or one per period (*from*, *to*, both optional).
- A property of type **ValueList** refers to a list. The record stores the id of the value and shows its title. The dialog offers the values that are valid today, plus the one the record already has. A newly chosen value must be valid on the day of the save; a value that has expired since stays on the record.
- **Target property:** when a save gives a record a different value of the list, the attribute's value for today is copied into this property, unless the same save changes the property itself. For example, the VAT rate of the chosen country goes into the record's own `VatRate`, which users can then change.
- Lists, values and constants are defined once per installation, like schemas. Users who can see a schema also get the values of the lists it uses (labels and titles, but no attributes). Facets and lists show the titles.
- You cannot delete a list or a value while schemas use it, nor an attribute or a constant that a formula reads (`dynamic.in_use`). Every change reaches open pages at once.

![The value lists: Packaging with a price per period beside the move types from code](../assets/screenshots/dynamic-entities-value-lists-light.webp){ .shot loading=lazy }

![A value of a list: titles, aliases and its price per period](../assets/screenshots/dynamic-entities-list-value-dark.webp){ .shot loading=lazy }

REST: `GET|POST /api/v1/dynamic-value-lists`, `PUT|DELETE /api/v1/dynamic-value-lists/{key}`, `GET|POST .../{key}/values`, `PUT|DELETE .../{key}/values/{id}` (`PUT` with `?concurrencyToken=`).

### Constants

A **constant** is a named value per period that formulas read with `const("Rate")`: a VAT rate, a fuel surcharge, a minimum price. Its periods (*from*, *to*, and a number, a text, a date or true/false) define which value applies on which day. The name consists of a capital letter followed by letters, digits and `_`, such as `VatRate` or `WAY2OFD_URL`, and cannot be changed later. REST: `GET|POST /api/v1/dynamic-constants`, `PUT|DELETE /api/v1/dynamic-constants/{id}`.

Constants also work in the addresses of [external APIs](external-apis.md#connections): `{{Name}}` stands for the value that applies today, if no setting has that name.

## Formulas

A property with a **formula** is computed from other values before every save. Users cannot change it, and it is never required. A request may send the current value, but any other value is refused with `dynamic.read_only`. The edit dialog shows the result while the user types (`POST /api/v1/dynamic/{set}/compute`, the same code as for the save), and the property dialog checks a formula while you type it.

![The edit dialog computes Estimate and Gross estimate while the user types: volume, packaging and boxes](../assets/screenshots/dynamic-entities-formula-dark.webp){ .shot loading=lazy }

```text
{Volume} * {Type.Rate}                                  a property, an attribute of the value list value
round({Volume} * const("Rate"), 2)                      a constant valid on the day of computation
if({Status} = "Done", {Price}, 0)
{Customer.Name} & " (" & {Number} & ")"                 a property of the referenced record
{owner.Discount}                                         a property of the record it belongs to
sum(children("Positions").Amount)                        the records that belong to this one
on({Date}, const("Rate"))                                the constant valid on the record's date
```

**Writing formulas.** The same editor, `FormulaField`, is used wherever you enter a formula: in the property dialog, in mappings, in computed import fields and in external API bindings.

- **Completion.** After `{` it lists the names the formula may read, with their types. A reference continues with its members (up to three steps, `{Customer.Country.Code}`), a collection inserts `children("Items")`, and the property dialog also offers `owner.` and the sets under the schema. When you type a word, it lists the functions with their signatures and descriptions; inside `children("` it lists the sets. Choose with ↑↓, insert with Enter or Tab, close with Esc; Ctrl+Space opens the list anywhere.
- **Checks.** The formula is checked while you type. For a name or function that does not exist, the editor suggests the nearest one (`{Volme} does not exist. Did you mean {Volume}?`). For a function with the wrong number of values it shows the signature.
- **Field explorer.** The tree button at the end of the input opens the **field explorer**, which shows the fields as a searchable tree. In a mapping it is also the panel beside the rules. A click inserts the field at the cursor of the formula you last edited.
- **Permissions.** The names come from the server and contain only what the user may read (`GET /api/v1/data/{set}/formula-fields`). Properties whose read permission the user lacks and sets the user may not read are not offered.

![The formula editor: after { the fields of the source with their types, a reference opens to its members](../assets/screenshots/dynamic-entities-formula-editor-light.webp){ .shot loading=lazy }

**How formulas are computed.**

- **Values:** numbers, texts, dates, yes/no, empty. You can use arithmetic (`+ - * /`), comparisons (`= != < <= > >=`), `and`, `or`, `not`, and `&` to join texts. If a value in arithmetic or in a comparison such as "less than" is empty, the result is empty; `=` and `!=` treat empty as a value.
- **Functions:** `if`, `coalesce`, `min`, `max`, `sum`, `avg`, `count`, `abs`, `round`, `floor`, `ceiling`, `today`, `date`, `year`, `month`, `day`, `addDays`, `addMonths`, `days`, `months`, `len`, `upper`, `lower`, `const("Name")`, `on(date, expression)`, `children("Set").Property`.
- **Paths:** `{Property}`, `{Reference.Property}` (up to four steps), `{ValueList.Attribute}`, `{owner.Property}`. A formula may read other computed properties. They are computed in the order this requires, and a cycle is refused when the schema is published.
- **Day of computation:** constants and attributes with periods use the value for the day on which the record is computed (when it is saved or recomputed). Inside a [time series](#time-series) that is the month, and with `on(date, ...)` the date you give.
- **Errors:** if a formula cannot be computed (division by zero, a text where a number belongs), the save is refused with `dynamic.formula_error` at its property. Nothing is stored half computed.
- **Permissions:** a formula may read a property with a read permission only if the computed property has the same read permission or is sensitive. A schema cannot read restricted members of another schema. Otherwise the publish is refused.
- **What else is computed:** when a record is saved, its owners are computed too, up the chain, if they summarize its set with `children(...)`. Then come the records below each changed owner that read `owner.`.
- **Recompute:** if a referenced record (`{Customer.Name}`), a value list or a constant changes, stored values do not change on their own. For a value list or a constant, the server queues a **recompute** of the schemas that read it. *Compute formulas again* in the schema menu (`POST /api/v1/dynamic-schemas/{key}/recompute`) starts one by hand. The recompute runs as a job (the schema's *Jobs* tab) over the records of every tenant. It saves each changed record with an audit entry and a realtime message. Records it could not compute are counted and keep their values.
- **Raise:** when a record is raised to a version with new formulas, they are computed; the preview lists them as *Computed*.

`Coworkee.Formulas` contains the language as a package without dependencies (`Formula.Parse(text).Evaluate(context, FormulaScope.On(today))`). Use it if other code of your app needs the same expressions.

## Time series

A **TimeSeries** property holds a number per month between two dates. *From* and *To* each name a date of the record (`Start`) or of the record it belongs to (`owner.Start`); the period can have up to 600 months. The edit dialog shows a field per month and the total. Months outside the period are refused, and as long as one of the dates is missing there are no months.

- Lists and formulas use the **aggregate** you choose for the property: the sum, the average or the value of the last month (`{Revenue}` in a formula).
- A time series can have a formula itself. It is computed for each month, with that month as the day of computation. `{Hours} * const("Rate")` therefore uses the rate of each month, and `{Planned}` in it is the value of another series for the same month.
- The value is stored as JSON in one column (`{"2026-01": 1200, "2026-02": 950}`), so the aggregate cannot be sorted or filtered in lists.

![A customer contract: planned revenue per month from Customer since to Contract until, with its sum](../assets/screenshots/dynamic-entities-time-series-light.webp){ .shot loading=lazy }

## Records

Every published schema gets:

- a list under `/data/{Set}` (`CoworkeeDataTable`) with the columns you chose for the list, search in the searchable texts, facets, sorting, export and import
- a dialog to create and edit records
- a page per record (`/data/{Set}/{id}`), with the groups as tabs, line or dock panels and a tab for each set that belongs to the record or refers to it; the open tab is in the address (`?tab=`)

Lists and pages update when someone else changes a record.

![The list of the demo customers](../assets/screenshots/dynamic-entities-list-light.webp){ .shot loading=lazy }

![The edit dialog of a customer with the groups as tabs](../assets/screenshots/dynamic-entities-dialog-light.webp){ .shot loading=lazy }

The record page can have more tabs and actions:

- a tab per Files property with its attachments (upload, preview, delete; changes need Edit)
- a *History* tab with every change, from which you can restore an earlier state (needs the schema's *History* setting and `Audit.View`)
- *Download as…* with the document templates of the set (needs the schema's *Documents* setting and the Pdf module)

![The Papers tab of a move: a floor plan and an inventory list attached](../assets/screenshots/dynamic-entities-files-light.webp){ .shot loading=lazy }

![The history of a move: status, volume and notes changed, each with author and time](../assets/screenshots/dynamic-entities-history-dark.webp){ .shot loading=lazy }

![Download as…: the templates Move sheet and Record sheet as PDF, Word or HTML](../assets/screenshots/dynamic-entities-documents-light.webp){ .shot loading=lazy }

The REST endpoints are `POST /api/v1/dynamic/{set}`, `GET|PUT|DELETE /api/v1/dynamic/{set}/{id}` (`PUT` with `?concurrencyToken=`), `POST /api/v1/dynamic/{set}/compute` (the computed values for unsaved input), `GET .../{id}/raise-preview`, `POST .../{id}/raise` and `GET .../{id}/related`. Lists are read through OData (`/odata/{Set}`).

## Import from documents

With the [document extraction](extraction.md) and an AI model, users can create records from PDFs and pictures: an invoice, a delivery note, a moving inventory. The import reads the properties of the current version that are marked **Read from documents by the import** (property dialog, section *Documents*; in code `.FromDocuments(description, formatHint, aliases)`). It does not read computed properties, references, files and time series.

**What the AI is told.** The schema of the import is built from these properties. For each one it contains the title (English first), the type, *Where the value stands* (description), *Format*, *Other names in documents* (aliases) and *Examples*. A choice becomes a list of its values, and money gets an extra field for the currency. For a ValueList property the labels of its list are sent as *known values*. The AI may still answer with a text that is not in the list; it then shows up in the review. The answer is a list of records, because one document can contain several.

**Reference pictures.** In the document settings of a property, administrators (`DynamicEntities.Schemas.Manage`) can upload up to three pictures of earlier documents. They mark the place of the value in percent of the picture (x, y, width, height; the preview shows the frame) and can add a hint. The AI gets each picture before the document, framed in red and labelled as an example whose values must not be used. Pictures are stored per installation, like schemas, and are sent with every import request. Use pictures without personal data.

![A reference picture of the volume: the frame in percent of the picture and a hint for the AI](../assets/screenshots/dynamic-entities-reference-pictures-dark.webp){ .shot loading=lazy }

**The steps of an import.** The list of a set shows *Import from documents* in its toolbar if the schema has such properties, the app has an AI model the user may use, and the user has the set's Create and Import permissions. In the dialog:

1. **Upload** up to ten documents (PDF or pictures, at most 20 MB each, scanned for viruses). An extraction job starts for each one. Its panel shows the progress live and lets the user correct the values (the [extraction panel](extraction.md#the-panel)).
2. **Check** turns the extracted rows into records without saving them. Values are read as in the edit dialog; a value that does not fit is shown as a problem of the row. Texts for value lists are compared with the label, the alias and the match key (an attribute marked as such) and finally by similar spelling (at least 80 % similarity and one clear best match). Every match must be unique. Texts without a match are listed under *Values the lists do not have*. There you pick the value they mean for this import. With `Schemas.Manage` you can also choose *Add as alias*, so that the next imports find the match themselves, or *Add as new value*.
3. **Existing records.** Under *Find existing records by* you choose the key properties; the default is the unique ones among the properties read. If the keys of a row match a record the user can see, the row updates that record. You choose how:
    - *Leave unchanged* skips the row.
    - *Fill empty values* only fills what is empty.
    - *Keep values changed by hand* overwrites only values that no user has changed since the record was created or last imported. This is read from the [audit trail](auditing.md), so a value that was changed before the audit trail recorded it counts as unchanged.
    - *Overwrite* replaces all values.
4. **Save** creates and updates the records one by one, with the user's permissions and the same checks as the edit dialog. The documents are attached to the chosen Files property of every record they produced. The audit entry of each change has the reason *Document import: file name*. The summary lists created, updated, skipped and failed rows. Documents with a failed row stay for another try; the others are removed.

![Import from documents: a moving order read by a local model, the record checked, the document attached to Papers](../assets/screenshots/dynamic-entities-document-import-light.webp){ .shot loading=lazy }

Documents waiting for an import belong to the user who uploaded them (at most 20 at a time, removed after seven days). Without the extraction module or an AI model, the button is hidden and the API answers 403 `dynamic.import_unavailable`. A self-hosted model (Ollama) works for all of this as well.

REST: `GET|POST /api/v1/dynamic/{set}/imports` (the file as form field `file`, optional `?ownerId=`), `DELETE .../imports/{id}`, `POST .../imports/check`, `POST .../imports/save`; reference pictures under `GET|POST /api/v1/dynamic-schemas/{key}/reference-images` (`?propertyId=&x=&y=&width=&height=&hint=`), `PUT|DELETE /api/v1/dynamic-schemas/reference-images/{id}` and `GET .../{id}/content`.

## Mappings

A **mapping** defines how records of one set become records of another. It has a formula for each field of the target, in the [formula language](#formulas), computed from the record of the source. Source and target can be any sets, dynamic or compiled (`Customers` to a dynamic `Leads`, `Moves` to `Offers`).

Administrators with `DynamicEntities.Mappings.Manage` edit mappings under *Administration → System → Mappings* (host only). A mapping has a title, *From*, *To* and one row per field of the target. These are the fields the import can fill; for a dynamic target, the properties of its current version except formulas, files, time series and "belongs to". An empty formula leaves the field empty. A required field without a formula is marked, whether the type requires it or, for a dynamic target, its schema.

The rules use the [formula editor](#formulas) with the field explorer beside them:

- **Preview.** While you type, every rule is computed on five records of the source, and rules that fail on all of them are named. Under each rule you see its **live value** for one record of the preview; a field that refers to a record shows that record's title. You choose the record under *Live values of* or by clicking a row of the preview.
- ***Map by name*** fills the empty fields from source fields with the same or a similar name (`CustomerName` from `Customer_Name`), without AI. A field that refers to a record can also be filled from a reference of the same name (`{Customer}`, its id).
- ***Suggest with AI*** also fills the empty fields. It only appears if an AI model is set up. The AI sees the names, labels and types of the fields, but no values.

![The mapping editor, dark: the completion offers the members of the customer, the fields of the source on the right](../assets/screenshots/dynamic-entities-mapping-editor-dark.webp){ .shot loading=lazy }

```text
Code      = 'L-' & {Number}
Size      = round({Volume} * 1.1, 2)
Customer  = {Customer.Name}
Contact   = coalesce({Customer.Mail}, 'unknown')
```

![A mapping from moves to moving customers: Map by name filled four fields, a live value under each rule, the explorer with the members of the customer](../assets/screenshots/dynamic-entities-mapping-editor-light.webp){ .shot loading=lazy }

Formulas read the source like the formulas of a property: `{Field}`, references with `{Ref.Field}`, `owner.`, `children("Set")`, value lists and constants.

A rule only reads what the user may read. If it uses a property with a read permission the user lacks, a reference to a set the user cannot view, or a sensitive or hidden member of a compiled set, saving and viewing are refused, and the message names what cannot be read. The user's row and [data filters](../features/data-filters.md) also apply to referenced, owner and child records: a record the user cannot see gives no value. A property of another record that has a read permission is never read; the rule reports an error. `children()` reads at most 5000 records per set and record.

### From a compiled set

Rules can read a compiled set in the same way, through the EF model of the app:

- a plain member (`{Number}`; an enum by its name, `Sea`)
- a reference followed by its path (`{PortOfLoading.UnLoCode}`, at most three references deep)
- a collection through `children("Containers")`, with a member for `sum`, `min`, `max`, `avg` (`sum(children("Containers").Weight)`) or without one for `count`

The editor offers the references and collections next to the plain members.

Every row on a path is read as its own set would show it to the user. If the user may not view that set, the rule is refused. If row or data filters hide a row, a reference gives no value, and a collection leaves the row out. Only members the user may read are available. If the type of a collection has no set of its own (containers that only exist inside their shipment), the plain members that are not sensitive are offered.

A path that ends at a record (`{PortOfLoading}`) or reads a collection like a reference (`{Containers.Number}`) is an error; the message says what to write instead.

An example: a forwarding app has shipments (compiled, `CalculatedShipment` with ports, containers and a transport mode). They are transferred into a dynamic set `ShipmentRecords`, with `Number` as key, and then sent to a carrier:

```csharp
public sealed class Shipment : AuditedEntity, IMultiTenant
{
    public Guid TenantId { get; set; }
    public required string Number { get; set; }
    public ShipmentMode Mode { get; set; }                  // Sea, Air, Road
    public Guid? PortOfLoadingId { get; set; }
    public Port? PortOfLoading { get; set; }                // a set of its own ("Ports"), with a permission and row filters
    public Guid? PortOfDischargeId { get; set; }
    public Port? PortOfDischarge { get; set; }
    public List<ShipmentContainer> Containers { get; set; } = [];   // no set of its own
}
```

```text
Number  = {Number}
From    = {PortOfLoading.UnLoCode}
To      = {PortOfDischarge.UnLoCode}
Mode    = {Mode}
Boxes   = count(children("Containers"))
Weight  = sum(children("Containers").Weight)
```

*Transfer* writes the chosen shipments (at most 1000 per transfer) into `ShipmentRecords`. Because of the key `Number`, a second transfer updates them. A [binding](external-apis.md#bindings) on `ShipmentRecords` (`body.route = {From} & '-' & {To}`) then sends them to the API. The same rules also work in a binding on the compiled set itself, without the dynamic set in between; see the example there. Everything the rules read is loaded with the records before the rules run, with one query per collection.

**Using a mapping.** The list of a set and the page of a record have a *Mappings* menu with entries for each mapping from that set:

- **View as: *Target*** shows the records as they would look in the target, read-only. Nothing is saved, and no record is created. In the list this covers the selected rows or, without a selection, all records the user can see, at most 200; on the record page it is that record. The user needs read access to the source.
- **Transfer to: *Target*** creates a new record in the target for each record.
    - In the list this covers the selected rows, at most 1000. The entry is disabled without a selection, and the confirmation shows the number. On the record page it is that record.
    - You can set a **key of a repeated transfer**, a target field that the mapping fills, e.g. `Code`. If the target already has a record with the same value, that record is updated, so transferring the same records again creates no duplicates. Without a key, every transfer creates new records.
    - The entry only appears for users who may import the target. They need read access to the source and Create and Import on the target.
    - The rules are computed first. If one fails on any record, nothing is started. The new records then go through the [import](../web/import-export.md) of the target as a background job, with the user's permissions. The progress is shown under *Import and export* and sent on the user's realtime topic. Failed rows are available as CSV, and *Undo import* reverses the transfer.

![View as: four selected moves computed as offers, nothing saved](../assets/screenshots/dynamic-entities-view-as-dark.webp){ .shot loading=lazy }

Mappings belong to the installation, like schemas; the records they read and write belong to the user's tenant. Sets and target fields appear with the titles of their schema in the user's language. Changes reach open lists and editors live.

**From code.** Every operation is a dispatcher request (`ListDynamicMappingsQuery`, `GetDynamicMappingQuery`, `SaveDynamicMappingCommand`, `DeleteDynamicMappingCommand`, `GetDynamicMappingFieldsQuery`, `PreviewDynamicMappingQuery`, `SuggestDynamicMappingRulesQuery`, `ViewDynamicMappingQuery`, `TransferDynamicMappingCommand`). The [assistant and MCP](ai.md) can therefore list, view and transfer with the same checks; managing needs `DynamicEntities.Mappings.Manage`. Behind these requests is `DynamicMappings` (scoped) with `ListAsync`, `SaveAsync`, `PreviewAsync`, `ViewAsync(id, ids)`, `TransferAsync(id, ids)` and `SuggestAsync`.

The rules themselves are computed by `MappingEvaluator` in `Coworkee.OData` (registered with the data transfer), which also works without dynamic entities. `MappingEvaluator.Evaluate(values, rules, today)` computes `MappingRule(Target, Formula)` for a dictionary, including nested objects and JSON. `EvaluateAsync(set, records, rules)` does the same for records of a registered set, with the user's read permissions.

REST: `GET /api/v1/dynamic-mappings` (`?source=`), `GET .../fields?source=&target=`, `POST .../preview`, `POST .../suggest`, `GET|PUT|DELETE .../{id}` (`PUT ?concurrencyToken=`), `POST /api/v1/dynamic-mappings`, `POST .../{id}/view` (body `{ "ids": [...] }`, or empty for the first 200 visible records) and `POST .../{id}/transfer` (body `{ "ids": [...] }`, required, so that a transfer never takes the whole set by accident). When saving, the body can contain `keyTarget`; the list returns `canTransfer` for each mapping.

## Permissions and tenants

Each schema defines the permissions `Dynamic.<Key>.View`, `.Create`, `.Edit`, `.Delete`, `.Import` and `.Export` (`DynamicEntitiesPermissions.View("Move")`). In the role editor they are under *Dynamic entities* with the schema's title. Administrators have them through the system role *Admin*. A property can have its own read permission, without which the value is hidden in lists, dialogs and OData, and its own write permission. With the permission mode *Owner*, a schema uses the permissions of the schema it belongs to.

Records are kept per tenant (`TenantId`, the tenant's query filter), and a schema can be limited to chosen tenants. [Data filters](../features/data-filters.md) apply to dynamic sets as they do to compiled ones.

## What works with dynamic sets today

| Feature | Dynamic sets |
|---|---|
| OData (`$filter`, `$orderby`, `$select`, `$expand` of schema references, `$count`) | yes |
| Facets (values, range) and list search (`$search` over searchable texts) | yes. For a reference or "belongs to", facet values are the display texts of the target, for a value list the titles of the values. A property's *Facet* setting is part of the record type, so changing it publishes a new type |
| Export and import of records (data transfer) | yes, with the set's Import and Export permissions |
| Realtime (lists and record pages update) | yes |
| Audit trail and [history](auditing.md) (changes recorded, sensitive values masked, restore of an earlier state) | yes, with the schema's *History* setting. The record page then has a *History* tab for users with `Audit.View`. A restore counts as an edit, so the set's Edit permission and the version and rules of the record apply |
| [Reporting](reporting.md) | yes: the report designer offers published sets as sources |
| [Webhooks](webhooks.md), [alerts](alerts.md) | yes, with `AddAllEntities()`: `<set>.created/updated/deleted` events (the schema's *Webhooks* setting turns them off) and rules on the set |
| Personal data export and erasure | covers the versions a user published, the jobs they started and the documents waiting for their import (erasure deletes these documents); values in records are data of the tenant |
| [Global search](search.md) | yes, with the schema's *Search* setting. The title of a hit is the display text or the first searchable text; a click opens the list |
| Files property | yes: one [attachment](attachments.md) slot per Files property and a tab on the record page. Whoever sees the record sees the files; changing them needs Edit |
| Documents from templates | yes, with the schema's *Documents* setting: the record page and the list offer *Download as…* when the Pdf module is on |
| [Import from documents](#import-from-documents) | yes, with the extraction module and an AI model: records from PDFs and pictures, reviewed before they are saved |
| [Mappings](#mappings) | yes: view as and transfer to another set (dynamic or compiled) with a formula per field |
| Comments, tags | no |

## Developer API

`IDynamicEntities` (scoped) reads and writes records from code of the app, as the current user:

```csharp
var moves = dynamicEntities.Set("Moves");                       // the entity set or the key of the schema
var move = await moves.FindAsync(id);                            // null when the user may not see it
var number = move!.GetValue<string>("Number");
await moves.UpdateAsync(id, r => r.SetValue("Status", "Done")); // sends only what changed
var created = await moves.CreateAsync(new { Number = "M-2", Customer = customerId, Price = 900m, PriceCurrency = "EUR" });
await moves.DeleteAsync(created);

var open = await moves.Query().Where("Status == @0", "Open").OrderBy("Number desc").Take(10).ToListAsync();

public sealed record Move(string Number, DateOnly? Date, decimal? Volume);
var big = await dynamicEntities.Set<Move>("Moves").Query().Where(m => m.Volume > 10).ToListAsync();   // runs as SQL

dynamic d = move.AsDynamic();                                    // d.Number, d.Status = "Done"
var values = DynamicRecords.From(dynamicEntities.Schema("Moves")!, someObjectOrDictionaryOrJson);
```

- **Permissions of the calls:** the API always acts as someone. In a request that is the signed-in user, in a background job the job's user and tenant, and in a seed contributor the system with every permission in the seed's tenant. Reads need View and return what that user can see (tenant, data filters, "belongs to"). Writes go through the record commands, so the rules of the record's version, the set's permissions, audit trail, realtime and webhooks apply. A refused write throws `DynamicRecordException` with the errors (`Errors[0].Code`, for instance `dynamic.required`, `auth.forbidden`, `dynamic.set_not_found`).
- **`Where(string)`** uses System.Linq.Dynamic.Core on the members of the record type. For a reference this is its key (`CustomerId`), for the currency of money `PriceCurrency`.
- **Typed views** (`Set<T>`) map the properties of `T`, or the parameters of its constructor, by name. If the schema lacks members or their types do not fit, the first use throws `InvalidOperationException` and names all of them.
- **`Schema(keyOrSet)`** returns the schema as this host serves it.

### Schemas declared in code

```csharp
public override void ConfigureServices(ModuleServiceContext context) => context.Services.AddDynamicEntities(o => o
    .ValueList("MoveTypes", l => l
        .Title("en", "Move type").Title("de", "Umzugsart")
        .Attribute("Rate", DynamicAttributeType.Number, perPeriod: true)
        .Value("Private", v => v.Title("de", "Privat").Attribute("Rate", null, new DateOnly(2026, 12, 31), 85).Attribute("Rate", new DateOnly(2027, 1, 1), null, 90))
        .Value("Office", v => v.Alias("Business").Attribute("Rate", null, null, 110)))
    .Schema("Customer", s =>
    {
        s.EntitySet("Customers").Title("en", "Customer").Title("de", "Kunde").DisplayTemplate("{{Name}}").GroupingStyle(DynamicGroupingStyle.Tabs);
        s.Group("Contact", ("en", "Contact"), ("de", "Kontakt")).Group("Contract", ("en", "Contract"), ("de", "Vertrag"));
        s.Text("Name").Required().Unique().Searchable().InGroup("Contact");
        s.Choice("Status", "Active", "Paused").Default("Active").Facet(FacetMode.Values).InGroup("Contract");
        s.Date("Since").InGroup("Contract");
        s.Date("Until").InGroup("Contract");
        s.TimeSeries("Revenue", "Since", "Until").InGroup("Contract");            // a number per month, the list shows the sum
    })
    .Schema("Move", s =>
    {
        s.EntitySet("Moves").DisplayTemplate("{{Number}} - {{Customer.Name}}").PermissionMode(DynamicPermissionMode.Owner);
        s.Text("Number").Required().Unique();
        s.Reference("Customer", "Customer").BelongsTo().Required();
        s.ValueList("Type", "MoveTypes");
        s.Number("Volume").Min(0).Facet(FacetMode.Range);
        s.Number("Estimate").Formula("round({Volume} * {Type.Rate}, 2)");
    }));
```

Call this in a module of the app (in its `ConfigureServices`), so that the migrations service sees it too. A schema can only refer to schemas that are declared before it or already published.

The seed contributor `CodeSchemaSync` (order -100, once per run) publishes the schemas when the migrations run. A missing schema becomes version 1 (`Source = Code`), and a changed declaration becomes the next version; if only titles or the order change, the current version is updated. If you remove a declared property or change its type, the seed stops with a message that names schema and property, and nothing is written. Seed contributors with a higher order run afterwards and can already write records of the new sets, as `DemoRecords` of the demo does.

Value lists from code are synced before the schemas. A missing list is created. Its titles, attributes and declared values are set again on every run; values added in the admin UI stay. The id of a declared value is the same in every installation, `DynamicValueListBuilder.ValueId("MoveTypes", "Office")`, so code and seeds can use it (`CreateAsync(new { Number = "M-2", Type = DynamicValueListBuilder.ValueId("MoveTypes", "Office") })`).

The admin UI marks schemas that come from code. Administrators can add properties and groups to them, but cannot remove or change the properties from code (`dynamic.declared_in_code`). Properties added in the UI stay when the code changes.

### Names other features read as sets

Some features read names of entity sets as their own, for instance the computed sources of [reporting](reporting.md). They reserve these names with an `IEntitySetNameReservation` (in `Coworkee.OData`). A schema whose entity set or key is reserved is refused, so a dynamic set is never hidden by another feature's name. Register your own reservation if a feature of your app reads names like entity sets:

```csharp
internal sealed class MyNames : IEntitySetNameReservation
{
    public bool IsTaken(string name) => string.Equals(name, "Dashboards", StringComparison.OrdinalIgnoreCase);
}

services.AddSingleton<IEntitySetNameReservation, MyNames>();
```

## Export and import of schemas

*Export* (list or editor menu) writes the chosen schemas with all their versions as JSON (`GET /api/v1/dynamic-schemas/export?keys=...`). *Import* reads such a file (`POST /api/v1/dynamic-schemas/import`, the file as the body) and reports for each schema whether it was created, got new versions, was imported as a draft, was unchanged or failed, with the reason. Use this to move schemas from a test to a production installation. To move the records, use the data transfer of each set.

## The demo content

With `--samples` (the default) and the option, the template declares a value list and two schemas in `src/MyApp.Infrastructure/DemoSchemas.cs`:

- **MoveTypes** (value list): *Private* and *Office*, each with a `Rate` per m³ per period (*Private* 85 until the end of 2026, 90 from 2027).
- **DemoCustomer** (`DemoCustomers`, titled *Demo customer*): `Name` (required, unique), `Email`, `Phone`, `Since`, `Until`, `Revenue` (time series from `Since` to `Until`), `Status` (Active, Paused, values facet); groups *Contact* and *Contract* as tabs; display `{{Name}}`.
- **DemoMove** (`DemoMoves`, titled *Demo move*): `Number` (required, unique), `Customer` (belongs to), `Date`, `Type` (value list *MoveTypes*, values facet), `Volume` (minimum 0, range facet), `Estimate` (formula `round({Volume} * {Type.Rate}, 2)`), `Price` (money), `Status` (Open, Planned, Done, values facet), `Notes`, `Papers` (files); `Number`, `Date`, `Type`, `Volume` and `Price` are read from documents by the import; display `{{Number}} - {{Customer.Name}}`; permission mode Owner.

`src/MyApp.Migrations/DemoRecords.cs` seeds three customers with eight moves into a new development database. The shared demo roles get `Dynamic.DemoCustomer.View` and, through the owner mode, access to the moves.

The names start with *Demo* because the key and the entity set of a schema must not repeat an entity of the app. The schema rules refuse a name that a compiled entity or its set already has: "The name 'Customer' is taken already." The starter specs *Shop*, *ERP* and *Workshop* have a `Customer` of their own, and so may any app that turns the option on later (`coworkee add dynamicEntities`).

`tests/MyApp.Api.Tests/DemoSchemaTests.cs` checks that the schemas are published, that a move belongs to its customer, that its estimate is computed from the rate of its type, and that the view permission allows reading both but not writing. Delete the three files to start without them; published schemas stay in the database until they are archived.

## Operations

- **Several replicas:** a publish raises a generation number in `cw.DynamicEntityStates`. Every replica compares it once per request to a dynamic route and, if needed, rebuilds its sets before it answers, so no request sees outdated columns. Open browsers are told over realtime.
- **The `dyn` schema** has one table per schema (`dyn.Moves`), created and changed when schemas are published and not by migrations. Database backups include it: [backups](backups.md) and `coworkee db backup` copy the whole database. Always restore the core tables and `dyn` together.
- **Providers:** PostgreSQL and SQL Server. On SQLite, which has no schemas, the tables are named `dyn_<Set>`. SQLite passes the tests but is meant for development.
- **No retrying execution strategy:** publishing, raising and saving records that belong together open their own transaction. With `EnableRetryOnFailure` on the connection, EF throws an exception there. `UseCoworkeeDatabase` and the template do not turn retries on.
- **Types stay in memory:** for each published form of a schema, a type is created in memory. Old types stay loaded until the process restarts (a few kilobytes per publish).

## Limits

- "Belongs to" only works with schemas; a dynamic record cannot belong to a compiled record (a shipment) yet.
- The display text of a record is stored when the record is saved. If you rename a customer, its moves show the new name only after they have been saved again.
- Schemas, value lists and constants are defined per installation, not per tenant.
- Computed values are stored. A value computed with today's rate stays until the record is saved or recomputed, and it does not change when a referenced record changes (`{Customer.Name}`).
- The aggregate of a time series cannot be sorted or filtered in lists.
- Not yet: mappings and sends to external APIs (later parts), comments and tags on records.
- The import from documents saves within the request. A few hundred rows per check and save are fine; use the data transfer of the set for larger amounts.
- Raising a record writes one audit entry on the record where it started, not one for each record it changed.
