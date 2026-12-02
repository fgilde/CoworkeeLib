# Settings and app configuration

Coworkee has two kinds of configuration that administrators change at runtime.

| | Settings | App configuration |
|---|---|---|
| For | single values per installation, tenant or user (SMTP host, theme, registration on/off) | a typed options class of the app (limits, feature switches, integrations) |
| Defined by | `ISettingDefinitionContributor` | a C# class, optionally generated from JSON |
| Stored in | settings table, secrets encrypted | `cw.ConfigurationEntries`, read through `IConfiguration` |
| Read with | `ISettingProvider` | `IOptionsMonitor<T>` |
| Admin page | Settings, tabs System and Tenant | Settings, one tab per class (system tenant only) |

## Settings

```csharp
internal sealed class SupportSettingDefinitions : ISettingDefinitionContributor
{
    public void Define(SettingDefinitionContext context) =>
        context.Group("Support", "Support")
            .Add("Support.Email", "Support address", SettingType.String, [SettingScope.Global, SettingScope.Tenant], visibleToClient: true)
            .Add("Support.MaxTickets", "Open tickets per user", SettingType.Int, [SettingScope.Global], defaultValue: "5")
            .Add("Support.ApiKey", "Ticket system API key", SettingType.Secret, [SettingScope.Global]);
}

context.Services.AddSingleton<ISettingDefinitionContributor, SupportSettingDefinitions>();
```

Types are `String`, `Text`, `Bool`, `Int`, `Secret`, `Choice`, `MultiChoice` and `Language`; scopes are `Global`, `Tenant` and `User`. The most specific value wins. Secrets are encrypted with ASP.NET Core data protection and never sent to the client; settings with `visibleToClient: true` are. A name is defined once in the whole app: two contributors adding the same name stop the start. Groups may be shared, the first contributor names them.

```csharp
var allowed = await settings.GetAsync<bool>(AccountSettings.AllowRegistration, ct);
```

Defaults can also come from configuration, `Coworkee:Settings:Defaults:<name>`: the app host sets `Coworkee:Settings:Defaults:Mail.Smtp.Host` and `Mail.Smtp.Port` for Mailpit.

A saved setting reaches every open page at once: global settings on the realtime topic `global:settings` (`SettingTopics.Global`), settings of the tenant on `tenant:settings`, user settings on the user's topic; the events name the setting, never its value. The Blazor client (`SettingsLiveUpdates` in `CoworkeeLayout`) reloads its client settings, and everything that follows `ThemeService.Changed` changes without a reload: the assistant button, the page mode of tables, the theme. Own components do the same with `ThemeService.Changed`, or follow the topics with `<RealtimeSubscription>`.

On the server `ISettingProvider` keeps the values one minute per process. A save clears the saving process's copy at once, and with Redis the other processes too (the auth server, further instances); without Redis they read a saved value within that minute.

