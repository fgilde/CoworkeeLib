# Coworkee Studio

Coworkee Studio is the desktop wizard of the [command line](cli.md). It walks through a new app page by page, explains what every choice brings and costs, previews logo, theme and sign-in design, lets you describe your entities and has the CLI create the solution. Existing apps open with an overview, where you run them and [deploy them to Azure](#deploy). It runs on Windows, macOS and Linux and speaks eight languages.

![Coworkee Studio](../assets/screenshots/studio-architecture-light.webp)

## Install and start

```bash
dotnet tool install -g Coworkee.Cli
coworkee ui
```

That is all: `coworkee ui` installs the Studio (global tool `Coworkee.Studio`, command `coworkee-ui`) in the version of the CLI when it is missing, updates it when it is older, and starts it. Further arguments go to the Studio:

| Argument | |
|---|---|
| `--spec <file>` | Opens an [app spec](cli.md#app-specs) |
| `--output <folder>` | Folder in which the app folder is created |
| `--theme light` or `dark` | Color mode (default: the system's) |
| `--lang en`, `de`, `fr`, `es`, `it`, `nl`, `pl` or `pt` | Language (default: the system's, else English) |

```bash
coworkee ui --spec shop.json
```

For local builds of Coworkee: `coworkee ui --add-source <folder> --studio-version <version>`.

The window opens at once with a splash: the Coworkee mark assembles, with the version and what is loading below it, while the Studio reads your apps and builds its pages. Once it is ready, the mark flies into the title bar, takes the place of its logo and the splash dissolves into the Studio. A click or `Esc` skips the animation; **Reduce motion** in the settings (see [Settings](#settings)) replaces it with a plain fade. If the Studio cannot start, the splash shows the reason and a **Close** button.

## The pages

The panel on the left shows where you are; every page you have seen is one click away. `Alt+→` and `Alt+←` go forward and back, `Ctrl+N` starts a new app, `Ctrl+O` and `Ctrl+S` open and save a spec, `F1` opens the help. The badge at the top shows whether the spec is valid; problems appear on the page they belong to.

### Welcome

Start a new app, open a spec (`.json` from the CLI, the [MCP server](mcp.md) or an earlier session), open an existing app or pick one of the recent specs and apps. A spec opens in the wizard; an app opens its overview, where you start it, see where it is deployed and deploy it (see [Open existing app](#open-existing-app)). Below those: **Start from a template** and **My apps**.

![Welcome](../assets/screenshots/studio-welcome-light.webp)

#### Start from a template

The [starter specs](gallery.md) (ERP, HR self-service, repair shop, recruiting, CRM, helpdesk, asset portal, small shop, events, approval requests, each with its processes) as cards with a search box and tag filter. A click fills every page of the wizard with that spec and opens *Basics*; from there it is your app, rename it and change what you like.

![Start from a template](../assets/screenshots/studio-gallery-light.webp)

#### My apps

Every app the Studio created lands in this list, with its folder, the day it was made and the options that differ from the template. **Add a folder** points the Studio at the place where your apps live; it looks up to three levels down for `.coworkee/app.json` (written by the CLI) or a solution with an `*.AppHost` project, so apps made with `coworkee new` show up too.

For each app you see whether it runs. The Studio checks for the app host process (`Shop.AppHost`), so an app started from Visual Studio or `coworkee run` counts as well, and it warns when another program sits on the dashboard port. **Start** and **Stop** use the same runner as the *Create* page. While it runs, the links open the Aspire dashboard (with the login token when the Studio started it), the web app and API, and Grafana and WebDataStudio. Those two get their ports from Aspire at start-up, so their links open the dashboard, where the address is listed next to the resource. Below that sit the last line of the output and links: **Overview and deployments** opens the app's overview (see [Open existing app](#open-existing-app)), **Edit in the Studio** opens it in the wizard, then the folder, the solution and VS Code.

### Basics

The name becomes the prefix of every project and namespace (`Shop.Api`, `Shop.Web`), so it is checked like the CLI checks it: a letter, then letters or digits. The title is what users read in the browser, the app bar, on the sign-in pages and in the Aspire dashboard. The location is the folder in which the app folder is created. The card *Source control* runs `git init` in the new folder (`--git`) and takes the GitHub repository as `owner/repo` (`--repository`), which gives the README a [QuickRun](https://quickrun.org) badge; a repository that is not `owner/repo` is flagged right below the field.

![Basics](../assets/screenshots/studio-basics-light.webp)

### Branding

Logo, the twenty-one [built-in themes](../modules/theming.md) as cards in light and dark, and brand colors with a color picker. The live preview draws the app shell (app bar, navigation, cards, buttons) in the colors, font and corner radius of the theme, in light and dark side by side. With brand colors the app gets its own theme, named like the title and based on the chosen one.

![Branding](../assets/screenshots/studio-branding-dark.webp)

### Sign-in

Seven layouts, drawn as small animated sketches of the real [sign-in pages](../security/sign-in-pages.md) in the colors of the chosen theme: `Card`, `Split`, `Slide`, `Spotlight` (the background fills the page, the form floats in a tall panel at one side), `Poster` (big type on one side, a calm form with underlined fields on the other), `Stack` (the form card in front of two tilted cards) and `Minimal` (a large logo and the form straight on the background). Below, the card *Backgrounds* shows the one or two backgrounds of the layout under the name the layout gives them (*Page background*, *Form side*, *Media side*, *Panel*, *Poster*, *Cards behind*). Each is the theme's default, an image or video (a local file or an http(s) address), a color or a gradient. The gradient control shows the stops on a bar: a click adds a stop in the color the gradient has there, a handle drags its stop, the row below sets the color (picker or text: `#rrggbb`, `#rrggbbaa`, `rgb()`, `hsl()` or a theme color such as `primary`), the position or removes it (two to eight stops); next to it the kind (linear, radial, conic), the angle and *Animated*, and a swatch of the gradient as the page draws it. The card *Look* has only what the layout offers: the side, the surface (`Solid` or `Glass`, Card and Spotlight), *Aurora* (drifting fields of color), darkening of the background image, the tilt of the cards behind (Stack) and the logo size (Minimal), then the background of the [loading screen](../modules/theming.md#loading-screen) (`Animated`, `SignInMedia` or `Plain`). Every sketch and the large preview follow the backgrounds and looks. A spec with the old layouts `Glass` or `Aurora` opens as `Card` with the glass surface or the Aurora animation.

![Sign-in](../assets/screenshots/studio-signin-light.webp)

### Architecture

A compact row of presets for the app type sets the modules and the infrastructure, each with its trade-off in the tooltip:

| Preset | Database | AI provider | Redis | For |
|---|---|---|---|---|
| Minimal | Postgres | (no assistant) | off | The shell, one instance; add modules later |
| Business app | Postgres | (no assistant) | on | Audit log, files, backups, client entities, CI |
| Collaboration | Postgres | Anthropic | on | Chat, comments and the assistant across instances |
| SaaS platform | Postgres | Azure OpenAI | on | Tenants, editions, Keycloak, RabbitMQ, Azure Blob |
| Local demo | SQLite | Ollama | off | Offline on one machine without keys; one writer at a time, no backups |
| Everything | Postgres | Ollama | on | Every module and every container |

Below the presets a filter box narrows the page to the options whose texts contain what you type: title, switch (`--chat`), package, description, when to use it, pros, cons and the choices (`SQLite` finds the database, `OpenRouter` the AI assistant). The matches are marked in the cards, a group without a match is hidden. **Cards** and **List**, on the line of the first group below the AI assistant (they change only the groups), switch between the cards and a list with one row per option: logo, name, switch and package, the description in two lines (all of it in the tooltip), the choices and the toggle. The Studio remembers which one you used.

![Filtering the options](../assets/screenshots/studio-architecture-filter-light.webp)

![The options as a list](../assets/screenshots/studio-architecture-list-dark.webp)

**AI assistant** comes first, so that only cards follow: the module itself with its switch (`--ai`) in the head of the section and, once it is on, the [model provider](../modules/ai.md#providers) from a grid with logos: Anthropic, OpenAI, Azure OpenAI, Gemini, OpenRouter, Mistral, Groq, DeepSeek, xAI, Together, Fireworks, Ollama, LM Studio or any OpenAI compatible server, with model and address (empty: the provider's defaults). While the module is off, only its switch and description show. Ollama adds a container that pulls the model. An API key typed here never goes into the spec: after creation the Studio writes it to the user secrets of the app host (`dotnet user-secrets set Parameters:ai-apikey`), so the assistant starts switched on. Everything stays changeable on the [AI page](../modules/ai.md#the-ai-page) of the app.

![AI assistant](../assets/screenshots/studio-ai-light.webp)

**Infrastructure** comes next: first the choices that decide how the app runs, each with what it means right below, then Keycloak, the blob storage and Open WebUI:

- **Database**: PostgreSQL (every module, backups from the admin pages), SQL Server (no backups from the admin pages, a heavy container) or SQLite (no container, one file under `.data`, one writer at a time, background jobs in memory, no backups). Off Postgres, the *Database backups* card is disabled and the module left out of the app.
- **Redis**: SignalR backplane, shared presence, caches and sign-in sessions across instances; without it everything stays in each process, which is fine for one instance.
- **Grafana** and **WebDataStudio**: dashboards over the telemetry of every service and the app database, and the database in the browser, both with the administrator's sign-in ([Grafana and WebDataStudio](../hosting/observability.md)).
- **SigNoz** (off by default): traces, metrics, logs, dashboards and alert rules in one UI, next to Grafana or instead of it, signed in through the auth server ([SigNoz](../hosting/observability.md#signoz)).
- **n8n** (off by default): workflow automation for integrations with other systems (ERP, mail, chat, AI chains), built by administrators in the browser; it knows the app's API and tools, administrators sign in once at the auth server. The card names its limits: no sign-in per user, and the Sustainable Use License (free for your own use, not for reselling n8n as a service) ([n8n](../hosting/n8n.md)).
- **Midway** (off by default): a debugging proxy like Fiddler; the admin setting *Route outgoing requests through Midway* sends the services' outgoing calls (webhooks, external APIs) through it, HTTPS included, and the webhook dialog offers its capture listener as test target. The card names what it records while switched on: tokens and personal data ([Midway](../hosting/midway.md)).
- **Uptime Kuma** (off by default): uptime monitoring with a public status page, set up on every start: a monitor for every service and tool, the status page `/status/<app>`; administrators sign in at the auth server. The card names its limits: one user for every administrator, and on Azure the history starts anew with every restart ([Uptime Kuma](../hosting/uptime-kuma.md)).
- **PDF tools (Stirling-PDF)** (off by default): PDF tools for the users in the browser (merge, split, compress, convert, OCR, sign); users with the permission `PdfTools.Use` sign in at the auth server and open a PDF of the app in them from its file viewer. The card names its limits: no sign-in per user inside Stirling, about 2 GB of memory ([PDF tools](../hosting/stirling-pdf.md)).
- **AspireUI** (off by default): a web UI in the app host to host and try more apps and stacks next to the app; they show up on the admin page *Services* ([AspireUI](../hosting/aspire.md#aspireui-in-a-generated-app)).

Below come the other groups (*General*, *Modules*, *Code*, *Tooling*) with every other option of `coworkee options`: description, pros, cons, when to use it, the package and the switch of `coworkee new`. Every card has an icon; where the option brings a product, it is the product's logo on its brand color: PostgreSQL, SQL Server, SQLite, Redis, Grafana, SigNoz, Keycloak, Elasticsearch, OpenSearch, Meilisearch, Kibana, RabbitMQ, n8n, LiveKit (calls), Elsa, Azure, Git, GitHub, GitHub Actions and the installable app (PWA); WebDataStudio, AspireUI, AirWorks and Midway show their app icon in color. Where an option brings a tool or product, an open button on the card opens its website: AirWorks, AspireUI, WebDataStudio, Grafana, Keycloak, Redis, Elasticsearch, GitHub Actions, the dev container, and for the database, event bus, blob storage and DTO mapping the product of the chosen choice (PostgreSQL, SQL Server, SQLite, RabbitMQ, Azure Blob Storage, Mapperly), and the sites of Elsa, Kibana and Open WebUI; `coworkee options` prints the same links. An option that only makes sense with another stays visible but disabled until that one is on, with the reason as tooltip, and stays out of the spec meanwhile: the *AirWorks packages* (`bundled` or `npm`) and the *AirWorks app launcher* with *AirWorks client*, *Elsa workflows* with *Workflows and approvals*, the *Workflow designer* with *Elsa workflows*, *Kibana* (right after *Search*) and the *Search engine* (Elasticsearch, OpenSearch or Meilisearch) with *Search*, *Redis Commander* and *RedisInsight* with Redis, *Open WebUI* with the Ollama provider, *Database backups* with PostgreSQL, the media side of the sign-in with a sign-in media, which in turn needs the Split or Slide layout or the loading screen *SignInMedia*. What you chose stays when you switch the other option off and on again. *General* also holds the [AirWorks client](../web/airworks.md) (its card links to the AirWorks documentation), the color mode and self registration; *Tooling* adds a GitHub Actions workflow and a dev container. The panel on the right lists what the solution will contain: projects, the containers of the Aspire app host (PostgreSQL or SQL Server, Redis, Mailpit, Elasticsearch, OpenSearch or Meilisearch, RabbitMQ, Azurite, Keycloak, Ollama, Open WebUI, LibreTranslate, Grafana with Prometheus, Loki, Tempo, the collector and on Postgres `postgres_exporter`, WebDataStudio, Kibana, Redis Commander and RedisInsight each with oauth2-proxy, AspireUI) and the Coworkee packages.

![Architecture](../assets/screenshots/studio-architecture-dark.webp)

### Languages

The languages of the app in a grid you can search by code, own or English name; 23 languages ship with Coworkee (English and German are on from the start), every other one is [machine translated](../modules/localization.md#machine-translation) at the first start. Below: the default language (one of the chosen), the source language of the translations and the translation services as cards with what each costs, where the texts go and what it needs. LibreTranslate is free, needs no account and runs as a container of the app host; DeepL, Azure and Google take their key from the user secrets (`Parameters:translation-key`), AI uses the model of the assistant.

![Languages](../assets/screenshots/studio-languages-light.webp)

### Entities

Feature modules with their entities: name, plural, client entity, DTO mapping and a grid of properties (name, type, required, maximum length). The cog of a property opens the rest: label, default value, search box, unique, display text and facet; for an enum its name, for a reference the target (`Module.Entity`, suggested from the designer), the shown text, the delete behaviour and the collection on the target; precision and scale for decimals and money. Below the modules, **Enums** holds the value lists. Problems are shown on the module, entity, property or enum they concern. The panel on the right shows what the CLI generates for the selected entity: page route, API route, permission names and files. **Example** adds a Sales module with customers and orders, a reference between them and an order status enum.

The **Workflow** card of an entity gives it a process ([workflows in a spec](cli.md#workflows)): the state of a new row, an optional string property the state is written into, the transitions (name, from which states, to which, permission, comment) and per state its color, a `dateTime` property stamped on entry, a role to notify and an approval (deciding roles, the states after approval and rejection, deadline and reminder in days, not by the one who asked). The generated list gets a state column with the actions.

![Entities](../assets/screenshots/studio-entities-light.webp)

**Diagram** shows the same entities as boxes with their properties; references are lines from the property to the target with `*` on the referencing side and `1` (required) or `0..1` (optional, dashed) at the target. Drag a box to move it, drag the dot on its header onto another box to add a reference (a small dialog asks for name, required and delete behaviour), drag the background to pan and use the wheel to zoom. Clicking a box opens the entity in the editor beside the diagram. **Auto layout** puts referenced entities above the ones that reference them, **Export PNG** saves the whole diagram as an image. The positions are saved in the spec (`layout` of an entity) and have no effect on the generated code.

![Entity diagram](../assets/screenshots/studio-entities-diagram-light.webp)

**Import entities…** reads a database (connection string or SQLite file), an OpenAPI document (file or address) or a CSV file with the same importer as [`coworkee entity import`](cli.md#import-entities). The preview lists the entities, enums and everything that was skipped; **Add to the spec** puts them into a module of the same name or a new one.

![Import entities](../assets/screenshots/studio-entities-import-light.webp)

### Users & roles

Development users and roles the app is seeded with. Each user has an email, a display name (default: from the email), an optional password (generated when empty), an administrator switch and check boxes for the roles; the administrator `admin@<name>.local` is always there. Roles have a name, a description and check boxes for the permissions the app will have: those of the chosen modules, of the samples and of your entities. With Keycloak the realm gets the same users with the same passwords.

![Users & roles](../assets/screenshots/studio-users-light.webp)

### Review

The summary (including database, AI provider, Redis, the containers, color mode, self registration and tooling), the validation with the rules of the CLI, the spec as JSON (copy or save it) and the equivalent command lines. The spec lists every module of the library under `options` with `true` or `false`, so with all modules on you see them all (a spec written by hand names only what differs from the defaults); your own modules and entities are under `modules`, and the *Modules* row of the summary names the ones that are on. The command lines: `coworkee new --spec` with everything, and `coworkee new` with switches for the same app without entities. Logo and media from other folders are copied next to the spec when you save it, because the CLI reads files of a spec only from its folder.

![Review](../assets/screenshots/studio-review-light.webp)

### Create

The Studio writes the spec, runs `coworkee spec validate` and `coworkee new --spec`, and shows each step of the CLI as it happens, with the full output when you want it. Output folder, logo and media go on the command line. Afterwards the **Sign in** card lists every user with password and roles, with copy buttons, and says whether Keycloak takes them too (they are also in `LOGIN.md` of the solution). Then: open the folder, open it in VS Code, Rider or Visual Studio, run the app, or deploy it. From now on the wizard edits this app: go back to any page, change something and the last page offers **Show the changes** instead of creating the app again (see [Open existing app](#open-existing-app)). A new app needs a free folder: when the folder of the name exists and has files, *Basics* says so, and when it holds an app, **Open this app to change it** opens it.

![Create](../assets/screenshots/studio-generate-dark.webp)

**Run the app** starts `dotnet run --project <app host>` inside the Studio. The card shows whether the app host is starting, running or has failed, and on failure the line that explains it (a port in use, a build error). Once it is up it links the Aspire dashboard (the login address with its token, read from the output) and the addresses of the web app, the API and the auth server (from their launch settings). While the app is not set up yet, the card shows the [setup token](../security/authentication.md#setup-wizard-or-seed) with a copy button, as *My apps* does. The output of the app host is one click away; **Stop** ends the app host and what it started, and so does closing the Studio.

![Running app](../assets/screenshots/studio-run-dark.webp)

**Deploy** is the optional last step: pick a target (`compose`, `azure` or `k8s`) and the Studio runs `coworkee deploy` in the app's folder with its output live, ending with the addresses of the services and tools and the administrator's sign-in. This writes the deployment files; to deploy to Azure with sign-in and resource group, use **Deploy…** on the app's overview (see [Deploy](#deploy)). See [Deployment](../hosting/deployment.md).

**GitHub deploy workflow…** in the deploy card shows the settings of the app's deploy workflow (resource group prefix, Azure region, branches, delete with the branch) from `.coworkee/app.json` and writes `.github/workflows/deploy-azure.yml` with `coworkee deploy azure --github`. When the file was changed by hand, the Studio asks whether to overwrite your changes or keep your file. A new app gets the workflow from the option *Deploy workflow* in the Tooling group. See [Deploying every branch with GitHub Actions](../hosting/deployment.md#deploying-every-branch-with-github-actions).

![GitHub deploy workflow](../assets/screenshots/studio-deploy-workflow-light.webp)

### Open existing app

*Open existing app* on the welcome page takes the folder of an app created with Coworkee (or any folder inside it). An app under *Recent* and **Overview and deployments** in *My apps* open the same way, and an app opened here joins *My apps*. Nothing changes in the app and the wizard stays as it was: you see the app's overview.

- the name, the folder and the options that differ from the template; **Refresh** reads everything again
- **On this machine**: whether it runs, **Start** and **Stop** (the runner of *My apps*), the links to the dashboard and the app, the setup token while the app is not set up yet
- **Deployments**: every record in `.coworkee/deployments/*.json` of the app folder with target, resource group, region, the Azure account, when it was last deployed and the public addresses as links, the Aspire dashboard first (**Aspire dashboard**, when the deployment has one); **Update** deploys it again, **Deploy…** starts a new one (see [Deploy](#deploy))
- open the folder, the solution or VS Code
- **Edit in the wizard** for changes to the app

![App overview with a deployment](../assets/screenshots/studio-overview-light.webp)

**Edit in the wizard** (in *My apps* also **Edit in the Studio**) opens the wizard on *Review* with the app's state: its `.coworkee/app.json`, or for older apps the options its files show. Switch modules and options on, add languages, modules and entities, then **Show the changes**: the Studio runs `coworkee add --spec ... --dry-run` in the app's folder and shows the plan (options, files to add, update, merge or delete, conflicts, modules and entities to generate). **Apply the changes** runs it for real, with the same live log as *Create*; files whose changes did not merge are listed as `.rej` files afterwards, see [Changing an existing app](cli.md#changing-an-existing-app).

While the wizard edits an app, *Review* lists in **Changes to the app** what differs from the app as it was opened (each option with its old and new value, new entities) and the command that does the same in the app's folder. Name and folder stay as they are (the name is the prefix of every project and namespace), *Users & roles* is shown for reference only (the app has seeded them already; change them in the app or its `DemoSeed.cs`) and the entities the app has stay as they are; new modules and entities are generated. A new logo or sign-in media is copied into the web client of the app. When the app's `.coworkee/app.json` is out of date because options were wired by hand, the options the app's packages show otherwise take the packages' value, and *Review* names them.

When the CLI is not installed, the Studio offers to run `dotnet tool install -g Coworkee.Cli` or to use a local CLI (`coworkee.exe` or `Coworkee.Cli.dll`).

### Deploy

**Deploy…** on the overview of an app deploys it to Azure Container Apps in four steps; nothing is created before the last one.

1. **Sign in to Azure.** The Studio checks that the [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) is installed (otherwise it links the installation) and signed in. Like `coworkee deploy`, it asks for a token (`az account get-access-token`), because `az account show` also answers from an expired cache. **Sign in** runs `az login`, which opens the browser, and checks again. When `az account show` works but no token comes (*Can't find token from MSAL cache*), the Azure CLI signed in through the Windows broker; the Studio shows the fix, `az config set core.enable_broker_on_windows=false` and `az login`, and **Run both and sign in** does it.
   The switch **Own Azure sign-in for this app** (off by default) gives the app a sign-in of its own, e.g. a customer's account next to your own: see [Own sign-in per app](#own-sign-in-per-app).
2. **Subscription.** The Azure CLI keeps several accounts signed in at once. The Studio lists the subscriptions of all of them (`az account list --all`, disabled ones left out), grouped by account and tenant, the default one selected; the account shown follows the subscription you pick. **Sign in with another account** runs `az login` and lists again; the accounts signed in already stay signed in. For a tenant where your account is a guest, type its id or domain (`contoso.onmicrosoft.com`) into *Tenant* first: the sign-in runs `az login --tenant <tenant>`.
3. **Where.** The resource group: type a new name (it is created) or pick one of yours (`az group list`), which also takes its region. The region (germanywestcentral, westeurope, northeurope, swedencentral, … eastus). The deployment name, the resource group unless you change it. The administrator's email, the signed-in account by default. The tools of the app host: a tool that is on goes along when the app uses it, off passes `--without`, Mailpit (a test mail server) only goes along when switched on (`--with mailpit`).
4. **Summary.** Everything you chose and the sentence *Everything is created in resource group X only*. **Deploy** runs

```bash
coworkee deploy azure --apply --yes --resource-group <rg> --location <region> --subscription <id> --name <name> [--own-azure-sign-in] [--admin-email <email>] [--without <tool>] [--with mailpit]
```

in the app's folder with its output live, as on *Create*. The CLI asks nothing (it gets no input) and builds, pushes and deploys (several minutes), runs the migrations job and writes the record `.coworkee/deployments/<name>.json`: target, subscription, tenant, resource group, region, account, time, the public addresses of the container apps and the tool switches. On success the Studio shows the addresses as links and where the administrator's password is: `.coworkee/deployments/<name>.secrets.json`, which the CLI keeps out of git. The Studio never shows the password itself. Back on the overview, the deployment is in the list.

![Deploy wizard, summary](../assets/screenshots/studio-deploy-light.webp)

**Update** on a deployment opens the same wizard with the values of its record (subscription, resource group, region, name, tools, own sign-in). After the sign-in check it goes straight to the summary, with the record's subscription picked (of the account that deployed it, when several see it). When no signed-in account sees that subscription any more, the Studio says so on the subscription step and puts the record's tenant into *Tenant*, so **Sign in with another account** signs in there; **Deploy** runs the same command again, and the kept parameters (administrator, passwords, certificates) stay as they were. **Back** goes to the steps before, to change something first. See [Deployment](../hosting/deployment.md) for what the CLI deploys.

#### Own sign-in per app

The Azure CLI keeps its sign-in and settings in one folder, `~/.azure` unless the environment variable `AZURE_CONFIG_DIR` points elsewhere. With **Own Azure sign-in for this app** switched on, the Studio uses a folder of the app under your user profile, `~/.coworkee/azure/<app folder name>-<hash of the app's path>`, and shows where it is. Every `az` call of the wizard and the `coworkee deploy` process get `AZURE_CONFIG_DIR` set to it, and through the CLI the app host and its Azure CLI credential too. **Sign in** then signs in to that folder only; the global sign-in of the Azure CLI stays as it is. The folder holds tokens: it is never inside the repository, and neither the Studio nor the CLI writes it to a log. The deployment record notes only that the app uses its own sign-in (`"ownAzureSignIn": true`), so an update, from the Studio or with `coworkee deploy azure --apply --name <name>`, uses the same folder again. Switching it off for an update passes `--own-azure-sign-in false`.

## Extensions

**Extensions** in the title bar lists every Visual Studio install (2022 from 17.14 on) and every installed Rider version on this machine, with the installed version of the [IDE extension](ide-extensions.md) and the newest one from the `ide-v*` releases on GitHub. **Install**, **Update** and **Remove** work per IDE: for Visual Studio through `VSIXInstaller`, for Rider by unpacking the release zip into the plugins folder of that Rider version (downloads are checked against the release checksums). The IDE has to be closed; the card says so and continues once it is.

![Extensions](../assets/screenshots/studio-extensions-light.webp)

## Assistant

The robot in the title bar opens the assistant next to the page: a chat with an AI coding tool installed on this computer (Claude Code, OpenAI Codex CLI or Gemini CLI) that is connected to `coworkee mcp`. With one tool installed it is used directly, with several a list picks it. It runs on your own account and quota of that tool; the panel says so. The answer streams in with the tool calls it made above it; **Cancel** stops it, **+** starts a new conversation, Ctrl+Enter sends.

- With an app open (its overview or the wizard on it) the tool works in the app's folder; when the run changed the app's files, Studio reads it again, so modules and options are shown as they are now (asking first when the wizard holds changes that are not applied yet).
- While a new app is designed, the tool gets the current spec and answers with a changed one, which the wizard takes over.

**May change the app** is off by default: the tool then only reads files and calls the Coworkee tools that change nothing (`coworkee mcp --read-only`); while a new app is designed it stays off. Without any tool the panel links where to get one and looks again on **Look again**. See [Assistant](assistant.md).

![Assistant](../assets/screenshots/studio-assistant-light.webp)

Without an installed tool the panel links to the installers and has a button to look again:

![The assistant panel without an installed tool](../assets/screenshots/studio-assistant-none-light.webp)

## Help and the MCP server

The help (`F1` or the question mark) explains the wizard, the CLI commands and the [MCP server](mcp.md): what `coworkee mcp` is, its tools, and the registration for Claude Code, Claude Desktop and VS Code with copy buttons.

![Help with the MCP server](../assets/screenshots/studio-help-light.webp)

## Language and updates

The language code in the title bar (`EN`, `DE`, `FR`, ...) opens a menu with the language of the system and the eight languages, the current one checked; a choice switches the Studio at once and is kept in the settings; the Studio speaks English, German, French, Spanish, Italian, Dutch, Polish and Portuguese. When nuget.org has a newer Coworkee Studio (prereleases only when the running Studio is one), the title bar shows **Update available x.y.z**. A click saves an opened spec, closes the Studio, runs `dotnet tool update -g Coworkee.Cli` and `dotnet tool update -g Coworkee.Studio` to that version (in a window of its own on Windows, because a running tool cannot replace its files) and starts the Studio again with the spec. From the command line: [`coworkee self-update`](cli.md#other-commands).

## Settings

The settings in the help drawer: language (the system's or one of the eight), color mode, reduce motion (a plain fade instead of the animated splash), the CLI to use (empty for the global tool, an executable or `Coworkee.Cli.dll`), a template source (`.nupkg` or folder, passed as `--template-source`) and a local package feed that the restore of the new app uses next to nuget.org. They are kept per user with the recent specs, the list of *My apps* and its folders in the application data folder under `Coworkee/Studio/settings.json`.
