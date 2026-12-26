---
title: "Blazor admin UI with MudBlazor and data tables"
description: "A complete Blazor WebAssembly admin UI on MudBlazor: navigation, admin pages, data tables with facets, grouping and saved views, themes and sign-in designs."
---

# Blazor admin UI

![Products table grouped by brand with the average rate per group](../assets/screenshots/products-grouped-light.webp){ .shot loading=lazy }

This is the demo's product list, grouped by brand, with an average below each group. Every table can be grouped by default. The page only declares the average, as an aggregate on the rate column.

`Coworkee.Client.Blazor` is a Blazor WebAssembly shell built with MudBlazor and MudBlazor.Extensions. It brings the layout, a permission-aware menu and the admin pages (users, roles, settings, themes, translations, audit log and a few more). Your app adds its own pages next to them.

```csharp
builder.Services.AddCoworkeeClient(new Uri(builder.HostEnvironment.BaseAddress), options =>
{
    options.AppTitle = "MyApp";
    options.AppLogo = "logo.svg";
});
builder.Services.AddSingleton<INavigationContributor, MyAppNavigation>();
```

## Menu and edit forms

Each `CoworkeeNavItem` from an `INavigationContributor` names its permission, so the menu only shows what the user may open. When a role changes, the client reloads its permissions and the menu follows without a page reload.

```csharp
public IEnumerable<CoworkeeNavItem> Items =>
[
    new("Products", "/catalog/products", Icons.Material.Outlined.ViewCarousel, CatalogPermissions.Products.View, Group: "Catalog"),
];
```

The menu itself is a `MudExTreeView` with a filter box. Users can pin it as an icon strip.

Forms for plain models come from `Dialogs.ShowEditAsync(title, model, save)`, which renders a `MudExObjectEditForm` in a full-height side sheet. It slides in from the side the user clicked on. If the API rejects the save, the dialog stays open and shows the validation messages.

For a foreign key you get an `ODataPicker` with one line of meta configuration. Its `Filter` (an OData filter, e.g. `IsActive eq true`) limits the rows it offers and is combined with the search.

## The data table

`CoworkeeDataTable<T>` is a MudBlazor grid over an [OData set](data.md). The server pages, sorts and counts.

```razor
<CoworkeeDataTable T="ProductDto" EntitySet="Products" Expand="Brand" SearchFields="SearchFields"
                   CreatePermission="@CatalogPermissions.Products.Create" OnCreate="CreateAsync" OnEdit="EditAsync">
    <Columns>
        <PropertyColumn Property="p => p.Name" />
        <PropertyColumn Property="p => p.Brand!.Name" Title="Brand" />
    </Columns>
</CoworkeeDataTable>
```

With this markup users get facets (as pills above the rows or in a side panel), a filter in every column header, the query builder as *Advanced filter* and grouping by dragging a header. A column with a facet shows the facet's options and counts in its filter, so the two always match.

A saved view stores the whole arrangement under a name: filters, column order and widths, grouping, sorting. Views are stored in the user's settings, so they are there on other devices too. The link button copies an address that opens the table exactly as it looks.

For paging there is a pager or endless scrolling. Administrators set the default, and users can override it.

The export writes the full filtered result as CSV, JSON or Excel (with the [document templates](../modules/pdf.md) also as PDF, Word and HTML), in a dialog with progress and *Cancel*. *Schedule export* mails it regularly.

With `RowHref` or `OnRowClick`, a click on a row opens it. Tables over `[Realtime]` entities reload when someone else changes a row.

Times come from the server in UTC, and a grid column does not convert them. Use `<PropertyColumn Property="o => o.CreatedAt.Local()" Format="g" />` (`LocalTimes`, namespace `Coworkee.Client.Blazor`) to show them in the browser's time zone.

## More building blocks

- Ctrl+K opens the [command palette](../ui/command-palette.md) on every page. It finds pages, records from the global search and actions, and passes everything else to the assistant.
- `CoworkeeDetailPanel` shows the details of a list or board item in a drawer bound to `?item={id}` ([detail panel](../ui/detail-panel.md)).
- `ResourceCalendar` shows resources by day, with bars, half days, holidays and day selection ([resource calendar](../ui/resource-calendar.md)).
- `CoworkeeBarChart`, `CoworkeeDonut` and `CoworkeeSparkline` draw [small charts](../ui/charts.md) without the Reporting module.

## Themes, sign-in and loading screen

