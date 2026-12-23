using Coworkee.Contracts.Configuration;

namespace Coworkee.Cli.Spec;

public static class OptionCatalog
{
    public const string General = "General";
    public const string Modules = "Modules";
    public const string Infrastructure = "Infrastructure";
    public const string Branding = "Branding";
    public const string SignIn = "Sign-in";
    public const string Code = "Code";
    public const string Tooling = "Tooling";

    /// <summary>Every group, for texts that name them.</summary>
    public const string GroupNames = General + ", " + Modules + ", " + Infrastructure + ", " + Branding + ", " + SignIn + ", " + Code + " or " + Tooling;

    /// <summary>Cultures the library ships texts for (Localization/{culture}.json of its modules), English being the keys; apps start with <see cref="DefaultLanguages"/>.</summary>
    public static readonly IReadOnlyList<string> ShippedLanguages =
        ["en", "ar", "bg", "cs", "da", "de", "el", "es", "fr", "hr", "id", "it", "ja", "km", "ko", "nl", "pl", "pt", "ru", "sv", "tr", "uk", "zh"];

    /// <summary>The languages an app offers when none are chosen; administrators switch on the other shipped ones later.</summary>
    public static readonly IReadOnlyList<string> DefaultLanguages = ["en", "de"];

    /// <summary>Languages to choose from, by their own name: the shipped ones and those the translation services (LibreTranslate included) translate into.</summary>
    public static readonly IReadOnlyList<OptionChoice> Languages =
    [
        new("en", "English"), new("de", "Deutsch"), new("fr", "Français"), new("es", "Español"), new("it", "Italiano"), new("pt", "Português"),
        new("pt-BR", "Português (Brasil)"), new("nl", "Nederlands"), new("pl", "Polski"), new("cs", "Čeština"), new("sk", "Slovenčina"), new("sl", "Slovenščina"),
        new("sv", "Svenska"), new("da", "Dansk"), new("nb", "Norsk bokmål"), new("fi", "Suomi"), new("et", "Eesti"), new("lv", "Latviešu"), new("lt", "Lietuvių"),
        new("hu", "Magyar"), new("ro", "Română"), new("bg", "Български"), new("el", "Ελληνικά"), new("tr", "Türkçe"), new("ru", "Русский"), new("uk", "Українська"),
        new("ar", "العربية"), new("he", "עברית"), new("hi", "हिन्दी"), new("ja", "日本語"), new("ko", "한국어"), new("zh", "中文"), new("zh-Hans", "中文（简体）"), new("zh-Hant", "中文（繁體）"),
        new("id", "Bahasa Indonesia"), new("vi", "Tiếng Việt"), new("th", "ไทย"), new("hr", "Hrvatski"), new("km", "ភាសាខ្មែរ"),
    ];

    /// <summary>The options whose choices are <see cref="Languages"/>, named in their own language.</summary>
    public static readonly IReadOnlyList<string> LanguageOptions = ["languages", "defaultLanguage", "translationSource"];

    /// <summary>The reference UIs of the API docs (Coworkee:OpenApi:Uis).</summary>
    public static readonly IReadOnlyList<OptionChoice> ApiReferenceUis =
    [
        new("swagger", "Swagger UI: every endpoint with its schemas, tried out in the page.", "https://swagger.io/tools/swagger-ui/"),
        new("scalar", "Scalar: a modern reference with search, code samples and a request client of its own.", "https://scalar.com/"),
        new("redoc", "Redoc: a calm three-column view for reading the API from end to end.", "https://redocly.com/redoc"),
    ];

    public static readonly IReadOnlyList<string> Themes = ["Ocean", "Coworkee", "Classic", "Forest", "Midnight", "Sunset", "HighContrast", "Octo", "Code", "Arctic", "Vampire", "Solar", "Atom", "Paper", "Aubergine", "GitHub", "LinkHub", "Terminal", "Slate", "Ember", "Mint"];

