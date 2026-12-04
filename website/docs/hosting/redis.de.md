# Skalieren mit Redis

Redis ist optional. Ein Dienst mit einem Connection-String `redis` teilt seinen Zustand darüber mit den anderen Instanzen; ohne ihn bleibt alles im Prozess und funktioniert für eine einzelne Instanz genauso.

| Was | Mit Redis | Ohne |
|---|---|---|
| SignalR | Backplane: Ein Ereignis erreicht die Verbindungen jeder Instanz | die Verbindungen dieser Instanz |
| Anwesenheit | ein Benutzer zählt einmal, egal welche Instanzen Verbindungen halten | pro Instanz |
| Caches für Berechtigungen, Einstellungen, Features und Texte | eine Änderung verwirft die Einträge sofort auf jeder Instanz | andere Instanzen merken es innerhalb der Cache-Lebensdauer |
| Sitzungs-Stamps und Sitzungsänderungen | gemeinsamer Stamp-Cache, Pub/Sub an jede Instanz ([Clients und Sitzungen](../security/clients.md)) | eigene Instanz, die anderen innerhalb einer Minute |
| Topics nach Berechtigungsänderungen | jede Instanz prüft ihre Verbindungen erneut ([Realtime](../modules/realtime.md)) | eigene Instanz |
| Anmeldesitzungen der Web-App | Sitzungsspeicher und Schlüsselring des Cookies in Redis: von den Instanzen geteilt, sie überstehen Neustarts | Speicher und lokaler Schlüsselring |
| Verteilte Sperre | `Coworkee:DistributedLock:Provider = Redis` ([Ereignisse und Sperren](../fundamentals/events.md)) | die Datenbank: ein Postgres-Advisory-Lock, ein SQL-Server-Application-Lock, mit SQLite eine Dateisperre |

## Aspire

Der AppHost gibt jedem Dienst, der `Coworkee.Realtime` referenziert (direkt oder über `Coworkee.Identity`), einen Redis-Container, ebenso der Web-App. Ein eigenes Redis oder keines:

```csharp
builder.AddCoworkeeApp("shop", options =>
{
    // Produktion: ein vorhandenes Redis
    options.UseRedis(builder.AddConnectionString("redis"));

    // oder: eine Instanz pro Dienst, kein Container
    options.WithoutRedis();
});
```

`coworkee new --redis false` erzeugt den AppHost mit `WithoutRedis()`. Mit Redis (Standard) rufen die erzeugten Service-Defaults zusätzlich `AddRedisClient("redis")` aus `Aspire.StackExchange.Redis` auf: Health-Check und Traces für die Verbindung, die die Coworkee-Dienste mitbenutzen.

## Redis Commander und RedisInsight

Zwei Tools schauen in den Redis-Container, beide aus, bis man sie einschaltet:

```csharp
builder.AddCoworkeeApp("shop", options =>
{
    options.UseRedisCommander();  // Schlüssel, Werte und eine Konsole
    options.UseRedisInsight();    // die Oberfläche von Redis: Schlüssel-Browser, Speicheranalyse, Profiler, Workbench
});
```

Sie nutzen Aspires `WithRedisCommander` und `WithRedisInsight` (Images fest, kein `latest`) und kommen nur mit dem Redis-Container, nicht mit `UseRedis(...)` oder `WithoutRedis()`. Jedes nimmt einen Callback für seine Ressource, z. B. `options.UseRedisInsight(insight => insight.WithDataVolume())`; `WithoutRedisCommander()` und `WithoutRedisInsight()` schalten sie wieder aus.

