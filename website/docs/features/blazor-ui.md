---
title: "Blazor admin UI with MudBlazor and data tables"
description: "A complete Blazor WebAssembly admin UI on MudBlazor: navigation, admin pages, data tables with facets, grouping and saved views, themes and sign-in designs."
---

# Blazor admin UI

![Products table grouped by brand with the average rate per group](../assets/screenshots/products-grouped-light.webp){ .shot loading=lazy }

The demo's product list, grouped by brand with an average below each group. Grouping is on by default; the average is the only part the page declares, as an aggregate on the rate column.

`Coworkee.Client.Blazor` is a Blazor WebAssembly shell on MudBlazor and MudBlazor.Extensions. It brings the layout, a permission-aware menu and the admin pages (users, roles, settings, themes, translations, audit log and a few more). Your app adds its own pages next to them.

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

Forms for plain models come from `Dialogs.ShowEditAsync(title, model, save)`, which renders a `MudExObjectEditForm` in a full-height side sheet. It slides in from the side the user clicked on. If the API rejects the save, the dialog stays open and shows its validation messages; a foreign key gets an `ODataPicker` with one line of meta configuration. Its `Filter` (an OData filter, e.g. `IsActive eq true`) narrows the rows it offers and is joined with the search.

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

From that markup users get facets (as pills above the rows or in a side panel), a filter in every column header, the query builder as *Advanced filter* and grouping by dragging a header. A column with a facet shows the facet's options and counts in its filter, so the two never disagree.

Saved views keep the whole arrangement under a name: filters, column order and widths, grouping, sorting. They are stored in the user's settings and follow the user to another device. The link button copies an address that opens the table exactly as it looks.

Paging is either a pager or endless scrolling; administrators set the default, users override it. Export covers CSV, JSON and Excel of the full filtered result (with the [document templates](../modules/pdf.md) also PDF, Word and HTML), in a dialog with progress and *Cancel*; *Schedule export* mails it regularly. `RowHref` or `OnRowClick` open a row by clicking it. Tables over `[Realtime]` entities reload when someone else changes a row, which is mostly useful and occasionally startling.

Times come from the server in UTC, and a grid column formats its value as it is: `<PropertyColumn Property="o => o.CreatedAt.Local()" Format="g" />` (`LocalTimes`, namespace `Coworkee.Client.Blazor`) shows them in the browser's time zone.

## More building blocks

Ctrl+K opens the [command palette](../ui/command-palette.md) on every page: pages, records from the global search, actions and the assistant as fallback. `CoworkeeDetailPanel` shows the details of a list or board item in a drawer bound to `?item={id}` ([detail panel](../ui/detail-panel.md)). `ResourceCalendar` puts resources against days with bars, half days, holidays and day selection ([resource calendar](../ui/resource-calendar.md)), and `CoworkeeBarChart`, `CoworkeeDonut` and `CoworkeeSparkline` draw [small charts](../ui/charts.md) without the Reporting module.

## Themes, sign-in and loading screen

![Themes page with the sign-in page layouts Card, Split and Slide and a tile per theme](../assets/screenshots/themes-light.webp){ .shot loading=lazy }

Twenty-one themes ship, Ocean is the default. Administrators edit them with a live preview and publish them; each user then picks one, plus light or dark mode. An app brings its own colors:

```csharp
context.Services.Configure<ThemingOptions>(themes =>
{
    themes.DefaultTheme = "Shop";
    themes.Themes.Add(new AppTheme("Shop", "Ocean", new Dictionary<string, string> { ["Primary"] = "#0a7d5a" }));
});
```

The sign-in pages of the auth server take colors, font and logo from the default theme. Layouts are `Card`, `Split` (image or video beside the form) and `Slide`, where a colored panel moves across between sign-in and registration. An own layout is one Razor file in the auth host.

While WebAssembly downloads, `CoworkeeLoadingScreen` shows a server-rendered screen in the theme's colors, with the real download progress in a ring around the logo. If the start fails, it turns into an error message with *Reload*.

