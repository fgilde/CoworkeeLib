# Dynamic entities

`Coworkee.DynamicEntities` (server) and `Coworkee.Client.Blazor.DynamicEntities` (client) let administrators define new kinds of records while the app runs: customers, moves, cases, devices. A **schema** has groups and typed properties; once published it is an entity set like one written in C#: its own table, OData with filters, sorting, facets and export, permissions per schema, tenants, audit trail, realtime, import, a list page, an edit dialog and a page per record. Schemas have versions, records keep the version they were saved with, and one record can **belong to** another (a move to its customer), with the owner's page showing what belongs to it.

Use it for data the app's users shape themselves and that would otherwise wait for a release. Data with logic of its own (workflows, calculations in code, integrations) stays a compiled entity; both live side by side, and code can read and write dynamic records through [a typed API](#developer-api).

![The schemas of an app: title, key, entity set, version, records, from code](../assets/screenshots/dynamic-entities-schemas-light.webp){ .shot loading=lazy }

## Turning it on

- **New app:** `coworkee new MyApp --dynamic-entities` (it needs the [files](files.md), on by default; *Everything* includes it). With samples (the default) the app also gets the [demo schemas](#the-demo-content).
- **Existing app:** `coworkee add files dynamicEntities` (or `coworkee add dynamicEntities` when the files are on) adds the packages, the module, the client registration and the router assembly, and the migration `AddDynamicEntities`.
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

Add `typeof(Coworkee.Client.Blazor.DynamicEntities.DynamicEntitiesClientExtensions).Assembly` to the router's assemblies (in `Routes.razor` and in `AddAdditionalAssemblies` of the web host), then a migration: it adds the core tables `cw.DynamicSchemas`, `cw.DynamicSchemaVersions`, `cw.DynamicEntityStates`, `cw.DynamicSchemaJobs`, `cw.DynamicValueLists`, `cw.DynamicListValues` and `cw.DynamicConstants`. The tables of the records are not part of migrations: publishing a schema creates and changes them in the database schema `dyn`.

## Schemas, properties and groups

*Administration → System → Schemas* (`DynamicEntities.Schemas.Manage`, host only) lists the schemas with title, key, entity set, version, number of records, a chip for a draft, an archived schema or one from code; it creates, imports, exports, archives, restores and deletes archived schemas for good. Schemas are defined once per installation; their records belong to each tenant. Host only holds for the API as well: every request on schemas, value lists, constants, reference pictures and mappings (`[HostOnly]`) answers `403 auth.host_only` to a user of another tenant, also its administrator.

*New schema* asks for the title only: the key follows it as a name in PascalCase (`Moving customer` → `MovingCustomer`, umlauts as ae/oe/ue) and the entity set as its plural (`MovingCustomers`); both can be changed in the dialog before the schema is created, the entity set stays editable while the schema is a draft.

![New schema: the title, the key and the list name that follow it](../assets/screenshots/dynamic-entities-new-schema-light.webp){ .shot loading=lazy }

A schema has a **key** (`Move`, also the name of its record type and of its permissions), an **entity set** (`Moves`, the OData set and the address `/data/Moves`), titles per language, an icon, a display template (`{{Number}} - {{Customer.Name}}`, the text that stands for a record in references, lookups and titles), a grouping style (one line, tabs or dock panels for the edit dialog and the record page), a permission mode, the tenants it is limited to and whether it shows in the navigation.

![The editor of a schema from code: the notice, the state bar, groups with their properties](../assets/screenshots/dynamic-entities-editor-light.webp){ .shot loading=lazy }

Properties sit in groups and are dragged inside and between them. Per property: name (fixed once published), type, titles and descriptions per language, group, required (blocks or only warns), default value, unique, indexed, minimum, maximum, length, pattern, shown in the list and in the dialog, facet (off, values, range), searchable, sensitive (masked in the audit trail), an optional read and write permission, and a [formula](#formulas) that computes the value.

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

Every column is nullable: required, ranges and patterns are rules of the record's version, not of the database. A renamed property keeps its column; a new type adds a column (`<Name>_2`) and the publish can convert the values.

## Versions

Changes go into a **draft**; the state bar says whether there are none, whether only cosmetic changes went live, or whether the draft needs a publish.

- **Cosmetic changes** (titles, descriptions, order, groups, display options) change the current version at once; no new type, no new columns.
- **Publish** first shows a preview: the changes by kind, new columns, per retyped property how many values convert and samples of those that do not (with a switch *Convert values*), the number of records, and problems that block it (duplicates for a new *unique*, for instance). Publishing writes the next version, changes the table in one transaction and gives every replica the new entity set without a restart; open lists of the set get the new columns within seconds.
- **Records keep their version.** A record saved with version 1 opens with the properties of version 1 until it is **raised**: the record page has *Raise version* with a preview of what changes; a record that belongs to another is raised with its owner, and so is everything below a record. A record the new version refuses (a new required value it lacks) stays on its version and says why.
- **Versions** tab: every version with author, time and note, compared with the one before.
- **Remove unused columns** (menu): columns no version in use needs any more (a property removed and no record on an old version) are dropped after a confirmation, as a job.
- **Archive** hides a schema and its records from users; *Restore* brings both back.
- **Delete for good** (menu or the notice of an archived schema) removes an archived schema with the records of every tenant. The dialog counts the records, their files and the records that belong to them, offers *Export definition* first (definition and versions; the records are exported from the list) and asks for the key typed again. It lists what keeps the schema instead: another schema that refers to it (in any version or its draft), a mapping or an API binding that names its list, the code of the app that declares it, or a job on its records that waits or runs. A job (the *Jobs* tab, kind *Delete for good*) drops the table, the files, the versions, the documents waiting for an import, the reference pictures, the data filters and scheduled exports of its list and the grants of its permissions in one transaction, writes an audit entry with the counts into the trail of each tenant that lost records or files (and of the tenant that deleted it) and signals every client: lists and navigation update at once. The audit trail of the schema and its records stays. REST: `GET /api/v1/dynamic-schemas/{key}/deletion` and `DELETE /api/v1/dynamic-schemas/{key}?confirm={key}` (the answer is the job), both with `DynamicEntities.Schemas.Manage`. A module that keeps the name of an entity set registers an `IEntitySetUsage` (Coworkee.OData) so that such a set is not deleted while it is named.

![Delete for good: the counts of what goes and the mapping that keeps the schema](../assets/screenshots/dynamic-entities-delete-schema-light.webp){ .shot loading=lazy }

![The publish preview: changes, new columns, records](../assets/screenshots/dynamic-entities-publish-light.webp){ .shot loading=lazy }

![Versions compared with the one before](../assets/screenshots/dynamic-entities-versions-dark.webp){ .shot loading=lazy }

Raising, converting and removing columns run as jobs (`cw.DynamicSchemaJobs`), listed in the *Jobs* tab of the schema.

## References and "belongs to"

A Reference property points at a schema or at a compiled entity set registered for OData (users, for instance). The edit dialog picks the target with a search by its title; lists show the title. For a schema target the record type has a navigation property, so `$expand=Customer` and `{{Customer.Name}}` in a display template work; a compiled target is a key with a title lookup (`GET /api/v1/dynamic/lookup/{target}`).

One reference of a schema may be marked **belongs to**:

- the owner's page shows a tab per schema that belongs to it, with the normal table filtered to the owner, and creates new records there with the owner set;
- deleting the owner deletes what belongs to it (softly), at every level;
- the version of a child follows its owner (raising the owner raises its children);
- with the permission mode **Owner** the child schema has no permissions of its own: whoever sees an owner sees its children, Edit on the owner allows editing them, and data filters of the owner apply.

Schemas that refer to the record with a plain reference get a tab too, titled with the set and the property (*Moves (Helper)*).

![A customer with its moves in a tab, and Raise version](../assets/screenshots/dynamic-entities-detail-light.webp){ .shot loading=lazy }

## Value lists

A **value list** is a set of values that properties choose from and that formulas read: countries with their VAT rate, move types with a price per m³, cost centres. *Administration → System → Value lists* (`DynamicEntities.Schemas.Manage`, host only) has two tabs: the lists with their values, and the [constants](#constants).

- A list has a **key** (`Countries`: a capital letter, then letters and digits; properties name the list by it, it never changes), titles per language and its **attributes**: name, type (text, number, date, yes/no), whether it has a value per period, an optional *match key* (it identifies a value, for imports later) and an optional *target property*.
- A **value** has a label (what imports and the API call it), titles per language, aliases (other names an import finds it by), the days it is valid, an order and its attribute values: one value, or one per period (*from*, *to*, both optional).
- A property of type **ValueList** names a list. The record stores the value's id and shows its title; the dialog offers the values valid today (and the one the record has). A value chosen anew must be valid on the day of the save; a record keeps a value that expired.
- **Target property:** when a save gives a record another value of the list and does not change the target itself, the attribute's value (the one valid today) goes into that property: the VAT rate of the chosen country into the record's own `VatRate`, which users may then change.
- Lists, values and constants are defined once per installation, like schemas. Users who see a schema get the values (labels and titles, no attributes) of the lists it uses with its description; facets and lists show titles.
- A list or a value that schemas use cannot be deleted while they use it; an attribute or constant a formula reads is refused there too (`dynamic.in_use`). Every change reaches open pages at once.

![The value lists: Packaging with a price per period beside the move types from code](../assets/screenshots/dynamic-entities-value-lists-light.webp){ .shot loading=lazy }

![A value of a list: titles, aliases and its price per period](../assets/screenshots/dynamic-entities-list-value-dark.webp){ .shot loading=lazy }

REST: `GET|POST /api/v1/dynamic-value-lists`, `PUT|DELETE /api/v1/dynamic-value-lists/{key}`, `GET|POST .../{key}/values`, `PUT|DELETE .../{key}/values/{id}` (`PUT` with `?concurrencyToken=`).

### Constants

A **constant** is a named value per period that formulas read with `const("Rate")`: a VAT rate, a fuel surcharge, a minimum price. Its periods (*from*, *to*, a number, a text, a date or true/false) say which value holds on which day; the name (a capital letter, then letters, digits and `_`, so `VatRate` or `WAY2OFD_URL`) cannot change once created. REST: `GET|POST /api/v1/dynamic-constants`, `PUT|DELETE /api/v1/dynamic-constants/{id}`. The addresses of [external APIs](external-apis.md#connections) read them as well: `{{Name}}` takes the value that holds today when no setting has that name.

## Formulas

A property with a **formula** is computed from other values before every save; users cannot change it (it is never required; a request may send the value it has, another value is refused with `dynamic.read_only`). The edit dialog shows the result while the user types (`POST /api/v1/dynamic/{set}/compute`, the same code as the save), and the property dialog checks a formula as it is typed.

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

**Writing formulas.** Every place that takes a formula (the property dialog, mappings, computed import fields, external API bindings) uses the same editor, `FormulaField`:

- After `{` it lists the names the formula may read with their types; a reference continues with its members (up to three steps, `{Customer.Country.Code}`), a collection puts in `children("Items")`, and the property dialog adds `owner.` and the sets under the schema. A word lists the functions with their signatures and what they do; inside `children("` it lists the sets. ↑↓ choose, Enter or Tab insert, Esc closes, Ctrl+Space opens the list anywhere.
- The formula is checked while it is typed: a name or function that does not exist is named with the nearest one (`{Volme} does not exist. Did you mean {Volume}?`), a function with the wrong number of values shows its signature.
- The tree button at the end of the input (and the panel beside the rules of a mapping) opens the **field explorer**: the fields as a searchable tree; a click puts the field in at the cursor of the formula last focused.
- The names come from the server as the user may read them (`GET /api/v1/data/{set}/formula-fields`): a property with a read permission he lacks, or a set he may not read, is not offered.

![The formula editor: after { the fields of the source with their types, a reference opens to its members](../assets/screenshots/dynamic-entities-formula-editor-light.webp){ .shot loading=lazy }

- **Values:** numbers, texts, dates, yes/no, empty. Arithmetic `+ - * /`, comparisons `= != < <= > >=`, `and`, `or`, `not`, `&` joins texts. An empty value in arithmetic or a comparison of order gives empty; `=` and `!=` treat empty as a value.
- **Functions:** `if`, `coalesce`, `min`, `max`, `sum`, `avg`, `count`, `abs`, `round`, `floor`, `ceiling`, `today`, `date`, `year`, `month`, `day`, `addDays`, `addMonths`, `days`, `months`, `len`, `upper`, `lower`, `const("Name")`, `on(date, expression)`, `children("Set").Property`.
- **Paths:** `{Property}`, `{Reference.Property}` (up to four steps), `{ValueList.Attribute}`, `{owner.Property}`. A formula may read other computed properties; the order follows what each reads, and a cycle is refused when the schema is published.
- **Day of computation:** constants and attributes with periods take the value of the day the record is computed (the save, a recompute), a month inside a [time series](#time-series), or the date `on(date, ...)` names.
- **Errors:** a formula that cannot be computed (division by zero, a text where a number belongs) refuses the save with `dynamic.formula_error` at its property; nothing is stored half computed.
- **Permissions:** a formula may read a property with a read permission only when the computed property has the same read permission or is sensitive; a schema cannot read restricted members of another schema. The publish refuses it otherwise.
- **What follows:** a save of a record computes its owners up the chain that sum its set with `children(...)`, then the records below each changed owner that read `owner.`. A change of a referenced record (`{Customer.Name}`), a value list or a constant does not change stored values on its own: changing a list or constant queues a **recompute** of the schemas that read it, and *Compute formulas again* in the schema menu (`POST /api/v1/dynamic-schemas/{key}/recompute`) starts one by hand. The recompute runs as a job (the schema's *Jobs* tab) over every tenant's records, saves each changed record with audit entry and realtime message, counts records it could not compute and keeps their values.
- **Raise:** raising a record to a version with new formulas computes them; the preview lists them as *Computed*.

`Coworkee.Formulas` is the language as a package without dependencies (`Formula.Parse(text).Evaluate(context, FormulaScope.On(today))`), for code of the app that needs the same expressions.

## Time series

A **TimeSeries** property holds a number per month between two dates: *From* and *To* name a date of the record (`Start`) or of the record it belongs to (`owner.Start`), up to 600 months. The edit dialog shows a field per month and the total; months outside the period are refused, and a period without both dates has no months yet.

- The list and formulas see the **aggregate** the property names: the sum, the average or the value of the last month (`{Revenue}` in a formula).
- A time series can have a formula itself: it is computed per month, with the month as the day of computation, so `{Hours} * const("Rate")` takes each month's rate and `{Planned}` inside it is that month's value of another series.
- The value is stored as JSON in one column (`{"2026-01": 1200, "2026-02": 950}`), so the aggregate cannot be sorted or filtered in lists.

![A customer contract: planned revenue per month from Customer since to Contract until, with its sum](../assets/screenshots/dynamic-entities-time-series-light.webp){ .shot loading=lazy }

## Records

Every published schema gets a list under `/data/{Set}` (`CoworkeeDataTable`: columns of the properties shown in the list, search over the searchable texts, facets, sorting, export, import), a dialog to create and edit, and a page per record (`/data/{Set}/{id}`) with the groups as tabs, line or dock panels, and a tab per set that belongs to it or refers to it; the open tab is in the address (`?tab=`). Lists and pages update when someone else changes a record.

![The list of the demo customers](../assets/screenshots/dynamic-entities-list-light.webp){ .shot loading=lazy }

![The edit dialog of a customer with the groups as tabs](../assets/screenshots/dynamic-entities-dialog-light.webp){ .shot loading=lazy }

The record page also has a tab per Files property with the attachments of that slot (upload, preview, delete with Edit), a *History* tab with every change and a restore of an earlier state (with the schema's *History* setting and `Audit.View`), and *Download as…* with the document templates of the set (with the schema's *Documents* setting and the Pdf module).

![The Papers tab of a move: a floor plan and an inventory list attached](../assets/screenshots/dynamic-entities-files-light.webp){ .shot loading=lazy }

![The history of a move: status, volume and notes changed, each with author and time](../assets/screenshots/dynamic-entities-history-dark.webp){ .shot loading=lazy }

![Download as…: the templates Move sheet and Record sheet as PDF, Word or HTML](../assets/screenshots/dynamic-entities-documents-light.webp){ .shot loading=lazy }

The REST endpoints are `POST /api/v1/dynamic/{set}`, `GET|PUT|DELETE /api/v1/dynamic/{set}/{id}` (`PUT` with `?concurrencyToken=`), `POST /api/v1/dynamic/{set}/compute` (the computed values for unsaved input), `GET .../{id}/raise-preview`, `POST .../{id}/raise` and `GET .../{id}/related`; reading goes through OData (`/odata/{Set}`).

## Import from documents

With the [document extraction](extraction.md) and an AI model, records come from PDFs and pictures: an invoice, a delivery note, a moving inventory. The import reads the properties of the current version that are marked **Read from documents by the import** (property dialog, section *Documents*; in code `.FromDocuments(description, formatHint, aliases)`). Computed properties, references, files and time series are not read.

**What the AI is told.** The schema of the import is built from those properties: the title (English first), the type (a choice becomes a list of its values, money gets a currency field next to it), *Where the value stands* (description), *Format*, *Other names in documents* (aliases) and *Examples*. A ValueList property sends the labels of its list as *known values*: the AI may answer with a text the list lacks, which then reaches the review. One document can hold several records: the answer is a list of them.

**Reference pictures.** Under the document settings of a property, administrators (`DynamicEntities.Schemas.Manage`) upload up to three pictures of earlier documents and mark the place of the value in percent of the picture (x, y, width, height; the preview shows the frame) with a hint. The AI gets each picture before the document, framed in red and labelled as an example whose values must not be taken. Pictures are stored per installation, like schemas: use ones without personal data, every import request carries them.

![A reference picture of the volume: the frame in percent of the picture and a hint for the AI](../assets/screenshots/dynamic-entities-reference-pictures-dark.webp){ .shot loading=lazy }

**The flow.** The list of a set shows *Import from documents* in its toolbar for users with the set's Create and Import permissions, when the schema has such properties and the app has an AI model the user may run. In the dialog:

1. **Upload** up to ten documents (PDF or pictures, at most 20 MB each, scanned for viruses). Each starts an extraction job; the panel of each document shows its progress live and lets the user correct the values (the [extraction panel](extraction.md#the-panel)).
2. **Check** turns the extracted rows into records without saving: values are read like in the edit dialog (a value that does not fit becomes a problem of the row); value-list texts are matched against the list: label, alias, match key (an attribute marked as such), then a close spelling (similarity of at least 80 % with one clear best). Each match must be unique. Texts that match nothing are listed under *Values the lists do not have*: pick the value they mean for this import, or, with `Schemas.Manage`, *Add as alias* (the next imports match it by themselves) or *Add as new value*.
3. **Existing records.** *Find existing records by* names the key properties (default: the unique ones among the read properties). A row whose keys equal those of a record the user can see updates it according to the strategy: *Leave unchanged* (skip), *Fill empty values*, *Keep values changed by hand* (overwrites only values no user changed since the record was created or last imported: read from the [audit trail](auditing.md): a value changed before the audit trail recorded it counts as unchanged), *Overwrite*.
4. **Save** creates and updates the records one by one with the user's permissions and the set's rules (the same checks as the edit dialog). The documents are attached to the chosen Files property of every record they produced. The audit entry of each change carries the reason *Document import: file name*. The summary lists created, updated, skipped and failed rows; documents with a failed row stay for another try, the others are removed.

![Import from documents: a moving order read by a local model, the record checked, the document attached to Papers](../assets/screenshots/dynamic-entities-document-import-light.webp){ .shot loading=lazy }

Documents waiting for an import belong to the user who uploaded them (at most 20 at a time, removed after seven days). Without the extraction module or without an AI model the button is hidden and the API answers 403 `dynamic.import_unavailable`; everything runs on a self-hosted model (Ollama) as well.

REST: `GET|POST /api/v1/dynamic/{set}/imports` (the file as form field `file`, optional `?ownerId=`), `DELETE .../imports/{id}`, `POST .../imports/check`, `POST .../imports/save`; reference pictures under `GET|POST /api/v1/dynamic-schemas/{key}/reference-images` (`?propertyId=&x=&y=&width=&height=&hint=`), `PUT|DELETE /api/v1/dynamic-schemas/reference-images/{id}` and `GET .../{id}/content`.

## Mappings

A **mapping** says how records of one set become records of another: a formula per field of the target, in the [formula language](#formulas), over the record of the source. Source and target are any sets: dynamic or compiled (`Customers` to a dynamic `Leads`, `Moves` to `Offers`). Administrators with `DynamicEntities.Mappings.Manage` keep them under *Administration → System → Mappings* (host only): title, *From*, *To*, then one row per field of the target (fields the import can fill; for a dynamic target the properties of its current version without formula, files, time series or "belongs to"). An empty formula leaves the field empty; a required field without a formula is marked (required by the type or, for a dynamic target, by its schema). The rules use the [formula editor](#formulas) with the field explorer beside them. The editor computes every rule on five records of the source as it is typed, names the rules that fail on all of them and shows the **live value** of each rule under it (a field that takes a record shows the record's title) for one record of the preview (*Live values of*, or a click on a row of the preview). *Map by name* fills the empty fields from fields of the source with the same or a similar name (`CustomerName` from `Customer_Name`), a field that takes a record also from a reference of the same name (`{Customer}`, its id), without AI; *Suggest with AI* shows only when an AI model is set up and fills the empty fields (the AI sees the names, labels and types of the fields, no values).

![The mapping editor, dark: the completion offers the members of the customer, the fields of the source on the right](../assets/screenshots/dynamic-entities-mapping-editor-dark.webp){ .shot loading=lazy }

```text
Code      = 'L-' & {Number}
Size      = round({Volume} * 1.1, 2)
Customer  = {Customer.Name}
Contact   = coalesce({Customer.Mail}, 'unknown')
```

![A mapping from moves to moving customers: Map by name filled four fields, a live value under each rule, the explorer with the members of the customer](../assets/screenshots/dynamic-entities-mapping-editor-light.webp){ .shot loading=lazy }

Formulas read the source like the formulas of a property: `{Field}`, references with `{Ref.Field}`, `owner.`, `children("Set")`, value lists and constants. A rule reads only what the user may read: properties with a read permission, references to sets the user cannot view and sensitive or hidden members of compiled sets refuse the save (and the view) with the names that cannot be read. Referenced, owner and child records are read through the user's row and [data filters](../features/data-filters.md): a record he cannot see gives no value; a property with a read permission of another record is never read (an error of the rule), and `children()` reads at most 5000 records per set and record.

### From a compiled set

A compiled set reads the same way, through the EF model of the app: a plain member (`{Number}`; an enum by its name, `Sea`), a reference followed by its path (`{PortOfLoading.UnLoCode}`, at most three references deep), and a collection through `children("Containers")`, with a member for `sum`, `min`, `max`, `avg` (`sum(children("Containers").Weight)`) or without for `count`. The editor offers the references and collections next to the plain members. Every row a path reaches is read as its own set lists it for the user: a set he may not view refuses the rule, a row its row or data filters hide gives no value (a reference) or is left out (a collection), and only the members he may read of it count. A collection whose type has no set of its own (containers that only exist inside their shipment) offers its plain members that are not sensitive. A path that ends at a record (`{PortOfLoading}`) or reads a collection like a reference (`{Containers.Number}`) is an error of its rule that says what to write instead.

A worked example: shipments of a forwarding app (compiled, `CalculatedShipment` with ports, containers and a transport mode) into a dynamic set `ShipmentRecords`, transferred with `Number` as key, then sent on to a carrier:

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

*Transfer* writes the chosen shipments (at most 1000 per transfer) into `ShipmentRecords`; with the key `Number` a second transfer updates them. A [binding](external-apis.md#bindings) on `ShipmentRecords` (`body.route = {From} & '-' & {To}`) then sends them to the API. The same rules also work in a binding on the compiled set itself, without the dynamic set in between: see the example there. The records are loaded with what the rules read (one query per collection) before the rules run.

**Where they are used.** The list of a set and the page of a record have a *Mappings* menu with an entry per mapping from that set:

- **View as: *Target*** shows the records (the list: the selected rows, without a selection all records the user can see, at most 200; the record page: that record) computed as the target, read-only. Nothing is saved, no record is created. Needs read on the source.
- **Transfer to: *Target*** makes each record a new record of the target (the list: the selected rows, at most 1000, the entry is off without a selection and the confirmation names the count; the record page: that record). With a **key of a repeated transfer** (a target field the mapping fills, e.g. `Code`) a record of the target with the same value is updated instead, so transferring the same records again creates no duplicates; without one every transfer creates records. The entry shows only to users who may import the target. Rules are computed first; if one fails on any record nothing is started. The new records go through the [import](../web/import-export.md) of the target as a background job (progress under *Import and export*, the user's realtime topic, failed rows as CSV, *Undo import*), with the user's permissions: read on the source, Create and Import on the target.

![View as: four selected moves computed as offers, nothing saved](../assets/screenshots/dynamic-entities-view-as-dark.webp){ .shot loading=lazy }

Mappings belong to the installation (like schemas), the records they read and write to the user's tenant. Sets and target fields carry the titles of their schema in the user's language. Changes reach open lists and editors live.

**From code.** Every operation is a dispatcher request (`ListDynamicMappingsQuery`, `GetDynamicMappingQuery`, `SaveDynamicMappingCommand`, `DeleteDynamicMappingCommand`, `GetDynamicMappingFieldsQuery`, `PreviewDynamicMappingQuery`, `SuggestDynamicMappingRulesQuery`, `ViewDynamicMappingQuery`, `TransferDynamicMappingCommand`), so the [assistant and MCP](ai.md) reach listing, viewing and transferring with the same checks; managing needs `DynamicEntities.Mappings.Manage`. Behind them `DynamicMappings` (scoped): `ListAsync`, `SaveAsync`, `PreviewAsync`, `ViewAsync(id, ids)`, `TransferAsync(id, ids)`, `SuggestAsync`. The evaluation itself is `MappingEvaluator` in `Coworkee.OData` (registered with the data transfer), usable without dynamic entities: `MappingEvaluator.Evaluate(values, rules, today)` computes `MappingRule(Target, Formula)` over a dictionary (nested objects and JSON included), `EvaluateAsync(set, records, rules)` over records of a registered set with the user's read rights.

REST: `GET /api/v1/dynamic-mappings` (`?source=`), `GET .../fields?source=&target=`, `POST .../preview`, `POST .../suggest`, `GET|PUT|DELETE .../{id}` (`PUT ?concurrencyToken=`), `POST /api/v1/dynamic-mappings`, `POST .../{id}/view` (body `{ "ids": [...] }`, or empty for the first 200 visible records) and `POST .../{id}/transfer` (body `{ "ids": [...] }`, required: a transfer never takes the whole set by default). The request body of save takes `keyTarget`; the list answers `canTransfer` per mapping.

## Permissions and tenants

Each schema defines `Dynamic.<Key>.View`, `.Create`, `.Edit`, `.Delete`, `.Import` and `.Export` (`DynamicEntitiesPermissions.View("Move")`), shown in the role editor under *Dynamic entities* with the schema's title. Administrators hold them through the system role *Admin*. A property can name its own read permission (without it the value is hidden in lists, dialogs and OData) and write permission. With the permission mode *Owner* a schema uses those of the schema its "belongs to" names.

Records are per tenant (`TenantId`, the tenant's query filter); a schema can be limited to chosen tenants. [Data filters](../features/data-filters.md) apply to dynamic sets like to compiled ones.

## What works with dynamic sets today

| Feature | Dynamic sets |
|---|---|
| OData (`$filter`, `$orderby`, `$select`, `$expand` of schema references, `$count`) | yes |
| Facets (values, range; a reference or "belongs to" counts by the target's display, a value list by the value's title) and list search (`$search` over searchable texts) | yes: a property's *Facet* setting is part of the record type, so changing it publishes a new type |
| Export and import of records (data transfer) | yes, with the set's Import and Export permissions |
| Realtime (lists and record pages update) | yes |
| Audit trail and [history](auditing.md) (changes recorded, sensitive values masked, restore of an earlier state) | yes, with the schema's *History* setting: the record page has a *History* tab for users with `Audit.View`; a restore is an edit (the set's Edit permission, the record's version and rules) |
| [Reporting](reporting.md) | yes: the report designer offers published sets as sources |
| [Webhooks](webhooks.md), [alerts](alerts.md) | yes, with `AddAllEntities()`: `<set>.created/updated/deleted` events (the schema's *Webhooks* setting turns them off) and rules over the set |
| Personal data export and erasure | the versions a user published, the jobs they started and the documents waiting for their import (erasure deletes them); values in records are data of the tenant |
| [Global search](search.md) | yes, with the schema's *Search* setting: the display (or the first searchable text) is the hit's title, a hit opens the list |
| Files property | yes: one [attachment](attachments.md) slot per Files property and a tab on the record page; seen by whoever sees the record, changed with Edit |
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

- **Who acts:** in a request the signed-in user; in a seed contributor the system with every permission in the seed's tenant; in a background job the job's user and tenant. Reads need View and see what that user sees (tenant, data filters, "belongs to"). Writes go through the record commands: the rules of the record's version, the set's permissions, audit trail, realtime, webhooks. A refused write throws `DynamicRecordException` with the errors (`Errors[0].Code`, for instance `dynamic.required`, `auth.forbidden`, `dynamic.set_not_found`).
- **`Where(string)`** is System.Linq.Dynamic.Core over the members of the record type: a reference is its key (`CustomerId`), the currency of money `PriceCurrency`.
- **Typed views** (`Set<T>`) map the properties of `T`, or the parameters of its constructor, by name; the first use throws `InvalidOperationException` naming every member the schema lacks or whose type does not fit.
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

Call it in a module of the app (its `ConfigureServices`), so the migrations host sees it too. A schema refers only to schemas declared before it or already published. The seed contributor `CodeSchemaSync` (order -100, once per run) publishes them when the migrations run: a missing schema becomes version 1 (`Source = Code`), a changed declaration the next version, titles or order alone change the current one. Removing or retyping a declared property stops the seed with a message naming schema and property; nothing is written. Seed contributors with a higher order run after it and can already write records of the new sets (the demo's `DemoRecords` does).

A value list from code is synced before the schemas: created when missing, its titles, attributes and declared values set again on every run; values the admin UI added stay. The id of a declared value is the same in every installation, `DynamicValueListBuilder.ValueId("MoveTypes", "Office")`, so code and seeds can set it (`CreateAsync(new { Number = "M-2", Type = DynamicValueListBuilder.ValueId("MoveTypes", "Office") })`).

In the admin UI a schema from code says so; administrators can add properties and groups there, the properties of the code are shown, not removed or changed (`dynamic.declared_in_code`). Properties added in the UI stay when the code changes.

### Names other features read as sets

`IEntitySetNameReservation` (in `Coworkee.OData`) names entity set names that a feature reads as its own, for instance the computed sources of [reporting](reporting.md). The schema rules ask every registered reservation and refuse a schema whose entity set (or key) is taken, so a dynamic set never hides behind another feature's name. Register your own when a feature of the app reads names like entity sets:

```csharp
internal sealed class MyNames : IEntitySetNameReservation
{
    public bool IsTaken(string name) => string.Equals(name, "Dashboards", StringComparison.OrdinalIgnoreCase);
}

services.AddSingleton<IEntitySetNameReservation, MyNames>();
```

## Export and import of schemas

*Export* (list or editor menu) writes the chosen schemas with all their versions as JSON (`GET /api/v1/dynamic-schemas/export?keys=...`); *Import* takes such a file (`POST /api/v1/dynamic-schemas/import`, the file as the body) and reports per schema: created, versions added, imported as draft, unchanged, or failed with the reason. Use it to move schemas from a test to a production installation; records move with the data transfer of each set.

## The demo content

With `--samples` (the default) and the option, the template declares a value list and two schemas in `src/MyApp.Infrastructure/DemoSchemas.cs`:

- **MoveTypes** (value list): *Private* and *Office*, each with a `Rate` per m³ per period (*Private* 85 until the end of 2026, 90 from 2027).
- **DemoCustomer** (`DemoCustomers`, titled *Demo customer*): `Name` (required, unique), `Email`, `Phone`, `Since`, `Until`, `Revenue` (time series from `Since` to `Until`), `Status` (Active, Paused, values facet); groups *Contact* and *Contract* as tabs; display `{{Name}}`.
- **DemoMove** (`DemoMoves`, titled *Demo move*): `Number` (required, unique), `Customer` (belongs to), `Date`, `Type` (value list *MoveTypes*, values facet), `Volume` (minimum 0, range facet), `Estimate` (formula `round({Volume} * {Type.Rate}, 2)`), `Price` (money), `Status` (Open, Planned, Done, values facet), `Notes`, `Papers` (files); `Number`, `Date`, `Type`, `Volume` and `Price` are read from documents by the import; display `{{Number}} - {{Customer.Name}}`; permission mode Owner.

`src/MyApp.Migrations/DemoRecords.cs` seeds three customers with eight moves into a new development database; the shared demo roles get `Dynamic.DemoCustomer.View` (and through the owner mode the moves). The names start with *Demo* because a schema's key and entity set must not repeat an entity of the app (the schema rules refuse a name a compiled entity or its set has: "The name 'Customer' is taken already."): the starter specs *Shop*, *ERP* and *Workshop* have a `Customer` of their own, and so may any app that turns the option on later (`coworkee add dynamicEntities`). `tests/MyApp.Api.Tests/DemoSchemaTests.cs` checks that the schemas publish, a move belongs to its customer, its estimate is computed from the rate of its type and the view permission reads both without writing. Delete the three files to start without them; the published schemas stay in the database until archived.

## Operations

- **Several replicas:** a publish raises a generation number in `cw.DynamicEntityStates`; every replica compares it once per request that touches a dynamic route and rebuilds its sets before answering, so no request sees stale columns. Realtime tells open browsers.
- **The `dyn` schema** holds one table per schema (`dyn.Moves`), created and changed by publishes, not by migrations. Database backups include it: [backups](backups.md) and `coworkee db backup` copy the whole database. Restore the core tables and `dyn` together.
- **Providers:** PostgreSQL and SQL Server. On SQLite the tables are named `dyn_<Set>` (no schemas); it passes the tests, but is meant for development.
- **No retrying execution strategy:** publish, raise and saves with records that belong together open their own transaction; a connection with `EnableRetryOnFailure` ends there in EF's exception. `UseCoworkeeDatabase` and the template do not turn retries on.
- **Loaded types stay:** every shape of a schema is a type emitted in memory; an old one stays loaded until the process restarts (a few kilobytes per publish).

## Limits

- "Belongs to" targets schemas only; a dynamic record cannot belong to a compiled record (a shipment) yet.
- The display text of a record is stored when the record is saved: renaming a customer does not update the display of its moves until they are saved again.
- Schemas, value lists and constants are defined per installation, not per tenant.
- Computed values are stored: a value computed with today's rate stays until the record is saved or recomputed again; a change of a referenced record (`{Customer.Name}`) is not followed.
- The aggregate of a time series cannot be sorted or filtered in lists.
- Not yet: mappings and sends to external APIs (later parts), comments and tags on records.
- The import from documents saves in the request: a few hundred rows per check and save are fine, larger batches belong to the data transfer of the set.
- A raise of a version writes one audit entry on the record it started from, not one per record it changed.
