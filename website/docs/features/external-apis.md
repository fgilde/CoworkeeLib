---
title: "External APIs for Blazor apps"
description: "Send records of a .NET app to the APIs of other systems: connections with protected credentials, operations imported from OpenAPI, bindings with formulas per field, a send action on lists and record pages, and server jobs with retries, status polling, logs and an AI explanation of errors."
---

# External APIs

```csharp
[DependsOn(typeof(CoworkeeExternalApisModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;

builder.Services.AddCoworkeeExternalApis(baseAddress);
```

That is the setup (plus one migration). In a new app it is the template option `--external-apis`, in an existing one `coworkee add externalApis`. Administrators then connect other systems under *Administration → System → External APIs*: a base address and a sign-in (bearer token, API key, user and password, OAuth client credentials), the secret stored protected and never shown again.

## Import, bind, send

An OpenAPI 3 or Swagger 2 document (JSON or YAML; a file, an address the server fetches, or pasted) gives the **operations** of a connection, with their path, query and header parameters and body fields. A **binding** puts an operation on any entity set, compiled or dynamic, with a formula per parameter and field (`body.total = round({Total} * 1.19, 2)`) that reads only what the sending user may read. The formulas use the [formula editor](../modules/dynamic-entities.md#formulas): completion of the fields of the set (references with their members, `children("…")`) and functions, a check with the nearest name, the field explorer, and a mark on required parameters without a formula. Lists and record pages of that set get a send menu, the confirmation names how many records go where.

![A binding on moves: a formula per header and body field](../assets/screenshots/external-apis-binding-dark.webp){ .shot loading=lazy }

## Jobs on the server

Every call is a job: one per record, or one for all records as an array or inside an object. The server retries what failed on the way (network, timeouts, 429, 5xx) with growing waits, asks for the status of long-running work until it is done, and logs each request and answer with secrets masked. A failed job is sent again from its dialog, and the app's AI model explains the error in the user's language. A follow-up operation picks up the result: fetch the document of a filing, cancel a booking.

![The jobs of sent moves](../assets/screenshots/external-apis-jobs-light.webp){ .shot loading=lazy }

## From code too

```csharp
await externalApis.SendAsync("ofd.submit", orders, ct);
```

Every step is a dispatcher request with its permission (`ExternalApis.Send`, `ExternalApis.Manage`), so the MCP server, the assistant and Elsa workflows send too. Calls pass the same SSRF protection as the webhooks; each tenant has its own connections and sees its own jobs.

Everything in detail, with body modes, status polling, configuration and limits: [External APIs](../modules/external-apis.md).
