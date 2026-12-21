# External APIs

`Coworkee.ExternalApis` (server) and `Coworkee.Client.Blazor.ExternalApis` (client) send records of the app to the APIs of other systems: an order to a carrier, an invoice to a portal, a filing to an authority. Administrators set up a **connection** (base address and sign-in), its **operations** (imported from an OpenAPI document or entered by hand) and **bindings** of an operation to an entity set, with a formula per parameter and body field. Users then send the selected records from the list or the record page; the server calls the API as a **job** in the background, retries what failed on the way, asks for the status of long-running work and logs every request and answer.

It works with every entity set, compiled or [dynamic](dynamic-entities.md), and needs neither. Outgoing calls share the protection and plumbing of the [webhooks](webhooks.md#protection-against-ssrf).

## Turning it on

- **New app:** `coworkee new MyApp --external-apis` (*Everything* includes it).
- **Existing app:** `coworkee add externalApis` adds the packages, the module, the client registration, the router assembly and the migration `AddExternalApis`.
- **By hand:**

```csharp
// API and migrations: tables, endpoints, permissions, the job runner
[DependsOn(typeof(CoworkeeExternalApisModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

```csharp
// WebAssembly client: the page External APIs, the send menu on lists and record pages
builder.Services.AddCoworkeeExternalApis(baseAddress);
```

Add `typeof(Coworkee.Client.Blazor.ExternalApis.ExternalApisClientExtensions).Assembly` to the router's assemblies (`Routes.Assemblies`), then a migration: it adds `cw.ExternalApiConnections`, `cw.ExternalApiOperations`, `cw.ExternalApiBindings`, `cw.ExternalApiJobs` and `cw.ExternalApiCalls`.

## Connections

*Administration → System → External APIs*, tab *Connections* (`ExternalApis.Manage`). A connection has a **key** (`ofd`, letters, digits, `-` and `_`), a title, a **base address** and a **sign-in**:

| Sign-in | What is sent |
|---|---|
| None | nothing |
| Bearer token | `Authorization: Bearer <token>` |
| API key | the key in a header or a query parameter of the name you give |
| User and password | `Authorization: Basic ...` |
| OAuth client credentials | a token from the token address (client id and secret, optional scope), fetched once and kept until shortly before it expires |

The secret (token, key, password, client secret) is stored protected with ASP.NET Core Data Protection like the secrets of webhooks and is never shown again; an empty field on save keeps it, unless the base address, the service, the token address or the sign-in (kind, name, place of the key) changes: then the secret has to be entered again, so a stored secret never goes to a new destination. In logs it shows as `***`, also a key in the query, and so does every request or answer header whose name looks like a credential (`Authorization`, `Cookie`, `Set-Cookie`, `...-Token`, `...-Key`). Put credentials on the connection, not as fixed header values of an operation.

The base address may hold `{setting:Name}` placeholders (or `{{Name}}`, as other tools write them), replaced at every call by the value of a [setting](settings.md) (`https://{setting:Ofd.Host}/v1`) or, when no setting has that name, of a [constant](dynamic-entities.md#constants) administrators define with the dynamic entities (`{{OFD_URL}}/v1`: the value of the period that holds today). Settings come first and must not be encrypted; a name that is neither a setting nor a constant is refused when the connection is saved (*There is no setting or constant 'OFD_URL'.*), a constant without a value today fails the call (*The constant 'OFD_URL' has no value today.*). A constant needs no code: an administrator adds it under *Value lists → Constants*, also to change the address later. Instead of an address a connection can name a service of the *Services* page: its address is used and the base address becomes a path below it. Every address (base, token, resolved service) passes the URL guard of the webhooks when saved and again at every call.

A local endpoint such as `http://127.0.0.1:8799` is refused when saved ("The address needs https.", "The address points into a private network."), as it would be for a webhook. To try a connection without an API of your own, give a base address below the capture listener of [Midway](../hosting/midway.md) (the address the webhook dialog offers as *Send to Midway*, with a last segment of your own such as `/carrier`): the URL guard lets exactly that listener through, it answers every call with `200 {"ok":true}` and Midway shows each request with its headers and body. The listener's port changes with every start of the app host, so such a connection is for trying out only.

![The connections: Carrier with an API key, pointed to the capture listener of Midway](../assets/screenshots/external-apis-connections-light.webp){ .shot loading=lazy }

![A connection to a local http address is refused: The address needs https.](../assets/screenshots/external-apis-connection-blocked-dark.webp){ .shot loading=lazy }

## Operations

Tab *Operations*. An operation is one call of a connection: **key** (code names it `<connection>.<operation>`, e.g. `ofd.submit`), title, method, path below the base address and **parameters**: name, where it goes (path, query, header), required, a fixed value. `{name}` in the path is a path parameter.

**Import OpenAPI** reads an OpenAPI 3 or Swagger 2 document as JSON or YAML (at most 5 MB; external references are not loaded) and makes an operation per path and method, the key from the `operationId` or method and path, with its path, query and header parameters and the fields of a JSON body. Importing again updates operations of the same key and keeps their status settings, the idempotency key and the fixed values of parameters that are still there.

The dialog takes the document three ways:

| Source | |
|---|---|
| File | a `.json`, `.yaml` or `.yml` file of at most 5 MB, read in the browser; the text stays editable before the import |
| Address | the server fetches the document (`ExternalApiImportRequest.Url`): an absolute address, or a path such as `/swagger.yaml` below the connection's base address (with its service and settings); `{{Name}}` and `{setting:Name}` take the value of a setting or a constant, as in the base address. The fetch goes through the URL guard of outgoing calls (https, no private networks, allowed ports, no redirects) with the webhooks' timeout and reads at most 5 million characters. *Sign in with the connection* (`WithAuth`) sends the connection's credentials along, only to the host of its base address (scheme, host and port); for another host the import is refused |
| Paste | the JSON or YAML text |

An address of another tool such as `{{WAY2OFD_URL}}/API/swagger.yaml` works as it is when the app has a setting or a constant `WAY2OFD_URL`; when the connection's base address is that system already, `/API/swagger.yaml` is enough.

![Import OpenAPI from an address: {{WAY2OFD_URL}}/API/swagger.yaml, signed in with the connection (Mint)](../assets/screenshots/external-apis-import-address-light.webp){ .shot loading=lazy }

![Import OpenAPI from a YAML file: the text stays editable before the import, dark](../assets/screenshots/external-apis-import-file-dark.webp){ .shot loading=lazy }

![Import OpenAPI from pasted YAML](../assets/screenshots/external-apis-import-paste-light.webp){ .shot loading=lazy }

```csharp
// from code, as the dialog does
await dispatcher.SendAsync(new ImportExternalApiOperationsCommand(new ExternalApiImportRequest(connectionId, null, "/API/swagger.yaml", WithAuth: true)), ct);
```

The **body** is one of:

| Body | Calls | Content |
|---|---|---|
| No body | one per record | nothing |
| One call per record | one per record | the record's object |
| One call, the records as array | one for all | `[ {...}, {...} ]` |
| One call, the records in an object | one for all | `{ "data": { "items": [ ... ] } }` for the path `data.items` |

Path, query and header parameters of a call for all records take the values of the first record.

The **answer** is either **direct** (the call's answer is the result) or **waits for a result**: a path in the answer gives the id of the work (`id`, `ticket.id`), the status address (`/jobs/{id}`, `{id}` is that id) is asked by the server until the status field holds one of the values for done or for failed. The first question comes after 10 seconds, then the wait doubles up to 10 minutes; after 24 hours without a final status the job fails.

**Send an idempotency key** adds `Idempotency-Key: <job id>` to the call, the same id on every try, so an API that supports it recognises a repeated call. Only then is a POST or PATCH tried again after a timeout or a 5xx answer; without it a POST or PATCH that may have reached the API fails at once (*Send again* repeats it by hand). GET, PUT and DELETE are always repeated, and so is any call that never left (blocked, no connection) or answered 429.

![An operation imported from OpenAPI: POST /bookings with the header X-Depot, one call per record, an idempotency key](../assets/screenshots/external-apis-operation-dark.webp){ .shot loading=lazy }

An operation can **follow** another: once a job of that operation succeeded, its dialog offers the follow-up (fetch the document of a filing, cancel a booking). The follow-up gets the job's result id as `id` and the top-level members of the result as values of its parameters.

## Bindings

Tab *Bindings*. A binding puts an operation on an entity set (`Orders`, `Customers`, a dynamic `Moves`) under a title, the entry of the send menu. Its **rules** give each target a formula in the [formula language](dynamic-entities.md#formulas) over the record: a parameter by its name, a body field as `body.<path>`:

```text
orderId          = {Number}
body.recipient   = {Customer.Name}
body.total       = round({Total} * 1.19, 2)
X-Reference      = 'APP-' & {Number}
```

A rule reads only what the sending user may read (properties with a read permission, data filters, sets the user cannot view), like the rules of [mappings](dynamic-entities.md#mappings): a rule that reads more is refused when the binding is saved by someone who may not read it, and a send fails with the record and the reason when the record cannot be read. Required and path parameters need a rule or a fixed value.

A binding on a compiled set reads its references and collections the same way ([from a compiled set](dynamic-entities.md#from-a-compiled-set)). Shipments sent in one call, `items` holding a body per shipment (operation with body *Object*, items path `items`; at most 500 records per send):

```text
body.number      = {Number}
body.pol         = {PortOfLoading.UnLoCode}
body.polName     = {PortOfLoading.Name}
body.pod         = {PortOfDischarge.UnLoCode}
body.mode        = {Mode}
body.containers  = count(children("Containers"))
body.weight      = sum(children("Containers").Weight)
```

```json
{ "items": [ { "number": "S-1", "pol": "DEHAM", "polName": "Hamburg", "pod": "CNSHA", "mode": "Sea", "containers": 2, "weight": 14.5 }, ... ] }
```

A port the sending user may not see is `null` in the body; a user without the permission of the ports cannot send with these rules (the send names the record and the rule).

![A binding on moves: a formula per header and body field](../assets/screenshots/external-apis-binding-light.webp){ .shot loading=lazy }

## Sending

The **send menu** (cloud icon) appears on the list and the record page of a set only where a binding exists and the user has `ExternalApis.Send`. On a list it sends the selected rows (at most 500), on a record page that record; the confirmation names the count and the target and says that it cannot be undone. Each call becomes a job; a message says that the results show under *External APIs*, which the menu's entry *Jobs* opens.

The list shows the menu only on tables with multiple selection (all lists of the library and of dynamic sets have it); an app's own table without it has no send action there, the record page still has one.

## Jobs

The tab *Jobs* lists the jobs: senders see their own, `ExternalApis.Manage` sees all. Status: *Queued*, *Running*, *Waiting for the result*, *Succeeded*, *Failed*. The job dialog shows the result, the result id, the records and every **call** (send, status question, token) with request, answer, status code and duration; bodies are cut at 16,000 characters, secrets masked.

![The jobs: sent moves, succeeded and failed](../assets/screenshots/external-apis-jobs-dark.webp){ .shot loading=lazy }

- **Retries.** A call that fails on the way (network, timeout, 408, 429, 5xx) is tried again after 30 seconds, then 60, at most 3 tries in all; other answers (400, 422, ...) fail the job at once. A POST or PATCH is repeated only with the idempotency key (see [Operations](#operations)). A status question that answers 404 or 425 in its first three tries counts as "not known yet"; it carries the header parameters of the operation.
- **One run per job.** A job is claimed before it is sent; a second run of the same job (a queue that delivers twice, the sweep, two servers) does nothing. A run that breaks off fails with its message, a status question goes on later.
- **Left jobs.** Every 5 minutes the server queues again a job that is queued or waiting and has not changed for longer than `MaxDelay` plus 5 minutes (a queue that failed after the save, a scheduled run lost with a restart).
- **Send again** starts a failed job from the beginning with the request it was made with.
- **Explain the error** asks the app's [AI model](ai.md) to explain the failed call in the user's language (from the request, answer and status); without an AI model the button is not there.
- Pages update live: a job's progress reaches its sender and the managers, changes of connections, operations and bindings reach every open page.

![A failed job: three tries to an unknown host, each call with its request, and Send again](../assets/screenshots/external-apis-job-light.webp){ .shot loading=lazy }

## From code and workflows

```csharp
public sealed class SubmitOrders(IExternalApis externalApis)
{
    public Task<Result<IReadOnlyList<ExternalApiJobDto>>> RunAsync(IEnumerable<OrderDto> orders, CancellationToken ct) =>
        externalApis.SendAsync("ofd.submit", orders, ct);
}
```

`SendAsync(operation, records)` serializes each object as JSON: parameters read the member of their name, the body is the object (or all objects, by the body mode). `SendAsync(bindingId, ids)` sends records through a binding as the send menu does. Both run as the current user with `ExternalApis.Send` and return the jobs.

Every operation is a dispatcher request with `[RequiresPermission]`, so the [MCP server](mcp.md), the assistant and workflows reach them too: `GetExternalApiConnectionsQuery`, `SaveExternalApiConnectionCommand`, `DeleteExternalApiConnectionCommand`, `GetExternalApiOperationsQuery`, `SaveExternalApiOperationCommand`, `DeleteExternalApiOperationCommand`, `ImportExternalApiOperationsCommand`, `GetExternalApiBindingsQuery`, `SaveExternalApiBindingCommand`, `DeleteExternalApiBindingCommand`, `GetExternalApiOffersQuery`, `SendExternalApiCommand`, `SendExternalApiRecordsCommand`, `GetExternalApiJobsQuery`, `GetExternalApiJobQuery`, `RetryExternalApiJobCommand`, `StartExternalApiFollowUpCommand`, `ExplainExternalApiJobCommand`. The commands that carry credentials are no AI tools.

In an [Elsa workflow](workflows-elsa.md) the activity *Send command* sends `SendExternalApiRecordsCommand` with `{"operation": "ofd.submit", "records": [ ... ]}` as the user it runs as.

REST under `/api/v1/external-apis`: `connections`, `operations` (`?connectionId=`), `operations/import`, `bindings` (`?entitySet=`), each with `POST`, `PUT .../{id}` and `DELETE .../{id}`; `GET offers/{entitySet}`, `POST bindings/{id}/send` (body: the ids), `GET jobs` (`?entitySet=&recordId=&take=`), `GET jobs/{id}`, `POST jobs/{id}/retry`, `POST jobs/{id}/explain`, `POST jobs/{id}/follow-up/{operationId}`.

## Permissions and tenants

| Permission | Allows |
|---|---|
| `ExternalApis.Send` | the send menu, sending through bindings and from code, the own jobs, retry and explanation of them. Code and workflows may send any JSON to any operation of the tenant with it (`SendExternalApiRecordsCommand`): give it to roles you trust with every connection |
| `ExternalApis.Manage` | connections, operations, bindings and every job; implies Send |

Connections, operations, bindings and jobs belong to a tenant: each tenant connects its own systems with its own credentials and sees only its own jobs.

## Configuration

`Coworkee:ExternalApis` in the configuration:

| Option | Default | |
|---|---|---|
| `MaxAttempts` | `3` | tries of a call that failed on the way, the first included |
| `FirstRetryDelay` | `00:00:30` | wait before the second try, doubled for each further one |
| `FirstPollDelay` | `00:00:10` | wait before the first status question, doubled for each further one |
| `MaxDelay` | `00:10:00` | the longest wait between tries or questions |
| `PollFor` | `24:00:00` | how long the server asks for the status before the job fails |
| `LogBodyLimit` | `16000` | characters of a body kept in the log |
| `MostRecords` | `500` | records of one send |

The network protection is that of the webhooks (`Coworkee:Webhooks`: `RequireHttps`, `AllowPrivateNetworks`, `AllowedPorts`, the timeout) and its [settings page](webhooks.md#settings) applies to both. So switching on private networks for a webhook test also lets connections reach the inner network. Tests against a local server set `RequireHttps=false`, `AllowPrivateNetworks=true` and its port in `AllowedPorts`.

## Limits

- JSON APIs only: bodies go out as `application/json`. Answers are read and searched for the result id and status up to 1,000,000 characters; the log keeps the first `LogBodyLimit`. An address with the record's values may have 6000 characters, a body 10,000,000.
- OpenAPI import takes documents of at most 5 MB (5 million characters from an address), no external references; an address is fetched without redirects.
- No schedule of its own: sending on a time or an event goes through a [workflow](workflows-elsa.md) or code.
- Jobs and calls stay until deleted with their tenant; there is no retention rule for them yet.
- Changes of connections, operations and bindings are not checked for concurrent edits: the last save wins.
