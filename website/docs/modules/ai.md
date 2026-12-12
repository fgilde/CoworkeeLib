# AI assistant and MCP

`Coworkee.Ai` lets a language model (Claude, GPT, a local model through Ollama, ...) work with the app through the same requests the UI uses. Every tool is a dispatcher request, so permissions, validation and audit apply to the assistant exactly as to a person.

New apps have it (template and CLI option `ai`, on by default); by hand, depend on `CoworkeeAiModule` (it needs the settings module). It adds the tables `cw.AiToolCalls` (tool call audit), `cw.AiChatSessions` and `cw.AiChatMessages` (conversations): add a migration. With the [Retention](retention.md) module, `ai-tool-calls` and `ai-sessions` set how long they are kept.

## Tools

```csharp
services.AddAiTool<SearchAssetsQuery>("search_assets", "Finds assets by text, folder and tags.");
services.AddAiTool<TagAssetsCommand>("tag_assets", "Adds tags to assets.");
```

Without any registration, every request of a loaded module that returns a `Result` and carries `[RequiresPermission]` or `[AiTool]` becomes a tool. Its name is the type name in snake case without `Command` or `Query` (`GetBrandsQuery` → `get_brands`), or `[AiTool(Name = ...)]`; its description is `[AiTool("...")]`, else `[Description]`. `[AiTool(Exclude = true)]` keeps a request out, for example one that changes permissions; requests with a `Stream` or file property are never tools. A request registered with `AddAiTool` wins over the discovered one.

```csharp
[RequiresPermission(CatalogPermissions.Brands.View)]
[Description("Lists brands, optionally filtered by name.")]
public sealed record GetBrandsQuery(string? Search) : IQuery<Result<IReadOnlyList<BrandDto>>>;
```

A user gets the tools only with `Ai.Chat`, and each tool only with every permission its `[RequiresPermission]` attributes name (several attributes: all of them). The request type becomes the tool's input schema, the `Result` its output, shaped by the response filters like the API's answers and cut after 20,000 characters. Failures reach the model as messages it can react to.

The library brings these tools:

| Tool | Module | |
|---|---|---|
| `list_data_sets` | OData | the entity sets the user may read, with the name and type of each field and the fields that have an index (`indexed`) |
| `query_data` | OData | rows of a set with `filter`, `orderBy`, `select`, `top` (1 to 50, default 20) and `skip`: the permissions, row filters, hidden properties and [query limits](../web/odata.md) of the tables apply |
| `global_search` | OData | the [global search](../web/global-search.md) over every kind of record the user may read (`query`, `types`, `limit` 1 to 50 per provider) |
| `generate_report` | Reporting | builds a report definition from a description with the app's AI model (`Reports.Manage`); `create_report` and `update_report` save it, see [Create a report with AI](reporting.md#create-a-report-with-ai) |

Further requests of the modules (users, roles, reports, ...) are tools by the rule above.

`query_data` reads the keys of the matching rows once, in the requested order, and takes the total and the page from them; the page's rows are then read by key with every filter still on. A filter no index serves reads the table once instead of once for the count and again for the page: on a table of 6.9 million rows the pages read fell from 1.4 million to 0.7 million. It reads at most `Coworkee:OData:KeyedRowLimit` keys (default 50,000, the setting of [lists read by key](../web/odata.md#lists-read-by-key); `0` turns it off): with more matching rows it stops after one key more, counts them as before, and reads the page by key while it lies among the keys read, otherwise as before. The answer is the same either way.

`list_data_sets` names the `indexed` fields of each set: the first property of every key and index of the set's EF model (a filtered index serves only queries with its filter and is left out), and those the set declares with `IndexedFields`. The tool descriptions tell the model to filter and sort on them where it can, since a filter on another field reads the whole table. A table of a foreign database whose EF mapping leaves out some of its indexes declares them on the set:

