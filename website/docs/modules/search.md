# Search

`Coworkee.Search` describes a full text index (`ISearchIndex`). Three packages implement it, one per search engine; all three are open source and run self-hosted:

| Package | Engine | Module |
|---|---|---|
| `Coworkee.Search.Elasticsearch` | [Elasticsearch](https://www.elastic.co/elasticsearch) (default) | `CoworkeeElasticsearchModule` |
| `Coworkee.Search.OpenSearch` | [OpenSearch](https://opensearch.org/), the Apache 2.0 fork of Elasticsearch | `CoworkeeOpenSearchModule` |
| `Coworkee.Search.Meilisearch` | [Meilisearch](https://www.meilisearch.com/), small and fast, less than a tenth of the memory | `CoworkeeMeilisearchModule` |

The app owns its documents and decides what goes in; the code that indexes and searches is the same for every engine, only the module differs.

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

The app host adds the container of the engine whose package a service references and passes it under the connection string of that engine: Elasticsearch with a password (parameter `elasticsearch-password`), OpenSearch with its security plugin switched off, Meilisearch with a generated master key (parameter `<app>-meilisearch-key`, kept in the user secrets of the app host). Each keeps its data in a volume. `options.ConfigureSearch(es => ...)`, `ConfigureOpenSearch(os => ...)` and `ConfigureMeilisearch(meili => ...)` change the container, `options.UseSearch(resource)` uses an existing one instead (for every engine), and `options.UseKibana()` puts [Kibana](../hosting/aspire.md#kibana) next to Elasticsearch, or OpenSearch Dashboards next to OpenSearch.

`coworkee deploy compose|azure|k8s` takes the engine along as it does Elasticsearch: a container reachable only inside the app's network, the connection string of the engine for the services. On Azure Container Apps the address is `https` on port 443.

## Search engines compared

The [contract tests](#tests) run every member of `ISearchIndex` against all three engines. What differs:

| | Elasticsearch | OpenSearch | Meilisearch |
|---|---|---|---|
| Container image | `elasticsearch` (the one of Aspire) | `opensearchproject/opensearch:3.10.0` from `public.ecr.aws` | `getmeili/meilisearch:v1.29` |
| Memory | about 1 GB | about 1 GB | some 100 MB |
| Web interface | Kibana (`UseKibana()`) | OpenSearch Dashboards (`UseKibana()`) | its own search preview, only while developing |
| Fuzzy filters (`FuzzyEquals`, `FuzzyContains`) | yes | yes | no: `SearchIndexException` with `IsInvalidRequest`; the term search forgives typos instead |
| `Equals` on text | exact | exact | ignores upper and lower case |
| Total of a search | exact | exact | exact up to 100,000 hits; estimated when the term may match any word (`AllWords = false`) |
| Alias swap | an alias moves to the new index | same | no aliases: the alias is an index, `SwapAsync` swaps the contents of both (`/swap-indexes`) and removes the fresh one |
| Data in a deployment on Azure | volume | volume | no volume (see below) |

### OpenSearch

OpenSearch speaks the REST API of Elasticsearch 7.10, so `Coworkee.Search.OpenSearch` sends the same requests as the Elasticsearch package. The app host starts OpenSearch without its security plugin: the demo configuration of the plugin ships known users and certificates, and the container is reachable only inside the app's network (a deployment publishes no port of it). For an OpenSearch of your own with sign-in, give user and password in the URL or in `Coworkee:Search:OpenSearch:Username` and `Password` and pass it with `options.UseSearch(builder.AddConnectionString("opensearch"))`.

`options.UseKibana()` with OpenSearch starts OpenSearch Dashboards (`opensearch-dashboards-server`, same version as OpenSearch) behind the sign-in proxy `opensearch-dashboards`, as for [Kibana](../hosting/aspire.md#kibana): it signs in at the app's auth server (client `<app>-opensearch-dashboards`), only administrators of the system tenant get in.

### Meilisearch

Meilisearch searches as you type and forgives typos out of the box. It differs from the other two in a few places, and the package bridges most of them:

- **No aliases.** The alias is an index of that name. `CreateIndexAsync` creates a fresh index, `SwapAsync` swaps its contents into the alias and deletes it, so searches keep running during a rebuild.
- **Ids.** Meilisearch takes only letters, digits, `-` and `_` as primary key. The package stores the id in `cw_id` and its base64url form as primary key `cw_key`; hits return the original id, the internal fields never reach the app.
- **Dates.** Meilisearch compares numbers, not dates. Every `Date` field gets a copy in epoch milliseconds under `cw_ts`, which filters and sorting use. A date that does not parse is refused as `SearchWriteError`.
- **Writes are tasks.** The package waits until a write is done, so a search right after `UpsertAsync` finds the document.
- **Substring filters** (`Contains`, `DoesNotContain`) use the experimental feature `containsFilter`; the package switches it on for the instance.
- **Any word** (`AllWords = false`) runs one search per word and merges them (federated search); the total is then an estimate.
- **No fuzzy filters.** `FuzzyEquals` and `FuzzyContains` throw a `SearchIndexException` (`IsInvalidRequest`). Use a `Term` instead.
- **Limits.** Index names (aliases) take letters, digits, `-` and `_`; a search counts at most 100,000 hits; numbers have to be JSON numbers to filter by range; `HasNoValue` also matches an empty text.

Meilisearch keeps its data in LMDB, a memory-mapped database that does not run on the SMB shares of Azure Files. A deployment to Azure Container Apps therefore starts Meilisearch without a volume: after a restart the index is empty until the index jobs of the app have filled it again. Compose and Kubernetes keep a volume. Rebuild the index on startup (or after `EnsureAsync` created it) if the app relies on it right away.

Its web interface (the *Meilisearch UI* link in the dashboard) is the search preview built into Meilisearch: it asks for the master key and runs only in development mode. A deployment runs Meilisearch in production mode, where that preview is switched off, so there is no tool to deploy and `UseKibana()` adds nothing.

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

A schema is an alias and its fields (`Keyword`, `Text`, `Date`, `Long`, `Double`, `Boolean`); fields not listed are stored but not searchable. `Keyword` fields filter, sort and count facets; `Text` fields are analysed and keep a keyword sub field for exact filters and sorting (Meilisearch filters and sorts the field itself). A document is an id and a `JsonObject` (dotted names become nested objects).

| Member of `ISearchIndex` | |
|---|---|
| `EnsureAsync(schema)` | creates the alias with a first index if missing and adds new fields to the mapping |
| `UpsertAsync(target, documents)` | adds or replaces documents in an alias or index; returns the refused ones (`SearchWriteError`) |
| `DeleteAsync(target, ids)`, `DeleteWhereAsync(target, filters)` | removes documents by id, or every document matching all filters |
| `SearchAsync(alias, query)` | hits, total, facets and a cursor for the next page |
| `SuggestAsync(alias, prefix, fields, filters, size)` | type-ahead: documents whose fields start with or fuzzily match the prefix |
| `CreateIndexAsync(schema)`, `SwapAsync(alias, index)` | rebuild in the background: fill a fresh index, then point the alias at it without downtime (the indexes it pointed at before are removed) |

A `SearchQuery` takes a `Term` (matched against `TextFields`; `Exact` searches it as a phrase, `AllWords` is on by default), `Filters` (`SearchFilter` with a `FilterOperator` such as `Equals`, `Contains`, `FuzzyContains`, `Between` or `HasValue`; several values of `Equals` mean "any of"), `FacetFilters` (selected facet values: they filter the hits while each facet still counts its own field as if nothing were selected), `Facets`, `Sort`, `Size` (default 50), `Cursor` (from the previous result) and `Include` (stored fields to return; empty returns only ids). A refused request throws a `SearchIndexException`; `IsInvalidRequest` tells a bad request (value, cursor) from an index that is not available.

## Tests

`tests/Coworkee.Search.Tests` holds one contract suite (`SearchIndexContract`, `IndexGlobalSearchContract`) and runs it against a container of each engine (Testcontainers): Elasticsearch, OpenSearch and Meilisearch answer the same queries with the same hits, facets and cursors. An engine that cannot do something (Meilisearch and fuzzy filters) has to refuse it with a `SearchIndexException`, which the suite checks too. A new engine derives from the contract and passes it.

## Global search

An alias joins the [global search](../web/global-search.md#search-index-elasticsearch) (command palette, `/search`, MCP) with `services.AddGlobalSearchIndex(alias, s => s.Fields(...))`.