    public static IReadOnlyList<CliOption> All { get; } =
    [
        new("title", General, "Title", "Display title in the browser, the app bar, the sign-in pages and the Aspire dashboard (default: the name).", OptionKind.Text, null,
            "Always, when the name is technical (Shop) and users should read something else (Acme Shop).", ["Free text with spaces"], ["None"]),
        new("samples", General, "Sample modules", "Catalog (products, brands, dashboard) and Documents modules with their pages, tests and demo data.", OptionKind.Bool, "true",
            "To learn the patterns or to demo the library; switch off for a real app.", ["Working examples of every pattern", "Demo data after the first start"], ["Code you delete later"]),
        new("tests", General, "Test projects", "API, migration, app host and page tests.", OptionKind.Bool, "true",
            "Almost always; leave out only for throw-away prototypes.", ["Tests that boot the real app", "A model test that catches missing migrations"], ["Need Docker to run"]),
        new("git", General, "Git repository", "Run git init in the new folder.", OptionKind.Bool, "false",
            "When the app becomes its own repository.", ["Ready for the first commit"], ["Not wanted inside an existing repository"], TemplateSymbol: false, InfoUrl: "https://git-scm.com/"),
        new("airworks", General, "AirWorks client", "A second client next to the Blazor app: the AirWorks web desktop (TypeScript) with windows, taskbar and apps for nearly everything the Blazor app offers: settings, files, data, chat, reports with their designer, the assistant and the administration. Same sign-in (and Keycloak), same api, theme and logo of the app; runs in the Aspire app host.", OptionKind.Bool, "false",
            "When users want a desktop-like workspace with several windows side by side, or the app needs a TypeScript client to extend.",
            ["Library apps for settings, files with preview, data, chat, reports and the administration", "Your own apps in TypeScript next to them", "Same users, permissions and data as the Blazor app"],
            ["Needs Node.js to build", "A second client to keep up to date"], InfoUrl: "https://fgilde.github.io/AirWorks/"),
        new("airworksPackages", General, "AirWorks packages", "Where the AirWorks client takes @coworkee/client and @coworkee/airworks from: the tarballs inside the template (no npm registry needed for them) or npm in the version of the template.", OptionKind.Choice, "bundled",
            "npm once the packages of the release are on npm and the app should update them like any other npm dependency.",
            ["Bundled: works offline and right after a release", "npm: updates like other npm dependencies"], ["Bundled: the tarballs live in the app's repository", "npm: needs the release on npmjs.com"],
            [new("bundled", "The tarballs inside the template, in ClientApp/vendor."), new("npm", "npm, the version of this template.", "https://www.npmjs.com/")], DependsOn: new("airworks")),
        new("airworksLauncher", General, "AirWorks app launcher", "How the start button of the AirWorks desktop shows the apps: the start menu sliding in from the side, or a full-screen grid of large icons over the blurred desktop with search and keyboard navigation. Coworkee:AirWorks:Launcher of the AirWorks host; users can switch it in the desktop settings.", OptionKind.Choice, "menu",
            "Overlay when the app has many apps or is used on tablets and phones; the menu keeps the desktop visible.",
            ["Overlay: all apps at a glance, search as you type", "Menu: the desktop stays visible"], ["Overlay: covers the desktop while open"],
            [new("menu", "The start menu slides in from the side."), new("overlay", "A full-screen app grid over the blurred desktop.")], DependsOn: new("airworks")),
        new("pwa", General, "Installable app", "Web manifest, service worker and offline page: the app installs on phones and desktops and opens without the browser bar. With notifications users switch on Web Push per device.", OptionKind.Bool, "true",
            "Almost always; off only when the app must not run as installed app.", ["Installs from the browser like a native app", "Push notifications on phones and desktops", "Asks to reload after each deployment"],
            ["A deployment needs its own VAPID key pair for push"], InfoUrl: "https://web.dev/explore/progressive-web-apps"),
        new("apiDocs", General, "API reference UIs", "The reference UIs of the API docs: Swagger UI at /swagger, Scalar at /scalar, Redoc at /redoc (Coworkee:OpenApi:Uis of the api). The navigation entry API opens the default one. The docs are on in Development and where Coworkee:OpenApi:Enabled is set. Empty offers Swagger UI.", OptionKind.Multi, null,
            "When the people who call the API prefer another reference than Swagger UI, or several.", ["All of them read the same OpenAPI document", "Requests are tried out with the session or an API key"], ["Redoc only reads, it sends no requests"],
            ApiReferenceUis),
        new("apiDocsDefault", General, "Default API reference", "The reference UI the navigation entry API and /api-docs open (Coworkee:OpenApi:DefaultUi); one of the API reference UIs, empty takes the first of them.", OptionKind.Choice, null,
            "When more than one reference UI is on.", ["One address for everyone: /api-docs"], ["Must be one of the API reference UIs"], ApiReferenceUis),
        new("repository", General, "GitHub repository", "GitHub repository of the app as owner/repo, e.g. acme/shop: the README gets a QuickRun badge that starts the app from there with one click.", OptionKind.Text, null,
            "When the app lives on GitHub and others should try it.", ["One click from the README to the running app"], ["GitHub only"], InfoUrl: "https://github.com/"),

        new("auditing", Modules, "Audit log", "Pages for the audit trail, entity history and restore, the security log and the request log of the API. The trail and the security log are always written.", OptionKind.Bool, "true",
            "Whenever someone needs to see who changed what.", ["History and restore per entity", "Requests with headers and bodies"], ["More admin pages", "The request log grows fast (30 days by default)"], Package: "Coworkee.Auditing"),
        new("notifications", Modules, "Notifications", "In-app notifications with mail digests.", OptionKind.Bool, "true",
            "When users should hear about changes (comments, chat, own events).", ["Bell with live updates", "Digest mails"], ["Tables and a background job"], Package: "Coworkee.Notifications"),
        new("chat", Modules, "Chat", "Direct and group chat with realtime delivery.", OptionKind.Bool, "true",
            "For apps where users work together.", ["Built-in communication"], ["Not every app needs it"], Package: "Coworkee.Chat"),
        new("calls", Modules, "Chat calls", "Audio and video calls and screen sharing from any chat over the open-source LiveKit server the app hosts itself: ring with accept and decline, join a running call, missed and ended calls in the chat. A container locally and on Docker Compose, an Azure Container Instance on Azure.", OptionKind.Bool, "true",
            "For teams that talk, not only write.", ["One click from the chat into a call", "Works in the mini chat, the pop-out window and the installed app"], ["One more server to run: on Azure a container instance with a public IP"],
            InfoUrl: "https://livekit.io/", DependsOn: new("chat")),
        new("reports", Modules, "Reports", "Dashboards over the OData entity sets with charts, KPIs, tables and filters, aggregated on the server.", OptionKind.Bool, "true",
            "For apps whose users want to see their numbers.", ["Users build their own dashboards", "Shared with roles"], ["A designer page and two tables"], Package: "Coworkee.Reporting"),
        new("ai", Modules, "AI assistant", "Assistant page with an AI provider of the app and tool call audit; every permitted command becomes a tool (provider and key in the settings).", OptionKind.Bool, "true",
            "When users should work with the app in natural language inside the app.", ["Tools come from the existing commands", "Any provider, also a local model"], ["Needs an AI provider to answer"], Package: "Coworkee.Ai"),
        new("mcp", Modules, "MCP server", "MCP endpoint (/mcp) for external AI clients (ChatGPT, Claude, Copilot, Cursor): every permitted command becomes a tool, called as the signed-in user with an API key or OAuth. Needs no AI provider of the app.", OptionKind.Bool, "true",
            "When people or agents should use the app from ChatGPT, Claude or their IDE.", ["Tools come from the existing commands", "No model or key of the app needed", "Every call runs with the user's permissions and is audited"], ["Tools act with the user's rights; read the tool call audit"], Package: "Coworkee.Ai"),
        new("dynamicRegistration", Modules, "MCP client self-registration", "OAuth dynamic client registration (RFC 7591) at the auth server: ChatGPT, Claude and other MCP clients register themselves and connect with the MCP server's address alone; administrators switch it off with the setting Clients.DynamicRegistration.", OptionKind.Bool, "true",
            "Whenever users add the app to ChatGPT or Claude: they only paste the MCP address.", ["No client to create by hand", "Clients always ask the user for consent", "Unused registrations are removed"], ["Anyone may register a client (rate limited, capped); it still needs a user's sign-in and consent"], DependsOn: new("mcp")),
        new("backup", Modules, "Database backups", "Backups and restore of the database from the admin pages.", OptionKind.Bool, "true",
            "Self-hosted installations without managed database backups.", ["Backup and restore without a DBA"], ["Managed databases bring their own"], Package: "Coworkee.Backup", DependsOn: new("database", "postgres", "sqlServer")),
        new("retention", Modules, "Retention", "Days to keep per kind of data (audit trail, outbox, logs, deleted records and files, tokens), a nightly job that deletes what is older and the admin page Retention to set them and delete now. New apps keep processed messages and tokens 14 days, import and export jobs 30, everything else until set.", OptionKind.Bool, "true",
            "Almost always: tables like the outbox, the audit trail and the mail log grow without end otherwise.", ["One page for every kind of data", "Modules and app code add their own data"], ["Deleted data is gone, there is no archive"], Package: "Coworkee.Retention"),
        new("files", Modules, "Files", "Folders and files of the tenant with preview, upload and per-folder permissions.", OptionKind.Bool, "false",
            "When users share documents like on a drive.", ["File manager with preview of nearly every type"], ["Blob storage grows"], Package: "Coworkee.Files"),
        new("features", Modules, "Features and editions", "Features switched per tenant, editions and the tenant administration of the host.", OptionKind.Bool, "false",
            "Multi-tenant SaaS with plans.", ["[RequiresFeature] and feature gates"], ["Only useful with several tenants"], Package: "Coworkee.Features"),
        new("social", Modules, "Comments, tags, ratings and reactions", "Comments, tags and star ratings for any entity, opted in per entity type.", OptionKind.Bool, "false",
            "Content that people discuss or rate.", ["Ready-made components"], ["Each entity type has to be registered"], Package: "Coworkee.Social"),
        new("workflows", Modules, "Workflows and approvals", "States and transitions per entity type, approvals by roles or users with deadlines, reminders and escalation, a history, the approvals inbox; declared in code. With the samples, products go through an approval.", OptionKind.Bool, "false",
            "When entities move through steps that people decide on, such as review and release.", ["Guards by permission, role or condition", "Buttons, timeline and inbox ready-made"], ["Each entity type has to be declared"], Package: "Coworkee.Workflows"),
        new("elsa", Modules, "Elsa workflows", "Elsa Workflows 3 in the api: its tables in the app's database, its api under /api/elsa for the permission Workflows.Elsa.Manage, activities and triggers for Coworkee workflows. Elsa Studio runs as its own app.", OptionKind.Bool, "false",
            "When administrators should build long running processes themselves, beyond the states declared in code.", ["Visual designer (Elsa Studio)", "Starts from transitions, decisions and entity changes", "Timers, signals of the app and an on/off switch per workflow"], ["Elsa brings many packages and its own tables", "Elsa Studio is a separate app to run"],
            Package: "Coworkee.Workflows.Elsa", InfoUrl: "https://elsa-workflows.github.io/elsa-documentation/", DependsOn: new("workflows")),
        new("elsaStudio", Modules, "Workflow designer", "Elsa Studio, the visual designer, as an app of its own in the app host: signs in at the auth server like the web app, lets in users with the permission Workflows.Elsa.Manage and works with the Elsa API of the api. The app's navigation links to it.", OptionKind.Bool, "false",
            "When administrators should draw their workflows instead of writing them in C#.", ["Drag and drop designer with the Coworkee activities", "Same users and sign-in as the app"], ["A third web app to run and deploy"],
            Package: "Coworkee.Workflows.Elsa.Studio", InfoUrl: "https://elsa-workflows.github.io/elsa-documentation/", DependsOn: new("elsa")),
        new("webhooks", Modules, "Webhooks", "Outgoing webhooks: admins register endpoints that get signed events about entity changes, workflow transitions and the app's own events, with retries and a delivery log. Every entity of the app sends events, filters per endpoint and a settings page for the administrators.", OptionKind.Bool, "false",
            "When other systems (an ERP, n8n, Zapier) should hear about changes without polling.", ["Signed like the Standard Webhooks spec", "Retries, delivery log and redelivery"], ["Entity sets have to be opted in", "Receivers must be reachable over https"], Package: "Coworkee.Webhooks"),
        new("alerts", Modules, "Rule alerts", "Rule alerts: administrators pick an entity and a condition (rows that match a filter, a date that is overdue, no update for days, a field that changed too much) and who hears of it; recipients get notifications in the app and by mail for the rows they may read, open alerts are acknowledged and end by themselves.", OptionKind.Bool, "false",
            "When people must hear of rows that need attention, e.g. an arrival that is overdue, without watching lists all day.", ["Rules built with the query builder of the data filters, with a live preview", "Recipients see only rows they may read"], ["Rows of other systems need the app to report their changes for the condition Changed"],
            Package: "Coworkee.Alerts", DependsOn: new("notifications")),
        new("extraction", Modules, "Document extraction", "Document extraction: the AI reads fields and line items from PDFs, scans and pictures by a schema (a class of the app, an import target or one it proposes), with a confidence and the quote and page of the document for every value; results are stored next to the document, users correct them, and the import wizard takes PDFs and pictures. A panel shows and corrects them next to the file viewer.", OptionKind.Bool, "false",
            "When people type data from invoices, delivery notes or forms into the app by hand.", ["Structured output of the configured AI model, no parsing of free text", "Every value with its evidence in the document", "Apps add their own kinds of documents and schemas"],
            ["Needs an AI model; the costs are those of the provider", "Scans and pictures need the OCR option or a model that reads them"], Package: "Coworkee.Extraction", DependsOn: new("ai")),
        new("cms", Modules, "CMS pages", "Pages administrators write in Markdown or HTML, such as the imprint, help or a landing page: versions, access for everyone, signed-in users, roles or groups, with or without the app's layout, linked in the navigation, the header or the footer.", OptionKind.Bool, "false",
            "When the app needs pages of its own text, e.g. an imprint that signed-out visitors can open.", ["Administrators change pages without a deployment", "Rendered and sanitized on the server"], ["No drafts, media library or page builder"], Package: "Coworkee.Cms"),
        new("dynamicEntities", Modules, "Dynamic entities", "Administrators define their own data types: schemas with properties, versions and records that behave like entity sets.", OptionKind.Bool, "false",
            "When administrators should add their own kinds of records without a deployment.", ["Records get lists, filters, permissions and live updates like the app's own entities", "Every change of a schema is a version; records keep the version they were saved with"], ["Tables are created and changed at runtime, in the database schema dyn"], Package: "Coworkee.DynamicEntities", DependsOn: new("files")),
        new("externalApis", Modules, "External APIs", "Records go to the APIs of other systems: connections with protected credentials, operations imported from OpenAPI, bindings to entity sets with a send action on their lists and record pages, and jobs on the server with retries, status polling and a log of every call.", OptionKind.Bool, "false",
            "When records have to reach another system's API, e.g. orders to a carrier or invoices to a portal.", ["Administrators connect, map and send without a deployment", "Calls run as jobs on the server: retries, status polling and a log of every request"], ["JSON APIs only; OpenAPI documents are imported as JSON files, not YAML or from an address"], Package: "Coworkee.ExternalApis"),
        new("pdf", Modules, "Document templates", "Document templates: every record downloads as PDF, Word or HTML from a template of its data set (a record sheet works for any set out of the box), and the table export, export schedules and the export mails gain PDF, Word and HTML from list templates. Apps add templates in code (invoices, delivery notes); administrators change every template or add their own on an admin page with a live preview on real records, per tenant. The app host adds a Gotenberg container (Chromium behind an HTTP API) for PDF.", OptionKind.Bool, "false",
            "When users need lists or documents as PDF, e.g. a weekly report by mail or an invoice from a record.", ["Templates in HTML and Scriban like the mail templates, changed without a deployment", "Gotenberg is open source and runs in the app's own environment, also on Azure"],
            ["One more container that needs about 1 GB of memory (2 GiB on Azure)", "Images and fonts of a template are embedded, remote addresses are not loaded"], Package: "Coworkee.Pdf", InfoUrl: "https://gotenberg.dev/"),
        new("developerPortal", Modules, "Developer portal", "A page /developer for the people who build on the app: its address, authentication with API keys, the reference UIs, SDK downloads generated with Kiota (TypeScript, C#, Python, Go) and the OpenAPI documents; the navigation entry API opens it (Coworkee:OpenApi:Portal of the api). With the setting Developer.PortalAccess administrators open it to visitors who are not signed in.", OptionKind.Bool, "false",
            "When other teams or customers write clients for the app's API.", ["SDKs with the app's address and API key usage", "Readable without a sign-in when administrators allow it"],
            ["The first download of a language waits a few seconds while the SDK is generated", "Only where the API docs are on"], Package: "Coworkee.Developer", InfoUrl: "https://learn.microsoft.com/openapi/kiota/"),
        new("widgets", Modules, "Web components", "Widgets of the app as web components for any site: a small Blazor app (<App>.Widgets) with the library widgets (data table, record, sign-in) and the app's own (<App>.Widgets.Components), served by the api with the loader /widgets/cw.js and a manifest. Sites embed them with a publishable key or let visitors sign in through a popup; administrators list the sites that may use them.", OptionKind.Bool, "false",
            "When customers or partners should show the app's data or forms on their own website, e.g. a tracking box or a quote form.", ["One script tag and an element on any page, no iframe", "Styles of the page and of the widgets stay apart", "Publishable keys, a sign-in popup and a list of allowed sites built in"],
            ["The first widget on a page downloads the .NET runtime, about 3 MB, which the browser caches afterwards", "Two more projects to build"], Package: "Coworkee.Widgets.Server", InfoUrl: "https://framework.coworkee.de/web/web-components/"),
        new("extendedAttributes", Modules, "Extended attributes", "Free key/value attributes for any entity without schema changes (the Documents sample brings it anyway).", OptionKind.Bool, "false",
            "When users need fields you cannot foresee.", ["No migration per field"], ["Values are not typed columns"], Package: "Coworkee.ExtendedAttributes"),
        // not "search": dotnet new reads --search as its own command
        new("elasticsearch", Modules, "Search", "Full text search index; the app host adds the container of the chosen search engine.", OptionKind.Bool, "false",
            "Full text search over many documents.", ["Facets, ranking, cursor paging"], ["One more container; Elasticsearch and OpenSearch need about 1 GB of memory", "The app decides what to index"], Package: "Coworkee.Search", InfoUrl: "https://framework.coworkee.de/modules/search/"),
        new("searchEngine", Modules, "Search engine", "The engine behind the search index: Elasticsearch, OpenSearch (its open-source fork with the same API) or Meilisearch (light, one small container). Each runs as a container in the app host and deploys with the app.", OptionKind.Choice, "elasticsearch",
            "When Elasticsearch is too heavy for the machine or its license does not fit.", ["The same search features in the app with every engine", "Changeable later with coworkee add"], ["Meilisearch has no fuzzy filters and compares texts without case"],
            [new("elasticsearch", "Elasticsearch, the most widely used engine; Kibana is its tool.", "https://www.elastic.co/elasticsearch"),
             new("openSearch", "OpenSearch, the Apache-licensed fork of Elasticsearch; OpenSearch Dashboards is its tool.", "https://opensearch.org/"),
             new("meilisearch", "Meilisearch, light and fast; brings its own web interface while developing. No fuzzy filters.", "https://www.meilisearch.com/")],
            DependsOn: new("elasticsearch")),
        new("eventBus", Modules, "Event bus", "Integration events through the transactional outbox.", OptionKind.Choice, "none",
            "When several apps or services react to each other's events.", ["Reliable delivery through the outbox", "Idempotent handlers through the inbox"], ["RabbitMQ is one more container"],
            [new("none", "No event bus."), new("inProcess", "Outbox and inbox, handlers in this app."), new("rabbitMq", "RabbitMQ transport, container in the app host.", "https://www.rabbitmq.com/")], "Coworkee.EventBus"),
        new("clientEntities", Modules, "Client entities", "The browser keeps copies of OData sets marked [ClientEntity] and filters them locally. Entities of the spec with clientEntity switch it on.", OptionKind.Bool, "false",
            "Lists users filter all day, up to some ten thousand rows.", ["Instant filtering, sorting, facets", "Fewer queries on the server"], ["Rows are kept on the device", "Not for millions of rows"], Package: "Coworkee.Client.Blazor.ClientEntities"),

        new("keycloak", Infrastructure, "Keycloak", "Keycloak container as external sign-in, with a realm for the app.", OptionKind.Bool, "false",
            "When users should sign in with an identity provider.", ["Single sign-on ready to try"], ["One more container"], InfoUrl: "https://www.keycloak.org/"),
        new("storage", Infrastructure, "Blob storage", "Where uploaded files and backups go.", OptionKind.Choice, "fileSystem",
            "Azure Blob when the app will run on Azure.", ["Same code for every provider"], ["Azurite is one more container"],
            [new("fileSystem", "Folder .data/blobs next to src."), new("azureBlob", "Azure Blob Storage, Azurite emulator in the app host.", "https://azure.microsoft.com/products/storage/blobs")], "Coworkee.Storage"),
        new("aiProvider", Infrastructure, "AI provider", "Model provider of the assistant (with the AI assistant); changeable later on the AI page of the app.", OptionKind.Choice, "anthropic",
            "Anthropic, OpenAI, Gemini or Mistral with a key; OpenRouter for many models behind one key; Ollama or LM Studio to run locally without a key; Azure OpenAI when data must stay in your Azure tenant; openAICompatible for gateways and vLLM.",
            ["Same tools and audit with every provider", "Ollama runs offline in a container"], ["Small local models call tools less reliably", "Ollama needs several GB of disk and RAM"],
            [.. Contracts.Ai.AiProviderCatalog.All.Select(p => new OptionChoice(p.Id, p.Notes, p.Local ? p.KeyUrl : null))], DependsOn: new("ai")),
        new("aiModel", Infrastructure, "AI model", "Model of the AI provider (Azure OpenAI: the deployment name); empty takes the provider's default. The key never goes into the spec: user secrets of the app host, Parameters:ai-apikey.", OptionKind.Text, null,
            "When the default model of the provider does not fit, or it has none (Azure OpenAI, LM Studio, openAICompatible).", ["Changeable later on the AI page"], ["None"], DependsOn: new("ai")),
        new("aiEndpoint", Infrastructure, "AI endpoint", "Base address of the AI provider, for Azure OpenAI, openAICompatible or a provider behind a proxy; empty takes the provider's address.", OptionKind.Text, null,
            "With Azure OpenAI (https://<resource>.openai.azure.com) or an OpenAI compatible server.", ["Changeable later on the AI page"], ["None"], DependsOn: new("ai")),
        new("redis", Infrastructure, "Redis", "Redis container in the app host: SignalR backplane, shared presence, cache invalidation and sign-in sessions across instances.", OptionKind.Bool, "true",
            "As soon as an api or the web app runs in more than one instance; keep it for production-like development.",
            ["Scale out without sticky state", "Permission and setting changes reach every instance at once", "Sign-in sessions survive restarts of the web app"],
            ["One more container", "Without it everything stays in each process, fine for a single instance"], InfoUrl: "https://redis.io/"),
        new("redisCommander", Infrastructure, "Redis Commander", "Redis Commander next to the Redis container: keys, values and a console in the browser. Sign-in at the app's auth server through oauth2-proxy; only administrators of the system tenant get in. Linked on the Services page and on the cache card of the system status.", OptionKind.Bool, "false",
            "When you want to look at or edit what the app keeps in Redis (presence, cache, sign-in sessions) while developing.",
            ["Browse, edit and delete keys, with a Redis console", "Same sign-in as the app, administrators only"],
            ["Two more containers (Redis Commander, oauth2-proxy)", "It can change and delete every key"], InfoUrl: "https://github.com/joeferner/redis-commander", DependsOn: new("redis")),
        new("redisInsight", Infrastructure, "RedisInsight", "RedisInsight next to the Redis container: Redis' own UI with a key browser, memory analysis, a profiler and a workbench. Sign-in at the app's auth server through oauth2-proxy; only administrators of the system tenant get in. Linked on the Services page and on the cache card of the system status.", OptionKind.Bool, "false",
            "When you want to analyse memory, watch commands live or work with Redis data types in a richer UI than Redis Commander.",
            ["Key browser, memory analysis, profiler and workbench", "Same sign-in as the app, administrators only"],
            ["Two more containers (RedisInsight, oauth2-proxy)", "It can change and delete every key"], InfoUrl: "https://redis.io/insight/", DependsOn: new("redis")),
        new("antivirus", Infrastructure, "Virus scan", "A ClamAV container in the app host and in a deployment: every upload (files, attachments, chat files, registration documents) is scanned before it is stored, an infected file is refused with the name of the finding. Without it uploads are stored unscanned.", OptionKind.Bool, "false",
            "When users upload files that others open, and always when the app is reachable from the internet.",
            ["Infected files never reach the storage", "Shown with its state on the Services page", "Replaceable by a scanner of your own"],
            ["One more container that needs about 1.5 GB of memory (3 GiB on Azure)", "After a start ClamAV loads its signatures for a minute or two and refuses uploads meanwhile"], InfoUrl: "https://www.clamav.net/"),
        new("ocr", Infrastructure, "OCR / text extraction", "An Apache Tika container with Tesseract in the app host and in a deployment: document extraction reads the text of PDFs and Office files page by page and recognises the text of scans and pictures (English and German by default) before the AI reads it. Without it plain text is read directly and other files go to the AI model as they are.", OptionKind.Bool, "false",
            "When the documents are scans or photos, or when the AI model should get text instead of files (cheaper, any model).",
            ["Open source and self-hosted, no data leaves the installation for the text", "Long documents are read page by page and extracted in parts", "Replaceable by a Tika server of your own"],
            ["One more container that needs about 1 GB of memory (2 GiB on Azure)", "OCR takes a few seconds per page"], InfoUrl: "https://tika.apache.org/", DependsOn: new("extraction")),
        new("grafana", Infrastructure, "Grafana", "Grafana with Prometheus, Loki, Tempo and an OpenTelemetry collector in the app host: metrics, logs and traces of every service, the app database and ready dashboards. Sign-in with the app's administrator, or at the app's auth server for administrators of the system tenant.", OptionKind.Bool, "true",
            "Whenever you want to see how the app behaves: request rates, errors, latency, runtime, database and users at a glance.",
            ["Dashboards for requests, runtime, database and the app's data from the first start", "Metrics, logs and traces side by side and kept across sessions of the Aspire dashboard", "Same sign-in as the app"],
            ["Five more containers (Grafana, Prometheus, Loki, Tempo, collector)", "Development only: a deployment brings its own monitoring"], InfoUrl: "https://grafana.com/"),
        new("signoz", Infrastructure, "SigNoz", "SigNoz with ClickHouse and its OpenTelemetry collector in the app host: traces, metrics and logs of every service in one UI, with dashboards (HTTP, .NET runtime, database, logs and traces) and alert rules provisioned on every start. Next to Grafana or instead of it. Sign-in at the app's auth server through oauth2-proxy for administrators of the system tenant (SigNoz's own single sign-on needs its enterprise license).", OptionKind.Bool, "false",
            "When you prefer one UI for traces, metrics and logs with alerts, or want to try SigNoz next to Grafana.",
            ["Traces, metrics, logs, dashboards and alerts in one UI", "Dashboards and alert rules for the services from the first start", "Deployed like Grafana, with the same sign-in"],
            ["Three more containers (SigNoz, collector, ClickHouse), ClickHouse needs 1-2 GB of memory", "Every administrator who signs in is SigNoz's admin"], InfoUrl: "https://signoz.io/"),
        new("webDataStudio", Infrastructure, "WebDataStudio", "WebDataStudio, a database studio in the browser, connected to the app database. Sign-in with the app's administrator, or at the app's auth server for administrators of the system tenant.", OptionKind.Bool, "true",
            "Whenever you want to look into the app database, run SQL or fix data while developing.",
            ["Tables, queries, charts and exports without a local database tool", "Same sign-in as the app"],
            ["One more container", "Development only: it has full access to the database"], InfoUrl: "https://fgilde.github.io/WebDataStudio/"),
        new("kibana", Infrastructure, "Kibana", "Kibana next to the Elasticsearch container (OpenSearch Dashboards with OpenSearch), to look into the search indexes. Sign-in at the app's auth server through oauth2-proxy (with Keycloak when it is on); only administrators of the system tenant get in. Meilisearch brings its own web interface instead.", OptionKind.Bool, "false",
            "When you want to see what the app indexed, try queries or watch the cluster while developing.",
            ["Discover, Dev Tools and index management on the app's indexes", "Same sign-in as the app, administrators only"],
            ["Two more containers (Kibana, oauth2-proxy), Kibana needs about 1 GB of memory", "Kibana sees every tenant's indexed data"], InfoUrl: "https://www.elastic.co/kibana", DependsOn: new("elasticsearch")),
        new("openWebUI", Infrastructure, "Open WebUI", "Open WebUI next to the Ollama container: a chat in the browser over the local models. Sign-in with the app's administrator, or at the app's auth server for administrators of the system tenant.", OptionKind.Bool, "false",
            "When you want to try the local models in a chat, compare them or write prompts before the app uses them.",
            ["Chat with every model Ollama has, with history", "Same sign-in as the app, administrators only"],
            ["One more container of about 4 GB", "Only with the Ollama provider"], InfoUrl: "https://openwebui.com/", DependsOn: new("aiProvider", "ollama")),
        new("n8n", Infrastructure, "n8n", "n8n workflow automation next to the app: integrations with other systems (ERP, CRM, mail, chat, AI chains) that administrators build and change in the browser without a deployment, with hundreds of connectors. It knows the system: the addresses of api, web app and tools as variables, a credential with an API key of the app, and Ollama and RabbitMQ when the app has them. Administrators of the system tenant sign in once at the app's auth server through oauth2-proxy and work as n8n's owner; webhooks and forms stay open to other systems. With the samples and webhooks a sample workflow gets new products, checks the signature and writes a description back through the API. The app's own business processes belong in Workflows (Elsa).", OptionKind.Bool, "false",
            "When the app should talk to other systems (send mails, post to a chat, sync an ERP or CRM, run AI chains) and administrators should change that without a release.",
            ["Hundreds of connectors, built and changed in the browser", "Knows the app's API, its webhooks and the tools of the app host", "Same sign-in as the app, its webhooks stay reachable for other systems"],
            ["Two more containers (n8n, oauth2-proxy) and about 1 GB of memory", "No sign-in per user: every administrator works as n8n's owner (single sign-on is part of n8n's licensed edition)", "Sustainable Use License: free for your own use, not for selling n8n as a hosted service"], InfoUrl: "https://n8n.io/"),
        new("midway", Infrastructure, "Midway", "Midway, a debugging proxy like Fiddler, next to the app: its UI shows every request it passes on with headers and bodies, and rules pause, change, mock, delay or fail them. An administrator switches the setting Route outgoing requests through Midway on to send the outgoing calls of the services (webhook deliveries, external APIs) through it, HTTPS decrypted with a certificate the services trust only for Midway; off by default. Its capture listener answers and records webhook tests. Administrators of the system tenant sign in at the app's auth server through oauth2-proxy; deployed, its listeners stay inside the environment.", OptionKind.Bool, "false",
            "When webhooks or calls to external APIs need debugging: what exactly went out and what came back, or a webhook test without a receiver of your own.",
            ["Every outgoing call with headers and bodies, HTTPS included, switched on and off at runtime", "Rules: pause, edit, mock, delay or fail calls", "A capture listener as webhook test target", "Same sign-in as the app, administrators only"],
            ["One more container (Midway)", "Records tokens and personal data of the calls while switched on", "Only clients of IHttpClientFactory go through it"], InfoUrl: "https://fgilde.github.io/Midway/"),
        new("uptimeKuma", Infrastructure, "Uptime Kuma", "Uptime Kuma next to the app: uptime monitoring with a public status page, set up on every start without a click: an HTTP monitor for every service (its health check) and tool of the app host, and the status page /status/{app} that lists them. Alerts by mail, chat or webhook are configured in its UI. Administrators of the system tenant sign in at the app's auth server through oauth2-proxy; the status page is open to everyone.", OptionKind.Bool, "false",
            "When users and the team should see at a glance whether the app is up, with the uptime history and an alert when a service goes down.",
            ["Monitors for every service and tool, kept in step on every start", "A public status page without sign-in", "Alerts through mail, chat, webhooks and many more services"],
            ["Two more containers (Uptime Kuma, oauth2-proxy)", "No sign-in per user: every administrator works as Kuma's only user", "On Azure the uptime history starts anew with every restart (SQLite in the container)"], InfoUrl: "https://uptime.kuma.pet/"),
        new("stirlingPdf", Infrastructure, "PDF tools (Stirling-PDF)", "Stirling-PDF next to the app: PDF tools for the users in the browser (merge, split, compress, convert, OCR, sign and more). Users with the permission PdfTools.Use sign in at the app's auth server through oauth2-proxy and open a PDF of the app in them from its file viewer; Stirling's own login, analytics and update check are off. PDF templates keep rendering with Gotenberg.", OptionKind.Bool, "false",
            "When users should edit PDF files themselves (merge, split, compress, OCR, sign) without installing software or uploading them to an online service.",
            ["Over 50 PDF tools in the browser, OCR included", "Same sign-in as the app, for users with the permission PdfTools.Use", "Self-hosted: the files never leave your servers, nothing is stored"],
            ["Two more containers (Stirling-PDF, oauth2-proxy), Stirling needs about 2 GB of memory", "No sign-in per user inside Stirling: everyone works as its only user", "Deployed only with the auth server"], InfoUrl: "https://www.stirlingpdf.com/"),
        new("aspireUI", Infrastructure, "AspireUI", "AspireUI, a web UI to host and try more apps and stacks next to the app, in the app host. Its apps show up on the admin page Services. Sign-in with the app's administrator, or at the app's auth server for administrators of the system tenant.", OptionKind.Bool, "false",
            "When the app should be tried next to other apps or stacks (a second service, a database tool, a sample), or the Services page should list them.",
            ["Start and stop more apps and stacks from one web UI", "The hosted apps show up on the admin page Services", "Same sign-in as the app"],
            ["One more container", "Development only: it hosts whatever you give it"], InfoUrl: "https://fgilde.github.io/AspireUI/"),
        new("database", Infrastructure, "Database", "Database engine of the app; the app host starts it and the initial migration is made for it.", OptionKind.Choice, "postgres",
            "Postgres unless your company runs SQL Server (or Azure SQL); SQLite for demos, prototypes and installs on one machine.",
            ["postgres: every module, database backups from the admin pages", "sqlServer: fits Microsoft shops and Azure SQL", "sqlite: no container, the database is one file"],
            ["sqlServer: no backups from the admin pages, a heavy container", "sqlite: one writer at a time, background jobs kept in memory, no backups from the admin pages"],
            [new("postgres", "PostgreSQL container in the app host.", "https://www.postgresql.org/"), new("sqlServer", "SQL Server container in the app host.", "https://www.microsoft.com/sql-server"), new("sqlite", "SQLite file .data/<name>.db, no container.", "https://sqlite.org/")]),

        new("theme", Branding, "Theme", "Default theme of the installation.", OptionKind.Choice, "Ocean",
            "Pick the look closest to your brand; brand colors adjust it.", ["Twenty-one themes that differ in more than colors, also in where the logo sits"], ["Tenants can still choose another"],
            [new("Ocean", "Blue, humanist font, rounded."), new("Coworkee", "Warm orange on paper."), new("Classic", "MudBlazor purple."), new("Forest", "Green with serif headings."),
             new("Midnight", "Indigo, monospace headings."), new("Sunset", "Pink, rounded, roomy."), new("HighContrast", "Black and white, no shadows."),
             new("Octo", "Neutral grays and blue, like a code hosting site."), new("Code", "Editor look: compact, dark gray with blue."), new("Arctic", "Cool polar blues and frost."),
             new("Vampire", "Purple and pink on a night background."), new("Solar", "Warm cream and deep teal, serif headings."), new("Atom", "Soft editor grays, blue and violet."),
             new("Paper", "Plain white paper, serif headings, flat."), new("Aubergine", "Aubergine app bar, green accents."),
             new("GitHub", "Dark header with the logo, white pages, blue links, like GitHub."), new("LinkHub", "Link page look: lime and violet, pill buttons, roomy."), new("Terminal", "Green on black like a shell, monospace, square, no logo."), new("Slate", "Dark sidebar with the logo next to light pages, indigo."), new("Ember", "Amber on charcoal, dark header with the logo."), new("Mint", "Fresh mint and teal, roomy, the logo in the header.")]),
        new("primaryColor", Branding, "Primary color", "Primary brand color #rrggbb. With a brand color the app gets its own theme (named like the title), based on the chosen theme, as default.", OptionKind.Color, null,
            "When the app should carry the brand color.", ["Contrast text is computed"], ["The title must not be the name of a built-in theme"]),
        new("secondaryColor", Branding, "Secondary color", "Secondary brand color #rrggbb.", OptionKind.Color, null,
            "Together with the primary color.", ["Accent in buttons and links"], ["None"]),
        new("logo", Branding, "Logo", "Logo file (svg, png, ...); the CLI copies it into the web client. It shows in the app bar, the browser tab and on the sign-in pages.", OptionKind.File, "coworkee-icon.svg",
            "Always for a real app.", ["One file for app, tab and sign-in"], ["SVG scales best"]),

        new("signInProviders", SignIn, "Sign-in providers", "Buttons for sign-in providers on the sign-in page; each needs an app registered at the provider, whose client id and secret go into the user secrets or the deployment parameters ({scheme}-client-id, {scheme}-client-secret). Keycloak is its own option.", OptionKind.Multi, null,
            "When users should sign in with accounts they already have.", ["No new password to remember", "Administrators add, switch off and order providers later on the sign-in providers page"],
            ["Each provider needs an app registered at the provider", "Apple, GitHub, Spotify and Discord add the package Coworkee.Auth.OAuth"],
            [Provider("google", ExternalProviderType.Google, "Google accounts."),
             Provider("microsoft", ExternalProviderType.Microsoft, "Microsoft accounts: personal, work and school."),
             Provider("entraid", ExternalProviderType.EntraId, "Work and school accounts of one Entra ID directory (parameter {scheme}-tenant-id)."),
             Provider("apple", ExternalProviderType.Apple, "Sign in with Apple (parameters {scheme}-team-id, {scheme}-key-id and {scheme}-private-key instead of a secret)."),
             Provider("linkedin", ExternalProviderType.LinkedIn, "LinkedIn accounts."),
             Provider("auth0", ExternalProviderType.Auth0, "The users of one Auth0 tenant (parameter {scheme}-domain)."),
             Provider("github", ExternalProviderType.GitHub, "GitHub accounts."),
             Provider("spotify", ExternalProviderType.Spotify, "Spotify accounts."),
             Provider("discord", ExternalProviderType.Discord, "Discord accounts.")]),
        new("signInLayout", SignIn, "Sign-in layout", "Layout of the sign-in pages. Glass and Aurora of older specs become Card with a glass surface or the drifting animation.", OptionKind.Choice, "Slide",
            "Split or Poster for a full-page image, Spotlight over a large background, Card, Stack or Minimal for a calm look.", ["Changeable later on the Themes page"], ["None"],
            [new("Card", "A centered card."), new("Split", "Image or video on one side, the form on the other."), new("Slide", "A colored panel next to the form."),
             new("Spotlight", "The background fills the page, the form floats in a tall panel at one side."), new("Poster", "Big type on one side, a calm form on the other."),
             new("Stack", "The form card in front of two tilted cards."), new("Minimal", "A large logo and the form straight on the background.")]),
        new("signInMedia", SignIn, "Sign-in media", "Image or video of the second background (beside the form, the poster or the cards behind): a local file (copied into the web client) or an http(s) address.", OptionKind.File, null,
            "With the Split, Slide, Poster or Stack layout, or as background of the loading screen.", [".mp4, .webm, .ogg and .mov play as video"], ["Large videos slow the first sign-in"],
            DependsOn: new("signInLayout", SignInLayoutOptions.With(o => o.PanelLabel is not null)) { Or = new("loadingScreen", "SignInMedia") }),
        new("signInMediaSide", SignIn, "Sign-in media side", "Side of the sign-in media, the poster or the floating panel.", OptionKind.Choice, "Left",
            "To match the media's composition.", ["None"], ["None"], [new("Left", "Media left."), new("Right", "Media right.")],
            DependsOn: new("signInLayout", SignInLayoutOptions.With(o => o.MediaSide))),
        new("signInPanelFill", SignIn, "Sign-in panel fill", "The second background as a color or gradient when there is no sign-in media: a color (#rrggbb, primary, ...) or the JSON of a fill ({\"gradient\": {\"kind\": \"linear\", \"angle\": 135, \"stops\": [...]}}).", OptionKind.Text, null,
            "When the panel should carry the brand without an image.", ["Up to eight colors, linear, radial or conic, optionally animated"], ["None"],
            TemplateSymbol: false, DependsOn: new("signInLayout", SignInLayoutOptions.With(o => o.PanelLabel is not null))),
        new("signInBackground", SignIn, "Sign-in background", "Image or video behind the whole sign-in page (the form side with Split and Poster): a local file (copied into the web client) or an http(s) address.", OptionKind.File, null,
            "For a photo or video behind every layout.", ["Works with every layout"], ["Large videos slow the first sign-in"]),
        new("signInPageFill", SignIn, "Sign-in page fill", "The page background as a color or gradient when there is no sign-in background: a color or the JSON of a fill, like the panel fill.", OptionKind.Text, null,
            "When the page should carry the brand without an image.", ["Up to eight colors, linear, radial or conic, optionally animated"], ["None"], TemplateSymbol: false),
        new("signInBackgroundDim", SignIn, "Sign-in background dim", "How much the background image is darkened, 0 to 90 percent.", OptionKind.Text, null,
            "When the form is hard to read over a bright image.", ["Readable text over any image"], ["None"],
            TemplateSymbol: false, DependsOn: new("signInLayout", SignInLayoutOptions.With(o => o.Dim))),
        new("signInSurface", SignIn, "Sign-in surface", "The card or panel of the form: solid, or frosted glass that shows the background through.", OptionKind.Choice, "Solid",
            "Glass over a colorful background or image.", ["Glass lets the background shine through"], ["Glass needs a background with some contrast"],
            [new("Solid", "The surface color of the theme."), new("Glass", "Frosted glass.")], TemplateSymbol: false, DependsOn: new("signInLayout", SignInLayoutOptions.With(o => o.Surface))),
        new("signInAnimation", SignIn, "Sign-in animation", "Soft blurred fields of the fill or theme colors that drift slowly behind the form.", OptionKind.Choice, "None",
            "Aurora for a lively page without media.", ["Movement without a video"], ["Some people find motion distracting"],
            [new("None", "No animation."), new("Aurora", "Drifting fields of color.")], TemplateSymbol: false, DependsOn: new("signInLayout", SignInLayoutOptions.With(o => o.Animation))),
        new("signInTilt", SignIn, "Sign-in tilt", "How far the cards behind the form are rotated, 0 to 12 degrees.", OptionKind.Text, null,
            "Small for a tidy stack, larger for a playful one.", ["Changes the character of the stack"], ["None"],
            TemplateSymbol: false, DependsOn: new("signInLayout", SignInLayoutOptions.With(o => o.Tilt))),
        new("signInLogoSize", SignIn, "Sign-in logo size", "Size of the logo above the form.", OptionKind.Choice, "Medium",
            "Large when the logo is the brand.", ["The logo carries the page"], ["None"],
            [new("Small", "A small logo."), new("Medium", "A medium logo."), new("Large", "A large logo.")], TemplateSymbol: false, DependsOn: new("signInLayout", SignInLayoutOptions.With(o => o.LogoSize))),
        new("signInBackgroundVideo", SignIn, "Sign-in background video", "Video over the sign-in page background, muted and looping: a local file (copied into the web client) or an http(s) address. The background image is its first frame for visitors who ask for less motion.", OptionKind.File, null,
            "For a moving brand film behind the form.", ["Works with every layout"], ["Large videos slow the first sign-in"]),
        new("signInFieldStyle", SignIn, "Sign-in field style", "Where the labels of the sign-in fields stand.", OptionKind.Choice, "Stacked",
            "Floating or Inline for a compact form.", ["Changeable later on the sign-in page"], ["None"],
            [new("Stacked", "The label above the field."), new("Floating", "The label small inside the top of the field."), new("Inline", "The label beside the field, filled fields without border.")],
            TemplateSymbol: false),
        new("signInFont", SignIn, "Sign-in font", "Font of the sign-in pages: the theme's or one of the fonts that come with them (no request to a font service).", OptionKind.Choice, "System",
            "When the sign-in pages should carry the brand's type.", ["Changeable later on the sign-in page"], ["None"],
            [new("System", "The theme's font."), .. Coworkee.Contracts.Theming.SignInFontFamilies.All.Select(f => new OptionChoice(f, "A font that comes with the sign-in pages."))], TemplateSymbol: false),
        new("signInCorners", SignIn, "Sign-in corners", "Corners of the card, the fields and the buttons of the sign-in pages.", OptionKind.Choice, "Round",
            "Square for a strict look, Soft in between.", ["Changeable later on the sign-in page"], ["None"],
            [new("Round", "The theme's radius."), new("Soft", "Slightly rounded."), new("Square", "No rounding.")], TemplateSymbol: false),
        new("signInLanguageSwitch", SignIn, "Sign-in language switch", "A choice of the app's languages on the sign-in pages.", OptionKind.Choice, "Hidden",
            "When visitors speak different languages.", ["Visitors pick their language before they sign in"], ["None"],
            [new("Hidden", "No choice; the browser's language."), new("Globe", "A globe with a menu."), new("List", "A row of links.")], TemplateSymbol: false),
        new("signInProviderButtons", SignIn, "Sign-in provider buttons", "How the buttons of the sign-in providers look.", OptionKind.Choice, "IconAndText",
            "IconOnly for many providers in one row.", ["Changeable later on the sign-in page"], ["None"],
            [new("IconAndText", "The provider's logo and name."), new("IconOnly", "The logo only."), new("Text", "The name only.")], DependsOn: new("signInProviders")),
        new("loadingScreen", SignIn, "Loading screen", "Background of the app's loading screen while the WebAssembly app loads.", OptionKind.Choice, "Animated",
            "SignInMedia to greet with the sign-in image or video already while loading.", ["Changeable later on the Themes page"], ["None"],
            [new("Animated", "Soft moving shapes in the theme's colours."), new("SignInMedia", "The image or video of the sign-in pages."), new("Plain", "The theme's background colour only.")]),

        new("mapping", Code, "DTO mapping", "Default mapping of generated entities to their DTOs; an entity can choose its own.", OptionKind.Choice, "manual",
            "Mapperly for many or large entities.", ["manual: plain code you can read", "mapperly: compile-time mapper, reports unmapped members"], ["manual: one more line per property", "mapperly: one more package"],
            [new("manual", "A ToDto extension method."), new("mapperly", "A Mapperly mapper.", "https://mapperly.riok.app/")], TemplateSymbol: false),

        // languages, color mode, registration and repository tooling
        new("languages", General, "Languages", "Languages the app offers from the start. 23 languages ship with the library; the others are machine translated at the first start with the translation service. Administrators switch more on later on the Languages page. Empty offers English and German.", OptionKind.Multi, null,
            "When the users speak only some of the languages, or languages other than English and German.", ["Users see only languages that make sense", "Any language the translation service knows"], ["Machine translations are good, not perfect: review them on the Translations page"], Languages),
        new("defaultLanguage", General, "Default language", "Language of users who chose none and whose browser asks for none of the offered ones.", OptionKind.Choice, "en",
            "When most users speak another language than English.", ["Right language at the first visit"], ["Must be one of the languages"], Languages),
        new("translationProvider", General, "Translation service", "Translates the texts a language lacks: at the first start, when a language is switched on, or on request. Changeable later in the settings (Translation).", OptionKind.Choice, "libreTranslate",
            "LibreTranslate to start free and without an account, DeepL or Azure for the best quality, AI when the assistant's model should do it.",
            ["libreTranslate: free, no account, the texts stay on your machine", "myMemory: free, no container, nothing to install", "deepL, azure, google: high quality, free monthly quota with an account"],
            ["libreTranslate: a container of about 600 MB plus about 100 MB per language, the first start waits for the download", "myMemory: 5,000 characters a day (50,000 with an email), too little for a whole language at once", "deepL, azure, google, ai: a key in the user secrets, texts leave the machine"],
            [new("libreTranslate", "LibreTranslate container in the app host, free and without an account.", "https://libretranslate.com/"), new("myMemory", "MyMemory public service, free without an account, small daily quota.", "https://mymemory.translated.net/"),
             new("deepL", "DeepL API, free plan up to 500,000 characters a month (key).", "https://www.deepl.com/pro-api"), new("azure", "Azure AI Translator, free tier up to 2 million characters a month (key, region).", "https://azure.microsoft.com/products/ai-services/ai-translator"),
             new("google", "Google Cloud Translation, 500,000 characters a month free (key).", "https://cloud.google.com/translate"), new("ai", "The model of the AI assistant."), new("none", "No machine translation; missing texts show in English.")]),
        new("translationSource", General, "Translation source", "The language translations start from. Texts are written in English; German starts from the shipped German wording where there is one.", OptionKind.Choice, "en",
            "German when your own texts are reviewed in German first.", ["Translations from your reviewed wording"], ["Only languages with shipped texts"], [new("en", "English"), new("de", "Deutsch")]),
        new("colorMode", General, "Color mode", "Light, dark or the system's mode as default of the installation; every user can switch it in the app bar.", OptionKind.Choice, "system",
            "Dark for apps used in dim rooms or all day.", ["Seeded as system wide setting, changeable later"], ["None"],
            [new("system", "Follow the operating system."), new("light", "Always light."), new("dark", "Always dark.")]),
        new("registration", General, "Self registration", "Visitors can register on the sign-in page (setting Account.AllowRegistration, changeable later).", OptionKind.Bool, "true",
            "Public apps where anyone may sign up; leave off when administrators invite users.", ["No invitation needed"], ["Anyone with the address can get an account"]),
        new("githubActions", Tooling, "GitHub Actions", "A workflow (.github/workflows/ci.yml) that builds the solution and runs its tests on every push and pull request.", OptionKind.Bool, "false",
            "When the app lives on GitHub.", ["Broken builds show up in pull requests", "The tests run with Docker on the runner"], ["Minutes of the GitHub plan"], InfoUrl: "https://github.com/features/actions"),
        new("deployWorkflow", Tooling, "Deploy workflow", "A GitHub Actions workflow (.github/workflows/deploy-azure.yml) that deploys every push to the listed branches to Azure Container Apps: one GitHub environment and one resource group per branch, signed in with OIDC. The one-time setup in Azure and GitHub is in the deployment docs.", OptionKind.Choice, "none",
            "When the app lives on GitHub and branches should run in Azure without deploying by hand.",
            ["One environment per branch, made on its first push", "No client secret: OIDC federated credentials", "Generated passwords and certificates stay from run to run"],
            ["Needs a one-time setup in Azure and GitHub", "Every running environment costs money in Azure"],
            [new("none", "No deploy workflow."), new("azure", "Azure Container Apps, one resource group per branch.", "https://learn.microsoft.com/azure/container-apps/")],
            TemplateSymbol: false, InfoUrl: "https://docs.github.com/actions/how-tos/secure-your-work/security-harden-deployments/oidc-in-azure"),
        new("deployResourceGroupPrefix", Tooling, "Resource group prefix", "The deploy workflow puts each branch into the resource group <prefix>-<branch>; empty takes the app's name.", OptionKind.Text, null,
            "When several apps share a subscription and their groups should be told apart.", ["The groups of the app sort together in the portal"], ["Changing it later makes new groups; the old ones stay"],
            TemplateSymbol: false, DependsOn: new("deployWorkflow", "azure")),
        new("deployLocation", Tooling, "Azure region", "The Azure region of the deployed environments, e.g. germanywestcentral or westeurope.", OptionKind.Text, "germanywestcentral",
            "The region closest to the users that offers Azure Container Apps.", ["Short distance to the users", "The data stays in the region"], ["Not every Azure service is offered in every region"],
            TemplateSymbol: false, DependsOn: new("deployWorkflow", "azure")),
        new("deployBranches", Tooling, "Deployed branches", "The branches whose pushes the deploy workflow deploys, separated by commas; * matches as in GitHub (release/*).", OptionKind.Text, "main",
            "main alone for one environment; add develop or release/* for more.", ["Each branch gets an environment of its own"], ["Every environment costs money while it runs"],
            TemplateSymbol: false, DependsOn: new("deployWorkflow", "azure")),
        new("deployTeardown", Tooling, "Delete with the branch", "When a deployed branch is deleted, the workflow deletes its resource group with everything in it: database, files, secrets. Never for the default branch.", OptionKind.Bool, "false",
            "For short-lived branches whose environments should not outlive them.", ["No forgotten environments that cost money"], ["The data of the environment is gone for good"],
            TemplateSymbol: false, DependsOn: new("deployWorkflow", "azure")),
        new("devcontainer", Tooling, "Dev container", "A .devcontainer with the .NET SDK and Docker in Docker for GitHub Codespaces and VS Code.", OptionKind.Bool, "false",
            "When people should start without installing anything.", ["Same tools for everyone", "Runs in GitHub Codespaces"], ["The container image is large"], InfoUrl: "https://containers.dev/"),
    ];

