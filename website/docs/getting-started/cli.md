# Command line

The `coworkee` tool creates a Coworkee application from the `Coworkee.Templates` package, with the modules, branding and entities you choose, and covers the everyday commands: run, migrations, new modules and entities, package updates. It also runs an [MCP server](mcp.md) for AI agents and opens Coworkee Studio, a desktop wizard.

## Install

```bash
dotnet tool install -g Coworkee.Cli
coworkee doctor
```

`coworkee doctor` checks the .NET SDK (at least the version in `global.json`), whether Docker runs and whether `dotnet-ef` is installed. Inside an app it also compares versions: `dotnet-ef` with the app's EF Core, the Aspire CLI with the Aspire SDK of the app host (an older CLI, e.g. 13.6 with a 17.0 app host, can hang in `aspire run`) and the coworkee CLI with the app's `CoworkeeVersion`. It warns you if a port of the launch profiles is already in use. Every finding comes with the command that fixes it; the exit code is 1 if something fails.

The Aspire CLI is optional, because `coworkee run` uses `dotnet run`. Since Aspire 17 a plain `dotnet run` of the app host (and F5 in the IDE) hands over to `aspire run`. `coworkee run`, `coworkee deploy` and the Studio turn that off (`ASPIRE_SUPPRESS_CLI_RUN_HOOK=1`) and run the app host themselves, with its own log.

## A new application

```bash
coworkee new Shop
cd Shop
coworkee run
```

`coworkee new` installs `Coworkee.Templates` in the version of the tool, creates the solution, generates the modules of a spec, restores the packages and adds the migration that the chosen modules need. The generated app references the Coworkee packages of that same version. The name must be simple: a letter, then letters or digits (`Shop`, `Crm2`). It becomes the prefix of every project and namespace.

The migration worker creates an administrator `admin@<name>.local` and the users from `--user` or the spec. At the end `coworkee new` prints a **Sign in** box with every user, its password and roles; the same table is in the solution's `LOGIN.md`. With Keycloak the realm has the same users with the same passwords.

```bash
coworkee new Shop --keycloak --user "ada@shop.test:Product Manager" --user boss@shop.test:admin
```

