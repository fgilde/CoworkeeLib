---
title: "Features of the .NET application framework"
description: "What Coworkee brings to a Blazor and ASP.NET Core app: modules, identity, multi-tenancy, data, admin UI, realtime, AI, reporting, localization and Aspire hosting."
---

# Features

Sign-in, a user list, roles, a settings page, an audit log, a table with filters. Coworkee ships these as NuGet packages for ASP.NET Core and Blazor, and one Aspire app host starts them together.

The pages below go through it area by area, with code from the real APIs and screenshots from the demo app (catalog, documents and 100,000 sales orders).

Two things run through every area: security and speed.

Permissions are checked on the server and reach down to single fields ([`HideUnless`](../web/odata.md#properties-behind-a-permission)) and rows (row filters and [layered data filters](data-filters.md)). The same rules apply to lists, search, export, reports, local copies, the assistant and webhooks.

Large lists stay fast because the browser keeps [local copies](../ui/client-entities.md), in memory or in SQLite, and because the server [reads the keys](../web/odata.md#lists-read-by-key) of the visible rows first. All of it also works on a database the app does not own: [Building on an existing database](../guides/existing-database.md).

<div class="grid cards" markdown>

-   **[Modular architecture](architecture.md)**

    Modules with `[DependsOn]`, a request pipeline with validation, permissions and caching, the `coworkee` CLI and Coworkee Studio.

-   **[Identity and security](identity.md)**

    Users, roles, a tree of groups, permissions down to a single record, an OpenIddict auth server with passkeys, Keycloak or any OpenID Connect provider, *Log in as* another user, personal API keys.

-   **[Multi-tenancy and settings](multi-tenancy.md)**

    Tenants with separated data, settings per host, tenant and user, features and editions for a SaaS product.

-   **[Data and queries](data.md)**

    EF Core on PostgreSQL, SQL Server or SQLite, field level audit, OData with facets, a query builder and client entities that answer in the browser.

-   **[Layered data filters](data-filters.md)**

    Filters per system, tenant, group and role that administrators set and users never see, applied to lists, counts, facets, search, reports, exports and local copies.

-   **[Building on an existing database](../guides/existing-database.md)**

    An ERP or an operations database another team owns: a plain EF Core context, OData sets with permissions and row filters, local copies, realtime watches, alerts and webhooks on its rows, migrations for the app's own database only.

-   **[Blazor admin UI](blazor-ui.md)**

    A MudBlazor shell with navigation, admin pages, data tables, forms generated from the model, theming and three sign-in designs.

-   **[Realtime and collaboration](realtime.md)**

    Live entity changes, notifications with preferences and following, presence, group chats with panels, a chat app, `@AI` and audio and video calls, comments, ratings and reactions, mail campaigns and background jobs.

-   **[Workflows and automation](../modules/workflows.md)**

    State machines with approvals, [Elsa workflows](../modules/workflows-elsa.md) with timers and signals, [rule alerts](../modules/alerts.md) on any entity set, signed [webhooks](../modules/webhooks.md) and [n8n](../hosting/n8n.md) next to the app.

-   **[AI assistant and MCP](ai.md)**

    An assistant that works with the user's permissions, 14 model providers, an MCP server in every app and [document extraction](../modules/extraction.md) from PDFs, scans and pictures.

-   **[Building with AI](building-with-ai.md)**

    A coding agent only writes the domain code. It gets the CLI as an MCP server, app specs as JSON and an `AGENTS.md` in every new app.

-   **[Reporting and dashboards](reporting.md)**

    Dashboards built in the browser on top of your OData sets, aggregated by the database in milliseconds, shared with roles, groups or the tenant and mailed as subscriptions.

-   **[CMS pages](cms.md)**

    Imprint, help and landing pages in Markdown or HTML with versions and access rules, with or without layout, in navigation, header and footer.

-   **[Dynamic entities](dynamic-entities.md)**

    Customers, cases or devices defined by administrators while the app runs: typed properties, versions, records that belong to others, each schema an OData set with lists, dialogs, record pages, history and files.

-   **[External APIs](external-apis.md)**

    Records sent to the APIs of other systems: connections from OpenAPI, bindings with formulas, a send action on lists and record pages, server jobs with retries, status polling and a log.

-   **[Localization](localization.md)**

    23 shipped languages, texts edited at runtime and machine translation through LibreTranslate, DeepL and others.

-   **[Aspire and observability](observability.md)**

    One app host for database, Redis, Keycloak, Grafana with logs, metrics and traces, WebDataStudio, AspireUI, n8n, the debugging proxy [Midway](../hosting/midway.md), [Uptime Kuma](../hosting/uptime-kuma.md) with a status page and the [PDF tools](../hosting/stirling-pdf.md) (Stirling-PDF) for the users.

-   **[Files and search](files.md)**

    A file manager with previews, public and temporary links on top of blob storage, attachments on records, a global search and full text search.

-   **[Use cases](use-cases.md)**

    Back office, B2B SaaS, customer portal and Sharemee, the asset platform this framework was extracted for.

</div>

Is a framework worth it at all, compared with a plain ASP.NET Core template? [Why Coworkee](why-coworkee.md) puts the two side by side, including where the template wins.
