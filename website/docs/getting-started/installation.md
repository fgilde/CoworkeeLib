# Installation

## Prerequisites

- .NET SDK 10 (the template's `global.json` asks for 10.0.300 or a later feature band)
- Docker (Postgres, Redis, Mailpit and, if you want it, Keycloak run as containers)
- An IDE with Aspire support, or just the `dotnet` CLI
- `dotnet-ef` for migrations, Node.js only for the AirWorks client; `coworkee doctor` checks the tools and their versions

## A new app in one minute

The Coworkee CLI creates a complete solution on top of the NuGet packages: app host, API, auth server, Blazor web app, migrations, sample modules.

```bash
dotnet tool install -g Coworkee.Cli
coworkee new Shop
cd Shop
coworkee run
```

The console prints the URL of the Aspire dashboard; open the web app from there. The [CLI page](cli.md) lists the options: modules on or off, event bus, storage, theme, brand colors, logo, sign-in design. With `coworkee new --spec app.json` the app comes with its own modules and entities, `coworkee ui` opens [Coworkee Studio](studio.md), a desktop wizard that does the same, and with `coworkee mcp` an AI agent can do it for you ([MCP server](mcp.md)).

If you don't want the CLI, use the same template with `dotnet new`:

```bash
dotnet new install Coworkee.Templates
dotnet new coworkee -n Shop
```

The template also appears in the *New Project* dialog of Visual Studio and Rider as **Coworkee application**. The app host is the startup project, so F5 starts the whole app as soon as it is created.

Visual Studio shows the options an app can change without a new migration, with their names and descriptions in the language of Visual Studio: sample modules, test projects, theme, color mode, sign-in layout, self registration, AI provider, Keycloak, Redis, blob storage, Grafana, WebDataStudio, installable app, GitHub Actions and dev container.

Options that change the database model (the database, modules such as files, workflows or webhooks, the event bus) are missing there, because the template only ships the initial migration of the default model. Choose them with `coworkee new` or [Coworkee Studio](studio.md), which add the migration, or switch them on later with `coworkee add`.

## The demo application

The [Coworkee demo app](https://github.com/fgilde/Coworkee/tree/master) is the complete sample: catalog, documents, dashboard, administration, seeded users and Keycloak, plus an [AirWorks client](../web/airworks.md#write-your-own-airworks-app) with hand-written apps (*myapp-airworks* in the Aspire dashboard; building it needs Node.js).

```bash
git clone https://github.com/fgilde/Coworkee coworkee-demo
cd coworkee-demo
dotnet run --project src/MyApp.AppHost
```

![The home page of the demo app](../assets/screenshots/home.png){ .shot }

The migrations service applies the migrations and seeds the users before the other services start; users and passwords are listed in the solution's `LOGIN.md` (they come from `src/MyApp.Migrations/DemoUsers.cs`). The sign-in page also offers **Sign in with Keycloak**, with the same users and passwords.

![Sign-in page with Keycloak](../assets/screenshots/login.png){ .shot }

## By hand

If you want neither the CLI nor the template, follow [Manual setup](manual-setup.md). It creates the solution with `dotnet new`, adds the projects, references and Coworkee packages, writes the few files each host needs, adds the first migration and starts the app. It works on the command line and in Rider or Visual Studio.

## Next

[Solution structure](solution-structure.md) explains the projects, [Your first feature](first-feature.md) adds a new entity end to end.
