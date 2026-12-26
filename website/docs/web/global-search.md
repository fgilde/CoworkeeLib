# Global search

One search covers everything a user may read: users, roles, groups, files, reports, chats and the app's own records. The command palette (**Ctrl+K**) shows the hits group by group as they arrive. The page `/search?q=` lists all of them with a filter per type, and AI clients use the MCP tool `global_search`.

## What a search finds

| Typed | Finds |
|---|---|
| `max` | values that start with *max* first, then values that contain it |
| `max power` | records where every word is found in one of the searched fields |
| `"Max Power"` | only values that equal the text |
| `users:max` or `type:users max` | searches only one provider; `user:` and `prod:` work too (the start of a provider name) |
| a GUID | the record with that id |

Every hit gets a score from 0 to 1 by the same rules (equal 1, prefix about 0.85, word start about 0.65, part about 0.45, all words 0.3), so hits of different providers can be ranked together. A provider's `Weight` scales its scores.

## Records of your OData sets

A set registered with `AddODataEntity` becomes searchable with one line in the same module:

```csharp title="MyApp.Catalog/CatalogModule.cs"
context.Services.AddODataEntity<Product>("Products", CatalogPermissions.Products.View);
context.Services.AddGlobalSearch<Product>(s => s
    .Fields(p => p.Name, p => p.Barcode, p => p.Description)
    .Subtitle(p => p.Barcode)
    .Thumbnail(p => p.ImageDataUrl)
    .Page("/catalog/products")
    .Icon("ViewCarousel"));
```

The search finds exactly what the OData list of the set returns: the set's permission, the tenant, [row rules](odata.md#row-level-rules) and soft delete all apply. If you search a hidden property, the app fails at start. The search runs in two rounds: values that start with the text (or the record of a typed id) come at once, then values that contain every word.

