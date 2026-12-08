# Suche

`Coworkee.Search` beschreibt einen Volltextindex (`ISearchIndex`). Drei Pakete setzen ihn um, eines je Suchmaschine; alle drei sind Open Source und laufen selbst gehostet:

| Paket | Suchmaschine | Modul |
|---|---|---|
| `Coworkee.Search.Elasticsearch` | [Elasticsearch](https://www.elastic.co/elasticsearch) (Standard) | `CoworkeeElasticsearchModule` |
| `Coworkee.Search.OpenSearch` | [OpenSearch](https://opensearch.org/), der Apache-2.0-Fork von Elasticsearch | `CoworkeeOpenSearchModule` |
| `Coworkee.Search.Meilisearch` | [Meilisearch](https://www.meilisearch.com/), klein und schnell, weniger als ein Zehntel des Speichers | `CoworkeeMeilisearchModule` |

Die App besitzt ihre Dokumente und entscheidet, was hineinkommt; der Code, der indiziert und sucht, ist für jede Suchmaschine derselbe, nur das Modul unterscheidet sich.

## Einrichtung

Füge das Modul einer Suchmaschine hinzu (Vorlagenoption `elasticsearch`, standardmäßig aus, und `searchEngine`: `elasticsearch`, `openSearch` oder `meilisearch`; im Studio die Karte *Suchmaschine* unter *Suche*):

```bash
coworkee new MyApp --elasticsearch true --search-engine meilisearch
```

```csharp
[DependsOn(typeof(CoworkeeMeilisearchModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;
```

| Suchmaschine | Adresse | Anmeldung |
|---|---|---|
| Elasticsearch | `Coworkee:Search:Elasticsearch:Url`, sonst der Connection-String `elasticsearch`, sonst `http://localhost:9200` | in der URL (`http://user:password@host:9200`) oder `Coworkee:Search:Elasticsearch:Username` und `Password` |
| OpenSearch | `Coworkee:Search:OpenSearch:Url`, sonst der Connection-String `opensearch`, sonst `http://localhost:9200` | in der URL oder `Coworkee:Search:OpenSearch:Username` und `Password` |
| Meilisearch | `Coworkee:Search:Meilisearch:Url`, sonst der Connection-String `meilisearch`, sonst `http://localhost:7700` | `Coworkee:Search:Meilisearch:ApiKey`; der Connection-String darf eine URL sein oder `Endpoint=http://host:7700;MasterKey=...` |

Der AppHost fügt den Container der Suchmaschine hinzu, deren Paket ein Dienst referenziert, und gibt ihn unter dem Connection-String dieser Suchmaschine weiter: Elasticsearch mit Passwort (Parameter `elasticsearch-password`), OpenSearch mit abgeschaltetem Security-Plugin, Meilisearch mit erzeugtem Master-Key (Parameter `<app>-meilisearch-key`, in den User-Secrets des AppHosts). Jeder behält seine Daten in einem Volume. `options.ConfigureSearch(es => ...)`, `ConfigureOpenSearch(os => ...)` und `ConfigureMeilisearch(meili => ...)` ändern den Container, `options.UseSearch(resource)` nimmt stattdessen einen vorhandenen (für jede Suchmaschine), und `options.UseKibana()` stellt [Kibana](../hosting/aspire.md#kibana) neben Elasticsearch oder OpenSearch Dashboards neben OpenSearch.

`coworkee deploy compose|azure|k8s` nimmt die Suchmaschine mit wie Elasticsearch: einen Container, der nur im Netz der App erreichbar ist, und den Connection-String der Suchmaschine für die Dienste. In Azure Container Apps ist die Adresse `https` auf Port 443.

## Die Suchmaschinen im Vergleich

Die [Vertragstests](#tests) prüfen jedes Member von `ISearchIndex` gegen alle drei Suchmaschinen. Was sich unterscheidet:

| | Elasticsearch | OpenSearch | Meilisearch |
|---|---|---|---|
| Container-Image | `elasticsearch` (das von Aspire) | `opensearchproject/opensearch:3.10.0` von `public.ecr.aws` | `getmeili/meilisearch:v1.29` |
| Speicher | etwa 1 GB | etwa 1 GB | einige 100 MB |
| Weboberfläche | Kibana (`UseKibana()`) | OpenSearch Dashboards (`UseKibana()`) | die eigene Suchvorschau, nur in der Entwicklung |
| Unscharfe Filter (`FuzzyEquals`, `FuzzyContains`) | ja | ja | nein: `SearchIndexException` mit `IsInvalidRequest`; dafür verzeiht die Suche nach `Term` Tippfehler |
| `Equals` auf Text | exakt | exakt | ohne Unterschied von Groß- und Kleinschreibung |
| Gesamtzahl einer Suche | exakt | exakt | exakt bis 100.000 Treffer; geschätzt, wenn jedes Wort reicht (`AllWords = false`) |
| Alias-Wechsel | der Alias zeigt auf den neuen Index | ebenso | keine Aliase: Der Alias ist ein Index, `SwapAsync` tauscht die Inhalte beider (`/swap-indexes`) und entfernt den frischen |
| Daten im Deployment auf Azure | Volume | Volume | kein Volume (siehe unten) |

### OpenSearch

OpenSearch spricht die REST-API von Elasticsearch 7.10, deshalb schickt `Coworkee.Search.OpenSearch` dieselben Anfragen wie das Elasticsearch-Paket. Der AppHost startet OpenSearch ohne sein Security-Plugin: Die Demo-Konfiguration des Plugins bringt bekannte Benutzer und Zertifikate mit, und der Container ist nur im Netz der App erreichbar (ein Deployment veröffentlicht keinen Port von ihm). Für ein eigenes OpenSearch mit Anmeldung gib Benutzer und Passwort in der URL oder in `Coworkee:Search:OpenSearch:Username` und `Password` an und übergib es mit `options.UseSearch(builder.AddConnectionString("opensearch"))`.

`options.UseKibana()` startet mit OpenSearch die OpenSearch Dashboards (`opensearch-dashboards-server`, dieselbe Version wie OpenSearch) hinter dem Anmelde-Proxy `opensearch-dashboards`, wie bei [Kibana](../hosting/aspire.md#kibana): Er meldet am Auth-Server der App an (Client `<app>-opensearch-dashboards`), nur Administratoren des System-Mandanten kommen hinein.

### Meilisearch

Meilisearch sucht schon beim Tippen und verzeiht von Haus aus Tippfehler. An einigen Stellen unterscheidet es sich von den beiden anderen, das Paket gleicht das meiste aus:

- **Keine Aliase.** Der Alias ist ein Index dieses Namens. `CreateIndexAsync` legt einen frischen Index an, `SwapAsync` tauscht seinen Inhalt in den Alias und löscht ihn, Suchen laufen während eines Neuaufbaus also weiter.
- **Ids.** Meilisearch nimmt als Primärschlüssel nur Buchstaben, Ziffern, `-` und `_`. Das Paket speichert die Id in `cw_id` und ihre Base64url-Form als Primärschlüssel `cw_key`; Treffer liefern die ursprüngliche Id, die internen Felder erreichen die App nie.
- **Datumswerte.** Meilisearch vergleicht Zahlen, keine Datumswerte. Jedes `Date`-Feld bekommt eine Kopie in Epoch-Millisekunden unter `cw_ts`, die Filter und Sortierung verwenden. Ein Datum, das sich nicht lesen lässt, wird als `SearchWriteError` abgelehnt.
- **Schreibvorgänge sind Tasks.** Das Paket wartet, bis ein Schreibvorgang fertig ist, eine Suche direkt nach `UpsertAsync` findet das Dokument also.
- **Teilstring-Filter** (`Contains`, `DoesNotContain`) nutzen das experimentelle Feature `containsFilter`; das Paket schaltet es für die Instanz ein.
- **Jedes Wort reicht** (`AllWords = false`): eine Suche je Wort, zusammengeführt (Federated Search); die Gesamtzahl ist dann geschätzt.
- **Keine unscharfen Filter.** `FuzzyEquals` und `FuzzyContains` werfen eine `SearchIndexException` (`IsInvalidRequest`). Nimm stattdessen einen `Term`.
- **Grenzen.** Indexnamen (Aliase) erlauben Buchstaben, Ziffern, `-` und `_`; eine Suche zählt höchstens 100.000 Treffer; Zahlen müssen JSON-Zahlen sein, damit Bereichsfilter greifen; `HasNoValue` trifft auch einen leeren Text.

Meilisearch hält seine Daten in LMDB, einer Datenbank über Memory-Mapped Files, die nicht auf den SMB-Freigaben von Azure Files läuft. Ein Deployment nach Azure Container Apps startet Meilisearch deshalb ohne Volume: Nach einem Neustart ist der Index leer, bis die Index-Jobs der App ihn wieder gefüllt haben. Compose und Kubernetes behalten ein Volume. Baue den Index beim Start neu auf (oder nachdem `EnsureAsync` ihn angelegt hat), wenn die App sich sofort auf ihn verlässt.

Seine Weboberfläche (der Link *Meilisearch UI* im Dashboard) ist die in Meilisearch eingebaute Suchvorschau: Sie fragt nach dem Master-Key und läuft nur im Entwicklungsmodus. Ein Deployment betreibt Meilisearch im Produktionsmodus, in dem diese Vorschau abgeschaltet ist; es gibt also kein Werkzeug zum Mitdeployen, und `UseKibana()` fügt nichts hinzu.

## Verwendung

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

Ein Schema ist ein Alias und seine Felder (`Keyword`, `Text`, `Date`, `Long`, `Double`, `Boolean`); nicht genannte Felder werden gespeichert, aber nicht durchsucht. `Keyword`-Felder filtern, sortieren und zählen Facetten; `Text`-Felder werden analysiert und behalten ein Keyword-Unterfeld für exakte Filter und Sortierung (Meilisearch filtert und sortiert das Feld selbst). Ein Dokument ist eine Id und ein `JsonObject` (Namen mit Punkt werden verschachtelte Objekte).

| Member von `ISearchIndex` | |
|---|---|
| `EnsureAsync(schema)` | legt den Alias mit einem ersten Index an, falls er fehlt, und ergänzt neue Felder im Mapping |
| `UpsertAsync(target, documents)` | fügt Dokumente in einen Alias oder Index ein oder ersetzt sie; gibt die abgelehnten zurück (`SearchWriteError`) |
| `DeleteAsync(target, ids)`, `DeleteWhereAsync(target, filters)` | entfernt Dokumente nach Id oder jedes Dokument, das alle Filter erfüllt |
| `SearchAsync(alias, query)` | Treffer, Gesamtzahl, Facetten und ein Cursor für die nächste Seite |
| `SuggestAsync(alias, prefix, fields, filters, size)` | Vorschläge beim Tippen: Dokumente, deren Felder mit dem Präfix beginnen oder ihm unscharf gleichen |
| `CreateIndexAsync(schema)`, `SwapAsync(alias, index)` | Neuaufbau im Hintergrund: einen frischen Index füllen, dann den Alias ohne Ausfall darauf umschalten (die Indizes, auf die er vorher zeigte, werden entfernt) |

Eine `SearchQuery` nimmt einen `Term` (gesucht in `TextFields`; `Exact` sucht ihn als Phrase, `AllWords` ist standardmäßig an), `Filters` (`SearchFilter` mit einem `FilterOperator` wie `Equals`, `Contains`, `FuzzyContains`, `Between` oder `HasValue`; mehrere Werte bei `Equals` bedeuten „einer davon“), `FacetFilters` (gewählte Facettenwerte: Sie filtern die Treffer, während jede Facette ihr eigenes Feld zählt, als wäre nichts gewählt), `Facets`, `Sort`, `Size` (Standard 50), `Cursor` (aus dem vorigen Ergebnis) und `Include` (gespeicherte Felder, die zurückkommen; leer gibt nur Ids). Eine abgelehnte Anfrage wirft eine `SearchIndexException`; `IsInvalidRequest` unterscheidet eine fehlerhafte Anfrage (Wert, Cursor) von einem nicht erreichbaren Index.

## Tests

`tests/Coworkee.Search.Tests` enthält eine Vertragssuite (`SearchIndexContract`, `IndexGlobalSearchContract`) und führt sie gegen einen Container jeder Suchmaschine aus (Testcontainers): Elasticsearch, OpenSearch und Meilisearch beantworten dieselben Anfragen mit denselben Treffern, Facetten und Cursorn. Kann eine Suchmaschine etwas nicht (Meilisearch und unscharfe Filter), muss sie es mit einer `SearchIndexException` ablehnen, was die Suite ebenfalls prüft. Eine neue Suchmaschine leitet vom Vertrag ab und besteht ihn.

## Globale Suche

Mit `services.AddGlobalSearchIndex(alias, s => s.Fields(...))` wird ein Alias Teil der [globalen Suche](../web/global-search.md#suchindex-elasticsearch) (Befehlspalette, `/search`, MCP).