Anything in the shell can be swapped with `builder.Services.ReplaceComponent<CoworkeeUserMenu, MyUserMenu>()`. The layout is split into parts such as `CoworkeeAppBar` and `CoworkeeNavMenu`, so a change replaces one piece.

The same apps can also run in a web desktop: `coworkee new Shop --airworks` adds an [AirWorks](../web/airworks.md) client with windows and a taskbar, signed in through the same auth server and talking to the same API.

## System status

*Administration → Monitoring → System status* (`/cw/admin/system-status`, permission `Settings.Manage`, system tenant only) shows the installation at a glance: versions of the library, the app and .NET, the database with pending migrations and the outbox backlog, background jobs with the last failures and a link to the job dashboard, mail waiting or failed in the last seven days, realtime connections, Redis, file storage, machine translation and the AI assistant. Each module adds its own card through `ISystemStatusContributor` (`services.AddSystemStatus<T>()`), and so can your app.

Cards lead to the tools behind them, only to those the app has (`Coworkee:Services:{tool}:Url`, a sign-in proxy `{tool}-signin` first): one link is an icon button, several open a small menu with icon and title per tool.

| Card | Shows | Links |
|---|---|---|
| Database | provider, server version, pending migrations, the outbox backlog (messages still going out), those retrying after an error and the dead ones (attempts used up), the latest failing messages | WebDataStudio |
| Cache | Redis connection and its latency | WebDataStudio, Redis Commander, RedisInsight |
| Message bus (with `Coworkee.EventBus.RabbitMq`) | connected or not, server version, the app's queue with waiting messages, consumers and dead letters (`{Queue}.dead`) | RabbitMQ management |
| Antivirus (with virus scanning, `ConnectionStrings:antivirus`) | whether clamd answers, ClamAV version, signature database and its date; while ClamAV loads its signatures after a start a warning | none: ClamAV has no web interface, this card is all there is |

A card of your own sets `Links` (`StatusLink(Title, Url, Icon, External)`, the icon by a name such as `rabbitmq`); `services.ToolLinks(("rediscommander", "Redis Commander"), ...)` on `CoworkeeServicesOptions` leaves out the tools the app lacks. The older single `Link` (a page of the app, `ExternalLink` for one outside) keeps working; `Links` win when both are set.

**Cleaning up.** Dead outbox messages and failed background jobs stay until someone acts on them, so the database and jobs cards offer it: *Retry all dead messages* / *Delete all dead messages* and *Retry all failed jobs* / *Delete all failed jobs* (with their count), and *Retry* / *Delete* on each failure listed. Every action asks first, needs `Settings.Manage` in the system tenant, writes an entry into the audit log (`SystemStatus.database` or `SystemStatus.jobs`, the message or job id or `*`, the number of items) and reloads every open status page. Retrying a message puts it back into the outbox with fresh attempts; jobs go through Hangfire (`Requeue` and `Delete`, never its tables). The API is `POST /api/v1/system/status/actions` with `SystemStatusActionRequest(Section, Action, Key)`; a card of your own offers actions by implementing `ISystemStatusActions` (`Section`, `RunAsync(action, key)`) and setting `Actions` and the problems' `Key`.

![Database and background jobs cards with dead messages and failed jobs](../assets/screenshots/system-status-cleanup-light.webp)

![System status with the tool menu of the cache card](../assets/screenshots/system-status-tools-light.webp)

![Antivirus and message bus cards](../assets/screenshots/system-status-antivirus-messagebus-dark.webp)

## Environment