| | Mit Auth-Server | Ohne |
|---|---|---|
| Anmeldung | [oauth2-proxy](https://oauth2-proxy.github.io/oauth2-proxy/) davor (`rediscommander-signin`, `redisinsight-signin`) meldet am Auth-Server der App an; nur Administratoren des System-Mandanten | keine: die Tools haben kein eigenes Login |
| Adresse | der Proxy; das Tool selbst hat keine im Dashboard (kein *Manage*-Link am Redis-Container) oder unter Dienste | das Tool, nur lokal |
| Deployment | der Proxy wird veröffentlicht (Docker Compose `127.0.0.1:8099` und `8100`, Azure ein externer Ingress), das Tool bleibt im Container-Netz; `coworkee deploy --without rediscommander` (oder `redisinsight`) lässt es weg | bleibt weg (Aspires eigene Regel) |

Beide stehen unter Dienste und sind auf der Karte Cache des [Systemstatus](../features/blazor-ui.md#systemstatus) verlinkt, neben WebDataStudio, das Redis ebenfalls öffnet, wenn beide im AppHost sind (Verbindung `REDIS`).

`coworkee new --redis-commander --redis-insight` (Template-Optionen `redisCommander` und `redisInsight`, mit `redis`) oder `coworkee add redisCommander` in einer bestehenden App schreiben die Aufrufe. Wer Aspires `redis.WithRedisInsight()` selbst über `ConfigureRedis` aufruft, bekommt das nackte Tool ohne Anmeldung, nur für lokale Läufe geeignet.

![Redis Commander nach der Anmeldung am Auth-Server: die Schlüssel der App nach Präfix](../assets/screenshots/rediscommander-light.webp){ .shot loading=lazy }

![RedisInsight nach der Anmeldung am Auth-Server](../assets/screenshots/redisinsight-signed-in-light.webp)

## Wie es funktioniert

- **Caches.** HybridCache hält die Caches mit Tags (Berechtigungen, Einstellungen, Features, Texte, gecachte Abfragen) in jeder Instanz, weil ein Entfernen per Tag eine zweite Ebene, die andere Instanzen lesen, nicht erreicht. Jedes Entfernen per Schlüssel oder Tag geht zusätzlich auf den Kanal `coworkee:cache-invalidation`; die anderen Instanzen verwerfen dieselben Einträge aus ihrem lokalen Cache.
- **Anwesenheit.** Jede Instanz schreibt die Benutzer, für die sie Verbindungen hält, in einen eigenen Hash `coworkee:presence:<instanz>`, der nach 30 Sekunden abläuft, wenn die Instanz ihn nicht erneut schreibt (alle 10 Sekunden). Ein Benutzer, der sich verbindet, wird nur gemeldet, wenn keine andere Instanz ihn online hat; ein Benutzer, der geht, wird nur offline gemeldet, wenn keine andere Instanz noch eine Verbindung hält. Die Benutzer einer abgestürzten Instanz fallen mit ihrem Hash heraus.
- **Web-App.** Die Data-Protection-Schlüssel des Sitzungs-Cookies liegen unter `coworkee:bff:data-protection`, sodass jede Instanz ein Cookie liest, das eine andere geschrieben hat.

Ein Redis, das nicht antwortet, ist nicht fatal: Die Dienste protokollieren eine Warnung und arbeiten mit dem, was sie lokal wissen. Einem Redis, das erst nach dem Start des Dienstes antwortet (Container Apps und Kubernetes starten beide nebeneinander), treten sie bei, sobald es antwortet: Die Verbindung versucht es weiter und legt die inzwischen angeforderten Abonnements dann an.

## Deployments

| Ziel | Redis | Replikate der Dienste |
|---|---|---|
| Lokal (`coworkee run`) | Container des AppHosts | eines pro Dienst |
| Docker Compose (`coworkee deploy compose`) | Container `redis` | eines pro Dienst |
| Kubernetes (`coworkee deploy k8s`) | Container `redis` | eines pro Dienst; mehr sind hinter Redis in Ordnung |
| Azure Container Apps (`coworkee deploy azure`) | Container-App `redis` (ein Replikat, Volume auf Azure Files) | skalieren unter Last (Standard von Container Apps, bis zu 10) hinter Redis, mit Sticky Sessions; **eines** ohne Redis |

Ohne Redis (`options.WithoutRedis()`) hielte ein zweites Replikat eigene Hub-Verbindungen, Caches und Anmeldesitzungen: Ein Ereignis erreichte nur die Clients des eigenen Replikats. Auf Container Apps läuft dann jeder Dienst als ein Replikat; auf Kubernetes bleibt es bei einem Replikat pro Dienst.

Der Blazor-Client öffnet die Hub-Verbindung als WebSocket ohne Negotiate-Anfrage und braucht deshalb keine Sticky Sessions. Ein Client, der aushandelt (`@coworkee/client`, sein Ausweichen auf Server-Sent Events oder Long Polling, wo ein Proxy WebSockets sperrt, ein eigenes Frontend), schickt die Negotiate-Anfrage und dann die Verbindung, und beide müssen dasselbe Replikat erreichen: Auf Container Apps bekommen die Dienste hinter Redis die Sticky Sessions des Ingress (ein Affinitäts-Cookie, es geht auch durch den Forwarder der Web-App); auf Kubernetes gibst du dem Ingress Session-Affinität, wenn mehr als ein Replikat läuft. Ein eigener Proxy vor der Web-App reicht das Upgrade durch (Header `Upgrade`/`Connection`) und hält ruhende Verbindungen länger offen als die 15 Sekunden zwischen den Pings von SignalR.

Ein anderes Redis, z. B. Azure Cache for Redis, statt des Containers:

```csharp
builder.AddCoworkeeApp("shop", options =>
{
    // ConnectionStrings:redis des AppHosts, z. B. "myapp.redis.cache.windows.net:6380,ssl=true,password=..."
    options.UseRedis(builder.AddConnectionString("redis"));
});
```

!!! note "Grenzen"
    Die Anwesenheitsabfrage liest den Hash jeder Instanz; für eine Handvoll Instanzen ist das in Ordnung. Benutzer einer abgestürzten Instanz verschwinden aus der Anwesenheitsliste, ein Offline-Ereignis wird für sie aber nicht gesendet.