`--user` takes `email[:role,role][:admin]` and can be repeated; the password is generated. The users are in `src/<Name>.Migrations/DemoUsers.cs`, which is read by the seed and, for Keycloak, by the app host. The seed runs only in the Development environment; a deployment gets one administrator from its parameters, or is set up in the browser (see [Deployment](../hosting/deployment.md#the-first-administrator)).

## Options

Every option is a switch of `coworkee new`. In a [spec](#app-specs) it is a key in `options`, under its id. `coworkee options` prints them all with the reasons for choosing each one, `coworkee options --json` prints them as data.

```bash
coworkee new Shop --no-samples --chat false --files --event-bus rabbitMq \
  --theme Forest --primary-color "#0a7d5a" --logo ./brand/logo.svg \
  --sign-in-layout Split --sign-in-media ./brand/welcome.mp4 --git
```

| Switch | Id | Values | Default | |
|---|---|---|---|---|
| `-o`, `--output` | | folder | `./<name>` | Target folder |
| `--spec` | | file | | Create the app from a spec, see below; switches win over the spec |
| `--everything` | | | | Every option on, like the preset *Everything* of Studio: every switch of `coworkee options` (not `--git` and `--deploy-teardown`), every API reference UI and sign-in provider, RabbitMQ, Azure Blob storage and Ollama. With `--spec` it overrides the spec's options, including its `eventBus`, `storage`, `aiProvider`, `apiDocs` and `signInProviders`; switches given next to it still win |
| `--template-source` | | file or folder | nuget.org | Install the template from a `.nupkg` or a folder, for offline use or a local build (`dotnet pack templates/Coworkee.Templates`); the source folder itself is not a template, see [Testing the template from source](https://github.com/fgilde/CoworkeeLib/blob/main/templates/Coworkee.Templates/README.md#testing-the-template-from-source) |
| `--title` | `title` | text | the name | Display title in the browser, the app bar, the sign-in pages and the Aspire dashboard |
| `--samples`, `--no-samples` | `samples` | bool | `true` | Catalog (products, brands, dashboard) and Documents modules with pages, tests and demo data |
| `--tests`, `--no-tests` | `tests` | bool | `true` | API, migration, app host and page tests |
| `--git` | `git` | bool | `false` | `git init` in the new folder |
| `--airworks` | `airworks` | bool | `false` | [AirWorks client](../web/airworks.md): a web desktop next to the Blazor app with the same sign-in and API, apps for nearly everything the Blazor app offers (settings, files, data, chat, reports with designer, assistant, administration); needs Node.js |
| `--airworks-packages` | `airworksPackages` | `bundled`, `npm` | `bundled` | Where the AirWorks client takes `@coworkee/client` and `@coworkee/airworks` from: the tarballs inside the template or npm in the version of the template |
| `--airworks-launcher` | `airworksLauncher` | `menu`, `overlay` | `menu` | How the start button of the AirWorks desktop shows the apps: the start menu from the side or a full-screen app grid over the blurred desktop (`Coworkee:AirWorks:Launcher` of the AirWorks host) |
| `--pwa` | `pwa` | bool | `true` | [Installable app](../ui/phones-and-pwa.md) with service worker and offline page; with `--notifications` also Web Push per device (`options.UsePush()` in the app host) |
| `--api-docs` | `apiDocs` | `swagger`, `scalar`, `redoc`, comma separated (an array in a spec) | `swagger` | [Reference UIs](../web/http-api.md#api-docs) of the API docs (`Coworkee:OpenApi:Uis` of the API) |
| `--api-docs-default` | `apiDocsDefault` | one of the reference UIs | the first of `apiDocs` | The reference UI the navigation entry *API* and `/api-docs` open (`Coworkee:OpenApi:DefaultUi`); must be one of `apiDocs` |
| `--repository` | `repository` | text | | GitHub repository as `owner/repo`; the README gets a [QuickRun](https://quickrun.org) badge. Every app has a `quickrun.yml` that starts the app host |
| `--auditing` | `auditing` | bool | `true` | Audit log pages, entity history and restore; the trail itself is always written |
| `--notifications` | `notifications` | bool | `true` | In-app notifications with mail digests |
| `--chat` | `chat` | bool | `true` | Direct and group chat |
| `--reports` | `reports` | bool | `true` | [Reports and dashboards](../modules/reporting.md) over the OData sets |
| `--ai` | `ai` | bool | `true` | AI assistant that uses the app's own model provider, with a log of its tool calls |
| `--mcp` | `mcp` | bool | `true` | [MCP server](../modules/mcp.md) (`/mcp`) for ChatGPT, Claude and other MCP clients, the app itself needs no AI provider |
| `--dynamic-registration` | `dynamicRegistration` | bool | `true` | MCP clients register themselves at the auth server (OAuth dynamic client registration, [MCP server](../modules/mcp.md#clients-that-register-themselves)); needs `--mcp` |
| `--backup` | `backup` | bool | `true` | Database backups from the admin pages |
| `--retention` | `retention` | bool | `true` | [Retention](../modules/retention.md): days to keep per kind of data, a nightly job and the admin page *Retention* |
| `--files` | `files` | bool | `false` | Folders and files with preview and per-folder permissions |
| `--features` | `features` | bool | `false` | Features, editions and the tenant administration |
| `--social` | `social` | bool | `false` | Comments, tags, ratings and reactions |
| `--workflows` | `workflows` | bool | `false` | States, transitions and approvals for entities; with the samples, products go through an approval |
| `--elsa` | `elsa` | bool | `false` | Elsa Workflows 3 in the API (needs `--workflows`) |
| `--elsa-studio` | `elsaStudio` | bool | `false` | [Workflow designer](../modules/workflows-elsa.md#elsa-studio): Elsa Studio as project `MyApp.ElsaStudio` in the app host, signed in at the auth server (needs `--elsa`) |
| `--webhooks` | `webhooks` | bool | `false` | Outgoing webhooks with signed deliveries, retries and a delivery log; every entity sends events, with filters per endpoint and a settings page |
| `--alerts` | `alerts` | bool | `false` | Rule alerts on every entity: the people who need to know are notified about overdue, stale or changed rows, with open alerts, acknowledgement and history; needs the notifications |
| `--extraction` | `extraction` | bool | `false` | [Document extraction](../modules/extraction.md): fields from PDFs, scans and pictures with the AI model, with evidence per value, corrections and PDF import; needs `--ai` |
| `--cms` | `cms` | bool | `false` | [CMS pages](../modules/cms.md) in Markdown or HTML with versions and access rules, in navigation, header and footer |
| `--dynamic-entities` | `dynamicEntities` | bool | `false` | [Dynamic entities](../modules/dynamic-entities.md): schemas that administrators define while the app runs, their records as entity sets with lists, dialogs and record pages; needs `--files`; with samples the demo schemas DemoCustomer and DemoMove |
| `--external-apis` | `externalApis` | bool | `false` | [External APIs](../modules/external-apis.md): connections, operations from OpenAPI and bindings that send records to other systems, as server jobs with retries, status polling and a log |
| `--pdf` | `pdf` | bool | `false` | [Document templates](../modules/pdf.md) in HTML and Scriban, rendered by Gotenberg; the table export, scheduled exports and the export mail can then produce PDF |
| `--developer-portal` | `developerPortal` | bool | `false` | [Developer portal](../web/developer-portal.md) at `/developer` with SDK downloads generated with Kiota (`Coworkee.Developer`, `Coworkee:OpenApi:Portal`) |
| `--widgets` | `widgets` | bool | `false` | [Web components](../web/web-components.md) for other sites: the widgets app `MyApp.Widgets` and the app's widgets `MyApp.Widgets.Components`, served by the api under `/widgets` with the loader `cw.js` (`Coworkee.Widgets.Server`) |
| `--extended-attributes` | `extendedAttributes` | bool | `false` | Key/value attributes for any entity (the Documents sample always includes them) |
| `--elasticsearch` | `elasticsearch` | bool | `false` | Search index; the app host adds the container of the search engine |
| `--search-engine` | `searchEngine` | `elasticsearch`, `openSearch`, `meilisearch` | `elasticsearch` | The engine of the search index (with `--elasticsearch`): its package, module and container, see [Search](../modules/search.md#search-engines-compared) |
| `--event-bus` | `eventBus` | `none`, `inProcess`, `rabbitMq` | `none` | Integration events through the outbox; `rabbitMq` adds the transport and a RabbitMQ container |
| `--client-entities` | `clientEntities` | bool | `false` | Browser copies of OData sets marked `[ClientEntity]`; spec entities with `clientEntity` switch it on |
| `--keycloak` | `keycloak` | bool | `false` | Keycloak container as external sign-in |
| `--sign-in-providers` | `signInProviders` | `google`, `microsoft`, `entraid`, `apple`, `linkedin`, `auth0`, `github`, `spotify`, `discord`, comma separated (an array in a spec) | none | Sign-in provider buttons: one `options.Use<Provider>SignIn()` each in the app host, whose parameters `<scheme>-client-id` and `<scheme>-client-secret` (Apple: `-team-id`, `-key-id`, `-private-key`) come from the user secrets or the deployment, and the buttons with icon and text; `apple`, `github`, `spotify` and `discord` add `Coworkee.Auth.OAuth` to the api and the auth server |
| `--storage` | `storage` | `fileSystem`, `azureBlob` | `fileSystem` | Blob storage; `azureBlob` runs Azurite in the app host |
| `--ai-provider` | `aiProvider` | `anthropic`, `openAI`, `azureOpenAI`, `gemini`, `openRouter`, `mistral`, `groq`, `deepSeek`, `xai`, `together`, `fireworks`, `ollama`, `lmStudio`, `openAICompatible` | `anthropic` | Model provider of the [assistant](../modules/ai.md#providers); `ollama` runs Ollama in the app host, `lmStudio` uses LM Studio on the same machine |
| `--ai-model` | `aiModel` | text | | Model of the provider (Azure OpenAI: the deployment name); if empty, the provider's default is used |
| `--ai-endpoint` | `aiEndpoint` | http(s) address | | Base address for Azure OpenAI, `openAICompatible` or a provider behind a proxy; the key goes to the user secrets of the app host (`Parameters:ai-apikey`), never into the spec |
| `--redis` | `redis` | bool | `true` | Redis container for backplane, presence, cache invalidation and sessions across instances ([Redis](../hosting/redis.md)) |
| `--redis-commander` | `redisCommander` | bool | `false` | Redis Commander next to Redis (with `--redis`), behind oauth2-proxy with the sign-in of the auth server for administrators of the system tenant ([Redis tools](../hosting/redis.md#redis-commander-and-redisinsight)) |
| `--redis-insight` | `redisInsight` | bool | `false` | RedisInsight next to Redis (with `--redis`), signed in like Redis Commander ([Redis tools](../hosting/redis.md#redis-commander-and-redisinsight)) |
| `--antivirus` | `antivirus` | bool | `false` | ClamAV container, also deployed: every upload is scanned before it is stored, an infected file is refused and the finding is named ([Virus scan](../modules/storage.md#virus-scan)) |
| `--ocr` | `ocr` | bool | `false` | Apache Tika container with Tesseract OCR, also deployed: the text of PDFs, Office files, mails, scans and pictures for the document extraction ([OCR and text extraction](../modules/extraction.md#ocr-and-text-extraction-apache-tika)); needs `--extraction` |
| `--grafana` | `grafana` | bool | `true` | Grafana with Prometheus, Loki, Tempo and a collector: telemetry of every service, the app database and dashboards ([Grafana and WebDataStudio](../hosting/observability.md)) |
| `--signoz` | `signoz` | bool | `false` | SigNoz with ClickHouse and its collector: traces, metrics, logs, dashboards and alert rules in one UI, next to Grafana or instead of it ([SigNoz](../hosting/observability.md#signoz)) |
| `--web-data-studio` | `webDataStudio` | bool | `true` | WebDataStudio connected to the app database ([Grafana and WebDataStudio](../hosting/observability.md)) |
| `--open-web-ui` | `openWebUI` | bool | `false` | Open WebUI next to Ollama (with `--ai-provider ollama`), a chat over the local models; administrators of the system tenant sign in at the auth server ([Open WebUI](../hosting/aspire.md#open-webui)) |
| `--kibana` | `kibana` | bool | `false` | Kibana next to Elasticsearch, OpenSearch Dashboards next to OpenSearch, nothing with Meilisearch (with `--elasticsearch`), signed in through the auth server for administrators of the system tenant ([Kibana](../hosting/aspire.md#kibana)) |
| `--n8n` | `n8n` | bool | `false` | n8n workflow automation for integrations with other systems; administrators of the system tenant sign in once at the app's auth server; with samples and webhooks there is a sample workflow ([n8n](../hosting/n8n.md)) |
| `--midway` | `midway` | bool | `false` | Midway, a debugging proxy: an admin setting (off by default) sends the services' outgoing calls through it, its capture listener receives webhook tests; administrators of the system tenant sign in at the app's auth server ([Midway](../hosting/midway.md)) |
| `--uptime-kuma` | `uptimeKuma` | bool | `false` | Uptime Kuma: a monitor for every service and tool and a public status page, set up on every start; administrators of the system tenant sign in at the app's auth server ([Uptime Kuma](../hosting/uptime-kuma.md)) |
| `--stirling-pdf` | `stirlingPdf` | bool | `false` | PDF tools (Stirling-PDF) for the users: merge, split, compress, convert, OCR, sign; users with `PdfTools.Use` sign in at the app's auth server and can open a PDF from the app's file viewer in these tools ([PDF tools](../hosting/stirling-pdf.md)) |
| `--aspire-ui` | `aspireUI` | bool | `false` | AspireUI in the app host, for hosting and trying out more apps and stacks next to the app; its administrators sign in at the app's auth server ([AspireUI](../hosting/aspire.md#aspireui-in-a-generated-app)) |
| `--database` | `database` | `postgres`, `sqlServer`, `sqlite` | `postgres` | Database engine, see [Database providers](../fundamentals/persistence.md#database-providers); `sqlServer` runs a SQL Server container, `sqlite` a file without container. Backups need `postgres` or `sqlServer` |
| `--theme` | `theme` | `Ocean`, `Coworkee`, `Classic`, `Forest`, `Midnight`, `Sunset`, `HighContrast`, `Octo`, `Code`, `Arctic`, `Vampire`, `Solar`, `Atom`, `Paper`, `Aubergine`, `GitHub`, `LinkHub`, `Terminal`, `Slate`, `Ember`, `Mint` | `Ocean` | Default theme |
| `--primary-color` | `primaryColor` | `#rrggbb` | | Brand color: the app gets its own theme, based on `--theme` and named like the title, as default |
| `--secondary-color` | `secondaryColor` | `#rrggbb` | | Second brand color |
| `--logo` | `logo` | file | Coworkee icon | Copied into the web client; app bar, browser tab and sign-in pages |
| `--sign-in-layout` | `signInLayout` | `Card`, `Split`, `Slide`, `Spotlight`, `Poster`, `Stack`, `Minimal` | `Slide` | Layout of the [sign-in pages](../security/sign-in-pages.md); `Glass` and `Aurora` of older specs become `Card` with `signInSurface Glass` or `signInAnimation Aurora` |
| `--sign-in-media` | `signInMedia` | file or http(s) address | | Image or video of the second background (Split, Slide, Poster, Stack) or behind the loading screen (`--loading-screen SignInMedia`, every layout); a file is copied to `wwwroot/media` of the web client |
| `--sign-in-media-side` | `signInMediaSide` | `Left`, `Right` | `Left` | Side of the media, the poster or the floating panel (Split, Slide, Spotlight, Poster) |
| `--sign-in-panel-fill` | `signInPanelFill` | color or fill JSON | | The second background as a color or gradient without media (Split, Slide, Poster, Stack), see [Sign-in fills](#sign-in-fills) |
| `--sign-in-background` | `signInBackground` | file or http(s) address | | Image or video behind the whole page (the form side with Split and Poster); a file is copied to `wwwroot/media` |
| `--sign-in-page-fill` | `signInPageFill` | color or fill JSON | | The page background as a color or gradient without `signInBackground` |
| `--sign-in-background-dim` | `signInBackgroundDim` | 0 to 90 | | Darkening of the background image in percent (Card, Slide, Spotlight, Stack, Minimal) |
| `--sign-in-surface` | `signInSurface` | `Solid`, `Glass` | `Solid` | The card or panel of the form (Card, Spotlight) |
| `--sign-in-animation` | `signInAnimation` | `None`, `Aurora` | `None` | Drifting fields of color behind the form (Card, Spotlight, Stack, Minimal) |
| `--sign-in-tilt` | `signInTilt` | 0 to 12 | | Rotation of the cards behind the form in degrees (Stack) |
| `--sign-in-logo-size` | `signInLogoSize` | `Small`, `Medium`, `Large` | `Medium` | The logo above the form (Minimal) |
| `--sign-in-background-video` | `signInBackgroundVideo` | video file or http(s) address | | Video over the page background, muted and looping; a file is copied to `wwwroot/media` |
| `--sign-in-field-style` | `signInFieldStyle` | `Stacked`, `Floating`, `Inline` | `Stacked` | Where the labels of the fields are placed, see [Look blocks](../security/sign-in-pages.md#look-blocks) |
| `--sign-in-font` | `signInFont` | `System`, `Inter`, `Montserrat`, `Roboto`, `Open Sans`, `Lato`, `Poppins`, `Source Sans 3`, `Nunito` | `System` | Font of the sign-in pages; `System` is the theme's |
| `--sign-in-corners` | `signInCorners` | `Round`, `Soft`, `Square` | `Round` | Corners of the card, the fields and the buttons |
| `--sign-in-language-switch` | `signInLanguageSwitch` | `Hidden`, `Globe`, `List` | `Hidden` | A choice of the app's languages on the sign-in pages |
| `--sign-in-provider-buttons` | `signInProviderButtons` | `IconAndText`, `IconOnly`, `Text` | `IconAndText` | How the buttons of the sign-in providers look (with `--sign-in-providers`) |
| `--loading-screen` | `loadingScreen` | `Animated`, `SignInMedia`, `Plain` | `Animated` | Background of the [loading screen](../modules/theming.md#loading-screen) |
| `--mapping` | `mapping` | `manual`, `mapperly` | `manual` | DTO mapping of generated entities, see [DTOs and mapping](../fundamentals/dtos.md) |
| `--languages` | `languages` | `en`, `de`, `fr`, `es`, `it`, `pt`, `pt-BR`, `nl`, `pl`, `ja`, `zh` and 28 more (`coworkee options`), comma separated (an array in a spec) | `en`, `de` | Languages offered from the start; those without shipped texts are [machine translated](../modules/localization.md#machine-translation) at the first start |
| `--default-language` | `defaultLanguage` | one of the languages | `en` | Language of users who chose none; must be one of `languages` |
| `--translation-provider` | `translationProvider` | `libreTranslate`, `myMemory`, `deepL`, `azure`, `google`, `ai`, `none` | `libreTranslate` | [Translation service](../modules/localization.md#machine-translation); `libreTranslate` runs a container with the models of the languages, services with a key read `Parameters:translation-key` (and `translation-region`) from the user secrets of the app host. `none` only works with the shipped languages, `ai` needs the AI assistant |
| `--translation-source` | `translationSource` | `en`, `de` | `en` | The language that texts are translated from |
| `--color-mode` | `colorMode` | `system`, `light`, `dark` | `system` | Default color mode, seeded as system wide setting `Theme.Mode` |
| `--registration` | `registration` | bool | `true` | Self registration on the sign-in page, seeded as setting `Account.AllowRegistration` |
| `--github-actions` | `githubActions` | bool | `false` | `.github/workflows/ci.yml`: build and tests on every push and pull request |
| `--deploy-workflow` | `deployWorkflow` | `none`, `azure` | `none` | `.github/workflows/deploy-azure.yml`: every push to `deployBranches` deploys the branch to Azure Container Apps, one resource group per branch, see [Deployment](../hosting/deployment.md#deploying-every-branch-with-github-actions) |
| `--deploy-resource-group-prefix` | `deployResourceGroupPrefix` | text | the app's name | The resource groups are `<prefix>-<branch>` |
| `--deploy-location` | `deployLocation` | text | `germanywestcentral` | Azure region of the environments |
| `--deploy-branches` | `deployBranches` | text, comma separated | `main` | Branches the workflow deploys; `*` matches as in GitHub |
| `--deploy-teardown` | `deployTeardown` | bool | `false` | Deleting a branch deletes its resource group with everything in it (never the default branch) |
| `--devcontainer` | `devcontainer` | bool | `false` | `.devcontainer/devcontainer.json` with the .NET SDK and Docker in Docker (Codespaces, VS Code) |

A boolean switch without a value means `true` (`--files`); `--chat false` switches it off.

**Options that need another one.** Some options only have an effect together with another one:

- `--airworks-packages` and `--airworks-launcher` with `--airworks`
- `--ai-provider`, `--ai-model` and `--ai-endpoint` with the AI assistant (`--ai`)
- `--dynamic-registration` with `--mcp`
- `--backup` with `--database postgres` or `sqlServer`
- `--elsa` with `--workflows`, and `--elsa-studio` with `--elsa`
- `--dynamic-entities` with `--files`
- `--kibana` and `--search-engine` with `--elasticsearch`
- `--redis-commander` and `--redis-insight` with `--redis`
- `--open-web-ui` with `--ai-provider ollama`
- `--sign-in-media` and `--sign-in-panel-fill` with a layout that has a second background (`Split`, `Slide`, `Poster`, `Stack`); the media also with `--loading-screen SignInMedia`
- `--sign-in-media-side` with `Split`, `Slide`, `Spotlight` or `Poster`
- the looks with the layouts that offer them (`--sign-in-surface`, `--sign-in-animation`, `--sign-in-background-dim`, `--sign-in-tilt`, `--sign-in-logo-size`, see the table)

If the other option is missing, the CLI ignores the switch and creates the app without it. It does not ask, because it has no prompts: every value is a switch or a spec key. But it warns you: `warn  airworksPackages: ignored, it only matters with airworks (coworkee options).` `coworkee spec validate` prints the same warnings after `ok`. Only `--backup true` with `sqlite` is an error.

`coworkee options` tells you what an option needs (`Needs: airworks`), `--json` has it as `dependsOn`. The Studio disables the card until the other option is on and shows the reason as a tooltip.

**Links.** `coworkee options` also prints the website of what an option brings (`More:`): Git, AirWorks, installable web apps, GitHub, Elsa, Elasticsearch, Kibana, Keycloak, Redis, Redis Commander, RedisInsight, Grafana, WebDataStudio, Open WebUI, AspireUI, GitHub Actions and the dev container. For options with several choices it prints one line per product (`More (postgres):`): npm, PostgreSQL, SQL Server, SQLite, RabbitMQ, Azure Blob Storage, Mapperly, Ollama, LM Studio, LibreTranslate, MyMemory, DeepL, Azure AI Translator and Google Cloud Translation. `--json` has them as `infoUrl` of the option and of the choice. In the Studio they are a button on the card.

The template comes with an initial migration for the default modules (with or without samples). If you switch a module with tables on or off (chat, AI, reports, backup, retention, notifications, files, features, social, workflows, webhooks, rule alerts, CMS pages, dynamic entities, event bus, extended attributes without samples) or choose another database than `postgres`, the template leaves this migration out and `coworkee new` creates `Initial` with `dotnet ef` after the restore. If you use plain `dotnet new`, run `coworkee migrations add Initial` yourself once.

## App specs

A spec describes the whole app as JSON: name, options, branding and feature modules with their entities. It is the format of Coworkee Studio and of the [MCP server](mcp.md).

```bash
coworkee spec example > shop.json    # a complete example
coworkee spec schema > spec.schema.json
coworkee spec validate shop.json
coworkee spec show shop.json         # what the spec creates: library modules on and off, options, your own modules
coworkee new --spec shop.json
```

The CLI comes with ten starter specs (ERP, HR self-service, repair shop, recruiting, CRM, helpdesk, asset portal, small shop, events, approval requests), each with its processes as [workflows](#workflows). `coworkee specs list` names them, `coworkee new Sales --template-spec crm` creates an app from one, and `coworkee specs show crm > crm.json` prints one so that you can change it first. On the [starter specs page](gallery.md) you can download them, and a small wizard writes a spec in the browser.

```json title="shop.json"
{
  "name": "Shop",
  "output": "shop",
  "options": { "samples": false, "chat": false, "files": true, "mapping": "manual", "languages": [ "en", "de" ], "defaultLanguage": "de" },
  "branding": {
    "title": "Acme Shop",
    "theme": "Forest",
    "primaryColor": "#0a7d5a",
    "logo": "brand/logo.svg",
    "signInLayout": "Split",
    "signInMedia": "brand/welcome.mp4"
  },
  "modules": [
    {
      "name": "Sales",
      "entities": [
        {
          "name": "Customer",
          "properties": [
            { "name": "Name", "required": true, "maxLength": 200, "display": true },
            { "name": "Email", "type": "email", "unique": true },
            { "name": "IsActive", "type": "bool", "default": "true", "facet": true }
          ]
        },
        {
          "name": "Order",
          "clientEntity": true,
          "mapping": "mapperly",
          "properties": [
            { "name": "Number", "required": true, "maxLength": 50, "unique": true },
            { "name": "Customer", "type": "reference", "reference": "Customer", "required": true, "inverse": "Orders", "facet": true },
            { "name": "Status", "type": "enum", "enum": "OrderStatus", "required": true, "default": "Open", "facet": true },
            { "name": "Total", "type": "money", "required": true },
            { "name": "OrderedOn", "type": "dateOnly", "label": "Order date" },
            { "name": "Note", "type": "text" }
          ]
        }
      ]
    }
  ],
  "enums": [ { "name": "OrderStatus", "values": [ "Open", "Paid", "Shipped" ] } ]
}
```

- `modules` are your own modules with their entities. The library's modules (audit log, chat, files, ...) are options under `options`. A spec you write only lists what differs from the defaults: without `"chat": false` the app has the chat. The Studio, however, writes every library module with `true` or `false`. `coworkee spec show` prints the full list for any spec: `Library modules on:` / `off:`, then every other option with its value (`(unused)` where it is ignored), and your own modules.
- `options` takes the ids from the table above; `branding` takes `title`, `theme`, `primaryColor`, `secondaryColor`, `logo`, `signInLayout`, `signInMedia`, `signInMediaSide`, `loadingScreen`, `signInPanelFill`, `signInBackground`, `signInPageFill`, `signInBackgroundDim`, `signInSurface`, `signInAnimation`, `signInTilt`, `signInLogoSize`, `signInBackgroundVideo`, `signInFieldStyle`, `signInFont`, `signInCorners` and `signInLanguageSwitch`. Values in `branding` win over the same ids in `options`.
- Files and `output` are relative to the spec file and must stay inside its folder (no absolute paths, no `..`). A logo is an image (svg, png, jpg, jpeg, webp, gif, ico), sign-in media is an image, a video (mp4, webm, ogg) or an http(s) address. Both files are public in the web client. A file you pass as a switch (`--logo C:\brand\logo.svg`) may be anywhere. Comments and trailing commas are allowed.
- The title is written into code and HTML unchanged, so it must not contain `"`, `\`, `<`, `>`, `@` or control characters.
- Property types: `string`, `int`, `long`, `decimal`, `double`, `bool`, `dateTime` (`DateTimeOffset`), `guid`, `dateOnly`, `timeOnly`, `text` (long text, with several lines in the form and no column in the list), `email` and `url` (strings with validation, 256 and 2000 characters unless `maxLength` sets another limit), `money` (decimal with `precision` 18 and `scale` 2 unless given), `enum` and `reference`. A property that is not `required` is nullable; `maxLength` is for strings, emails and urls, `precision` and `scale` for decimals and money.
- `enum` names an entry of `enums` (the values in order, the first one is the default). The enum is generated in the contracts project. JSON and OData use its names, and so do the list, the form and the facets.
- `reference` points to another entity by name (`Customer`) or with its module (`Crm.Customer`). The property is the navigation, `<Name>Id` the foreign key. `referenceDisplay` is the text property of the target that the list and the picker show (default: its display property). `onDelete` is `restrict` (default), `cascade` or `setNull` (optional references only). `inverse` gives the target a collection (same module only). A module may reference other modules as long as none of them references it back.
- `default` sets the initial value of numbers, bools, enums and texts; `unique` adds a unique index per tenant and a check in the command; `label` is the column and field caption; `display` marks the text that names a row; `searchable` (default: true for texts) puts it in the search box; `facet` offers it as a facet next to the list (bools, enums, references, whole numbers, strings).
- `plural` is used for the table, OData set, route and page (default: an English plural of the name). `mapping` overrides the `mapping` option.
- Entity names must not be the same as namespaces of the app (`Application`, `Contracts`, `Infrastructure`, `Domain`, `Features`, `Persistence`, `Permissions`, `Endpoints`): inside the app the namespace would hide the type.

### Sign-in fills

`signInPageFill` and `signInPanelFill` (and the same keys in `branding`) take a color or a gradient. A color is `#rgb`, `#rrggbb`, `#rrggbbaa`, `rgb()`, `rgba()`, `hsl()` or `hsla()` with numbers only, or a theme color: `primary`, `secondary`, `tertiary`, `background` or `surface`. Anything else is an error, because the value ends up in the style sheet of the sign-in pages. A gradient has a `kind` (`linear`, `radial`, `conic`), an `angle` (0 to 359, 0 points up), two to eight `stops` with `color` and `position` (0 to 100) and `animated`. On the command line the fill is a color or its JSON (`--sign-in-page-fill "#0a7d5a"`).

```json
"branding": {
  "signInLayout": "Spotlight",
  "signInSurface": "Glass",
  "signInPageFill": {
    "gradient": { "kind": "linear", "angle": 135, "animated": true,
      "stops": [ { "color": "primary", "position": 0 }, { "color": "#1d3c78", "position": 55 }, { "color": "secondary", "position": 100 } ] }
  }
}
```

Layout, media and its side, the background file and the loading screen go into the app host (`options.SignIn`). `coworkee new` writes fills, surface, animation, darkening, tilt and logo size into `Coworkee:Auth:Design` in the `appsettings.json` of the auth server and the api, spelled as in `SignInDesign`. It only writes values that differ from the default and that the layout offers:

```json
{ "Coworkee": { "Auth": { "Design": {
  "PageFill": { "Gradient": { "Kind": "Linear", "Angle": 135, "Stops": [ { "Color": "primary", "Position": 0 }, { "Color": "#1d3c78", "Position": 55 }, { "Color": "secondary", "Position": 100 } ], "Animated": true } },
  "Surface": "Glass"
} } } }
```

### Workflows

```json
{
  "name": "Request",
  "properties": [
    { "name": "Title", "required": true, "maxLength": 200, "display": true },
    { "name": "DecidedOn", "type": "dateTime" }
  ],
  "workflow": {
    "initial": "Draft",
    "transitions": [
      { "name": "Submit", "from": ["Draft"], "to": "In review" },
      { "name": "Reopen", "from": ["Rejected"], "to": "Draft", "permission": "Reopen", "comment": true }
    ],
    "states": [
      {
        "name": "In review",
        "color": "warning",
        "approval": { "approved": "Approved", "rejected": "Rejected", "roles": ["Approver"], "dueInDays": 3, "remindAfterDays": 1, "notByRequester": true }
      },
      { "name": "Approved", "color": "success", "stamp": "DecidedOn", "notify": "Purchasing" },
      { "name": "Rejected", "color": "error", "stamp": "DecidedOn" }
    ]
  }
}
```

- `workflow` gives an entity the states, transitions and approvals of [Workflows and approvals](../modules/workflows.md) and switches the `workflows` option on. The CLI writes the declaration (`AddCoworkeeWorkflows`) into `Features/<Plural>/<Name>Workflow.cs`, registers it in the module and adds a *Status* column with the state and its actions to the list. Open approvals wait on the *Approvals* page (`/workflows/approvals`). Guards (`When`), actions (`Then`, `OnEnter`) and anything else the spec does not cover you add to that file afterwards.
- `initial` is the state of a new row. A transition has a `name` (the action people click), the states it starts `from` and the state it leads `to`. `permission` is a permission of the entity (`Edit` by default) or one of its own like `Ship`, which becomes `<Module>.<Plural>.Ship` and can be given to roles. `comment` asks for a reason.
- `states` only lists states that do something. `color` is the color of the chip (`primary`, `secondary`, `info`, `success`, `warning`, `error`). `stamp` names an optional `dateTime` property that is set when the state is entered. `notify` names a role whose members are notified at that moment. With `approval`, the members of `roles` (roles of the spec or `admin`) decide; one of them is enough. It can have a deadline (`dueInDays`), one reminder (`remindAfterDays`) and `notByRequester`. Afterwards the workflow moves on to `approved` or `rejected`.
- `mirrorTo` names an optional string property that also gets the name of the state. Reports need it, and so do client entities, whose state column filters, sorts and groups by it. The workflow sets the mirrored property and the stamps itself, so they are not in the form.
- State and transition names go through the localizer; for other languages, add them to the app's texts.

### Users and roles

```json
"roles": [ { "name": "Sales", "description": "Takes orders", "permissions": [ "Sales.Customers.View", "Sales.Orders.View", "Sales.Orders.Create", "Sales.Orders.Edit" ] } ],
"users": [
  { "email": "ada@shop.test", "displayName": "Ada Lovelace", "roles": [ "Sales" ] },
  { "email": "grace@shop.test", "roles": [ "User" ], "admin": true, "password": "Grace-2026!" }
]
```

- `roles` are created in addition to the template's own (with samples *Product Manager* and *Brand Manager*, without them *User*). Their permissions must exist in the app: those of the chosen modules (`Identity.Users.View`, `Chat.Use`, `Reports.View`, ...), those of the samples, `<Module>.<Plural>.View|Create|Edit|Delete` for the spec's entities and the permissions of their workflow transitions (`<Module>.<Plural>.Ship`). Validation lists the ones you can use.
- `users` need an email. `displayName` defaults to the part before `@`, `roles` names roles of the spec or the template, `admin` grants every permission. Without `password` one is generated; your own needs at least 8 characters with upper and lower case letters, a digit and a symbol.

`coworkee spec validate` and `coworkee new` report every problem with its path, for example `modules[0].entities[1].properties[0].name: 'Id' is taken by the entity itself.`

## Modules and entities

Every module in a spec, and every `coworkee module add`, creates a project `src/<App>.<Module>`, built the way [Your first feature](first-feature.md) builds the brands. For each entity you get:

| Where | What |
|---|---|
| contracts | `<Entity>Dto`, `AddEdit<Entity>Request`, `<Module>Permissions.<Plural>` (view, create, edit, delete) |
| module | entity (`AuditedEntity`, `IMultiTenant`, `[Realtime]`, `[ClientEntity]` when asked, `[ProvideFacet]` on facets), table with maximum lengths, precisions, foreign keys with their delete behaviour and unique indexes, permission definitions, OData set, add/edit command with permission check, existence check of referenced rows, uniqueness check and validator (required, lengths, emails, urls, enums), delete command, mapping (`ToDto` method or Mapperly mapper; a reference carries id and display text of its target), endpoints `POST`, `PUT /{id}` and `POST /delete` under `/api/v1/<plural>` |
| contracts, once per enum | `Enums/<Enum>.cs`, serialized by name |
| web client | page `/<module>/<plural>` with data table (references expanded and shown by their text, money formatted), create, edit (pickers for references, several lines for long text) and delete, live reload, API client and a navigation entry in the group of the module |

The module is added to the `.slnx`, the infrastructure project references it and `<App>DatabaseModule` depends on it. `Program.cs` of the web client registers the API clients and navigation entries.

```bash
coworkee module add Sales --entity Order --property Number:string:required:50:unique --property Total:money --client-entity
coworkee entity add Sales Invoice -p Number:required:30 -p Order:ref=Order:required:onDelete=cascade -p Status:enum=InvoiceStatus:default=Open:facet \
  --enum InvoiceStatus=Open,Paid --mapping Mapperly
coworkee entity add Sales Delivery -p Name:required:100 -p Carrier:ref=Logistics.Carrier
coworkee migrations add AddSales
```

`--property` reads `Name[:type][:required][:maxLength][:flag][:key=value]` (default: `Name:string:required:200`). The flags are `required`, `unique`, `display`, `facet` and `searchable`. The keys are the same as in a spec: `enum`, `ref` (or `reference`), `referenceDisplay`, `onDelete`, `inverse`, `default`, `label`, `precision`, `scale`, `searchable`. `--enum Name=Value1,Value2` adds an enum to the contracts, `--plural` sets the plural (default: name + s). `entity add` needs a module created by the CLI.

A reference may point to any entity of the app that has an OData set, generated or from the samples (`ref=Catalog.Brand`); the module then references the target's project. The generated list expands its references, and an `$expand` into a set the user may not read answers with 403. That is why the entity's View permission includes the View permission of every referenced entity in the same module. If the target is in another module, the CLI prints a `note` with the permission the roles need in addition.

### Generated DTOs

With `--codegen` the CLI does not write `<Entity>Dto` and its mapping just once. Instead they are generated from the entity on every build (see [DTOs and mapping](../fundamentals/dtos.md#with-the-cli)):

```bash
coworkee module add Crm --entity Customer -p Name:required:200 --codegen
coworkee entity add Crm Contact -p Email:email:required -p Customer:ref=Customer:required:inverse=Contacts --codegen --mapping Manual
```

- The entity gets `[AutoGenerateDto(Namespace = "<App>.Contracts.<Module>")]`; handlers, endpoints, page and API client use the generated `<Entity>Dto` and `ToDto()` just like handwritten ones.
- The module references `Coworkee.CodeGen` (and `Riok.Mapperly`) and gets a `codegen.json`. It puts DTOs into `src/<App>.Contracts/<Module>/Generated/` and mappings into `src/<App>.<Module>/Generated/`, and leaves out the id, tenant, audit and soft delete columns. An existing `codegen.json` is kept.
- The mapping is a Mapperly mapper; `--mapping Manual` uses the generated extension methods.
- The generator writes its files while the module compiles, so the CLI builds the module once at the end. This build fails because the DTO is still missing; that is expected. Commit the files of both `Generated` folders together with the entity.
- A generated DTO contains the generated DTO of a referenced entity, so references must point to entities of the same module whose DTO is generated too. The CLI refuses any others. Inverse collections stay out of the DTO (`[IgnoreOnGeneration]`).

### Changing generated entities

You can later change and remove properties, entities and modules that the CLI generated. The commands recognize each place by its generated shape (with Roslyn) and edit it there:

```bash
coworkee entity property add Sales Order Note:text --dry-run
coworkee entity property change Sales Order Total:money:required
coworkee entity property remove Sales Order Note
coworkee entity remove Sales Invoice
coworkee module remove Legacy --dry-run
```

- `property add` and `change` take the same syntax as `--property`; `change` keeps the name and the place of the property. They edit the entity, table mapping, DTO, request, handler, validator, mapping, page, search fields and the global search.
- `entity remove` deletes the entity's files and its lines in the module class, `Program.cs` of the web client, the demo roles (`DemoUsers.cs`) and `.coworkee/app.json`. It refuses as long as another entity references it. `module remove` does the same for a module made with `module add`: project, contracts, pages, the `.slnx` line, the project reference and `[DependsOn]` of the database module. It refuses as long as another project references it.
- Only code that still looks the way the CLI generated it is changed. If a place was edited by hand, is missing or is found more than once, it is listed as `not changed <file>: <place>: <reason>` and stays as it is. The property of the entity class itself must be found, otherwise nothing is changed at all. Code outside the generated files that still uses a removed entity or module is listed (`reference: still uses ...`), never changed. Usings and project references stay.
- `--dry-run` lists what would change. Either all files are written or none. Add a migration afterwards (the CLI suggests the name).

## Seed contributors

`coworkee seed add <Name>` writes a [seed contributor](../fundamentals/persistence.md#seed-contributors): data that every database needs, checked and written by the migrations project on every run. The command only generates the class; it runs with the migrations (`coworkee run`, `coworkee db seed`, a deployment).

```bash
coworkee seed add DemoProfiles --development        # src/<App>.Migrations/Seeds/DemoProfilesSeed.cs
coworkee seed add StandardTags --module Sales       # src/<App>.Sales/Seeds/StandardTagsSeed.cs
```

| Option | |
|---|---|
| `--module <Module>` | into the module instead of the migrations project; the api then also runs it for a tenant set up in the browser or created later |
| `--host` | once per run instead of once per tenant |
| `--development`, `--deployment` | only in local runs (with the demo users) or only in deployments; neither or both: always |

## Import entities

Do you already have a database, an API or a spreadsheet? `coworkee entity import` turns it into a module:

```bash
coworkee entity import --from db "Host=localhost;Database=shop;Username=app;Password=..." --module Legacy --tables orders,customers
coworkee entity import --from db legacy.db --dry-run
coworkee entity import --from openapi https://localhost:7301/openapi/v1.json --module Store
coworkee entity import --from csv suppliers.csv --spec-out shop.json
coworkee migrations add ImportLegacy
```

| Source | What becomes what |
|---|---|
| `db` (Postgres, SQL Server, SQLite) | tables become entities, columns properties with type, required (not null), maximum length, precision and scale, single-column unique indexes `unique`, single-column foreign keys references (with `cascade` or `setNull`), Postgres enum types enums. The provider is guessed from the connection string (an existing file means SQLite); `--provider` sets it explicitly. |
| `openapi` (OpenAPI 3 or Swagger 2, JSON) | object schemas of `components.schemas` become entities (a `Dto` suffix is dropped, `allOf` is merged), string enums enums, `$ref` references, `format` picks date, time, uuid, email and url; `customerId` next to an imported `Customer` becomes a reference too. Convert YAML documents to JSON first. |
| `csv` | the header names the properties, the first 500 rows tell their types (bool, int, long, decimal, guid, date, time, date-time, email, url, string with a maximum length) and whether they are required. |

Names become C# identifiers (`order_items` becomes `OrderItems`) and table names singular (`Orders` becomes `Order`). Names that the generated code itself uses get a suffix (`Task` becomes `TaskItem`). Every entity has its own id, tenant and audit columns, so these are left out; a natural primary key stays as a unique property.

The command prints every entity and everything it skipped: link tables of a many-to-many relation (not supported, create an entity with two references instead), JSON, XML, binary and spatial columns, foreign keys over several columns or to tables that are not imported, and lists in an API.

Without `--spec-out` the module goes straight into the app. A new module is created in one step; an existing one gets the entities one by one, referenced ones first. `--spec-out` writes the module into a spec file instead (in an existing spec everything else is kept), and `--dry-run` only prints the spec and its problems. Before anything is written, everything is checked like a spec. `--codegen` generates the DTOs of the imported entities as [above](#generated-dtos).

## Changing an existing app

Options are not only for `coworkee new`. `coworkee add` turns them on in an app you already work on, `coworkee remove` turns them off:

```bash
coworkee add reports --dry-run       # print the plan, change nothing
coworkee add reports
coworkee add eventBus rabbitMq       # or eventBus=rabbitMq
coworkee add ai openAI               # switches ai on and sets aiProvider
coworkee add languages fr,it         # adds to the languages the app has
coworkee remove chat
coworkee add --spec shop.json        # options, modules and entities of a spec
```

The CLI needs to know what the app was created with. `coworkee new` records that in `.coworkee/app.json` (every option that differs from its default, your modules and entities, no passwords); `coworkee add` updates it. For apps created before that file existed, the CLI reads the options from the files the template wrote: package references, the app host, the infrastructure module and the seed. `coworkee spec current` prints what it finds.

It then creates an app from the template of the app's Coworkee version twice in a temporary folder, once with the app's options and once with the new ones, and merges the difference into your files:

| Case | What happens |
|---|---|
| A new file of the template | It is added |
| A file you never touched | It becomes the template's new version |
| A file you changed, and the template's change fits in | Both are merged (`git merge-file`) |
| A file you changed, and the two changes conflict | Your file stays; `<file>.rej` holds the merge with conflict markers, the CLI lists it |
| A file the template drops | Deleted when you never touched it, otherwise listed |

Merge each `.rej` into its file by hand and then delete it. Two files never conflict:

- `Directory.Packages.props` gets the template's `PackageVersion` for every package that a project references but the props do not list. Each one is reported as `package`. (An app's own props rarely merge cleanly, and without the version the restore would fail with NU1010.)
- `LOGIN.md` and `DemoUsers.cs` only change where an option changes them. The template generates a new administrator password each time, so the CLI uses the app's own (from `DemoUsers.cs` or, if the app set its own password there, from `LOGIN.md`).

Existing migrations are never touched. If the database model changed, the CLI restores the packages after the merge and adds the migration `Add<Option>` (for example `AddReports`), with the provider of the app. `--no-migration` skips that. `--template-source` takes a local `Coworkee.Templates` package (if the app has a `coworkee-local` feed in its `nuget.config`, it is found there automatically).

`coworkee remove` only goes ahead if every file it touches merges cleanly; otherwise it changes nothing and lists the files. If you remove a module that has its own tables, you get a migration that drops them together with their data.

With `--spec`, the CLI generates the modules and entities of the spec that the app does not have yet, just like `coworkee module add` and `coworkee entity add`. Coworkee Studio uses this for *Open existing app*.

## The local database

| Command | What it does |
|---|---|
| `coworkee db reset [--yes]` | Deletes the database: the data volume of the app host (`<app>.apphost-<hash>-postgres-data` or `-sqlserver-data`) or the SQLite file `.data/<name>.db`. Stop the app host first; the next start migrates and seeds again |
| `coworkee db seed` | Runs the migrations project against the running database: migrations, demo users and roles, and the seed contributors |
| `coworkee db backup [file]` | `pg_dump` in the running Postgres container, `BACKUP DATABASE` with `sqlcmd` in the SQL Server container, or a copy of the SQLite file; by default into `.data/backups/` |
| `coworkee db restore <file> [--yes]` | The other way round: `pg_restore --clean`, `RESTORE DATABASE ... WITH REPLACE` or the copy back |

`reset` and `restore` ask before they delete anything; `--yes` skips the question (scripts). If you ran an app from several folders, it has several volumes; pick one with `--volume <name>`. With Postgres and SQL Server the app has to be running (`coworkee run`) for `seed`, `backup` and `restore`; with SQLite and SQL Server you stop it before a restore.

## Coworkee Studio

```bash
coworkee ui
coworkee ui --spec shop.json
```

`coworkee ui` starts Coworkee Studio, a desktop wizard for name, title, logo, colors, modules, sign-in design, theme and entities. It creates the app with this CLI. The Studio is the global tool `Coworkee.Studio` (command `coworkee-ui`): `coworkee ui` installs it in the version of the CLI if it is missing and updates it if it is older. Other arguments are passed on to the Studio, see [Coworkee Studio](studio.md).

For local builds there are `--prerelease`, `--add-source <folder>` and `--studio-version <version>`. A version you name explicitly is installed even if it is older than the installed one. `--prerelease` takes the newest prerelease instead of the CLI's version and is ignored if you also pass `--studio-version`.

## Assistant

```bash
coworkee assistant
coworkee assistant --tool claude|codex|gemini
```

`coworkee assistant` starts an AI coding tool installed on this computer (Claude Code, OpenAI Codex CLI or Gemini CLI) in its own terminal UI, in the folder of the app. It attaches `coworkee mcp` for this session only and passes a short note on Coworkee. The tool runs on your own account and quota. If several tools are installed, the command asks which one, or takes `--tool`. If none is installed, it tells you where to get one and exits with 1. See [Assistant](assistant.md).

`coworkee` without arguments shows the Coworkee logo and a menu in a terminal (assistant, new app, run the app, Coworkee Studio, help). When its output is redirected, in CI or without a terminal it prints the help. `coworkee --version` and `coworkee --help` also show the logo only in a terminal. `NO_COLOR` turns the colors off.

![coworkee without arguments in a terminal: the logo, the menu and the prompt](../assets/screenshots/cli-menu-wide.webp){ width=620 }

Terminals narrower than 60 columns get a small logo:

![The same in a terminal of 50 columns](../assets/screenshots/cli-menu-narrow.webp){ width=360 }

When no tool is installed:

![coworkee assistant without an installed tool: where to get one](../assets/screenshots/cli-assistant-none.webp){ width=620 }

## IDE extensions

`coworkee ide --solution <folder>` serves the pages of the [Visual Studio and Rider extensions](ide-extensions.md) for one solution on `127.0.0.1` and talks to the IDE over stdin and stdout. The extensions start it themselves; options and protocol are on [their page](ide-extensions.md#coworkee-ide). `coworkee --version` prints the plain version (`0.1.57`), which the extensions check against the version they need.

## Other commands

| Command | What it does |
|---|---|
| `coworkee run` | Runs the `*.AppHost` project of the solution |
| `coworkee migrations add <name>` | `dotnet ef migrations add <name>` with the `*.Infrastructure` project as project and startup project; restores the solution first if that project was never restored (a fresh clone or worktree) |
| `coworkee module add <name>` | A feature module with its first entity, see above |
| `coworkee entity add <module> <name>` | Another entity in a module, see above |
| `coworkee entity property add\|change\|remove <module> <entity> <property> [--dry-run]` | Adds, changes or removes a property of a generated entity in all files, see [Changing generated entities](#changing-generated-entities) |
| `coworkee entity remove <module> <name> [--dry-run]`, `coworkee module remove <name> [--dry-run]` | Removes a generated entity or module with its wiring, see above |
| `coworkee entity import --from db\|openapi\|csv <source>` | Entities from a database, an OpenAPI document or a CSV file, see above |
| `coworkee texts export --lang <code> [--keys <glob>] [--out <file>]` | Copies the library texts of a language into `src/<App>.Contracts/Localization/<code>.json` to change them, merging with what is there, see [Localization](../modules/localization.md#changing-library-texts) |
| `coworkee options [--json]` | The options of `coworkee new` |
| `coworkee spec schema`, `example`, `validate <file>`, `show <file>` | App specs |
| `coworkee specs list`, `show <id>` | The [starter specs](gallery.md) |
| `coworkee add <option> [value]`, `coworkee remove <option>` | Options of an existing app, see above |
| `coworkee db reset`, `seed`, `backup`, `restore` | The local database, see above |
| `coworkee spec current` | The options of the app in this folder |
| `coworkee update [--version <version>] [--prerelease] [--dry-run]` | Sets `<CoworkeeVersion>` in `Directory.Packages.props`, by default to the newest version on nuget.org, and applies the upgrade rules, see below |
| `coworkee self-update [--version <version>] [--prerelease]` | Updates this CLI and, when installed, Coworkee Studio to the same version, see below |
| `coworkee deploy [compose\|azure\|k8s] [-o <folder>] [--no-build] [--without <tool>] [--with mailpit] [--admin-email <email>]` | Publishes the app host and its tools for Docker Compose (with a filled `.env`, the images and a list of addresses and the sign-in), Azure Container Apps or Kubernetes, see [Deployment](../hosting/deployment.md) |
| `coworkee deploy azure --resource-group <group> --location <region> --apply [--subscription <id>] [--name <name>] [--own-azure-sign-in] [--yes]` | Deploys to Azure Container Apps into that one resource group (the Azure CLI must be signed in; `--own-azure-sign-in` uses the app's own sign-in in `~/.coworkee/azure`, which is noted in the record), runs the migrations and keeps the generated parameters in `.coworkee/deployments`, see [Deployment](../hosting/deployment.md#deploying-from-your-machine) |
| `coworkee deploy azure --github [--resource-group-prefix <prefix>] [--location <region>] [--branches <branch>...] [--teardown-on-delete true\|false] [--force]` | Writes `.github/workflows/deploy-azure.yml` from the app's `deploy*` options and the given switches and keeps them in `.coworkee/app.json`; a workflow changed by hand is overwritten only with `--force`, see [Deployment](../hosting/deployment.md#deploying-every-branch-with-github-actions) |
| `coworkee doctor` | Checks the tools, see above |
| `coworkee ui` | Coworkee Studio |
| `coworkee assistant [--tool <tool>]` | An installed AI coding tool with the Coworkee MCP server, see [Assistant](assistant.md) |
| `coworkee mcp [--read-only]` | [MCP server](mcp.md) over stdio; `--read-only` offers only the tools that change nothing |
| `coworkee ide --solution <folder>` | The pages of the [IDE extensions](ide-extensions.md), started by Visual Studio and Rider |

`coworkee update` does more than set the version. The CLI comes with the upgrade rules of every Coworkee version (`upgrade-rules.json`, taken from the [changelog](../reference/changelog.md)). For each version between the app's and the new one it does the following:

- It prints the breaking changes.
- It applies what can be done automatically: renames like `PostgresFixture` to `DatabaseFixture`, package and SDK versions that are too old for the new version, the loading screen line in `App.razor`, and single new lines, which it inserts after the line they belong to with the same indentation (like `builder.ConfigureContainer(new DefaultServiceProviderFactory());` in the migrations host).
- It lists the manual steps with every `file:line` they concern.

It also raises the app's own Nextended pins in `Directory.Packages.props` (`Nextended.CodeGen`, `Nextended.Aspire.Hosting.*`, ...) if they are older than the Nextended version that the new Coworkee packages depend on, because a lower pin would make the restore fail with NU1605. Newer pins stay. `--dry-run` shows all of this and changes nothing.

Afterwards run `dotnet restore`. The CLI tells you if the library's model changed and you need a migration (`coworkee migrations add CoworkeeUpdate`).

`coworkee self-update` updates the tools themselves: `dotnet tool update -g Coworkee.Cli` and, if the Studio is installed, `dotnet tool update -g Coworkee.Studio`, both to the newest version on nuget.org or to `--version`. A prerelease CLI also considers prereleases; a release does so with `--prerelease`. On Windows the running `coworkee.exe` cannot replace itself, so the update runs in a separate window once the command has ended.

## Output for tools

`coworkee new` prints a line `==> <step>` before each step (installing the template, creating the solution, generating a module, restoring, adding the migration, git), `> <command>` before each command it runs, and exits with a code other than 0 if a step fails. Problems with the input are printed one per line on stderr.

## Without the tool

The template also works with plain `dotnet new`; the switches are the ids from the table (`--eventBus`, `--primaryColor`, ...):

```bash
dotnet new install Coworkee.Templates
dotnet new coworkee -n Shop --samples false --keycloak true --title "My Shop" --theme Sunset
dotnet run --project Shop/src/Shop.AppHost
```

`dotnet new coworkee --help` lists them. Copy a logo into `src/<Name>.Web.Client/wwwroot` yourself before you pass `--logo <file name>`.