    // a sign-in provider with the how-to of its brand: where to register the app
    private static OptionChoice Provider(string value, ExternalProviderType type, string description) => new(value, description, ExternalProviderBrands.For(type).HowToUrl);

    /// <summary>What a <see cref="OptionKind.Multi"/> option offers while it lists nothing: English and German, Swagger UI.</summary>
    public static IReadOnlyList<string> Unlisted(string id) => id switch
    {
        "languages" => DefaultLanguages,
        "apiDocs" => ["swagger"],
        _ => [],
    };

    public static CliOption? Find(string id) => All.FirstOrDefault(o => string.Equals(o.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The preset Everything of Studio and <c>coworkee new --everything</c>: every switch of the catalog on, so an option added later is in it too (not
    /// git and deployTeardown, actions of the CLI rather than parts of the app), every API reference UI and sign-in provider, RabbitMQ, Azure Blob storage and Ollama.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Everything =>
        new Dictionary<string, string>(All.Where(o => o.Kind == OptionKind.Bool && o.Id is not ("git" or "deployTeardown")).Select(o => KeyValuePair.Create(o.Id, "true")))
        {
            ["eventBus"] = "rabbitMq",
            ["storage"] = "azureBlob",
            ["aiProvider"] = "ollama",
            ["apiDocs"] = string.Join(',', Find("apiDocs")!.Choices!.Select(c => c.Value)),
            ["signInProviders"] = string.Join(',', Find("signInProviders")!.Choices!.Select(c => c.Value)),
        };

    /// <summary>The dependency that keeps the option from mattering (its own, or one of the option it depends on), or null when it matters.</summary>
    public static OptionDependency? Unmet(CliOption option, Func<string, string?> value) => option.DependsOn is { } need ? Unmet(need, value) : null;

    private static OptionDependency? Unmet(OptionDependency need, Func<string, string?> value)
    {
        var unmet = Find(need.Option) is { } parent && Unmet(parent, value) is { } root ? root : need.IsMet(value(need.Option)) ? null : need;
        return unmet is not null && need.Or is { } other && Unmet(other, value) is null ? null : unmet;
    }

    public static bool IsActive(CliOption option, Func<string, string?> value) => Unmet(option, value) is null;

    public static bool IsActive(CliOption option, IReadOnlyDictionary<string, string?> values) => IsActive(option, id => values[id]);

    /// <summary>
    /// The description of the option in template.json, translated with <paramref name="translate"/>: <c>dotnet new --help</c> shows nothing else,
    /// so an option that works only with another one names its flag there ("Needs --chat.").
    /// </summary>
    public static string TemplateDescription(CliOption option, Func<string, string>? translate = null)
    {
        translate ??= text => text;
        return option.DependsOn is { } need
            ? $"{translate(option.Description)} {string.Format(System.Globalization.CultureInfo.InvariantCulture, translate("Needs {0}"), Needed(need))}."
            : translate(option.Description);
    }

    private static string Needed(OptionDependency need) =>
        Find(need.Option)!.Flag + (need.Values.Length > 0 ? " " + string.Join('|', need.Values) : string.Empty) + (need.Or is { } other ? " | " + Needed(other) : string.Empty);
}
