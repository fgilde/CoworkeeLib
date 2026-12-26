# Suche

`Coworkee.Search` definiert einen Volltextindex (`ISearchIndex`). Drei Pakete setzen ihn um, eines je Suchmaschine. Alle drei Suchmaschinen sind Open Source und werden selbst gehostet:

| Paket | Suchmaschine | Modul |
|---|---|---|
| `Coworkee.Search.Elasticsearch` | [Elasticsearch](https://www.elastic.co/elasticsearch) (Standard) | `CoworkeeElasticsearchModule` |
| `Coworkee.Search.OpenSearch` | [OpenSearch](https://opensearch.org/), der Apache-2.0-Fork von Elasticsearch | `CoworkeeOpenSearchModule` |
| `Coworkee.Search.Meilisearch` | [Meilisearch](https://www.meilisearch.com/), klein und schnell, braucht weniger als ein Zehntel des Speichers | `CoworkeeMeilisearchModule` |

Die App besitzt ihre Dokumente und entscheidet, was in den Index kommt. Der Code, der indiziert und sucht, ist für jede Suchmaschine derselbe; nur das Modul unterscheidet sich.

## Einrichtung

Füge das Modul einer Suchmaschine hinzu (Template-Option `elasticsearch`, standardmäßig aus, und `searchEngine`: `elasticsearch`, `openSearch` oder `meilisearch`; im Studio die Karte *Suchmaschine* unter *Suche*):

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

Der AppHost fügt den Container der Suchmaschine hinzu, deren Paket ein Dienst referenziert, und übergibt dessen Adresse unter dem Connection-String dieser Suchmaschine. Jeder Container speichert seine Daten in einem Volume.

- Elasticsearch läuft mit einem Passwort (Parameter `elasticsearch-password`).
- OpenSearch läuft mit ausgeschaltetem Security-Plugin.
- Meilisearch läuft mit einem erzeugten Master-Key (Parameter `<app>-meilisearch-key`, in den User Secrets des AppHosts gespeichert).

In den Optionen kannst du das ändern:

- `options.ConfigureSearch(es => ...)`, `ConfigureOpenSearch(os => ...)` und `ConfigureMeilisearch(meili => ...)` ändern den Container.
- `options.UseSearch(resource)` verwendet stattdessen eine vorhandene Suchmaschine (für jede der drei).
- `options.UseKibana()` ergänzt [Kibana](../hosting/aspire.md#kibana) für Elasticsearch oder OpenSearch Dashboards für OpenSearch.

`coworkee deploy compose|azure|k8s` stellt jede Suchmaschine auf dieselbe Art bereit: in einem Container, der nur im Netz der App erreichbar ist, mit dem Connection-String der Suchmaschine für die Dienste. In Azure Container Apps ist die Adresse `https` auf Port 443.

## Die Suchmaschinen im Vergleich

Die [Vertragstests](#tests) prüfen jedes Member von `ISearchIndex` gegen alle drei Suchmaschinen. Das sind die Unterschiede:

| | Elasticsearch | OpenSearch | Meilisearch |
|---|---|---|---|
| Container-Image | `elasticsearch` (das von Aspire) | `opensearchproject/opensearch:3.10.0` von `public.ecr.aws` | `getmeili/meilisearch:v1.29` |
| Speicher | etwa 1 GB | etwa 1 GB | einige 100 MB |
| Weboberfläche | Kibana (`UseKibana()`) | OpenSearch Dashboards (`UseKibana()`) | die eigene Suchvorschau, nur in der Entwicklung |
| Unscharfe Filter (`FuzzyEquals`, `FuzzyContains`) | ja | ja | nein: `SearchIndexException` mit `IsInvalidRequest`; dafür toleriert die Suche nach `Term` Tippfehler |
| `Equals` auf Text | exakt | exakt | ohne Unterschied von Groß- und Kleinschreibung |
| Gesamtzahl einer Suche | exakt | exakt | exakt bis 100.000 Treffer; geschätzt, wenn jedes Wort reicht (`AllWords = false`) |
| Alias-Wechsel | der Alias zeigt auf den neuen Index | ebenso | keine Aliase: Der Alias ist ein Index, `SwapAsync` tauscht die Inhalte beider (`/swap-indexes`) und entfernt den frischen |
| Daten im Deployment auf Azure | Volume | Volume | kein Volume (siehe unten) |

### OpenSearch

OpenSearch hat die REST-API von Elasticsearch 7.10, deshalb schickt `Coworkee.Search.OpenSearch` dieselben Anfragen wie das Elasticsearch-Paket. Der AppHost startet OpenSearch ohne sein Security-Plugin, weil dessen Demo-Konfiguration bekannte Benutzer und Zertifikate mitbringt. Der Container ist nur im Netz der App erreichbar (ein Deployment veröffentlicht keinen Port von ihm).

Betreibst du ein eigenes OpenSearch mit Anmeldung, gib Benutzer und Passwort in der URL oder in `Coworkee:Search:OpenSearch:Username` und `Password` an und übergib es mit `options.UseSearch(builder.AddConnectionString("opensearch"))`.

Mit OpenSearch startet `options.UseKibana()` die OpenSearch Dashboards (`opensearch-dashboards-server`, dieselbe Version wie OpenSearch) hinter dem Anmelde-Proxy `opensearch-dashboards`, wie bei [Kibana](../hosting/aspire.md#kibana). Benutzer melden sich am Auth-Server der App an (Client `<app>-opensearch-dashboards`); nur Administratoren des System-Mandanten kommen hinein.

### Meilisearch

Meilisearch sucht schon beim Tippen und toleriert standardmäßig Tippfehler. An einigen Stellen unterscheidet es sich von den beiden anderen. Das Paket gleicht das meiste aus:

- **Keine Aliase.** Der Alias ist ein Index dieses Namens. `CreateIndexAsync` legt einen neuen Index an; `SwapAsync` tauscht seinen Inhalt in den Alias und löscht ihn. Suchen laufen während eines Neuaufbaus weiter.
- **Ids.** Meilisearch erlaubt im Primärschlüssel nur Buchstaben, Ziffern, `-` und `_`. Das Paket speichert die Id in `cw_id` und ihre Base64url-Form als Primärschlüssel `cw_key`. Treffer liefern die ursprüngliche Id; die internen Felder sieht die App nie.
- **Datumswerte.** Meilisearch vergleicht Zahlen, keine Datumswerte. Jedes `Date`-Feld bekommt eine Kopie in Epoch-Millisekunden unter `cw_ts`, die Filter und Sortierung verwenden. Ein Datum, das sich nicht lesen lässt, wird als `SearchWriteError` abgelehnt.
- **Schreibvorgänge sind Tasks.** Das Paket wartet, bis ein Schreibvorgang fertig ist, eine Suche direkt nach `UpsertAsync` findet das Dokument also.
- **Teilstring-Filter** (`Contains`, `DoesNotContain`) nutzen das experimentelle Feature `containsFilter`; das Paket schaltet es für die Instanz ein.
- **Jedes Wort reicht** (`AllWords = false`): Es läuft eine Suche je Wort, die Ergebnisse werden zusammengeführt (Federated Search); die Gesamtzahl ist dann geschätzt.
- **Keine unscharfen Filter.** `FuzzyEquals` und `FuzzyContains` werfen eine `SearchIndexException` (`IsInvalidRequest`). Verwende stattdessen einen `Term`.
- **Grenzen.** Indexnamen (Aliase) dürfen Buchstaben, Ziffern, `-` und `_` enthalten. Eine Suche zählt höchstens 100.000 Treffer. Zahlen müssen JSON-Zahlen sein, damit Bereichsfilter greifen. `HasNoValue` trifft auch einen leeren Text.

Meilisearch speichert seine Daten in LMDB, einer Datenbank über Memory-Mapped Files, die nicht auf den SMB-Freigaben von Azure Files läuft. Ein Deployment nach Azure Container Apps startet Meilisearch deshalb ohne Volume: Nach einem Neustart ist der Index leer, bis die Index-Jobs der App ihn wieder gefüllt haben. Braucht die App den Index sofort, baue ihn beim Start neu auf (oder nachdem `EnsureAsync` ihn angelegt hat). Compose und Kubernetes behalten ein Volume.

Seine Weboberfläche (der Link *Meilisearch UI* im Dashboard) ist die in Meilisearch eingebaute Suchvorschau. Sie fragt nach dem Master-Key und läuft nur im Entwicklungsmodus. Ein Deployment betreibt Meilisearch im Produktionsmodus, in dem die Vorschau ausgeschaltet ist. Ein anderes Werkzeug gibt es nicht, `UseKibana()` fügt also nichts hinzu.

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

Ein Schema besteht aus einem Alias und seinen Feldern (`Keyword`, `Text`, `Date`, `Long`, `Double`, `Boolean`). Nicht genannte Felder werden gespeichert, sind aber nicht durchsuchbar. Mit `Keyword`-Feldern filterst, sortierst und zählst du Facetten. `Text`-Felder werden analysiert und behalten ein Keyword-Unterfeld für exakte Filter und Sortierung (Meilisearch filtert und sortiert das Feld selbst). Ein Dokument besteht aus einer Id und einem `JsonObject` (Namen mit Punkt werden verschachtelte Objekte).

| Member von `ISearchIndex` | |
|---|---|
| `EnsureAsync(schema)` | legt den Alias mit einem ersten Index an, falls er fehlt, und ergänzt neue Felder im Mapping |
| `UpsertAsync(target, documents)` | fügt Dokumente in einen Alias oder Index ein oder ersetzt sie; gibt die abgelehnten zurück (`SearchWriteError`) |
| `DeleteAsync(target, ids)`, `DeleteWhereAsync(target, filters)` | entfernt Dokumente nach Id oder jedes Dokument, das alle Filter erfüllt |
| `SearchAsync(alias, query)` | Treffer, Gesamtzahl, Facetten und ein Cursor für die nächste Seite |
| `SuggestAsync(alias, prefix, fields, filters, size)` | Vorschläge beim Tippen: Dokumente, deren Felder mit dem Präfix beginnen oder ihm ähneln |
| `CreateIndexAsync(schema)`, `SwapAsync(alias, index)` | Neuaufbau im Hintergrund: einen frischen Index füllen, dann den Alias ohne Ausfall darauf umschalten (die Indizes, auf die er vorher zeigte, werden entfernt) |

Eine `SearchQuery` hat diese Eigenschaften:

- `Term` wird in `TextFields` gesucht; `Exact` sucht ihn als Phrase, `AllWords` ist standardmäßig an.
- `Filters` sind `SearchFilter`-Einträge mit einem `FilterOperator` wie `Equals`, `Contains`, `FuzzyContains`, `Between` oder `HasValue`. Mehrere Werte bei `Equals` bedeuten „einer davon“.
- `FacetFilters` sind die gewählten Facettenwerte. Sie filtern die Treffer, während jede Facette ihr eigenes Feld zählt, als wäre nichts gewählt.
- `Facets`, `Sort` und `Size` (Standard 50).
- `Cursor` stammt aus dem vorigen Ergebnis.
- `Include` nennt die gespeicherten Felder, die zurückkommen; leer gibt nur Ids zurück.

Eine abgelehnte Anfrage wirft eine `SearchIndexException`. An `IsInvalidRequest` erkennst du, ob die Anfrage fehlerhaft war (Wert, Cursor) oder der Index nicht erreichbar ist.

## Tests

`tests/Coworkee.Search.Tests` enthält eine Vertragssuite (`SearchIndexContract`, `IndexGlobalSearchContract`) und führt sie gegen einen Container jeder Suchmaschine aus (Testcontainers). Elasticsearch, OpenSearch und Meilisearch müssen dieselben Anfragen mit denselben Treffern, Facetten und Cursorn beantworten. Kann eine Suchmaschine etwas nicht (Meilisearch und unscharfe Filter), muss sie es mit einer `SearchIndexException` ablehnen; auch das prüft die Suite. Für eine neue Suchmaschine leitest du ihre Tests vom Vertrag ab, und sie müssen bestehen.

## Globale Suche

Mit `services.AddGlobalSearchIndex(alias, s => s.Fields(...))` nimmst du einen Alias in die [globale Suche](../web/global-search.md#suchindex-elasticsearch) auf (Befehlspalette, `/search`, MCP).
