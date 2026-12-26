# Search

`Coworkee.Search` defines a full text index (`ISearchIndex`). Three packages implement it, one per search engine. All three engines are open source and self-hosted:

| Package | Engine | Module |
|---|---|---|
| `Coworkee.Search.Elasticsearch` | [Elasticsearch](https://www.elastic.co/elasticsearch) (default) | `CoworkeeElasticsearchModule` |
| `Coworkee.Search.OpenSearch` | [OpenSearch](https://opensearch.org/), the Apache 2.0 fork of Elasticsearch | `CoworkeeOpenSearchModule` |
| `Coworkee.Search.Meilisearch` | [Meilisearch](https://www.meilisearch.com/), small and fast, less than a tenth of the memory | `CoworkeeMeilisearchModule` |

The app owns its documents and decides what goes into the index. The code that indexes and searches is the same for every engine; only the module differs.

## Setup

Add the module of one engine (template option `elasticsearch`, off by default, and `searchEngine`: `elasticsearch`, `openSearch` or `meilisearch`; in the Studio the card *Search engine* below *Search*):

```bash
coworkee new MyApp --elasticsearch true --search-engine meilisearch
```

```csharp
[DependsOn(typeof(CoworkeeMeilisearchModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

| Engine | Address | Sign-in |
|---|---|---|
| Elasticsearch | `Coworkee:Search:Elasticsearch:Url`, else the connection string `elasticsearch`, else `http://localhost:9200` | in the URL (`http://user:password@host:9200`) or `Coworkee:Search:Elasticsearch:Username` and `Password` |
| OpenSearch | `Coworkee:Search:OpenSearch:Url`, else the connection string `opensearch`, else `http://localhost:9200` | in the URL or `Coworkee:Search:OpenSearch:Username` and `Password` |
| Meilisearch | `Coworkee:Search:Meilisearch:Url`, else the connection string `meilisearch`, else `http://localhost:7700` | `Coworkee:Search:Meilisearch:ApiKey`; the connection string may be a URL or `Endpoint=http://host:7700;MasterKey=...` |

The app host adds the container of the engine whose package a service references and passes its address under the connection string of that engine. Each container keeps its data in a volume.

- Elasticsearch runs with a password (parameter `elasticsearch-password`).
- OpenSearch runs with its security plugin switched off.
- Meilisearch runs with a generated master key (parameter `<app>-meilisearch-key`, kept in the user secrets of the app host).

You can change this in the options:

- `options.ConfigureSearch(es => ...)`, `ConfigureOpenSearch(os => ...)` and `ConfigureMeilisearch(meili => ...)` change the container.
- `options.UseSearch(resource)` uses an existing search engine instead (for every engine).
- `options.UseKibana()` adds [Kibana](../hosting/aspire.md#kibana) to Elasticsearch, or OpenSearch Dashboards to OpenSearch.

`coworkee deploy compose|azure|k8s` deploys each engine the same way: in a container that is reachable only inside the app's network, with the connection string of the engine for the services. On Azure Container Apps the address is `https` on port 443.

## Search engines compared

The [contract tests](#tests) run every member of `ISearchIndex` against all three engines. These are the differences:

| | Elasticsearch | OpenSearch | Meilisearch |
|---|---|---|---|
| Container image | `elasticsearch` (the one of Aspire) | `opensearchproject/opensearch:3.10.0` from `public.ecr.aws` | `getmeili/meilisearch:v1.29` |
| Memory | about 1 GB | about 1 GB | some 100 MB |
| Web interface | Kibana (`UseKibana()`) | OpenSearch Dashboards (`UseKibana()`) | its own search preview, only while developing |
| Fuzzy filters (`FuzzyEquals`, `FuzzyContains`) | yes | yes | no: `SearchIndexException` with `IsInvalidRequest`; the term search tolerates typos instead |
| `Equals` on text | exact | exact | ignores upper and lower case |
| Total of a search | exact | exact | exact up to 100,000 hits; estimated when the term may match any word (`AllWords = false`) |
| Alias swap | an alias moves to the new index | same | no aliases: the alias is an index, `SwapAsync` swaps the contents of both (`/swap-indexes`) and removes the fresh one |
| Data in a deployment on Azure | volume | volume | no volume (see below) |

### OpenSearch

OpenSearch has the REST API of Elasticsearch 7.10, so `Coworkee.Search.OpenSearch` sends the same requests as the Elasticsearch package. The app host starts OpenSearch without its security plugin, because the plugin's demo configuration ships known users and certificates. The container is reachable only inside the app's network (a deployment publishes no port of it).

If you run your own OpenSearch with sign-in, set user and password in the URL or in `Coworkee:Search:OpenSearch:Username` and `Password` and pass it with `options.UseSearch(builder.AddConnectionString("opensearch"))`.

With OpenSearch, `options.UseKibana()` starts OpenSearch Dashboards (`opensearch-dashboards-server`, same version as OpenSearch) behind the sign-in proxy `opensearch-dashboards`, as for [Kibana](../hosting/aspire.md#kibana). Users sign in at the app's auth server (client `<app>-opensearch-dashboards`); only administrators of the system tenant get in.

### Meilisearch

Meilisearch searches as you type and tolerates typos by default. It differs from the other two in a few places. The package evens out most of them:

- **No aliases.** The alias is an index of that name. `CreateIndexAsync` creates a new index; `SwapAsync` swaps its contents into the alias and deletes it. Searches keep running during a rebuild.
- **Ids.** Meilisearch only allows letters, digits, `-` and `_` in a primary key. The package stores the id in `cw_id` and its base64url form as primary key `cw_key`. Hits return the original id; the app never sees the internal fields.
- **Dates.** Meilisearch compares numbers, not dates. Every `Date` field gets a copy in epoch milliseconds under `cw_ts`, which filters and sorting use. A date that cannot be parsed is refused as `SearchWriteError`.
- **Writes are tasks.** The package waits until a write is done, so a search right after `UpsertAsync` finds the document.
- **Substring filters** (`Contains`, `DoesNotContain`) use the experimental feature `containsFilter`; the package switches it on for the instance.
- **Any word** (`AllWords = false`) runs one search per word and merges them (federated search); the total is then an estimate.
- **No fuzzy filters.** `FuzzyEquals` and `FuzzyContains` throw a `SearchIndexException` (`IsInvalidRequest`). Use a `Term` instead.
- **Limits.** Index names (aliases) may contain letters, digits, `-` and `_`. A search counts at most 100,000 hits. Numbers have to be JSON numbers to filter by range. `HasNoValue` also matches an empty text.

Meilisearch keeps its data in LMDB, a memory-mapped database that does not run on the SMB shares of Azure Files. A deployment to Azure Container Apps therefore starts Meilisearch without a volume: after a restart the index is empty until the index jobs of the app have filled it again. If the app needs the index right away, rebuild it on startup (or after `EnsureAsync` created it). Compose and Kubernetes keep a volume.

Its web interface (the *Meilisearch UI* link in the dashboard) is the search preview built into Meilisearch. It asks for the master key and runs only in development mode. A deployment runs Meilisearch in production mode, where the preview is switched off. There is no other tool to deploy, so `UseKibana()` adds nothing.

## Usage

```csharp
var schema = new SearchSchema("myapp-products",
[
    new SearchField("name", SearchFieldType.Text),
    new SearchField("brand", SearchFieldType.Keyword),
    new SearchField("rate", SearchFieldType.Double),
]);

await index.EnsureAsync(schema, ct);
await index.UpsertAsync(schema.Alias, [new SearchDocument(product.Id.ToString(), body)], ct);
```

A schema consists of an alias and its fields (`Keyword`, `Text`, `Date`, `Long`, `Double`, `Boolean`). Fields that are not listed are stored but not searchable. Use `Keyword` fields to filter, sort and count facets. `Text` fields are analyzed and keep a keyword sub field for exact filters and sorting (Meilisearch filters and sorts the field itself). A document consists of an id and a `JsonObject` (dotted names become nested objects).

| Member of `ISearchIndex` | |
|---|---|
| `EnsureAsync(schema)` | creates the alias with a first index if missing and adds new fields to the mapping |
| `UpsertAsync(target, documents)` | adds or replaces documents in an alias or index; returns the refused ones (`SearchWriteError`) |
| `DeleteAsync(target, ids)`, `DeleteWhereAsync(target, filters)` | removes documents by id, or every document matching all filters |
| `SearchAsync(alias, query)` | hits, total, facets and a cursor for the next page |
| `SuggestAsync(alias, prefix, fields, filters, size)` | type-ahead: documents whose fields start with or fuzzily match the prefix |
| `CreateIndexAsync(schema)`, `SwapAsync(alias, index)` | rebuild in the background: fill a fresh index, then point the alias at it without downtime (the indexes it pointed at before are removed) |

A `SearchQuery` has these properties:

- `Term` is matched against `TextFields`; `Exact` searches it as a phrase, `AllWords` is on by default.
- `Filters` are `SearchFilter` entries with a `FilterOperator` such as `Equals`, `Contains`, `FuzzyContains`, `Between` or `HasValue`. Several values of `Equals` mean "any of".
- `FacetFilters` are the selected facet values. They filter the hits, while each facet still counts its own field as if nothing were selected.
- `Facets`, `Sort` and `Size` (default 50).
- `Cursor` comes from the previous result.
- `Include` names the stored fields to return; empty returns only ids.

A refused request throws a `SearchIndexException`. `IsInvalidRequest` tells you whether the request was bad (value, cursor) or the index is not available.

## Tests

`tests/Coworkee.Search.Tests` holds one contract suite (`SearchIndexContract`, `IndexGlobalSearchContract`) and runs it against a container of each engine (Testcontainers). Elasticsearch, OpenSearch and Meilisearch have to answer the same queries with the same hits, facets and cursors. If an engine cannot do something (Meilisearch and fuzzy filters), it has to refuse it with a `SearchIndexException`; the suite checks that too. To add an engine, derive its tests from the contract and make them pass.

## Global search

To include an alias in the [global search](../web/global-search.md#search-index-elasticsearch) (command palette, `/search`, MCP), call `services.AddGlobalSearchIndex(alias, s => s.Fields(...))`.