![Themes page with the sign-in page layouts Card, Split and Slide and a tile per theme](../assets/screenshots/themes-light.webp){ .shot loading=lazy }

Coworkee ships twenty-one themes; Ocean is the default. Administrators edit them with a live preview and publish them; each user then picks one, plus light or dark mode. This is how you add your app's own colors:

```csharp
context.Services.Configure<ThemingOptions>(themes =>
{
    themes.DefaultTheme = "Shop";
    themes.Themes.Add(new AppTheme("Shop", "Ocean", new Dictionary<string, string> { ["Primary"] = "#0a7d5a" }));
});
```

The sign-in pages of the auth server take colors, font and logo from the default theme. There are [seven layouts](../security/sign-in-pages.md#layouts), among them `Card`, `Split` (image or video beside the form) and `Slide`, where a colored panel moves across between sign-in and registration. A layout of your own is a single Razor file in the auth host.

While WebAssembly downloads, `CoworkeeLoadingScreen` shows a server-rendered screen in the theme's colors, with the real download progress in a ring around the logo. If the start fails, it turns into an error message with *Reload*.

Anything in the shell can be swapped with `builder.Services.ReplaceComponent<CoworkeeUserMenu, MyUserMenu>()`. The layout is split into parts such as `CoworkeeAppBar` and `CoworkeeNavMenu`, so you only replace the part you want to change.

The same apps can also run in a web desktop: `coworkee new Shop --airworks` adds an [AirWorks](../web/airworks.md) client with windows and a taskbar, which uses the same auth server and the same API.

## System status

*Administration → Monitoring → System status* (`/cw/admin/system-status`, permission `Settings.Manage`, system tenant only) shows the state of the installation on one page:

- the versions of the library, the app and .NET
- the database with pending migrations and the outbox backlog
- background jobs with the last failures and a link to the job dashboard
- mail that is waiting or has failed in the last seven days
- realtime connections, Redis, file storage, machine translation and the AI assistant

Each module adds its own card through `ISystemStatusContributor` (`services.AddSystemStatus<T>()`), and your app can do the same.

The cards link to the matching tools, as far as the app has them (`Coworkee:Services:{tool}:Url`; a sign-in proxy `{tool}-signin` is used first). A single link is an icon button. Several links open a small menu with an icon and a title per tool.

| Card | Shows | Links |
|---|---|---|
| Database | provider, server version, pending migrations, the outbox backlog (messages still going out), those retrying after an error and the dead ones (attempts used up), the latest failing messages | WebDataStudio |
| Cache | Redis connection and its latency | WebDataStudio, Redis Commander, RedisInsight |
| Message bus (with `Coworkee.EventBus.RabbitMq`) | connected or not, server version, the app's queue with waiting messages, consumers and dead letters (`{Queue}.dead`) | RabbitMQ management |
| Antivirus (with virus scanning, `ConnectionStrings:antivirus`) | whether clamd answers, ClamAV version, signature database and its date; while ClamAV loads its signatures after a start a warning | none: ClamAV has no web interface |

In a card of your own you set `Links` (`StatusLink(Title, Url, Icon, External)`, with the icon given by a name such as `rabbitmq`). `services.ToolLinks(("rediscommander", "Redis Commander"), ...)` on `CoworkeeServicesOptions` leaves out the tools the app does not have. The older single `Link` (a page of the app, `ExternalLink` for one outside) keeps working; if both are set, `Links` is used.

**Cleaning up.** Dead outbox messages and failed background jobs stay until someone deals with them. The database and jobs cards have the buttons for that: *Retry all dead messages* / *Delete all dead messages* and *Retry all failed jobs* / *Delete all failed jobs* (with their count), and *Retry* / *Delete* on each failure listed.

Every action asks for confirmation and needs `Settings.Manage` in the system tenant. It writes an entry into the audit log (`SystemStatus.database` or `SystemStatus.jobs`, the message or job id or `*`, the number of items) and reloads every open status page. A retried message goes back into the outbox with its attempts reset. Jobs are handled through Hangfire (`Requeue` and `Delete`, never directly in its tables).

The API is `POST /api/v1/system/status/actions` with `SystemStatusActionRequest(Section, Action, Key)`. To offer actions on a card of your own, implement `ISystemStatusActions` (`Section`, `RunAsync(action, key)`) and set `Actions` and the `Key` of the problems.

![System status with the tool menu of the cache card](../assets/screenshots/system-status-tools-light.webp)

![Antivirus and message bus cards](../assets/screenshots/system-status-antivirus-messagebus-dark.webp)

## Environment

*Administration → Monitoring → Environment* (`/cw/admin/environment`) lists every environment variable and secret of the deployment. There is one card per resource (projects, containers, jobs) with its image and a table of name, value and origin. You can search names and plain values, and there is a filter chip per kind.

The page is only for administrators of the system tenant. What counts is their `admin` role in the system tenant, not a permission that an administrator could grant to someone else. Nobody else sees the navigation entry.

The token must also come from the app's own web client (`Coworkee:EnvironmentView:Clients`, which the app host sets to the client of `AddWeb`). Requests with an API key, a service client, "Log in as" or a token issued for another client get 403 with the code `environment.system_admin_only`, like everybody else. If such a token belongs to an administrator of the system tenant, the code is `environment.wrong_client` instead, and the page asks them to open it in the administration app.

**Signing in again.** The page is locked when it opens. *Unlock* sends the browser through `/bff/login?returnUrl=...&prompt=login&max_age=0`, and the user signs in again: with the password, then the second factor or passkey if set up. An external OpenID Connect provider is asked with `max_age=0`, which Google accepts too. Only a sign-in that checked a credential counts. *Log in as* and *Back to my account* do not set a new time; the latter restores the administrator's own.

The auth server writes the time of that sign-in as `auth_time` into the access and ID tokens, and a refresh keeps it. The API only answers while it is at most 5 minutes old. After that it returns 401 with the code `environment.step_up_required` and `WWW-Authenticate: Bearer error="insufficient_user_authentication", max_age="300"` (RFC 9470), which the BFF passes on without ending the session.

A countdown shows the time left. When it reaches 0, or when the tab was hidden for more than a minute, the page removes all loaded values from memory and locks again. There is no silent renewal.

**Masking.** The listing never contains the value of a secret. That applies to:

- a secret of a container app (`secretRef`)
- a variable whose name looks secret (`PASSWORD`, `SECRET`, `TOKEN`, `PWD`, `KEY`, `KEYS`, `HEADER`, `URI`, `CONNECTIONSTRING`, `CREDENTIAL`, everything starting with `IDENTITY_` or `MSI_`)
- a value with credentials in an address (`scheme://user:pass@host`)

The eye icon fetches the value once (`POST /api/v1/admin/environment/{resource}/value` with the resource's `kind` and `purpose: "reveal"`; 404 if the resource no longer has the secret) and keeps it in memory until the page locks. Copying a secret fetches it every time (`purpose: "copy"`), copying a plain value makes no call.

*Copy as .env* on a card copies its variables in `.env` form. A value with `$` is put in single quotes so that nothing expands it. A `'` in such a value is written `\'`, the form Docker Compose documents. No form reads the same in Compose and in every dotenv parser: the Node `dotenv` package keeps that backslash. A Key Vault reference is copied as a comment with its URL.

The origin column says where a value comes from: *Variable*, *Secret* (a secret of the container app) or *Key Vault* (its URL is shown instead of a value). The page has no realtime updates; the refresh button reloads the listing.

**Security log.** Opening the page writes the entry `EnvironmentViewed` with the source and the number of resources. Every fetched value writes `EnvironmentValueRead` with the resource, name and purpose, never the value. If an administrator of another tenant is refused, a failed `EnvironmentViewed` is written. The endpoints stay out of the request log and answer with `Cache-Control: no-store`.

**Where the values come from.** Locally, the page shows the variables of the API's own process. The other resources are in the Aspire dashboard, which the page links to. In Azure Container Apps, set `options.EnvironmentView.Azure = true` in the app host, and the page shows every container app and job of the app's resource group (see [Deployment: the environment view](../hosting/deployment.md#the-environment-view)). Without it the page shows the API's own variables and explains how to turn the Azure source on.

![The environment page before you sign in again](../assets/screenshots/environment-locked-light.webp)

![The environment of a deployment with a revealed connection string](../assets/screenshots/environment-dark.webp)

**Status:** the library's admin pages live under `/cw/admin/...` (see [Pages of the library](../ui/customizing.md#pages-of-the-library)). Grouped rows cannot be virtualized, so a grouped table falls back to the pager.

Reference: [client and layout](../ui/client.md), [data tables](../ui/data-table.md), [phones, installable app and push](../ui/phones-and-pwa.md), [replacing components](../ui/customizing.md), [theming](../modules/theming.md), [sign-in pages](../security/sign-in-pages.md).