*Administration → Monitoring → Environment* (`/cw/admin/environment`) lists every environment variable and secret of the deployment: one card per resource (projects, containers, jobs) with its image, a table of name, value and origin, a search over names and plain values and a chip per kind. It is for the administrators of the system tenant only: the check is their `admin` role in the system tenant, no permission an administrator could grant to someone else, and the navigation entry shows to nobody else. The token must come from the app's own web client (`Coworkee:EnvironmentView:Clients`, which the app host sets to the client of `AddWeb`): a token the administrator got for another client, an API key, a service client or "Log in as" gets 403 with the code `environment.system_admin_only`, as everybody else; an administrator of the system tenant in such a token gets `environment.wrong_client` instead, and the page tells him to open it in the administration app.

**A fresh sign-in.** The page opens locked. *Unlock* sends the browser through `/bff/login?returnUrl=...&prompt=login&max_age=0`: the user signs in again (password, then the second factor or passkey if set up; an external OpenID Connect provider is asked with `max_age=0`, which Google accepts too). Only a sign-in that checked a credential counts: *Log in as* and *Back to my account* bring no new time, the latter restores the administrator's own. The auth server stamps the time of that sign-in as `auth_time` into the access and ID tokens (a refresh keeps it), and the API answers only while it is at most 5 minutes old; otherwise 401 with the code `environment.step_up_required` and `WWW-Authenticate: Bearer error="insufficient_user_authentication", max_age="300"` (RFC 9470), which the BFF passes on without ending the session. A countdown shows the time left; at 0, or when the tab stayed hidden for more than a minute, the page drops every loaded value from memory and locks again. There is no silent renewal.

**Masking.** A secret of a container app (`secretRef`) and a variable whose name looks secret (`PASSWORD`, `SECRET`, `TOKEN`, `PWD`, `KEY`, `KEYS`, `HEADER`, `URI`, `CONNECTIONSTRING`, `CREDENTIAL`, everything starting with `IDENTITY_` or `MSI_`) and a value with credentials in an address (`scheme://user:pass@host`) come without their value: the listing never carries one. The eye fetches the value once (`POST /api/v1/admin/environment/{resource}/value` with the resource's `kind` and `purpose: "reveal"`; a secret the resource no longer has is 404) and keeps it in memory until the page locks; copying a secret fetches it every time (`purpose: "copy"`), copying a plain value makes no call. *Copy as .env* on a card copies its variables in `.env` form (a value with `$` single-quoted, so nothing expands it; a `'` in such a value is written `'`, the form Docker Compose documents. No form reads the same in Compose and in every dotenv parser: the Node `dotenv` package keeps that backslash), a Key Vault reference as a comment with its URL. The origin column says where a value comes from: *Variable*, *Secret* (a secret of the container app) or *Key Vault* (its URL shows instead of a value). Values are read on demand: no realtime, the refresh button reloads the listing.

**Security log.** Opening the page writes `EnvironmentViewed` (the source and the number of resources), every fetched value `EnvironmentValueRead` (resource, name and purpose, never the value); a refused administrator of another tenant writes a failed `EnvironmentViewed`. The endpoints stay out of the request log and answer with `Cache-Control: no-store`.

**Where the values come from.** Locally the API's own process; the other resources are in the Aspire dashboard, which the page links. In Azure Container Apps with `options.EnvironmentView.Azure = true` in the app host, every container app and job of the app's resource group (see [Deployment: the environment view](../hosting/deployment.md#the-environment-view)); without it the page shows the API's own variables and says how to turn the Azure source on.

![The environment page before the fresh sign-in](../assets/screenshots/environment-locked-light.webp)

![The environment of a deployment with a revealed connection string](../assets/screenshots/environment-dark.webp)

**Status:** the library's admin pages live under `/cw/admin/...` (see [Pages of the library](../ui/customizing.md#pages-of-the-library)). Grouped rows cannot be virtualized, so a grouped table falls back to the pager.

Reference: [client and layout](../ui/client.md), [data tables](../ui/data-table.md), [phones, installable app and push](../ui/phones-and-pwa.md), [replacing components](../ui/customizing.md), [theming](../modules/theming.md), [sign-in pages](../security/sign-in-pages.md).
