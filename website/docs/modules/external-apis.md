# External APIs

`Coworkee.ExternalApis` (server) and `Coworkee.Client.Blazor.ExternalApis` (client) send records of the app to the APIs of other systems: an order to a carrier, an invoice to a portal, a filing to an authority. Administrators set this up in three steps:

- a **connection** with the base address and the sign-in,
- its **operations**, imported from an OpenAPI document or entered by hand,
- **bindings** of an operation to an entity set, with a formula per parameter and body field.

Users then send the selected records from the list, or a single one from its record page. The server calls the API as a **job** in the background. It retries calls that failed on the way, asks for the status of long-running work and logs every request and answer.

It works with every entity set, compiled or [dynamic](dynamic-entities.md); you do not need the dynamic entities module for it. Outgoing calls use the same protection as the [webhooks](webhooks.md#protection-against-ssrf).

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

Add `typeof(Coworkee.Client.Blazor.ExternalApis.ExternalApisClientExtensions).Assembly` to the router's assemblies (`Routes.Assemblies`). Then create a migration, which adds `cw.ExternalApiConnections`, `cw.ExternalApiOperations`, `cw.ExternalApiBindings`, `cw.ExternalApiJobs` and `cw.ExternalApiCalls`.

## Connections

Connections are on the tab *Connections* under *Administration → System → External APIs* (`ExternalApis.Manage`). A connection has a **key** (such as `ofd`; letters, digits, `-` and `_`), a title, a **base address** and a **sign-in**:

| Sign-in | What is sent |
|---|---|
| None | nothing |
| Bearer token | `Authorization: Bearer <token>` |
| API key | the key in a header or a query parameter of the name you give |
| User and password | `Authorization: Basic ...` |
| OAuth client credentials | a token from the token address (client id and secret, optional scope), fetched once and reused until shortly before it expires |

The secret (token, key, password, client secret) is stored protected with ASP.NET Core Data Protection, like the secrets of webhooks, and is never shown again. If you leave the field empty when you save, the secret stays as it is. If you change the base address, the service, the token address or the sign-in (kind, name or place of the key), you have to enter it again, so that a stored secret is never sent to a new destination.

Logs show `***` instead of the secret, also for a key in the query. The same applies to every request or answer header whose name looks like a credential (`Authorization`, `Cookie`, `Set-Cookie`, `...-Token`, `...-Key`). Put credentials on the connection and not into fixed header values of an operation.

The base address may contain placeholders, written `{setting:Name}` or, as in other tools, `{{Name}}`. They are replaced at every call:

- first by the value of a [setting](settings.md) (`https://{setting:Ofd.Host}/v1`), which must not be encrypted;
- if there is no such setting, by the value of a [constant](dynamic-entities.md#constants) that administrators define with the dynamic entities (`{{OFD_URL}}/v1`). The value of the period that includes today is used.

If a name is neither a setting nor a constant, the connection cannot be saved (*There is no setting or constant 'OFD_URL'.*). If a constant has no value for today, the call fails (*The constant 'OFD_URL' has no value today.*). A constant needs no code: administrators add it under *Value lists → Constants* and can change the address there later.

Instead of an address, a connection can name a service of the *Services* page. The address of the service is then used, and the base address becomes a path below it. Every address (base, token, resolved service) goes through the URL guard of the webhooks, both when it is saved and at every call.

As with a webhook, a local endpoint such as `http://127.0.0.1:8799` is refused when you save it ("The address needs https.", "The address points into a private network.").

To try a connection without an API of your own, use the capture listener of [Midway](../hosting/midway.md). Take the address that the webhook dialog offers as *Send to Midway* and give it a last segment of your own, such as `/carrier`. The URL guard makes an exception for this listener. It answers every call with `200 {"ok":true}`, and Midway shows each request with its headers and body. The listener's port changes with every start of the app host, so such a connection is only good for trying things out.

![The connections: Carrier with an API key, pointed to the capture listener of Midway](../assets/screenshots/external-apis-connections-light.webp){ .shot loading=lazy }

![A connection to a local http address is refused: The address needs https.](../assets/screenshots/external-apis-connection-blocked-dark.webp){ .shot loading=lazy }

## Operations

An operation (tab *Operations*) is one call of a connection. It has a **key**, a title, a method, a path below the base address and **parameters**. In code you refer to it as `<connection>.<operation>`, e.g. `ofd.submit`. A parameter has a name and a place (path, query, header); it can be required and can have a fixed value. `{name}` in the path is a path parameter.

**Import OpenAPI** reads an OpenAPI 3 or Swagger 2 document as JSON or YAML (at most 5 MB; external references are not loaded). It creates one operation per path and method, with the path, query and header parameters and the fields of a JSON body. The key comes from the `operationId` or, without one, from method and path. When you import again, operations with the same key are updated. They keep their status settings, the idempotency key and the fixed values of parameters that still exist.

The dialog accepts the document in three ways:

| Source | |
|---|---|
| File | a `.json`, `.yaml` or `.yml` file of at most 5 MB, read in the browser; the text stays editable before the import |
| Address | the server fetches the document (`ExternalApiImportRequest.Url`). Use an absolute address, or a path such as `/swagger.yaml` below the connection's base address (with its service and settings). `{{Name}}` and `{setting:Name}` stand for a setting or a constant, as in the base address. The request goes through the URL guard of outgoing calls (https, no private networks, allowed ports, no redirects) with the timeout of the webhooks and reads at most 5 million characters. *Sign in with the connection* (`WithAuth`) sends the connection's credentials along, but only to the host of its base address (scheme, host and port); for another host the import is refused |
| Paste | the JSON or YAML text |

An address copied from another tool, such as `{{WAY2OFD_URL}}/API/swagger.yaml`, works unchanged if the app has a setting or a constant `WAY2OFD_URL`. If the connection's base address already points to that system, `/API/swagger.yaml` is enough.

![Import OpenAPI from an address: {{WAY2OFD_URL}}/API/swagger.yaml, signed in with the connection (Mint)](../assets/screenshots/external-apis-import-address-light.webp){ .shot loading=lazy }

![Import OpenAPI from a YAML file: the text stays editable before the import, dark](../assets/screenshots/external-apis-import-file-dark.webp){ .shot loading=lazy }

![Import OpenAPI from pasted YAML](../assets/screenshots/external-apis-import-paste-light.webp){ .shot loading=lazy }

```csharp
// from code, as the dialog does
await dispatcher.SendAsync(new ImportExternalApiOperationsCommand(new ExternalApiImportRequest(connectionId, null, "/API/swagger.yaml", WithAuth: true)), ct);
```

There are four kinds of **body**:

| Body | Calls | Content |
|---|---|---|
| No body | one per record | nothing |
| One call per record | one per record | the record's object |
| One call, the records as array | one for all | `[ {...}, {...} ]` |
| One call, the records in an object | one for all | `{ "data": { "items": [ ... ] } }` for the path `data.items` |

When one call sends all records, its path, query and header parameters take the values of the first record.

The **answer** is either **direct**, so the call's answer is the result, or the operation **waits for a result**. In that case a path in the answer gives the id of the work (`id`, `ticket.id`). The server then asks the status address (`/jobs/{id}`, where `{id}` is that id) until the status field contains one of the values for done or failed. It first asks after 10 seconds, then doubles the wait up to 10 minutes. After 24 hours without a final status the job fails.

**Send an idempotency key** adds `Idempotency-Key: <job id>` to the call. The id is the same on every try, so an API that supports the header recognises a repeated call. Only with this key is a POST or PATCH tried again after a timeout or a 5xx answer. Without it, a POST or PATCH that may have reached the API fails at once, and *Send again* repeats it by hand. GET, PUT and DELETE are always repeated, and so is any call that was never sent (blocked, no connection) or was answered with 429.

![An operation imported from OpenAPI: POST /bookings with the header X-Depot, one call per record, an idempotency key](../assets/screenshots/external-apis-operation-dark.webp){ .shot loading=lazy }

An operation can **follow** another one. Once a job of the first operation has succeeded, its dialog offers the follow-up, for example to fetch the document of a filing or to cancel a booking. The follow-up receives the result id of the job as `id` and the top-level members of the result as values for its parameters.

## Bindings

A binding (tab *Bindings*) makes an operation available on an entity set (`Orders`, `Customers`, a dynamic `Moves`). Its title is the entry in the send menu. Its **rules** give each target a formula in the [formula language](dynamic-entities.md#formulas), computed from the record. A parameter is addressed by its name, a body field as `body.<path>`:

```text
orderId          = {Number}
body.recipient   = {Customer.Name}
body.total       = round({Total} * 1.19, 2)
X-Reference      = 'APP-' & {Number}
```

Like the rules of [mappings](dynamic-entities.md#mappings), a rule only reads what the sending user may read; read permissions of properties, data filters and the view permission of sets all apply. A binding with a rule that reads more cannot be saved by someone who may not read it. If a record cannot be read while sending, the send fails and names the record and the reason. Required parameters and path parameters need a rule or a fixed value.

A binding on a compiled set reads references and collections the same way ([from a compiled set](dynamic-entities.md#from-a-compiled-set)). The following example sends shipments in one call, with one entry per shipment in `items`. The operation has the body *Object* and the items path `items`; one send takes at most 500 records:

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

If the sending user may not see a port, it is `null` in the body. A user without the permission for ports cannot send with these rules at all; the error names the record and the rule.

![A binding on moves: a formula per header and body field](../assets/screenshots/external-apis-binding-light.webp){ .shot loading=lazy }

## Sending

The **send menu** (cloud icon) appears on the list and the record page of a set if a binding exists for it and the user has `ExternalApis.Send`. On a list it sends the selected rows (at most 500), on a record page that record. The confirmation shows the number of records and the target and warns that sending cannot be undone. Each call becomes a job. A message then says that the results appear under *External APIs*; the menu entry *Jobs* opens that page.

On lists, the menu only appears if the table has multiple selection, as all lists of the library and of dynamic sets do. If a table of your own app does not have it, users can still send from the record page.

## Jobs

The tab *Jobs* lists the jobs. Senders see their own, users with `ExternalApis.Manage` see all. The status is *Queued*, *Running*, *Waiting for the result*, *Succeeded* or *Failed*. The job dialog shows the result, the result id, the records and every **call** (send, status question, token) with request, answer, status code and duration. Bodies are cut at 16,000 characters, and secrets are masked.

![The jobs: sent moves, succeeded and failed](../assets/screenshots/external-apis-jobs-dark.webp){ .shot loading=lazy }

- **Retries.** A call that fails on the way (network, timeout, 408, 429, 5xx) is tried again after 30 seconds and then after 60, with at most 3 tries in all. Any other error (400, 422, ...) fails the job at once. A POST or PATCH is only repeated with the idempotency key (see [Operations](#operations)). If a status question is answered with 404 or 425 in its first three tries, this counts as "not known yet". Status questions are sent with the header parameters of the operation.
- **One run per job.** A run claims its job before it sends anything. A second run of the same job does nothing, whether it comes from a queue that delivers twice, from the regular sweep or from another server. If a run breaks off, the job fails with the error message; a status question is continued later.
- **Stuck jobs.** Every 5 minutes the server looks for jobs that are queued or waiting and have not changed for longer than `MaxDelay` plus 5 minutes, and queues them again. This happens when queueing failed after the save or a scheduled run was lost in a restart.
- **Send again** starts a failed job from the beginning, with its original request.
- **Explain the error** asks the app's [AI model](ai.md) to explain the failed call in the user's language, based on the request, answer and status. Without an AI model the button is hidden.
- **Live updates.** Senders and managers see the progress of a job live. Changes to connections, operations and bindings reach every open page.

![A failed job: three tries to an unknown host, each call with its request, and Send again](../assets/screenshots/external-apis-job-light.webp){ .shot loading=lazy }

## From code and workflows

```csharp
public sealed class SubmitOrders(IExternalApis externalApis)
{
    public Task<Result<IReadOnlyList<ExternalApiJobDto>>> RunAsync(IEnumerable<OrderDto> orders, CancellationToken ct) =>
        externalApis.SendAsync("ofd.submit", orders, ct);
}
```

`SendAsync(operation, records)` serializes each object as JSON. Each parameter reads the member of the same name; the body is the object, or all objects, depending on the kind of body. `SendAsync(bindingId, ids)` sends records through a binding, as the send menu does. Both run as the current user, who needs `ExternalApis.Send`, and return the jobs.

Everything here is a dispatcher request with `[RequiresPermission]`, so the [MCP server](mcp.md), the assistant and workflows can use it too: `GetExternalApiConnectionsQuery`, `SaveExternalApiConnectionCommand`, `DeleteExternalApiConnectionCommand`, `GetExternalApiOperationsQuery`, `SaveExternalApiOperationCommand`, `DeleteExternalApiOperationCommand`, `ImportExternalApiOperationsCommand`, `GetExternalApiBindingsQuery`, `SaveExternalApiBindingCommand`, `DeleteExternalApiBindingCommand`, `GetExternalApiOffersQuery`, `SendExternalApiCommand`, `SendExternalApiRecordsCommand`, `GetExternalApiJobsQuery`, `GetExternalApiJobQuery`, `RetryExternalApiJobCommand`, `StartExternalApiFollowUpCommand`, `ExplainExternalApiJobCommand`. The commands that carry credentials are not available as AI tools.

In an [Elsa workflow](workflows-elsa.md), the activity *Send command* sends `SendExternalApiRecordsCommand` with `{"operation": "ofd.submit", "records": [ ... ]}`. It runs as the user of the activity.

REST under `/api/v1/external-apis`: `connections`, `operations` (`?connectionId=`), `operations/import`, `bindings` (`?entitySet=`), each with `POST`, `PUT .../{id}` and `DELETE .../{id}`; `GET offers/{entitySet}`, `POST bindings/{id}/send` (body: the ids), `GET jobs` (`?entitySet=&recordId=&take=`), `GET jobs/{id}`, `POST jobs/{id}/retry`, `POST jobs/{id}/explain`, `POST jobs/{id}/follow-up/{operationId}`.

## Permissions and tenants

| Permission | Allows |
|---|---|
| `ExternalApis.Send` | using the send menu, sending through bindings and from code, seeing one's own jobs, sending them again and having their errors explained. Code and workflows can use it to send any JSON to any operation of the tenant (`SendExternalApiRecordsCommand`), so give it only to roles you trust with every connection |
| `ExternalApis.Manage` | managing connections, operations and bindings, and seeing every job; includes Send |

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

The network protection is that of the webhooks (`Coworkee:Webhooks`: `RequireHttps`, `AllowPrivateNetworks`, `AllowedPorts`, the timeout), and the [settings page](webhooks.md#settings) there applies to both. If you allow private networks to test a webhook, connections can reach the internal network too. For tests against a local server, set `RequireHttps=false` and `AllowPrivateNetworks=true` and add its port to `AllowedPorts`.

## Limits

- Only JSON APIs are supported; bodies are sent as `application/json`. Answers are read up to 1,000,000 characters to find the result id and the status; the log keeps the first `LogBodyLimit`. An address, including the values of the record, can have 6000 characters, a body 10,000,000.
- The OpenAPI import takes documents of at most 5 MB (5 million characters from an address) without external references. When it fetches an address, it does not follow redirects.
- There is no schedule of its own. To send at a certain time or on an event, use a [workflow](workflows-elsa.md) or code.
- Jobs and calls stay until they are deleted with their tenant; there is no retention rule for them yet.
- Connections, operations and bindings are not checked for concurrent edits: the last save wins.