Fields can read through a navigation (`t => t.Customer!.Name`). They are read in the query and follow the [navigation rules](odata.md#navigations-follow-their-target), so a hidden target neither matches nor shows. `Title`, `Subtitle`, `Url` and `Thumbnail` run on the loaded row, which has no navigations. To show values of other rows, use fields.

`$search` on the set's OData list (and its exports) and the search box of its [data tables](../ui/data-table.md#search-fields) look in the same fields, unless the entity names its own with `ISearchable` or the set declares them with `AddODataEntity(..., o => o.SearchFields(...))`. Without `Fields`, the global search uses the fields the set declares, so you maintain only one list for all three:

```csharp
context.Services.AddODataEntity<Product>("Products", CatalogPermissions.Products.View, o => o.SearchFields(p => p.Name, p => p.Barcode));
context.Services.AddGlobalSearch<Product>(s => s.Subtitle(p => p.Barcode).Url(p => $"/catalog/products/{p.Id}"));
```

| Option | Default |
|---|---|
| `Fields(...)` | the set's `SearchFields`, otherwise required; the first one is the title |
| `Title`, `Subtitle` | first field, none |
| `Url(p => ...)` | `Page`, with a search for the title |
| `Page("/list")` | the list page; a hit opens it with a search for the record |
| `Thumbnail(p => ...)` | none; data URLs over 32 KB are left out |
| `Name`, `Group` | the entity set in lower case, the entity set |
| `Icon("Person")` | a Material icon name (or SVG markup) |
| `Weight(0.8)` | 1 |
| `LeadFields(when, ...)` | none; see [lead fields](#lead-fields-for-large-sets) |

### Lead fields for large sets

A search over several text columns reads every row the user may see, because no database index can answer `LOWER(column) LIKE` over a handful of columns. With a few thousand rows this takes milliseconds. With millions it takes longer than the provider timeout (`Coworkee:GlobalSearch:ProviderTimeout`, 3 s), and the user gets nothing.

`LeadFields` names columns that an index can answer (a number, a key). Whenever its condition holds, these columns are searched first on their own:

```csharp title="MyApp.Shipping/ShippingModule.cs"
context.Services.AddGlobalSearch<Shipment>(s => s
    .Fields(x => x.DisplayNumber, x => x.HouseBill, x => x.ContainerNumber)
    // a user who sees every shipment: the number column first, it is in an index
    .LeadFields((scope, ct) => scope.GetRequiredService<IShipmentScope>().SeesAllAsync(ct), x => x.Number));
```

`when` runs once per search, in the provider's scope and signed in as the user. If it returns true, each round searches the lead fields first and streams their hits. The other fields then fill up the rest of the limit:

- With five lead hits, the slow rounds never run.
- With fewer, they still run. If they time out, the lead hits have already been sent (the provider ends as `TimedOut` with them).

A lead field may stand in for a search field that no index can answer: `x.Number` for `x.Number ?? x.HouseBill` when `HouseBill` is searched too. Lead fields do not become search fields for `$search`, the data tables or local copies, and totals (`totals=true`) still count the matches of `Fields`.

While the lead fields find fewer hits than the limit, each round costs one more query. For small sets the condition should therefore return false.

### Local copies first

If the set is a [client entity](../ui/client-entities.md) and its copy in the browser is complete, the command palette searches the copy as you type and shows those hits at once. The server's hits are added without duplicates (same link, or same title and subtitle). The copy only holds rows the user may read.

For this, the provider tells the client how to search (`GlobalSearchProviderDto.Local` in `/providers`): the fields as OData paths, the properties for title and subtitle, and the link as a template (`/catalog/products/{Id}`) or the list page. Coworkee works these out by calling `Title`, `Subtitle` and `Url` on two made-up rows, so they must read properties of the row itself (texts, ids, numbers).

In these cases the search runs on the server only:

- a title joins two values, a link has an escaped or formatted value, or a field is not a property path
- the global search is defined on another entity than the mirrored set
- the search has a type filter (`users:max`) or quotes
- no page has started the copy in this visit yet (a table of the set does that)

## Providers of the library

| Provider | Finds | Permission |
|---|---|---|
| `users` | name, user name, e-mail; opens the user | `Identity.Users.View` |
| `roles`, `groups` | name and description | `Identity.Roles.View`, `Identity.Groups.View` |
| `files` | file names; opens the files page with the preview | `Files.View` |
| `reports` | reports the user sees (own, tenant, own roles) | `Reports.View` |
| `chats` | the user's own conversations whose messages contain the words | `Chat.Use` |

The palette itself finds pages and actions, because the browser already knows them.

## Your own providers

For anything else, e.g. a remote system, implement `IGlobalSearchProvider`. Providers are singletons. Each search gets its own scope, so providers can run side by side.

```csharp
public sealed class TicketSearch : IGlobalSearchProvider
{
    public string Name => "tickets";
    public string Group => "Tickets";
    public string? Icon => "ConfirmationNumber";
    public string? Permission => "Tickets.View";

    public async IAsyncEnumerable<GlobalSearchHit> SearchAsync(GlobalSearchQuery query, GlobalSearchContext context, [EnumeratorCancellation] CancellationToken ct)
    {
        var tickets = context.Services.GetRequiredService<ITicketService>();
        foreach (var ticket in await tickets.FindAsync(query.Text, context.Limit, ct))
        {
            var match = SearchMatch.Best(query, ticket.Title, ticket.Number);
            yield return new GlobalSearchHit(Name, Group, ticket.Title)
            {
                Url = $"/tickets/{ticket.Id}", Id = ticket.Id.ToString(), Score = match?.Score ?? 0.3, Highlights = match?.Highlights ?? [],
            };
        }
    }
}

services.AddGlobalSearchProvider<TicketSearch>();
```

To support [totals](#pages-and-totals), a provider also implements `Task<long?> CountAsync(GlobalSearchQuery query, GlobalSearchContext context, CancellationToken ct)`. The interface's default returns null.

## Search index (Elasticsearch)

With the [search module](../modules/search.md), an index alias becomes a provider. The index cannot apply the rules of the database. Each document therefore needs its tenant (`tenantId`, or another field that you set with `TenantField`), and `Where` adds the filters a user needs.

```csharp
services.AddGlobalSearchIndex("myapp-products", s => s
    .Fields("name", "barcode").Subtitle("barcode")
    .Url("/catalog/products?id={id}")
    .Permission(CatalogPermissions.Products.View));
```

## Endpoints

| Endpoint | Answer |
|---|---|
| `GET /api/v1/search?q=&types=&limit=&skip=&totals=` | all hits, best first, and how each provider ended (`GlobalSearchResult`) |
| `GET /api/v1/search/stream?q=&types=&limit=&skip=&totals=` | JSON lines (`application/x-ndjson`): each hit as soon as it is found, then one line per provider with `Done`, `TimedOut` or `Failed` |
| `GET /api/v1/search/providers` | the providers the user may use, with `Local` for searching a local copy |
| `GET /api/v1/search/fields` | the declared search fields of every set the user may read, as OData paths, for [data tables](../ui/data-table.md#search-fields) |

`types` is a comma-separated list of provider names. `limit` is the number of hits per provider (`Coworkee:GlobalSearch:DefaultLimit`, default 5, at most `MaxLimit`, default 50). A provider that is still busy after `Coworkee:GlobalSearch:ProviderTimeout` (3 s) ends as `timedOut` and does not hold up the others. If the browser cancels the request, all providers stop. Hits pass through the [response filters](response-filters.md) like any answer of the API, so a `ResponseFilter<GlobalSearchHit>` can hide subtitles from some users.

### Pages and totals

A results page with a table and a pager per type asks for one type at a time:

- `skip` leaves out the provider's first hits (at most `Coworkee:GlobalSearch:MaxSkip`, default 1000). Each page also reads the hits before it.
- `totals=true` adds how many records match in all, as `GlobalSearchProviderStatus.Total` (in the stream, `Total` on the provider's last line).

Sets searched with `AddGlobalSearch` count the rows the search can find: every word in one of the fields, with the same rows and tenants as the hits. Your own provider counts if it implements `CountAsync`; otherwise `Total` stays null.

```csharp
// page 3 of the shipments, 5 per page, with the total for "x-y of n"
var result = await search.SearchAsync("S0522", ["shipment"], limit: 5, skip: 10, totals: true);
var shown = result.Hits;                                  // hits 11 to 15
var total = result.Providers.Single().Total;              // e.g. 42
```

The BFF passes the stream on line by line without buffering it and sends `X-Accel-Buffering: no` for nginx. Other proxies in front of the app must not buffer `application/x-ndjson` either.

The MCP tool `global_search` (`query`, `types`, `limit`) returns the same result as the JSON endpoint and is read-only.
