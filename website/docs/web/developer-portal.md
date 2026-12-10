---
title: "Developer portal: API reference, try-it and SDK downloads"
description: "The developer portal of a Coworkee app: base address, authentication with API keys, Swagger UI, Scalar and Redoc, SDKs for TypeScript, C#, Python and Go generated with Kiota, and the OpenAPI documents."
---

# Developer portal

The developer portal is a page of the app at `/developer` for the people who build on its API: other teams, customers, integrators. It shows where the API lives and how to authenticate, frames the default [reference UI](http-api.md#api-docs), offers SDKs that the app generates itself with [Kiota](https://learn.microsoft.com/openapi/kiota/), and links the OpenAPI documents of every API version.

![The developer portal of a template app: the hero with base URL and versions, the two ways to authenticate with the header and curl snippets](../assets/screenshots/dev-portal-light.webp){ .shot loading=lazy }

## Turn it on

The portal needs the API docs (on in Development, elsewhere with `Coworkee:OpenApi:Enabled`) and the module `Coworkee.Developer` in the API:

```bash
coworkee new MyApp --developer-portal true          # new app
coworkee add developerPortal                        # existing app
```

Both add the package to the API project, `typeof(CoworkeeDeveloperModule)` to the `DependsOn` of the API module, `Coworkee:OpenApi:Portal: true` to the API's `appsettings.json` and two `NuGetAuditSuppress` lines to `Directory.Build.props`. By hand:

```csharp title="MyApp.Api/MyAppApiModule.cs"
[DependsOn(typeof(MyAppDatabaseModule), typeof(Coworkee.Developer.CoworkeeDeveloperModule))]
public sealed class MyAppApiModule : CoworkeeModule, IWebModule
```

```json title="MyApp.Api/appsettings.json"
"Coworkee": { "OpenApi": { "Uis": "swagger,scalar", "DefaultUi": "scalar", "Portal": true } }
```

```xml title="Directory.Build.props"
<!-- the Kiota builder of Coworkee.Developer: its advisories concern the Java and PHP generators and Copilot plugin manifests, which the SDK downloads do not use -->
<NuGetAuditSuppress Include="https://github.com/advisories/GHSA-rm89-rhwj-9j92" />
<NuGetAuditSuppress Include="https://github.com/advisories/GHSA-6gw6-rv2g-25mg" />
```

Without the suppressions NuGet audit reports the Kiota builder, and a build that treats warnings as errors fails. In Coworkee Studio the portal is the card *Developer portal* among the modules.

With the portal on, the entry *Overview* of the [navigation group **API**](http-api.md#the-navigation-group-api) and `/api-docs` open the portal instead of the default reference UI. The portal is a library page with the key `developer`: `options.Pages.Disable("developer")` takes it and the entries *Overview*, *Reference* and *SDKs* away, `options.Pages.Replace("developer", "/my/portal")` sends Overview and `/api-docs` to your own page.

## What it shows

- **Overview**: the app's base address (the web host forwards the API, so clients call the app's own address), the API versions and links to the sections.
- **Authentication**: requests in the browser run with the session of the signed-in user; scripts, servers and SDKs send a personal [API key](../security/api-keys.md) as `X-Api-Key` or as bearer token. *Create an API key* opens the user's keys; it shows only for users with `ApiKeys.Create`, and visitors who are not signed in get *Sign in to create an API key*.
- **API reference**: a card per enabled UI (Swagger UI, Scalar, Redoc) and the default one framed in the page, in the app's colour mode.
- **SDKs**: a card per language with the download, the install commands and the first call, all filled in with the app's address. With more than one API version a picker chooses the version.
- **OpenAPI**: the document of each version for code generators, Postman or Insomnia.
- **Web components**: with `Coworkee.Widgets.Server` in the API, the page `/developer/web-components` lists the app's [web components](web-components.md) and configures each one: attributes, a live preview with a publishable key and *Hostile CSS*, the embed snippet, events and CSS hooks. It does not need the portal option.

![The SDK cards in the Midnight theme: TypeScript, C#, Python and Go, each with its download button, install commands and first call](../assets/screenshots/dev-portal-sdks-dark.webp){ .shot loading=lazy }

The page works on phones; the title wraps and the cards stack.

![The portal on a phone in the Forest theme](../assets/screenshots/dev-portal-phone-light.webp){ .shot loading=lazy width=300 }

When the API cannot be reached (a 500, the API down behind the web host), the page says so and offers *Try again* instead of "Not found."; a failed SDK list has its own *Try again*.

## SDK downloads

`GET /api/v1/developer/sdks?version=n` lists the languages with install commands, the first call and the file name of the download; `GET /api/v1/developer/sdks/{language}?version=n` returns the zip. Languages: `typescript`, `csharp`, `python`, `go` (Kiota's Java and PHP generators are left out, see the advisories above). Each zip holds the generated client, a project file and a README with the app's address and the API key:

| Language | Project | Runtime |
|---|---|---|
| TypeScript | `package.json`, `tsconfig.json`, client in `src/` | `@microsoft/kiota-bundle` |
| C# | `MyApp.Sdk.csproj` (.NET 8) | `Microsoft.Kiota.Bundle` |
| Python | `requirements.txt`, package `myapp_sdk` | `microsoft-kiota-bundle` |
| Go | `go.mod` | Kiota's Go libraries |

The app generates an SDK the first time someone asks for it, from its own OpenAPI document of that version, and keeps it in memory per document hash, language and version: concurrent downloads of the same language wait for one generation, a new deployment with a changed API generates anew. A generation is bounded to 60 seconds (`503` with a problem response after that) and 64 MB; a failure answers `500` with a problem response and is tried again by a request after one minute (until then the same answer, so a language that fails every time does not keep Kiota busy). The README of a C# download is a working program:

```csharp
var auth = new ApiKeyAuthenticationProvider(Environment.GetEnvironmentVariable("MYAPP_API_KEY")!, "X-Api-Key", ApiKeyAuthenticationProvider.KeyLocation.Header);
var adapter = new DefaultRequestAdapter(auth) { BaseUrl = "https://myapp.example" };
var client = new MyAppClient(adapter);
var result = await client.Api.V1.Audit.GetAsync();
```

The base address in READMEs and snippets is `Coworkee:Notifications:PublicAppUrl` when set, else the address the request came in at (through the web host its forwarded host).

## Who may read it

The portal follows the rule of the reference UIs, the setting **Developer.PortalAccess** (*Administration → Settings → System*, group *API documentation*):

| Value | Who |
|---|---|
| Signed in (default) | signed-in users with the permission `ApiDocs.View`; others see why they may not |
| Public | everyone, also without signing in: portal, reference UIs, OpenAPI documents and SDK downloads |

In public mode a visitor who is not signed in tries requests out with an API key he enters in the reference UI; the web host never sends a session for him, and a request that carries its own API key acts as that key, never as the session of a signed-in user. Public mode shows nothing the OpenAPI document does not show already: what a request may do is still decided by the permissions of its user or key.

## Related

- [HTTP APIs: API docs](http-api.md#api-docs) — the reference UIs, configuration and the navigation entry
- [Web components](web-components.md) — Blazor components on other sites, the list and detail pages
- [SDKs](sdk.md) — clients written by hand, the snapshot of the document, `@coworkee/client`
- [API keys](../security/api-keys.md)