The section **Cloud file pickers** of the System tab holds the ids of Google Drive, OneDrive and Dropbox for every upload field, see [Files](files.md#cloud-file-pickers).

### Own settings in the admin page

The tabs **System** (scope `Global`) and **Tenant** (scope `Tenant`) and the user's **My settings** (scope `User`) have no form code per setting. They load the definitions and render them with `MudExObjectEditForm`, so a setting of your module appears there as soon as its contributor is registered:

```csharp title="Server module"
internal sealed class BillingSettingDefinitions : ISettingDefinitionContributor
{
    public void Define(SettingDefinitionContext context) =>
        context.Group("Billing", "Billing")
            .Add("Billing.Currency", "Currency", SettingType.Choice, [SettingScope.Tenant], "EUR", choices: ["EUR", "USD", "CHF"],
                description: "The currency of new invoices.")
            .Add("Billing.ApiKey", "API key", SettingType.Secret, [SettingScope.Global]);
}

context.Services.AddSingleton<ISettingDefinitionContributor, BillingSettingDefinitions>();
```

| Definition | Form |
|---|---|
| group | a section with the group's display name |
| display name, `description` | label and help text (looked up in the translations, so `de.json` can translate them) |
| `String` / `Int` | text or number field; the default value is the placeholder, an empty field falls back to the default |
| `Text` | a text field with four lines |
| `Bool` | a check box, showing the stored value or the default |
| `Choice` | a select of the `choices`; each value is shown translated when the translations have an entry for it, else as is |
| `MultiChoice` | a select of the `choices` with several values, stored comma separated (`Reading,Writing`); nothing chosen is stored as an empty value, which unlike no value does not fall back to the default. Read it with `SettingDefinition.SplitChoices(value)` |
| `Language` | a select of the app's languages; empty means inherit, shown as *Configured default* in the System tab and *Inherited* in Tenant and My settings (labelled *Language* in My settings) |
| `Secret` | a password field that stays empty; the help text says whether a value is stored, and only a typed value is sent |
| `enabledWhen` | the field is disabled while the other setting's value is not in the condition's values |
| `fixedValue` | the host fixes the value in its configuration (e.g. `ModeOverride` for `Auth.LoginMode`): the field is disabled and the help text names the fixed value; the stored value applies once the host no longer fixes it |
| group with a `page` | not shown on the settings tabs; see below |
| scopes | a setting shows in the tab of each of its scopes |

Saving sends only the changed values; the server checks them (`Expected a whole number.` and so on) and the message shows in the snackbar. Who sees the tabs follows the `Settings.Manage` permission; **System** is shown in the system tenant only.

Behind the form is a class built at runtime with one property per setting (`Mail.Smtp.Host` becomes `Mail_Smtp_Host`), so the form behaves like every other object form. Fields have no reset of their own: clear a text or number field to return to the default.

### Dependent settings

`enabledWhen` ties a field to another setting: it is disabled while that setting's value is not among the listed values. `SettingCondition.IsTrue` covers the common case of a switch:

```csharp
context.Group("FilePickers", "Cloud file pickers")
    .Add("FilePickers.GoogleDrive.Enabled", "Google Drive", SettingType.Bool, [SettingScope.Global])
    .Add("FilePickers.GoogleDrive.ClientId", "Google Drive client id", SettingType.String, [SettingScope.Global],
        enabledWhen: SettingCondition.IsTrue("FilePickers.GoogleDrive.Enabled"));

// several values: the translation fields depend on the provider
enabledWhen: new SettingCondition(LocalizationSettings.TranslationProvider, [TranslationProviders.DeepL, TranslationProviders.Azure])
```

This is a convenience of the form only; the server does not enforce it. A condition on a setting that is not part of the form (another scope, for example) leaves the field enabled.

### Settings with their own permission

`Settings.Manage` opens the settings tabs. A setting that needs more names a permission in its definition (`SettingDefinition.Permission`):

```csharp
context.Group("Support", "Support")
    .Add("Support.Banner", "Banner text", SettingType.Text, [SettingScope.Global, SettingScope.Tenant], permission: SupportPermissions.Banner);
```

The setting then changes only with that permission on top of the scope's own rule, on every way in: the settings tabs, `PUT /api/v1/settings/global`, `PUT /api/v1/settings/tenant` and `PUT /api/v1/settings/user`. Without it the whole save is refused with `403` (`settings.permission`, *Changing 'Support.Banner' needs the permission ...*). The definitions (`GET /api/v1/settings/definitions`, `/definitions/user`) leave the setting out for whoever lacks the permission, so the form does not show a field he could not save. Reading the values is not restricted by it. The head script below is built this way.

### Groups on their own page

`context.Group(name, displayName, page: "/admin/ai-settings")` marks a group as maintained on its own admin page. The settings tabs skip it, and the user's **My settings** keep every group that has no page. The AI group works this way: its settings, including the MCP switch, live on `/admin/ai-settings`. So does Mail: provider, credentials and the own-server switch of a tenant live on `/admin/mail-settings`, see [Mailing](mailing.md#the-mail-settings-page). Retention keeps its days on `/admin/retention`, see [Retention](retention.md).

### One topic on a page of its own

A page that gathers one topic from settings and app configuration uses the same forms with a filter, so definition, storage, validation and live updates stay those of the settings page. The page *Sign-in* works this way (see [Sign-in pages](../security/sign-in-pages.md#on-the-page-sign-in)):

```razor
<SettingsForm Scope="SettingScope.Global" Groups="@(new HashSet<string> { "Security", "Account" })" />
<AppConfigurationEditor T="CoworkeeAppSettings" Registration="appSettings" Only="@(["Registration"])" />
```

`Groups` shows only the setting groups named (also groups with a `page`); the groups stay on the settings tabs as well. `Only` shows only these property paths of a section (`"Registration"`, `"Texts.Title"`); the other properties keep their values and are saved unchanged. A saved setting reloads a `SettingsForm` of its scope unless the form holds unsaved changes; a saved configuration value (realtime topic `type:ConfigurationEntry`, only for `Settings.Manage`, the key as id, never the value) reloads the `AppConfigurationEditor` of its section. Saving a section never touches a section registered inside it (the app settings `Coworkee` keep `Coworkee:Auth:Design`).

### Language settings

`SettingType.Language` fits settings that hold a culture. `Localization.Culture` (**Default language**) is the language the app starts in: a tenant overrides the system value, and a user overrides both. An empty value inherits.

![Settings page](../assets/screenshots/settings.png){ .shot }

### Head script

A tag manager or an analytics snippet belongs in the head of every page. The head script is a setting for that, off until the app turns it on in a server module:

```csharp
context.Services.AddCoworkeeHeadScript();                         // one script for the installation, set from the system tenant
context.Services.AddCoworkeeHeadScript(perOrganisation: true);    // every tenant may set its own for its users
```

| | |
|---|---|
| Settings | `HeadScript.Enabled` (*Head script on*) and `HeadScript.Value` (*Head script*, HTML with `<script>` tags) in the group *Head script*, scopes `Global` (and `Tenant` with `perOrganisation`); a default goes into `Coworkee:Settings:Defaults:HeadScript.Value` |
| Permission | `Settings.HeadScript` (*Change the head script*). Every change needs it, also through the settings tabs and `PUT /api/v1/settings/{scope}`, where `Settings.Manage` is needed on top |
| Read | `GET /api/v1/settings/head-script` answers `{ enabled, value }` without sign-in (the installation's script), signed in with the script of the user's tenant, else the installation's. Signed-in clients get both values with the client settings |
| Change | `PUT /api/v1/settings/head-script` with `{ enabled, value }`: from the system tenant the installation's script, from any other tenant its own (with `perOrganisation`, else `403`); at most 50,000 characters. The AI assistant and MCP cannot call it |
| Blazor app | the layout adds the script once the app has started: inline JavaScript runs in the global scope, `<script src>` loads as a tag, `<noscript>` and `<iframe>` go to the end of the body. A changed script applies after a reload |

The web app's Content-Security-Policy allows no inline scripts. The layout therefore runs inline JavaScript through `eval`, which the policy allows for Blazor already; a script loaded from another host (`https://www.googletagmanager.com` for Google Tag Manager) needs that host in `script-src`, and whatever it sends or shows needs `connect-src`, `img-src` or `frame-src`: `Coworkee:Bff:SecurityHeaders:Sources`, see [Security headers of the web app](../security/authentication.md#security-headers-of-the-web-app). A replaced policy without `'unsafe-eval'` runs no inline head script.

!!! warning "A script setting is stored cross-site scripting by design"
    The script runs in the browser of every user with the user's session: it can read the pages and call the API as the user. Grant `Settings.HeadScript` to few people (the system role *Admin* has every permission, with `perOrganisation` also in each tenant). Every change is in the audit log (`SettingValue`, with who changed it; the value itself is masked like every setting value). A tenant's script reaches only its own users, never another tenant's or those of the system tenant; a user who signs in as someone else gets the script of that user's tenant until the page is loaded again.

### Endpoints and permissions

| Route | Who |
|---|---|
| `GET /api/v1/settings/definitions` | `Settings.Manage`: the groups and definitions of the tabs |
| `GET`/`PUT /api/v1/settings/global` | `Settings.Manage`, from the system tenant only |
| `GET`/`PUT /api/v1/settings/tenant` | `Settings.Manage`: the values of the user's tenant |
| `GET /api/v1/settings/definitions/user`, `GET`/`PUT /api/v1/settings/user` | every signed-in user: the definitions and values of scope `User` (*My settings*) |
| `GET /api/v1/settings/client` | every signed-in user: the values of the settings with `visibleToClient: true`, as they apply to the user |
| `GET`/`PUT /api/v1/settings/head-script` | see [Head script](#head-script) |

Reads list every definition of the scope with `hasValue`; secrets never come back. Writes check the type (`Expected true or false.`, `Expected a whole number.`, `Expected one of: ...`) and a definition's own permission, and are kept in the audit log.

## Client values

Some state of a client needs no definition: the layouts of a list, the templates of a form, the presets of a filter. **Client values** store such free text under a key, for the user (`ClientValueScope.User`) or for every user of the tenant (`ClientValueScope.Global`). Reads merge both: the user's own value wins, `isUserValue` tells which one applied. The value is stored as it is, usually JSON.

```razor
@inject IClientValues Values   @* Coworkee.Client.Blazor.Data *@

@code {
    private OrderLayout? _layout;

    protected override async Task OnInitializedAsync()
    {
        _layout = await Values.GetAsync<OrderLayout>("layout.orders");   // JSON, or null
        Values.Changed += OnChanged;                                     // another tab, another device, a new global value
    }

    private Task SaveAsync() => Values.SetAsync("layout.orders", _layout);                  // the user's own, as JSON
    private Task ResetAsync() => Values.DeleteAsync("layout.orders");                      // the global value applies again
    private Task ShareAsync() => Values.SetAsync("layout.orders", _layout, ClientValueScope.Global);

    private void OnChanged(ClientValueDto value)
    {
        if (value.Key == "layout.orders")
        {
            _layout = value.Value is { } json ? JsonSerializer.Deserialize<OrderLayout>(json, CoworkeeJson.Web) : null;
            InvokeAsync(StateHasChanged);
        }
    }
}
```

`IClientValues` loads every value of the user once (one request, shared by all components) and keeps them live: a change of the user's own values arrives on the user's realtime topic, a global value on `tenant:client-values` (`SettingTopics.ClientValues`); `Changed` fires once per key that changed, with the value that applies now (`Value` null: none left). `GetAllAsync()` lists the values ordered by key, `FindAsync(key)` returns one as stored. `SetAsync(key, string)` stores text as it is, `SetAsync<T>` and `GetAsync<T>` write and read JSON (`CoworkeeJson.Web`). A component that subscribes to `Changed` unsubscribes in `Dispose`.

| Route | Who |
|---|---|
| `GET /api/v1/client-values` | every signed-in user: his values and the tenant's global ones, merged (`key`, `value`, `isUserValue`), ordered by key |
| `GET /api/v1/client-values/keys` | the keys of the same list |
| `GET /api/v1/client-values/value?key=` | one value; `value: null` when there is none |
| `PUT /api/v1/client-values` | `{ key, value, scope }`: `User` (default) for the caller's own value; `Global` needs `Settings.ClientValues.ManageGlobal` |
| `DELETE /api/v1/client-values?key=&scope=` | the caller's own value (default), or with `scope=Global` and the permission the global one; nothing to delete is no error |

A key holds up to 256 printable characters (no line breaks or other control characters; spaces, `/` and `&` are fine, so keys go in the query). Limits in `Coworkee:ClientValues`: `MaxValueBytes` (default 65536, UTF-8) and `MaxKeysPerUser` (default 1000 own keys per user and tenant; existing keys still change). A broken rule answers 400. The rows live in `cw.ClientValues` (the app's next migration creates the table), belong to the tenant and are audited; a user's own values are part of his [personal data](../security/privacy.md) (section `clientValues`) and are deleted with him. No other user, not even an administrator, reads them through the API.

```json
{ "Coworkee": { "ClientValues": { "MaxValueBytes": 1048576, "MaxKeysPerUser": 2000 } } }
```

The requests are `GetClientValues`, `GetClientValueKeys`, `GetClientValue`, `SetClientValue` and `DeleteClientValue` (namespace `Coworkee.Settings`), for an endpoint of the app's own, for example one under another route; the assistant does not offer them.

## Typed app settings

The app describes its settings as classes. Values come from appsettings and the environment; what administrators change is stored in `cw.ConfigurationEntries` and lies on top for every service of the app. The Settings page renders each class with `MudExObjectEditForm`, the way the classic settings page did, and services read `IOptionsMonitor<T>` and see changes within 15 seconds (`reloadInterval` of `AddCoworkeeDatabaseConfiguration`). Values read once at startup apply after a restart.

Every service that should see the changes adds the database layer to its configuration:

```csharp title="Program.cs of the api, the auth server and workers"
builder.Configuration.AddCoworkeeDatabaseConfiguration("myapp"); // the connection string name of the app database
```

### Built-in app settings

Without further code the page shows **App settings**: `CoworkeeAppSettings`, bound to the section `Coworkee`, with self registration (`Registration`), notification digests (`Notifications`) and background jobs (`Jobs`). Wiring values the app host usually sets (`Jobs:ConnectionStringName`, `Jobs:RunServer`, `Jobs:DashboardPath`, `Notifications:PublicAppUrl`) are protected: they change only after you unlock the field with its lock button, and then apply after a restart; lists the configuration binder could only append to (`Jobs:Queues`, `Jobs:RetryDelaysInSeconds`) are hidden.

### Extend the app settings

Derive from `CoworkeeAppSettings` and register the type on both sides. The rules of the built-in sections stay; add your own:

```csharp title="Contracts"
public sealed class MyAppSettings : CoworkeeAppSettings
{
    public BillingSettings Billing { get; set; } = new();
}

public sealed class BillingSettings
{
    public string Currency { get; set; } = "EUR";
    public string? ApiKey { get; set; }
    public string? WebhookUrl { get; set; }
    public string? WebhookSecret { get; set; }
}
```

```csharp title="Server module"
context.Services.AddCoworkeeSettings<MyAppSettings>(context.Configuration, rules => rules
    .Lock(s => s.Billing.Currency)          // shown disabled, never changed
    .Protect(s => s.Billing.WebhookUrl)     // changeable after unlocking the field
    .Hide(s => s.Billing.WebhookSecret));   // never leaves the server
```

```csharp title="Blazor client"
builder.Services.AddCoworkeeSettings<MyAppSettings>(meta =>
{
    meta.Property(s => s.Billing.ApiKey).WithGroup("Billing");
    meta.Property(s => s.Billing.Currency).WithGroup("Billing");
});
```

Services read `IOptionsMonitor<MyAppSettings>`; the new properties live under `Coworkee:Billing`.

### Replace the app settings

Any other class replaces the built-in one completely, usually with a section of its own:

```csharp
context.Services.AddCoworkeeSettings<ShopSettings>(context.Configuration, section: "Shop", title: "Shop");   // server
builder.Services.AddCoworkeeSettings<ShopSettings>(section: "Shop", title: "Shop");                         // client
```

### Rules

| | |
|---|---|
| `Lock(s => s.A.B)` | the value shows disabled with a lock icon ("Set in the configuration"); the server keeps what applies whatever comes in. Use it for values only the host may set. Locking an object locks all its properties |
| `Protect(s => s.A.B)` | the value is changeable but risky: the field is disabled until you press its lock button, and protected again after saving or reloading. Only the form protects, the server saves what comes in |
| `Hide(s => s.A.B)` | the value is neither sent to the browser nor changed |
| secrets | properties named like password, secret, api key, token or connection string come masked; sending the mask back keeps the stored value |
| meta | the client `meta` groups, labels, orders or renders properties like any `MudExObjectEditForm`; locks and hides from the server apply on top. The form shows each section under its heading in two columns (lists over the full width); `WrapInMudItem(i => i.md = 12)` widens a single field. Computed properties (no setter) are left out and fields have no reset of their own; a list item opened in its dialog (like a registration document) follows the same rules |
| scope | typed settings apply to the whole installation and are edited from the system tenant only; per tenant and per user values are settings (above) |

**Restore defaults** drops the values changed in the app; appsettings and environment apply again.

Behind the page: `GET /api/v1/configuration` (the sections), `GET`/`PUT /api/v1/configuration/{section}` and `DELETE /api/v1/configuration/{section}` (restore defaults), all with `Settings.Manage` from the system tenant.

### Editors for file types, sizes, schedules and translations

Four attributes from `Coworkee.Contracts.Configuration` pick a better editor for a property, in the Settings page and in every other object form of the app:

| Attribute | Property | Editor |
|---|---|---|
| `[ContentTypes]` | `List<string>` or `string[]` of MIME types | chips with readable names and icons, and a search over every MIME type Nextended's `MimeType` knows, by name, file extension (`.epub`) or MIME type, each hit with its icon and kind (images, documents, videos, audio, archives, text, fonts, 3D models, other). The wildcards (`image/*`, `video/*`, `audio/*`, `text/*`) and common types come first; the menu next to it adds whole groups (all images, Office documents, ...). It shows at most 50 hits, so the editor stays fast. Empty accepts every type |
| `[FileSize]` | `long?` or `long` in bytes | a number in KB, MB or GB; empty means no limit |
| `[Cron]` | `string` with a cron expression | presets (every few minutes, hourly, daily, weekly, monthly) and the expression itself, described in words (UTC); an invalid expression is not taken |
| `[Translations]` | `Dictionary<string, string>` of culture to text | a row per language with its name and code; the app's languages to pick, other culture codes like `fr-CA` typed in, rows removed with their button |

```csharp title="Contracts"
public sealed class ImportSettings
{
    [Cron]
    public string Schedule { get; set; } = "0 2 * * *";

    [ContentTypes]
    public List<string> AcceptedFiles { get; set; } = ["text/csv"];

    [FileSize]
    public long? MaxFileSize { get; set; } = 10 * 1024 * 1024;

    [Translations]
    public Dictionary<string, string> Titles { get; set; } = [];
}
```

The built-in settings use them for the registration documents (`Registration:Documents`, with their names and descriptions per language) and the digest time (`Notifications:DigestCron`). A `RenderWith` in the client `meta` still wins over the attribute.

### Labels, help texts and groups from `[Display]`

`[Display]` from `System.ComponentModel.DataAnnotations` describes a property where it is declared, without client code: `Name` is the label, `Description` the help text under the field and `GroupName` the section it shows in. Like every text of the form they go through the translations, so the German text belongs in `de.json`.

```csharp
public sealed class BillingSettings
{
    [Display(Name = "Currency", GroupName = "Invoices", Description = "The currency of new invoices.")]
    public string Currency { get; set; } = "EUR";
}
```

A registration document shows how that reads: its dialog has the sections *Shown to the user* (name and hint, valid in every language), *Translations (optional)* (the name and hint for single languages, each row labeled *Translation for German* and so on) and *Upload* (required, accepted file types, largest file).

### More sections

Further classes show as further tabs next to the app settings:

```csharp title="Server"
builder.Configuration
    .AddCoworkeeAppConfigurationDefaults(PortalConfiguration.Defaults(), PortalConfiguration.Section)
    .AddCoworkeeDatabaseConfiguration("myapp");

context.Services.AddCoworkeeAppConfiguration<PortalConfiguration>(context.Configuration, PortalConfiguration.Section, PortalConfiguration.Title,
    rules => rules.Lock(c => c.Storage));
```

```csharp title="Blazor client"
builder.Services.AddCoworkeeAppConfiguration<PortalConfiguration>(PortalConfiguration.Section, PortalConfiguration.Title);
```

`AddCoworkeeAppConfigurationDefaults(stream, section)` adds a JSON document of the section as the lowest layer: appsettings, the environment and the values changed in the app all override it. Generate the class from the same `appconfig.json` with `Nextended.CodeGen`, so the JSON defaults and the class cannot drift apart:

```json title="CodeGen.config.json"
{ "JsonConfigs": [ { "SourceFile": "Configuration/appconfig.json", "RootClassName": "PortalConfiguration", "Namespace": "MyApp.Contracts.Configuration" } ] }
```

The old address `/admin/configuration` leads to the Settings page.

## Services

`CoworkeeServicesOptions` (section `Coworkee:Services`) names the services of the app: the api, auth server and web app, the Aspire dashboard, the Hangfire dashboard, Mailpit, pgAdmin and every other resource with a web endpoint. The [app host](../hosting/aspire.md) fills it while developing; deployments list their public addresses in appsettings:

```json
{ "Coworkee": { "Services": {
    "myapp-api": { "Url": "https://api.example.com", "HealthPath": "/health" },
    "grafana": { "Url": "https://grafana.example.com", "Title": "Grafana" } } } }
```

```csharp
public sealed class Links(IOptionsMonitor<CoworkeeServicesOptions> services)
{
    public string? Mailpit => services.CurrentValue.GetValueOrDefault("mail")?.Url;
}
```

**Administration > System > Services** shows them as tiles with icon, address and live state, grouped by source (**App** for `Coworkee:Services`, **AspireUI** for the apps of an AspireUI); a click opens the service in a new tab, services with several addresses list all of them as links. The Aspire dashboard (`dashboard`) is no tile: it stands on top as a highlighted card while it answers ([The Aspire dashboard on the Services page](../hosting/aspire.md#the-aspire-dashboard-on-the-services-page)). A source that could not be asked shows a hint, the other sources still appear. The browser asks the api (`GET /api/v1/services`, settings permission, system tenant, answers `{ services, unavailableSources }`), which probes every service every ten seconds: with `HealthPath` a success status counts as running, without it any answer below 500.

The tiles show `Title` or else the name. The app host passes the titles of its tools (*Redis Commander*, *RedisInsight*, *RabbitMQ*, *Prometheus*, *Grafana*, ...); tools behind a sign-in proxy are tiles of their proxy, the tool's own address is never listed.

![Services with the tools of the app host](../assets/screenshots/services-tools-light.webp)

Health checks of the api tagged `CoworkeeServicesOptions.HealthCheckTag` (`coworkee-service`) are tiles too, without an address: their state (*Healthy*, *Degraded* in the warning color, *Unhealthy*) and what the check says below it. The virus scanner adds `antivirus` this way ([Virus scan](storage.md#on-the-services-page)); your own checks join with the tag:

```csharp
context.Services.AddHealthChecks().AddCheck<PaymentGatewayCheck>("payments", tags: [CoworkeeServicesOptions.HealthCheckTag]);
```

### Service directory

`IServiceDirectory` combines the configured services (`Coworkee:Services`) with those of other sources, so backend code can look up a service by name without knowing where it is listed. It lives in the namespace `Coworkee.Settings` and is registered by the settings module: every host that adds the module can inject it. It is *scoped*, like the other settings services; a singleton or a hosted service creates a scope first. There is no user check, it is backend code.

```csharp
using Coworkee.Contracts.Settings;
using Coworkee.Settings;

public sealed class BillingClient(IServiceDirectory directory, IHttpClientFactory clients)
{
    public async Task<string?> StatusAsync(CancellationToken cancellationToken)
    {
        if (await directory.ResolveAsync("billing", cancellationToken) is not { } billing)
        {
            return null;   // unknown name, or the source that knows it is unavailable
        }

        var address = billing.Urls?.FirstOrDefault(u => u.StartsWith("https:", StringComparison.OrdinalIgnoreCase)) ?? billing.Url;
        if (address.Length == 0)
        {
            return null;   // listed, but without an address
        }

        using var client = clients.CreateClient();
        client.BaseAddress = new Uri(address);
        return await client.GetStringAsync("status", cancellationToken);
    }
}
```

In a singleton or a hosted service, create the scope yourself:

```csharp
public sealed class BillingPoller(IServiceScopeFactory scopes) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var scope = scopes.CreateScope();
        var directory = scope.ServiceProvider.GetRequiredService<IServiceDirectory>();
        var billing = await directory.ResolveAsync("billing", stoppingToken);
        // ...
    }
}
```

- `ResolveAsync(name)` finds a service by name, case-insensitive. The configured services come first, so a configured service wins over an AspireUI app of the same name. It is fast: the health of a configured service is not probed and stays `Unknown`.
- `ResolveAsync("aspireui:billing")` asks only the source named before the colon (`app` for `Coworkee:Services`, `aspireui`, or the name of your own source). Use it when two sources know the same name and you need a specific one. A prefix that is no source name is part of the name.
- `GetAllAsync()` lists every service of every source with the sources that failed in `UnavailableSources`. It is what the admin page and `GET /api/v1/services` show.

**When `ResolveAsync` returns `null`:** no source knows the name, or the only source that knows it is unavailable (it failed, or did not answer within three seconds). The caller cannot tell the two cases apart; `GetAllAsync` does, through `UnavailableSources`. Always handle `null`: a service can be missing at any time.

**`Url` or `Urls`:** `Url` is the first address, `Urls` lists every address when a source knows several. Configured services have exactly one `Url` and no `Urls`. An AspireUI app lists all its endpoints in `Urls`, http endpoints can come first, and an app without endpoints has an *empty* `Url`. Pick from `Urls` when you care for https (see the example) and check for an empty result.

**`IServiceDirectory`, `IOptionsMonitor<CoworkeeServicesOptions>` or Aspire service discovery?**

| Need | Use |
|---|---|
| The address of a service you configure yourself (a link, a redirect), synchronous, no I/O | `IOptionsMonitor<CoworkeeServicesOptions>` |
| A service that may come from an AspireUI app or your own source, or a list of all services | `IServiceDirectory` |
| Calls between the resources of one app host (api to auth server, worker to api) | Aspire service discovery: `WithReference` in the app host and `https+http://name` as the base address of the `HttpClient` |

The directory is for finding and showing services, discovery is for calling resources the app host wires together.

A source that fails or takes longer than three seconds is left out, is reported as unavailable and never breaks the others. A failure the source already logged is not logged a second time by the directory.

**AspireUI** lists the apps and stacks you host yourself with an AspireUI (`Source` = `aspireui`, all addresses in `Urls`). The app host connects it with `WithRetrieveApi()` and nothing else:

```csharp
builder.AddAspireUI().WithRetrieveApi();   // or WithRetrieveApi(key) with a parameter
```

Without Aspire, or for a deployed app, set the address and the key of the retrieve API yourself:

```json
{ "Coworkee": { "AspireUI": { "Url": "https://aspireui.example.com", "ApiKey": "..." } } }
```

Without `Url` the source stays inactive. The list is cached for 15 seconds; the key is only sent to the AspireUI as `X-Api-Key` and never logged or returned by the api. User information in the address is dropped before it is logged or cached.

**Your own source:** implement `IServiceSource` and register it next to the built-in ones. This one reads a JSON list `[{ "name": "...", "url": "..." }]` from a registry:

```csharp
using System.Net.Http.Json;
using Coworkee.Contracts.Settings;
using Coworkee.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

public sealed class RegistryServiceSource(IHttpClientFactory clients) : IServiceSource
{
    public string Name => "registry";

    public async Task<IReadOnlyList<ServiceDto>> GetAsync(CancellationToken cancellationToken)
    {
        var entries = await clients.CreateClient().GetFromJsonAsync<List<RegistryEntry>>("https://registry.example.com/services.json", cancellationToken) ?? [];
        return [.. entries.Select(e => new ServiceDto(e.Name, e.Name, e.Url, ServiceHealth.Unknown, Name))];
    }

    private sealed record RegistryEntry(string Name, string Url);
}

// in ConfigureServices
services.TryAddEnumerable(ServiceDescriptor.Singleton<IServiceSource, RegistryServiceSource>());
```

Throw when the source cannot be asked, the directory then reports it as unavailable. Override `FindAsync` if a single service can be answered cheaper than listing all. The directory sets `Source` of every entry to the `Name` of its source.
