# Coworkee Studio

Coworkee Studio is the desktop wizard for the [command line](cli.md). It takes you through a new app page by page, explains what each choice brings and costs, and previews logo, theme and sign-in design. You describe your entities, and the CLI creates the solution. Existing apps open with an overview, where you run them and [deploy them to Azure](#deploy). The Studio runs on Windows, macOS and Linux, in eight languages.

![Coworkee Studio](../assets/screenshots/studio-architecture-light.webp)

## Install and start

```bash
dotnet tool install -g Coworkee.Cli
coworkee ui
```

That is all you need. `coworkee ui` installs the Studio (global tool `Coworkee.Studio`, command `coworkee-ui`) in the version of the CLI if it is missing, updates it if it is older, and starts it. Further arguments go to the Studio:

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

The window opens at once with a splash screen, while the Studio reads your apps and builds its pages. The Coworkee mark assembles, with the version and what is loading below it. When everything is ready, the mark flies into the title bar and the splash fades into the Studio. A click or `Esc` skips the animation; **Reduce motion** in the [settings](#settings) replaces it with a plain fade. If the Studio cannot start, the splash shows the reason and a **Close** button.

## The pages

The panel on the left shows where you are, and a click takes you back to any page you have already seen. `Alt+→` and `Alt+←` go forward and back, `Ctrl+N` starts a new app, `Ctrl+O` and `Ctrl+S` open and save a spec, `F1` opens the help. The badge at the top shows whether the spec is valid; problems appear on the page they belong to.

### Welcome

Here you start a new app, open a spec (a `.json` from the CLI, the [MCP server](mcp.md) or an earlier session), open an existing app or pick one of the recent specs and apps. A spec opens in the wizard. An app opens with its overview, where you start it, see where it is deployed and deploy it (see [Open existing app](#open-existing-app)). Below that you find **Start from a template** and **My apps**.

![Welcome](../assets/screenshots/studio-welcome-light.webp)

#### Start from a template

This section shows the [starter specs](gallery.md) as cards, with a search box and a tag filter: ERP, HR self-service, repair shop, recruiting, CRM, helpdesk, asset portal, small shop, events and approval requests, each with its processes. A click fills every page of the wizard with that spec and opens *Basics*. From there on it is your app: rename it and change what you like.

![Start from a template](../assets/screenshots/studio-gallery-light.webp)

#### My apps

Every app the Studio created lands in this list, with its folder, the date and the options that differ from the template. **Add a folder** points the Studio at the place where your apps live; it looks up to three levels down for `.coworkee/app.json` (written by the CLI) or a solution with an `*.AppHost` project, so apps made with `coworkee new` show up too.

For each app you see whether it is running. The Studio looks for the app host process (`Shop.AppHost`), so an app started from Visual Studio or `coworkee run` counts as well. It also warns you when another program is using the dashboard port. **Start** and **Stop** use the same runner as the *Create* page.

While the app runs, links open the Aspire dashboard (with the login token if the Studio started it), the web app and API, and Grafana and WebDataStudio. Those two only get their ports from Aspire at start-up, so their links lead to the dashboard, where the address is listed next to the resource.

Below that you see the last line of the output and more links: **Overview and deployments** opens the app's overview (see [Open existing app](#open-existing-app)), **Edit in the Studio** opens it in the wizard, and others open the folder, the solution and VS Code.

### Basics

The name becomes the prefix of every project and namespace (`Shop.Api`, `Shop.Web`), so the same rule applies as in the CLI: a letter, then letters or digits. The title is what users see in the browser, in the app bar, on the sign-in pages and in the Aspire dashboard. The location is the folder in which the app folder is created.

The card *Source control* runs `git init` in the new folder (`--git`). It also takes the GitHub repository as `owner/repo` (`--repository`), which gives the README a [QuickRun](https://quickrun.org) badge; if the value is not in the form `owner/repo`, you see that right below the field.

![Basics](../assets/screenshots/studio-basics-light.webp)

### Branding

On this page you choose the logo, one of the twenty-one [built-in themes](../modules/theming.md) (shown as cards in light and dark) and the brand colors with a color picker. The live preview draws the app shell (app bar, navigation, cards, buttons) in the colors, font and corner radius of the theme, in light and dark side by side. If you set brand colors, the app gets its own theme, named after the title and based on the chosen one.

![Branding](../assets/screenshots/studio-branding-dark.webp)

### Sign-in

You choose from seven layouts, drawn as small animated sketches of the real [sign-in pages](../security/sign-in-pages.md) in the colors of your theme:

- `Card`, `Split` and `Slide`
- `Spotlight`: the background fills the page, the form floats in a tall panel at one side
- `Poster`: big type on one side, a calm form with underlined fields on the other
- `Stack`: the form card in front of two tilted cards
- `Minimal`: a large logo, and the form straight on the background

The card *Backgrounds* below shows the one or two backgrounds of the layout, under the names the layout gives them (*Page background*, *Form side*, *Media side*, *Panel*, *Poster*, *Cards behind*). For each you use the theme's default, an image or video (a local file or an http(s) address), a color or a gradient.

A gradient shows its two to eight stops on a bar. Click the bar to add a stop in the color the gradient has there, and drag a handle to move its stop. In the row below you set the color (with the picker or as text: `#rrggbb`, `#rrggbbaa`, `rgb()`, `hsl()` or a theme color such as `primary`) and the position, or remove the stop. Next to it are the kind (linear, radial, conic), the angle, *Animated* and a swatch that shows the gradient as the page draws it.

The card *Look* only has what the layout offers: the side, the surface (`Solid` or `Glass`, for Card and Spotlight), *Aurora* (drifting fields of color), darkening of the background image, the tilt of the cards behind (Stack) and the logo size (Minimal). It also has the background of the [loading screen](../modules/theming.md#loading-screen) (`Animated`, `SignInMedia` or `Plain`). Every sketch and the large preview follow your choices. A spec with the old layouts `Glass` or `Aurora` opens as `Card` with the glass surface or the Aurora animation.

![Sign-in](../assets/screenshots/studio-signin-light.webp)

### Architecture

At the top is a row of presets for typical apps. A preset sets the modules and the infrastructure; its tooltip tells you the trade-off:

| Preset | Database | AI provider | Redis | For |
|---|---|---|---|---|
| Minimal | Postgres | (no assistant) | off | The shell, one instance; add modules later |
| Business app | Postgres | (no assistant) | on | Audit log, files, backups, client entities, CI |
| Collaboration | Postgres | Anthropic | on | Chat, comments and the assistant across instances |
| SaaS platform | Postgres | Azure OpenAI | on | Tenants, editions, Keycloak, RabbitMQ, Azure Blob |
| Local demo | SQLite | Ollama | off | Offline on one machine without keys; one writer at a time, no backups |
| Everything | Postgres | Ollama | on | Every module and every container |

The filter box below the presets narrows the page down to the options whose texts contain what you type: title, switch (`--chat`), package, description, when to use it, pros, cons and the choices (`SQLite` finds the database, `OpenRouter` the AI assistant). Matches are marked in the cards, and groups without a match are hidden.

**Cards** and **List** switch the groups between cards and a list with one row per option: logo, name, switch and package, two lines of the description (the tooltip has all of it), the choices and the toggle. You find the two buttons on the line of the first group below the AI assistant; that section itself does not change. The Studio remembers which view you used.

![Filtering the options](../assets/screenshots/studio-architecture-filter-light.webp)

![The options as a list](../assets/screenshots/studio-architecture-list-dark.webp)

**AI assistant** comes first, so that only cards follow. The module's switch (`--ai`) is in the head of the section; while it is off, you only see the switch and the description. Once it is on, you pick the [model provider](../modules/ai.md#providers) from a grid with logos: Anthropic, OpenAI, Azure OpenAI, Gemini, OpenRouter, Mistral, Groq, DeepSeek, xAI, Together, Fireworks, Ollama, LM Studio or any OpenAI compatible server. You can also set model and address; leave them empty for the provider's defaults. Ollama adds a container that pulls the model.

An API key you type here never goes into the spec. After the app is created, the Studio writes the key to the user secrets of the app host (`dotnet user-secrets set Parameters:ai-apikey`), so the assistant is switched on from the first start. You can change all of this later on the [AI page](../modules/ai.md#the-ai-page) of the app.

![AI assistant](../assets/screenshots/studio-ai-light.webp)

**Infrastructure** comes next. It starts with the choices that decide how the app runs, each with its consequences right below, followed by Keycloak, the blob storage and Open WebUI:

- **Database**: PostgreSQL (every module, backups from the admin pages), SQL Server (backups from the admin pages too, a heavy container) or SQLite (no container, one file under `.data`, one writer at a time, background jobs in memory, no backups). With SQLite, the *Database backups* card is disabled and the module is left out of the app.
- **Redis**: SignalR backplane, shared presence, caches and sign-in sessions across instances; without it everything stays inside each process, which is fine for a single instance.
- **Grafana** and **WebDataStudio**: Grafana has dashboards for the telemetry of every service and for the app database, WebDataStudio shows the database in the browser. The administrator's sign-in works for both ([Grafana and WebDataStudio](../hosting/observability.md)).
- **SigNoz** (off by default): traces, metrics, logs, dashboards and alert rules in one UI, next to Grafana or instead of it, signed in through the auth server ([SigNoz](../hosting/observability.md#signoz)).
- **n8n** (off by default): workflow automation for integrations with other systems (ERP, mail, chat, AI chains), built by administrators in the browser; it knows the app's API and tools, administrators sign in once at the auth server. The card tells you the limits: no sign-in per user, and the Sustainable Use License (free for your own use, not for reselling n8n as a service) ([n8n](../hosting/n8n.md)).
- **Midway** (off by default): a debugging proxy like Fiddler; the admin setting *Route outgoing requests through Midway* sends the services' outgoing calls (webhooks, external APIs) through it, including HTTPS, and the webhook dialog offers its capture listener as a test target. The card tells you what it records while it is switched on: tokens and personal data ([Midway](../hosting/midway.md)).
- **Uptime Kuma** (off by default): uptime monitoring with a monitor for every service and tool and the public status page `/status/<app>`, set up on every start; administrators sign in at the auth server. The card tells you the limits: all administrators share one user, and on Azure the history starts over with every restart ([Uptime Kuma](../hosting/uptime-kuma.md)).
- **PDF tools (Stirling-PDF)** (off by default): PDF tools for the users in the browser (merge, split, compress, convert, OCR, sign); users with the permission `PdfTools.Use` sign in at the auth server and can open a PDF from the app's file viewer in these tools. The card tells you the limits: no sign-in per user inside Stirling, about 2 GB of memory ([PDF tools](../hosting/stirling-pdf.md)).
- **AspireUI** (off by default): a web UI in the app host for hosting and trying out more apps and stacks next to the app; they show up on the admin page *Services* ([AspireUI](../hosting/aspire.md#aspireui-in-a-generated-app)).

Below that come the other groups (*General*, *Modules*, *Code*, *Tooling*) with every other option of `coworkee options`: description, pros, cons, when to use it, the package and the switch of `coworkee new`. *General* also holds the [AirWorks client](../web/airworks.md) (its card links to the AirWorks documentation), the color mode and self registration; *Tooling* adds a GitHub Actions workflow and a dev container.

Every card has an icon. If the option brings a product, it is the product's logo on its brand color: PostgreSQL, SQL Server, SQLite, Redis, Grafana, SigNoz, Keycloak, Elasticsearch, OpenSearch, Meilisearch, Kibana, RabbitMQ, n8n, LiveKit (calls), Elsa, Azure, Git, GitHub, GitHub Actions and the installable app (PWA). WebDataStudio, AspireUI, AirWorks and Midway show their app icon in color.

Many cards also have a button that opens the website of the tool or product: AirWorks, AspireUI, WebDataStudio, Grafana, Keycloak, Redis, Elasticsearch, Elsa, Kibana, Open WebUI, GitHub Actions and the dev container. For database, event bus, blob storage and DTO mapping it opens the site of the product you chose (PostgreSQL, SQL Server, SQLite, RabbitMQ, Azure Blob Storage, Mapperly). `coworkee options` prints the same links.

Some options only make sense together with another one. They stay visible but disabled until the other option is on, with the reason as a tooltip, and are left out of the spec until then. If you switch the other option off and on again, your choice is still there. These options depend on another one:

- *AirWorks packages* (`bundled` or `npm`) and *AirWorks app launcher* on *AirWorks client*
- *Elsa workflows* on *Workflows and approvals*, and *Workflow designer* on *Elsa workflows*
- *Kibana* (right after *Search*) and *Search engine* (Elasticsearch, OpenSearch or Meilisearch) on *Search*
- *Redis Commander* and *RedisInsight* on Redis
- *Open WebUI* on the Ollama provider
- *Database backups* on PostgreSQL or SQL Server
- the sign-in media on the layouts Split, Slide, Poster and Stack or the loading screen *SignInMedia*, and the media side on Split, Slide, Spotlight and Poster

The panel on the right lists what the solution will contain: the projects, the Coworkee packages and the containers of the Aspire app host (PostgreSQL or SQL Server, Redis, Mailpit, Elasticsearch, OpenSearch or Meilisearch, RabbitMQ, Azurite, Keycloak, Ollama, Open WebUI, LibreTranslate, Grafana with Prometheus, Loki, Tempo, the collector and on Postgres `postgres_exporter`, WebDataStudio, Kibana, Redis Commander and RedisInsight each with oauth2-proxy, AspireUI).

![Architecture](../assets/screenshots/studio-architecture-dark.webp)

### Languages

The languages of the app are shown in a grid that you can search by code, native name or English name. Coworkee ships 23 languages (English and German are on from the start); every other one is [machine translated](../modules/localization.md#machine-translation) when the app first starts.

Below the grid you set the default language (one of the chosen ones), the source language of the translations and the translation service. Each service has a card that tells you what it costs, where the texts go and what it needs. LibreTranslate is free, needs no account and runs as a container of the app host. DeepL, Azure and Google take their key from the user secrets (`Parameters:translation-key`), and AI uses the model of the assistant.

![Languages](../assets/screenshots/studio-languages-light.webp)

### Entities

Here you create feature modules with their entities. An entity has a name, a plural, the client entity switch, the DTO mapping and a grid of properties (name, type, required, maximum length).

The cog of a property opens its other settings: label, default value, search box, unique, display text and facet, plus precision and scale for decimals and money. For an enum you set its name; for a reference the target (`Module.Entity`, suggested from the designer), the text that is shown, the delete behaviour and the collection on the target. The value lists are below the modules, under **Enums**.

Problems are shown on the module, entity, property or enum they concern. The panel on the right shows what the CLI generates for the selected entity: page route, API route, permission names and files. **Example** adds a Sales module with customers and orders, a reference between them and an enum for the order status.

The **Workflow** card gives an entity a process ([workflows in a spec](cli.md#workflows)). You set the state of a new row, optionally a string property the state is also written into, and the transitions (name, from which states, to which state, permission, comment). For each state you set its color and, if you need them, a `dateTime` property that is stamped on entry, a role to notify and an approval (deciding roles, the states after approval and rejection, deadline and reminder in days, not by the person who asked). The generated list gets a state column with the actions.

![Entities](../assets/screenshots/studio-entities-light.webp)

**Diagram** shows the same entities as boxes with their properties. References are lines from the property to the target, with `*` on the referencing side and `1` (required) or `0..1` (optional, dashed) at the target. Drag a box to move it. To add a reference, drag the dot on a box's header onto another box; a small dialog asks for name, required and delete behaviour. Drag the background to pan and use the wheel to zoom. Clicking a box opens the entity in the editor beside the diagram. **Auto layout** puts referenced entities above the ones that reference them, **Export PNG** saves the whole diagram as an image. The positions are saved in the spec (`layout` of an entity) and have no effect on the generated code.

![Entity diagram](../assets/screenshots/studio-entities-diagram-light.webp)

**Import entities…** reads a database (connection string or SQLite file), an OpenAPI document (file or address) or a CSV file with the same importer as [`coworkee entity import`](cli.md#import-entities). The preview lists the entities, the enums and everything that was skipped; **Add to the spec** puts them into a module of the same name or a new one.

![Import entities](../assets/screenshots/studio-entities-import-light.webp)

### Users & roles

Here you set up the development users and roles that the app is seeded with. A user has an email, a display name (taken from the email by default), an optional password (generated if left empty), an administrator switch and check boxes for the roles. The administrator `admin@<name>.local` is always there. A role has a name, a description and check boxes for the permissions the app will have: those of the chosen modules, of the samples and of your entities. With Keycloak, the realm gets the same users with the same passwords.

![Users & roles](../assets/screenshots/studio-users-light.webp)

### Review

This page shows the summary (including database, AI provider, Redis, the containers, color mode, self registration and tooling), the result of the CLI's validation, the spec as JSON to copy or save, and the matching command lines.

The spec lists every library module under `options` with `true` or `false`, so with all modules on you see all of them. (A spec written by hand only names what differs from the defaults.) Your own modules and entities are under `modules`, and the *Modules* row of the summary names the ones that are switched on.

There are two command lines: `coworkee new --spec` with everything, and `coworkee new` with switches for the same app without entities. Logo and media from other folders are copied next to the spec when you save it, because the CLI only reads a spec's files from its own folder.

![Review](../assets/screenshots/studio-review-light.webp)

### Create

The Studio writes the spec, runs `coworkee spec validate` and `coworkee new --spec`, and shows each step of the CLI as it happens, with the full output if you want it. It passes the output folder, logo and media on the command line. Afterwards the **Sign in** card lists every user with password and roles, has copy buttons and tells you whether Keycloak accepts them too (they are also in the solution's `LOGIN.md`). From there you can open the folder, open it in VS Code, Rider or Visual Studio, run the app, or deploy it.

From now on the wizard edits this app. Go back to any page and change something, and the last page offers **Show the changes** instead of creating the app again (see [Open existing app](#open-existing-app)). A new app needs a free folder. If a folder with that name exists and has files in it, *Basics* tells you; if it holds an app, **Open this app to change it** opens it.

![Create](../assets/screenshots/studio-generate-dark.webp)

**Run the app** starts `dotnet run --project <app host>` inside the Studio. The card shows whether the app host is starting, running or has failed, and in that case the line that explains why (a port in use, a build error). Once it is running, the card links to the Aspire dashboard (the login address with its token, read from the output) and to the web app, the API and the auth server (addresses from their launch settings). As long as the app is not set up yet, it shows the [setup token](../security/authentication.md#setup-wizard-or-seed) with a copy button, just like *My apps*. A click shows the output of the app host. **Stop** ends the app host and everything it started, and so does closing the Studio.

![Running app](../assets/screenshots/studio-run-dark.webp)

**Deploy** is the optional last step: pick a target (`compose`, `azure` or `k8s`), and the Studio runs `coworkee deploy` in the app's folder. You see the output live, and at the end the addresses of the services and tools and the administrator's sign-in. This writes the deployment files; to deploy to Azure with sign-in and resource group, use **Deploy…** on the app's overview (see [Deploy](#deploy)). See [Deployment](../hosting/deployment.md).

**GitHub deploy workflow…** on the deploy card shows the settings of the app's deploy workflow (resource group prefix, Azure region, branches, delete with the branch) from `.coworkee/app.json` and writes `.github/workflows/deploy-azure.yml` with `coworkee deploy azure --github`. If the file was changed by hand, the Studio asks whether to overwrite your changes or keep your file. A new app gets the workflow from the option *Deploy workflow* in the Tooling group. See [Deploying every branch with GitHub Actions](../hosting/deployment.md#deploying-every-branch-with-github-actions).

![GitHub deploy workflow](../assets/screenshots/studio-deploy-workflow-light.webp)

### Open existing app

*Open existing app* on the welcome page takes the folder of an app created with Coworkee (or any folder inside it). An app under *Recent* and **Overview and deployments** in *My apps* open the same way, and an app you open here is added to *My apps*. Opening an app changes nothing in it, and the wizard stays as it was. The overview shows:

- the name, the folder and the options that differ from the template; **Refresh** reads everything again
- **On this machine**: whether the app is running, **Start** and **Stop** (as in *My apps*), the links to the dashboard and the app, and the setup token as long as the app is not set up yet
- **Deployments**: every record in `.coworkee/deployments/*.json` of the app folder with target, resource group, region, Azure account, the time of the last deployment and the public addresses as links, starting with the **Aspire dashboard** if the deployment has one. **Update** deploys it again, **Deploy…** starts a new one (see [Deploy](#deploy))
- links that open the folder, the solution or VS Code
- **Edit in the wizard** for changes to the app

![App overview with a deployment](../assets/screenshots/studio-overview-light.webp)

**Edit in the wizard** (in *My apps* also **Edit in the Studio**) opens the wizard on *Review* with the app's current state. It comes from `.coworkee/app.json` or, for older apps, from the options its files show. Switch modules and options on, add languages, modules and entities, then choose **Show the changes**. The Studio runs `coworkee add --spec ... --dry-run` in the app's folder and shows the plan (options, files to add, update, merge or delete, conflicts, modules and entities to generate). **Apply the changes** runs it for real, with the same live log as *Create*; files whose changes could not be merged are listed as `.rej` files afterwards, see [Changing an existing app](cli.md#changing-an-existing-app).

While the wizard edits an app, **Changes to the app** on the *Review* page lists what differs from the app as you opened it (each option with its old and new value, new entities) and the command that does the same in the app's folder.

Some things stay as they are: name and folder (the name is the prefix of every project and namespace) and the entities the app already has. *Users & roles* is only shown for reference, because the app has already seeded them; change them in the app or its `DemoSeed.cs`. New modules and entities are generated, and a new logo or sign-in media is copied into the web client of the app.

If the app's `.coworkee/app.json` is out of date because options were wired by hand, the app's packages win: options that they show differently take the packages' value, and *Review* names them.

If the CLI is not installed, the Studio offers to run `dotnet tool install -g Coworkee.Cli` or to use a local CLI (`coworkee.exe` or `Coworkee.Cli.dll`).

### Deploy

**Deploy…** on the overview of an app deploys it to Azure Container Apps in four steps; nothing is created before the last one.

1. **Sign in to Azure.** The Studio checks that the [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) is installed (otherwise it links the installation) and signed in. Like `coworkee deploy`, it asks for a token (`az account get-access-token`), because `az account show` also answers from an expired cache. **Sign in** runs `az login`, which opens the browser, and checks again. If `az account show` works but there is no token (*Can't find token from MSAL cache*), the Azure CLI signed in through the Windows broker. The Studio then shows the fix, `az config set core.enable_broker_on_windows=false` and `az login`; **Run both and sign in** does it for you.
   The switch **Own Azure sign-in for this app** (off by default) gives the app its own sign-in, for example a customer's account next to yours, see [Own sign-in per app](#own-sign-in-per-app).
2. **Subscription.** The Azure CLI keeps several accounts signed in at once. The Studio lists the subscriptions of all of them (`az account list --all`, without the disabled ones), grouped by account and tenant, with the default one selected. The account shown changes with the subscription you pick. **Sign in with another account** runs `az login` and refreshes the list; accounts that are already signed in stay signed in. For a tenant where your account is a guest, type its id or domain (`contoso.onmicrosoft.com`) into *Tenant* first: the sign-in runs `az login --tenant <tenant>`.
3. **Where.** For the resource group, type a new name (it is created) or pick one of yours (`az group list`), which also sets its region. Then choose the region (germanywestcentral, westeurope, northeurope, swedencentral, … eastus), the deployment name (the resource group unless you change it) and the administrator's email (the signed-in account by default). Last come the tools of the app host. A tool that is on is deployed if the app uses it; switching it off passes `--without`. Mailpit (a test mail server) is only deployed if you switch it on (`--with mailpit`).
4. **Summary.** This step shows everything you chose and the sentence *Everything is created in resource group X only*. **Deploy** runs

```bash
coworkee deploy azure --apply --yes --resource-group <rg> --location <region> --subscription <id> --name <name> [--own-azure-sign-in] [--admin-email <email>] [--without <tool>] [--with mailpit]
```

in the app's folder and shows the output live, as on *Create*. The CLI asks no questions (it gets no input). It builds, pushes and deploys, which takes several minutes, and runs the migrations job. Then it writes the record `.coworkee/deployments/<name>.json` with target, subscription, tenant, resource group, region, account, time, the public addresses of the container apps and the tool switches.

When it has succeeded, the Studio shows the addresses as links and tells you where the administrator's password is: in `.coworkee/deployments/<name>.secrets.json`, which the CLI keeps out of git. The Studio never shows the password itself. The deployment is now in the list on the overview.

![Deploy wizard, summary](../assets/screenshots/studio-deploy-light.webp)

**Update** on a deployment opens the same wizard with the values of its record (subscription, resource group, region, name, tools, own sign-in). After the sign-in check it goes straight to the summary, with the record's subscription selected; if several accounts see it, the one that deployed it is used. **Back** takes you to the earlier steps if you want to change something first. **Deploy** runs the same command again, and the stored parameters (administrator, passwords, certificates) stay as they were.

If none of the signed-in accounts can see that subscription any more, the Studio tells you on the subscription step and puts the record's tenant into *Tenant*, so that **Sign in with another account** signs in there. What the CLI deploys is described in [Deployment](../hosting/deployment.md).

#### Own sign-in per app

The Azure CLI keeps its sign-in and settings in one folder, `~/.azure` unless the environment variable `AZURE_CONFIG_DIR` points elsewhere. With **Own Azure sign-in for this app** switched on, the Studio uses a separate folder for the app under your user profile, `~/.coworkee/azure/<app folder name>-<hash of the app's path>`, and shows where it is. It sets `AZURE_CONFIG_DIR` to that folder for every `az` call of the wizard and for the `coworkee deploy` process; through the CLI, the app host and its Azure CLI credential get it too. **Sign in** then only signs in to that folder, and the global sign-in of the Azure CLI stays as it is.

The folder holds tokens. It is never inside the repository, and neither the Studio nor the CLI writes it to a log. The deployment record only notes that the app uses its own sign-in (`"ownAzureSignIn": true`), so that an update, from the Studio or with `coworkee deploy azure --apply --name <name>`, uses the same folder again. If you switch it off for an update, the Studio passes `--own-azure-sign-in false`.

## Extensions

**Extensions** in the title bar lists every Visual Studio installation (2022 from 17.14 on) and every installed Rider version on this machine, with the installed version of the [IDE extension](ide-extensions.md) and the newest one from the `ide-v*` releases on GitHub. You **Install**, **Update** and **Remove** it for each IDE separately: for Visual Studio through `VSIXInstaller`, for Rider by unpacking the release zip into the plugins folder of that Rider version (downloads are checked against the release checksums). The IDE has to be closed for that; the card tells you and continues as soon as it is.

![Extensions](../assets/screenshots/studio-extensions-light.webp)

## Assistant

The robot in the title bar opens the assistant next to the page. It is a chat with an AI coding tool installed on this computer (Claude Code, OpenAI Codex CLI or Gemini CLI) that is connected to `coworkee mcp`. If only one tool is installed, it is used directly; if there are several, you pick one from a list. It runs on your own account and quota, as the panel also tells you. The answer streams in, with its tool calls above it. **Cancel** stops it, **+** starts a new conversation, Ctrl+Enter sends.

- When an app is open (its overview, or the wizard editing it), the tool works in the app's folder. If the run changed the app's files, the Studio reads it again to show the current modules and options. It asks first if the wizard holds changes that are not applied yet.
- While you design a new app, the tool gets the current spec and answers with a changed one, which the wizard takes over.

**May change the app** is off by default: the tool then only reads files and calls the Coworkee tools that change nothing (`coworkee mcp --read-only`); while you design a new app it stays off. See [Assistant](assistant.md).

![Assistant](../assets/screenshots/studio-assistant-light.webp)

If no tool is installed, the panel links to the installers, and **Look again** checks once more:

![The assistant panel without an installed tool](../assets/screenshots/studio-assistant-none-light.webp)

## Help and the MCP server

The help (`F1` or the question mark) explains the wizard, the CLI commands and the [MCP server](mcp.md): what `coworkee mcp` is, its tools, and how to register it in Claude Code, Claude Desktop and VS Code with copy buttons.

![Help with the MCP server](../assets/screenshots/studio-help-light.webp)

## Language and updates

The language code in the title bar (`EN`, `DE`, `FR`, ...) opens a menu with the language of the system and the eight languages of the Studio: English, German, French, Spanish, Italian, Dutch, Polish and Portuguese. The current one is checked. Your choice applies at once and is kept in the settings.

When nuget.org has a newer Coworkee Studio, the title bar shows **Update available x.y.z** (prereleases only if the running Studio is one). A click saves an opened spec, closes the Studio, runs `dotnet tool update -g Coworkee.Cli` and `dotnet tool update -g Coworkee.Studio` to that version and starts the Studio again with the spec. On Windows the update runs in a window of its own, because a running tool cannot replace its files. From the command line you do the same with [`coworkee self-update`](cli.md#other-commands).

## Settings

The settings are in the help drawer:

- language (the system's or one of the eight) and color mode
- reduce motion (a plain fade instead of the animated splash)
- the CLI to use (empty for the global tool, otherwise an executable or `Coworkee.Cli.dll`)
- a template source (`.nupkg` or folder, passed as `--template-source`)
- a local package feed that the restore of the new app uses next to nuget.org

They are stored per user in the application data folder, in `Coworkee/Studio/settings.json`, together with the recent specs and the list of *My apps* with its folders.
