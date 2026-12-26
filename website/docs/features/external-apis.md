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

This is the whole setup, plus one migration. For a new app, use the template option `--external-apis`; for an existing one, run `coworkee add externalApis`. Administrators then connect other systems under *Administration → System → External APIs*: a base address and a sign-in (bearer token, API key, user and password, OAuth client credentials). The secret is stored protected and never shown again.

## Import, bind and send

You import the **operations** of a connection from an OpenAPI 3 or Swagger 2 document in JSON or YAML: a file, an address the server fetches, or pasted text. Each operation comes with its path, query and header parameters and its body fields.

A **binding** connects an operation to any entity set, compiled or dynamic. It has a formula per parameter and field (`body.total = round({Total} * 1.19, 2)`), which reads only what the sending user may read. You write the formulas in the [formula editor](../modules/dynamic-entities.md#formulas). It completes functions and the fields of the set (references with their members, `children("…")`), suggests the nearest name for a typo, has a field explorer and marks required parameters without a formula.

Lists and record pages of that set get a send menu. The confirmation says how many records go where.

![A binding on moves: a formula per header and body field](../assets/screenshots/external-apis-binding-dark.webp){ .shot loading=lazy }

## Jobs on the server

Every call is a job: one per record, or one for all records as an array or inside an object. If a call fails on the way (network, timeouts, 429, 5xx), the server retries it with growing waits. For long-running work it asks for the status until the work is done. Each request and answer is logged with secrets masked.

You can send a failed job again from its dialog, and the app's AI model explains the error in the user's language. A follow-up operation works with the result, for example to fetch the document of a filing or cancel a booking.

![The jobs of sent moves](../assets/screenshots/external-apis-jobs-light.webp){ .shot loading=lazy }

## Sending from code

```csharp
await externalApis.SendAsync("ofd.submit", orders, ct);
```

Every step is a dispatcher request with its permission (`ExternalApis.Send`, `ExternalApis.Manage`), so the MCP server, the assistant and Elsa workflows can send as well. Calls go through the same SSRF protection as the webhooks. Each tenant has its own connections and sees its own jobs.

Body modes, status polling, configuration and limits are described in detail in the module reference: [External APIs](../modules/external-apis.md).