```csharp
services.AddODataEntity<Shipment>("Shipments", ShipmentPermissions.View, o => o.IndexedFields(s => s.HouseBill, s => s.UpdatedAt));
```

Fields the user may not read stay out of `indexed` like out of the fields.

## The assistant window

- **Assistant window** for users with `Ai.Chat`: a button at the bottom right (or wherever the [display](#where-the-assistant-shows) puts it, and always `Ctrl+I`) opens a chat with the tools of all modules, as the signed-in user. It comes small, large or full screen, and full screen on phones; it is not there while the assistant is not active or the user lacks `Ai.Chat`. The old `/assistant` route opens the window.
- **Conversations** stay on the server per user: titled after the first message (a first message that fails leaves the title *New conversation*), renamed, deleted and searched in the side bar, live in every open tab, and part of the personal data export and erasure.
- **Streamed answers** appear as they are written, as Markdown that cannot carry markup or data: raw HTML shows as text and images become links. Links to other sites lose query and fragment and show their host, app links stay as they are, mail links keep only the address, and other schemes go nowhere, so a planted link cannot carry data away.
- **Tool chips** under each answer show what the assistant did; with `AssistantLinks` they link to what it created or changed:

    ```csharp
    builder.Services.AddCoworkeeClient(baseAddress, options =>
        options.AssistantLinks["add_edit_product"] = "/catalog/products/{id}");
    ```

- **[MCP server](mcp.md)** under `/mcp` with the same tools, for Claude Desktop, Claude Code, VS Code, Cursor and other MCP clients, signed in with an [API key](../security/api-keys.md).
- **Tool call audit** for users with `Ai.Audit` (*Administration > Monitoring > AI tool calls*, `/cw/admin/ai-tool-calls`, OData set `AiToolCalls`): every call with its input (values that look like secrets masked, cut after 4,000 characters), success or error, duration, user, channel (`chat`, `chat-local` for [reads the browser answered](#answers-from-the-browsers-local-data), or `mcp`) and API key; the output is not stored.
- Queries run at once. Every command, which changes data, waits: the window shows exactly what the assistant wants to run (inputs that look like secrets masked) with *Run* and *Cancel*, destructive ones highlighted, and only the user's click runs it. Creating a product by chat takes one click. Text planted in data or in the conversation can therefore never change anything on its own. A new message cancels a waiting call.
- A waiting call is stored encrypted with ASP.NET Data Protection (share the key ring between API instances), decided once even when two tabs click at the same time, and never runs twice.

The window talks to `/api/v1/ai`: `GET status`, `GET tools` (the user's tools), `GET|POST sessions` (`?search=`; a new conversation may bring its own `id`, which the chat page uses for a draft shown before its first message; an id that exists already answers `409`), `GET|PUT|DELETE sessions/{id}`, and `POST sessions/{id}/messages` and `POST sessions/{id}/confirm`, which answer with `application/x-ndjson`: one `AiStreamEvent` per line, `delta` (text), `tool` (a tool call), `client_action` (`Action`: call id, name and JSON arguments for the client), `client_query` (a read the client may answer from its [local copy](#answers-from-the-browsers-local-data), answered with `POST sessions/{id}/client-results`), then `done` (the saved message) or `error`. The answer runs to its end and is saved even when the browser goes away. The AI page uses `GET connection`, `POST connection/models` and `POST connection/test`; the audit `GET tool-calls?channel=` (`Ai.Audit`).

Messages, confirmations, model lists and connection tests go through the rate limit policy `ai` (30 requests a minute per caller by default, `Coworkee:RateLimiting:Policies:ai` or the page [Rate limits](../security/rate-limiting.md)), like the MCP server.

![Assistant window with conversations](../assets/screenshots/mcp-ai-window-dark.png){ .shot }

![A destructive tool waits for confirmation](../assets/screenshots/mcp-ai-confirm-light.png){ .shot }

![The assistant on a phone](../assets/screenshots/mcp-ai-mobile-light.png){ .shot }

## Files for the AI

![Files attached to a question in an AI chat](../assets/screenshots/ai-files-light.webp){ .shot }

The paper clip next to the input of the assistant window and of an AI chat gives files to the model with the next message (also a message with files and no text). In a chat of people, the files of a message that mentions [`@AI`](chat.md#the-assistant-in-a-chat) go along the same way.

| File | Goes to the model as |
|---|---|
| pictures (`png`, `jpeg`, `gif`, `webp`) | the picture itself, for every provider; a model that does not read pictures refuses the request, so the turn runs once more with a note in place of each picture, and the answer ends with *The picture could not be read: the AI model does not understand pictures.* (in the reader's language) |
| PDFs | the document with Anthropic, OpenAI and Azure OpenAI; with other providers a note that the model cannot read it |
| text (`text/*`, JSON, XML, CSV, YAML, Markdown, code files) | its text, at most 50,000 characters |
| anything else, empty or too large files | a note with the name |

At most 10 files per message, 10 MB each and 20 MB together (the window checks before sending, the server again: `400`). The conversation keeps only the names (*📎 report.pdf*), not the files: a later question in the same conversation no longer sees their content. `POST sessions/{id}/messages` takes them as `files: [{ "name", "contentType", "data" }]` (`data` Base64) in `AiSendRequest`.

Other modules ask the assistant the same way through `IAiChatResponder` (`Coworkee.Application.Ai`): a list of turns (`AiChatTurn` with author, text and `AiChatFile`s), the answer streamed through a callback, as the current user and with read-only tools; the chat uses it for `@AI`.

## Where the assistant shows

The global setting `Ai.Display` decides where users find the assistant; administrators set it under **Administration > User interface > Header** (`/cw/admin/header`), the AI page links there. `Ai.Enabled` still decides whether the assistant is there at all, and `Ctrl+I` opens it in every mode.

| `Ai.Display` | |
|---|---|
| `BottomRight` | floating button at the bottom right (default) |
| `BottomLeft` | floating button at the bottom left; the window opens on the left |
| `AppBar` | a button in the app bar, item `assistant` of the [managed header](../ui/client.md#managed-header), by default before the about button |
| `Navigation` | an *Assistant* entry in the navigation (`/assistant`) |
| `Off` | no button, only `Ctrl+I` and the command palette |

Without a floating button the window opens at the top right under the app bar.

### The assistant knows the UI

With every message the window sends an `AiUiContext` (`Ui` of `AiSendRequest` and `AiConfirmRequest`): the menu the user sees (menu path, title, address; placed, hidden and translated like the drawer, the administration last), the current page, the themes, the color mode, the languages, right to left and the client actions. The server puts it into the system prompt, cut to about 4,000 characters, so "how do I change the colors?" gets a click path such as *Administration > System > Themes* with the titles the user sees, never a page the user cannot open, and an offer to go there. Pages outside the menu and detail pages the model finds with `find_pages` instead, so the prompt does not grow with the app.

Tell the assistant what a page is for with `Description` on the navigation item, or `[AssistantPage]` on the page component (a sentence, keywords welcome; a translation key works too). `find_pages` matches it. The library's admin pages have one.

```csharp
new CoworkeeNavItem("Products", "/catalog/products", Icons.Material.Outlined.Inventory, CatalogPermissions.View,
    Description: "Products, prices and stock; import from Excel.");
```

**Client actions** are tools the browser runs, not the server. The model only gets those the client declared, the server streams a `client_action` event, and no request runs on the server and nothing goes into the audit. The window runs the action at once, without a confirmation (they only change the view, which the user can switch back), checks its arguments, and notes the outcome under the answer ("Switched to dark mode", or "Unknown theme: Neon").

| Action | |
|---|---|
| `navigate` | opens a page of the app the user may open, or offers it as a *Go there* button (`offer`) |
| `set_theme`, `set_color_mode`, `set_right_to_left`, `set_language` | appearance, kept as user settings like in the menus |
| `find_pages` | pages the user may open that match words, also detail pages and pages outside the menu, with address template and parameters |
| `read_page` | the open page: its lists (state, total, ticked rows, facets with counts, columns), the record of a detail page, its tabs and anchors |
| `set_table_state` | search, facets, sort, columns or a saved view of a list on the page |
| `highlight`, `find_anchor`, `open_tab`, `find_setting` | show where something is (see [Guiding the user](#guiding-the-user)) |
| `open_create` | the create dialog of a list, prefilled, for the user to save |

An action that sets `Answers` sends its result back to the model (`AssistantActionResult.Answer`, else `succeeded` and the note), so the model can go on with it: `navigate` answers `opened`, `offered`, `not_found` or `not_allowed`, `read_page` what the page shows. The server waits for that answer up to `Ai.LocalQueryTimeout` seconds; without one the model hears that the client was asked. Add your own with an `IAssistantClientAction`:

```csharp
builder.Services.AddScoped<IAssistantClientAction, OpenCartAction>();

sealed class OpenCartAction(NavigationManager nav, CartState cart) : IAssistantClientAction
{
    public string Name => "open_cart";
    public string Description => "Opens the shopping cart and answers how many items are in it.";
    public JsonElement Parameters { get; } = JsonDocument.Parse("""{"type":"object","properties":{}}""").RootElement;
    public bool Answers => true;

    public Task<AssistantActionResult> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        nav.NavigateTo("/cart");
        return Task.FromResult(new AssistantActionResult(true, "Opened the cart", Answer: new { items = cart.Count }));
    }
}
```

Names take letters, digits, `_` and `-`; a name of a server tool always means the server tool. Keep client actions to changes of the view: they run without asking.

### Guiding the user

The assistant does not only answer, it shows. Asked "where do I change the colors?", it opens the drawer and the *Administration > System* group and puts a coach mark on *Themes*: the page around it dims, a short text explains it, *Got it* (or any click, Esc, leaving the page, the next message) closes it.

![Coach mark of the assistant on a menu entry](../assets/screenshots/ai-guide-coach-mark-light.webp){ .shot loading=lazy }

What it does depends on how the user asks:

- **"Do it"** (the default): it writes through the tool, after the user's confirmation as always, then opens or highlights the result. Tool results carry the page of what they created or changed as `link` (see below).
- **"How do I …" / "show me"**: it changes nothing. It opens the page, highlights the control or opens the create dialog of the list prefilled (`open_create`), and the user saves himself.
- **Somewhere else**: it highlights on the open page right away, but goes to another page only when the user asked to go there; otherwise it offers a *Go there* button.

**Pages.** Every page the user may open is found automatically: the menu entries, the library's pages and the routed components of the app (`CoworkeeClientOptions.PageAssemblies`, by default the entry assembly; add the assemblies your pages live in). `navigate` checks the address against them and against the user's `[Authorize]` policies and roles before it opens anything, and answers `not_found` or `not_allowed` otherwise. Keep a page out, or describe it and its parameters:

```razor
@page "/orders/{Id:guid}"
@attribute [AssistantPage(Description = "One order with its lines, documents and history.")]

@code {
    [Parameter] public Guid Id { get; set; }

    [SupplyParameterFromQuery(Name = "tab")]
    [Description("The tab to open: lines, documents or history.")]
    public string? Tab { get; set; }
}
```

`[AssistantPage(Hidden = true)]` keeps a page out (the setup wizard, frames). Route constraints (`int`, `guid`, ...) are checked, so `/orders/drill` is `not_found`.

**Lists.** `read_page` reads the lists on the page and `set_table_state` changes them as the user would: "only the products of Werkbank" sets the facets, the address follows, and the facet chip shows what changed. It waits up to three seconds for the list of a page the assistant just opened, and answers `applied` at once; the new total comes along when it is counted within two seconds, else `null`. `navigate` drops query values that hold a list's state, so filters only ever come through `set_table_state`. `list_facets` (a server tool) lists the facets of any data set with their counts, also of a page that is not open. Facet values are matched by their labels, so the model never builds an OData filter for the user's view.

![The products list after "only the products of Werkbank", with the facet chip and a coach mark](../assets/screenshots/ai-guide-filtered-list-dark.webp){ .shot loading=lazy }

**Anchors.** What `highlight` can show carries a key: `nav:<href>` and `navgroup:<text>` for the menu, `appbar:<item>`, `table:<key>:search|new|export|views|columns`, `facet:<key>:<group>`, `row:<key>:<id>`, `record:<key>:<id>` on the header of a detail page, `tab:<host>:<tab>`, `setting:<tab>:<name>` (`setting:user:<name>` for the user's own settings on the profile) and `action:<page>:new` on the library's *New* buttons. `find_anchor` lists those of the open page and the menu, `find_setting` finds a setting with its page and anchor, `open_tab` opens a tab. Mark places of your own with `GuideAnchor` (or the attributes `data-guide` and `data-guide-label`):

```razor
<GuideAnchor Key="action:orders:import" Label="@L["Import orders"]">
    <MudButton OnClick="ImportAsync">@L["Import"]</MudButton>
</GuideAnchor>
```

A page with tabs registers them, so `open_tab` and `highlight` can switch to the right one:

```csharp
[Inject] private AssistantSurface Surface { get; set; } = null!;
private MudTabs? _tabs;
private IDisposable? _assistantTabs;

protected override void OnInitialized() =>
    _assistantTabs = Surface.Register(AssistantTabs.Of("order", [new("lines", L["Lines"]), new("documents", L["Documents"])], () => _tabs));

public void Dispose() => _assistantTabs?.Dispose();
```

Give each `MudTabPanel` the class `cw-guide-tab-<key>` inside an element with `data-guide-tabs="<host>"`; MudBlazor puts only `Class` on the tab button. A detail page says which record it shows with `Surface.ShowRecord("Orders", () => Id.ToString())` in `OnInitialized` (the function follows the page's parameters; dispose the result when the page leaves), so "this one" means it. The library's user, role, chat, document and mail template pages do.

**Results.** `[EntityPage]` on a result DTO, or on the request when the result has no value, gives the tool result the page of the record:

```csharp
[EntityPage("/orders/{Id}")]
public sealed record OrderDto(Guid Id, string Number);

[EntityPage("/orders/{Result}")] // the Guid a create returns
public sealed record CreateOrder(OrderRequest Order) : ICommand<Result<Guid>>;
```

Placeholders name properties of the result as the model gets it (after [response filters](../web/response-filters.md): a hidden property never reaches it through a link), else of the request; `{Result}` is the result itself. The model gets `{"result": ..., "link": "/orders/..."}` and opens it through `navigate`, which checks it like any other address. The library's users, roles, mail and PDF templates link to their pages.

**Teaching.** `open_create` opens the create dialog of a list. The values reach the dialog only through `OnCreateWith` of the table; with only `OnCreate` the dialog opens empty:

```razor
<CoworkeeDataTable T="OrderDto" EntitySet="Orders" OnCreateWith="CreateAsync" CreatePermission="@OrderPermissions.Create" ... />

@code {
    // keys are properties of OrderDto (never Id), values at most 500 characters
    private Task CreateAsync(IReadOnlyDictionary<string, string> values) =>
        OrderDialog.ShowAsync(Dialogs, new OrderForm { Customer = values.GetValueOrDefault("Customer") });
}
```

A *New* button outside a list (the library's document and mail templates do this) registers its dialog with the page, and `read_page` lists it under `creates`:

```csharp
// the values fill writable properties of the form by name (text, numbers, yes/no, enum members; never Id, at most 500 characters)
protected override void OnInitialized() =>
    _assistantCreate = Surface.Register(AssistantCreate.For<OrderForm>("orders", L["Orders"], form => InvokeAsync(() => CreateAsync(form))));
```

Nothing of this writes data: highlights, lists, tabs and dialogs change only the view, the user saves himself, and every write still goes through a confirmed command with the user's permissions. In tests, `FakeClaude` of [Coworkee.Testing](../testing.md#the-assistant) plays the model.

### Answers from the browser's local data

When the app keeps [client entities](../ui/client-entities.md), the browser holds complete copies of some OData sets. The assistant reads them there instead of in the database: a `query_data` on such a set takes milliseconds in the browser instead of a database query (on a large set, seconds; in a measured case 28 seconds). Apps change nothing; it works with every set a table or your own code has started and that is complete and not switched to the server.

1. With every message the window lists those sets in `AiUiContext.LocalSets` (from `IClientDataCache.LocalSets`).
2. When the model calls `query_data` on one of them, the server streams a `client_query` event (`Action`: call id, `query_data`, the JSON arguments) and waits.
3. The window runs the query on the copy (`IClientDataCache.QueryLocallyAsync`: filter, order, `top` 1 to 50, `skip`, `select`) and posts `AiClientResult` (call id, output) to `POST /api/v1/ai/sessions/{id}/client-results`. The output has the shape of the server tool, `{"rows":[{"Name":"Drill"}],"total":1}`, with the same field names and JSON.
4. The server hands it to the model like its own tool result, cut after 20,000 characters, and audits the call with the channel `chat-local`.

The server runs the read itself (channel `chat`) when the browser cannot answer it: the copy is not complete or switched to the server, the filter is beyond the [local engine](../ui/client-entities.md#what-runs-locally) (`any`, `all`, unknown functions) or names a field the client's row type does not have, a `select` names a field the row type lacks or the server does not return, without a `select` the row type lacks any field the server tool would return (the [client entity manifest](../ui/client-entities.md#endpoints) names them as `Fields`), or the arguments do not parse. So a local answer never holds less than the server's: a narrower client row type only answers reads that select fields it has. The window then posts `null` at once, so the server does not wait. Without an answer within `Ai.LocalQueryTimeout` seconds (4 by default, 1 to 30), for example because the tab was closed, the server runs it too.

Nothing changes for security: a copy holds exactly the rows and fields the user's own OData read returns (permissions, row filters, hidden properties), so the answer shows nothing the server tool would not, and it only ever goes into this user's own turn. Only `query_data` goes to the browser; every other tool, and every change of data with its confirmation, stays on the server. Only the user of the running turn can answer (the waiting call is keyed by user, conversation and call id; anyone else gets `404`), only while it waits, and only with a JSON object of at most 200,000 characters (`400` otherwise).

`global_search` stays on the server: the command palette finds only the providers of local sets in the browser, the others (users, roles, files, ...) need the server anyway. The [MCP server](mcp.md) has no browser and always reads on the server.

Switch it off with `Ai.LocalQueries` = `false`. The waiting call lives in the memory of the API instance that streams the turn, like the guard against parallel messages of one user: with several API instances route a user's requests to the same instance (sticky sessions), otherwise the answer finds nothing waiting and the server runs the read after the timeout.

## Providers

The assistant talks to the model through `IChatClient` of `Microsoft.Extensions.AI`, with the same tools, rules and audit for every provider. Most providers speak the OpenAI chat API, so they only differ in address, key and models; the catalog (`AiProviderCatalog` in `Coworkee.Contracts.Ai`) knows them:

| Provider | Id | Needs | Default model | Get a key | Notes |
|---|---|---|---|---|---|
| Anthropic | `anthropic` | key | `claude-opus-5-5` | [console.anthropic.com](https://console.anthropic.com/settings/keys) | the most reliable tool use |
| OpenAI | `openAI` | key | `gpt-5` | [platform.openai.com](https://platform.openai.com/api-keys) | GPT models (ChatGPT) |
| Azure OpenAI | `azureOpenAI` | endpoint, deployment, key | (the deployment) | [Azure portal](https://portal.azure.com/#view/Microsoft_Azure_ProjectOxford/CognitiveServicesHub/~/OpenAI) | data stays in your Azure tenant; v1 API of Azure OpenAI |
| Google Gemini | `gemini` | key | `gemini-2.5-flash` | [aistudio.google.com](https://aistudio.google.com/apikey) | Google's OpenAI compatible API; free tier |
| OpenRouter | `openRouter` | key | `anthropic/claude-sonnet-4.5` | [openrouter.ai/keys](https://openrouter.ai/keys) | hundreds of models behind one key, `:free` models cost nothing |
| Mistral | `mistral` | key | `mistral-large-latest` | [console.mistral.ai](https://console.mistral.ai/api-keys) | hosted in the EU; free experiment plan |
| Groq | `groq` | key | `openai/gpt-oss-120b` | [console.groq.com](https://console.groq.com/keys) | open models at high speed; free tier |
| DeepSeek | `deepSeek` | key | `deepseek-chat` | [platform.deepseek.com](https://platform.deepseek.com/api_keys) | low prices; servers in China |
| xAI Grok | `xai` | key | `grok-4` | [console.x.ai](https://console.x.ai) | Grok models |
| Together AI | `together` | key | `meta-llama/Llama-3.3-70B-Instruct-Turbo` | [api.together.ai](https://api.together.ai/settings/api-keys) | open models in the cloud |
| Fireworks AI | `fireworks` | key | `accounts/fireworks/models/llama-v3p3-70b-instruct` | [fireworks.ai](https://fireworks.ai/account/api-keys) | open models in the cloud |
| Ollama | `ollama` | nothing | `llama3.2` | [ollama.com](https://ollama.com/search) | local and offline; small models call tools less reliably |
| LM Studio | `lmStudio` | a loaded model | (the loaded model) | [lmstudio.ai](https://lmstudio.ai) | local; start the server of the LM Studio app (`http://localhost:1234/v1`) |
| Custom | `openAICompatible` | base address, model | | | any server that speaks the OpenAI chat API: gateways, vLLM, LiteLLM, a company proxy |

Providers without tool calls (Perplexity, for example) do not fit: the assistant works through tools.

### The AI page

Host administrators with `Settings.Manage` set it up under **Administration > System > AI** (`/cw/admin/ai-settings`): switch the assistant on, pick a provider card, enter address, key and model, and save. Changes apply to the next message, without a restart. The same page switches the [MCP server](mcp.md) on and off.

![AI page](../assets/screenshots/ai-admin-light.webp){ .shot }

- **Key**: stored encrypted and never sent back to the browser; the page shows it masked with *Replace* and *Remove*. When the provider or the address changes, the stored key is dropped on save, so it never reaches another server.
- **Load models** asks the provider for its models with the entered key (`/models` of the OpenAI compatible APIs, `/v1/models` of Anthropic, `/api/tags` of Ollama); any other name can be typed.
- **Test connection** sends a short prompt and a tool call probe and shows the latency, the answer and whether the model calls tools, or the provider's error.
- **Advanced**: temperature, maximum output tokens, tool rounds per message, [answers from the browser's local data](#answers-from-the-browsers-local-data) and how long to wait for them, extra headers (`HTTP-Referer` and `X-Title` name your app on OpenRouter) and a key header for servers that expect the key in another header than `Authorization: Bearer` (for example `api-key`).

![Connection test](../assets/screenshots/ai-admin-test-dark.webp){ .shot }

### Settings

The page writes the AI settings. They are global only, so no tenant switches the assistant on or raises limits on the host's key; they also have defaults in the configuration, e.g. from the app host or environment variables:

| Setting | |
|---|---|
| `Ai.Enabled` | on or off, `false` by default |
| `Ai.Display` | where the assistant shows, see [above](#where-the-assistant-shows); `BottomRight` by default |
| `Ai.Provider` | a provider id of the table above, `anthropic` by default |
| `Ai.Model` | empty: the provider's default; Azure OpenAI: the deployment name |
| `Ai.Endpoint` | empty: the provider's address; Azure OpenAI resource (`https://acme.openai.azure.com`), Ollama or LM Studio address, or the base address of a custom server |
| `Ai.ApiKey` | API key (secret) |
| `Ai.Headers` | extra headers, one `Name: value` per line |
| `Ai.AuthHeader` | header that carries the key instead of `Authorization: Bearer` |
| `Ai.Temperature` | empty: the model's default; 0 to 2, lower answers more predictably |
| `Ai.MaxOutputTokens` | empty: the provider's default (16000 for Anthropic) |
| `Ai.MaxToolRounds` | how many tool rounds one answer may take, `10` by default |
| `Ai.LocalQueries` | reads of sets the browser holds locally are answered there, `true` by default; see [above](#answers-from-the-browsers-local-data) |
| `Ai.LocalQueryTimeout` | seconds the server waits for the browser's local answer before it runs the read itself, `4` by default, 1 to 30 |
| `Mcp.Enabled` | the [MCP server](mcp.md) at runtime, `true` by default; needs no provider |

With [n8n](../hosting/n8n.md#ai-models-in-n8n) of the app host, provider, endpoint and key also go into a credential of n8n, so its AI nodes use the same provider; clearing the key deletes it there.

```json
{
  "Coworkee": {
    "Settings": {
      "Defaults": {
        "Ai.Enabled": "true",
        "Ai.Provider": "azureOpenAI",
        "Ai.Endpoint": "https://acme.openai.azure.com",
        "Ai.Model": "gpt-5-assistant"
      }
    }
  }
}
```

### New apps

`coworkee new` takes the provider, the model and the address (`--ai-provider`, `--ai-model`, `--ai-endpoint`, see [CLI](../getting-started/cli.md)); the Studio offers the same in its AI card. The key never goes into the spec or the command line: the app host reads it, and optionally endpoint and model, from its user secrets:

```bash
dotnet user-secrets set Parameters:ai-apikey sk-... --project src/Shop.AppHost
dotnet user-secrets set Parameters:ai-endpoint https://acme.openai.azure.com --project src/Shop.AppHost
dotnet user-secrets set Parameters:ai-model gpt-5-assistant --project src/Shop.AppHost
```

With a key the assistant starts switched on. `--ai-provider ollama` adds an Ollama container that pulls the model; `lmStudio` switches the assistant on without a key and talks to LM Studio on the same machine.

### In code

`AiConnections` reads the current connection and creates chat clients on it, for features of your own (summaries, translations):

```csharp
public sealed class Summaries(AiConnections ai)
{
    public async Task<string?> SummarizeAsync(string text, CancellationToken ct)
    {
        using var client = await ai.CreateClientAsync(ct); // null while the assistant is off or incomplete
        return client is null ? null : (await client.GetResponseAsync($"Summarize: {text}", cancellationToken: ct)).Text;
    }
}
```

Another model service (Bedrock, a gateway with its own SDK) plugs in through `IAiChatClientFactory`:

```csharp
services.AddSingleton<IAiChatClientFactory, BedrockChatClients>();

internal sealed class BedrockChatClients : IAiChatClientFactory
{
    public IChatClient Create(AiConnection connection) => new BedrockChatClient(connection.EffectiveModel!);
}
```

The module takes its HTTP client `Coworkee.Ai` out of the standard resilience handler that the service defaults give every client: answers often take longer than its timeouts, and the provider clients retry on their own. Apps need nothing in their service defaults for this.
