# Coworkee.ExternalApis

Sends records to outside APIs: connections (base address with `{setting:Name}` placeholders or a service of the Services directory; sign-in
none, bearer, API key, basic or OAuth client credentials; secrets protected with Data Protection), operations (imported from an OpenAPI 3 or
Swagger 2 document, or by hand) and bindings of an operation to an entity set (a formula per parameter and body field). Each call is a job in
the background: retries with back-off, status questions on the server for APIs that answer with an id, a request and response log, follow-up
actions and an AI explanation of an error.

```csharp
[DependsOn(typeof(CoworkeeExternalApisModule))]
public sealed class AppModule : CoworkeeModule;

await externalApis.SendAsync("tax.submit", [new { id = order.Id, number = order.Number }]);   // IExternalApis
```

Outgoing calls follow the policy of `Coworkee:Webhooks` (https, allowed ports, no private networks, timeout); retries and polling are set in
`Coworkee:ExternalApis`. The tables `cw.ExternalApi*` join the app's model: add a migration after adding the module.
