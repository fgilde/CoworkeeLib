# Skalieren mit Redis

Redis ist optional. Ein Dienst mit einem Connection-String `redis` teilt seinen Zustand darüber mit den anderen Instanzen; ohne ihn bleibt alles im Prozess und funktioniert für eine einzelne Instanz genauso.

| Was | Mit Redis | Ohne |
|---|---|---|
| SignalR | Backplane: Ein Ereignis erreicht die Verbindungen jeder Instanz | die Verbindungen dieser Instanz |
| Anwesenheit | ein Benutzer zählt einmal, egal auf welchen Instanzen er Verbindungen hat | pro Instanz |
| Caches für Berechtigungen, Einstellungen, Features und Texte | eine Änderung verwirft die Einträge sofort auf jeder Instanz | andere Instanzen merken es innerhalb der Cache-Lebensdauer |
| Sitzungs-Stamps und Sitzungsänderungen | gemeinsamer Stamp-Cache, Pub/Sub an jede Instanz ([Clients und Sitzungen](../security/clients.md)) | eigene Instanz, die anderen innerhalb einer Minute |
| Topics nach Berechtigungsänderungen | jede Instanz prüft ihre Verbindungen erneut ([Realtime](../modules/realtime.md)) | eigene Instanz |
| Anmeldesitzungen der Web-App | Sitzungsspeicher und Schlüsselring des Cookies in Redis: von den Instanzen geteilt, sie überstehen Neustarts | Speicher und lokaler Schlüsselring |
| Verteilte Sperre | `Coworkee:DistributedLock:Provider = Redis` ([Ereignisse und Sperren](../fundamentals/events.md)) | die Datenbank: ein Postgres-Advisory-Lock, ein SQL-Server-Application-Lock, mit SQLite eine Dateisperre |

## Aspire

Der AppHost gibt jedem Dienst, der `Coworkee.Realtime` referenziert (direkt oder über `Coworkee.Identity`), einen Redis-Container, ebenso der Web-App. Du kannst auch ein eigenes Redis verwenden oder keines:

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

Mit zwei Tools kannst du in den Redis-Container schauen. Beide sind aus, bis du sie einschaltest:

```csharp
builder.AddCoworkeeApp("shop", options =>
{
    options.UseRedisCommander();  // Schlüssel, Werte und eine Konsole
    options.UseRedisInsight();    // die Oberfläche von Redis: Schlüssel-Browser, Speicheranalyse, Profiler, Workbench
});
```

Sie nutzen Aspires `WithRedisCommander` und `WithRedisInsight` (feste Images, kein `latest`). Es gibt sie nur mit dem Redis-Container, nicht mit `UseRedis(...)` oder `WithoutRedis()`. Beide akzeptieren einen Callback für ihre Ressource, z. B. `options.UseRedisInsight(insight => insight.WithDataVolume())`; `WithoutRedisCommander()` und `WithoutRedisInsight()` schalten sie wieder aus.

| | Mit Auth-Server | Ohne |
|---|---|---|
| Anmeldung | [oauth2-proxy](https://oauth2-proxy.github.io/oauth2-proxy/) davor (`rediscommander-signin`, `redisinsight-signin`) meldet dich am Auth-Server der App an; nur Administratoren des System-Mandanten | keine: Die Tools haben keine eigene Anmeldung |
| Adresse | der Proxy; das Tool selbst hat keine im Dashboard (kein *Manage*-Link am Redis-Container) oder unter Dienste | das Tool, nur lokal |
| Deployment | der Proxy wird veröffentlicht (Docker Compose `127.0.0.1:8099` und `8100`, Azure ein externer Ingress), das Tool bleibt im Container-Netz; `coworkee deploy --without rediscommander` (oder `redisinsight`) lässt es weg | bleibt weg (Aspires eigene Regel) |

Beide stehen unter Dienste und sind auf der Karte Cache des [Systemstatus](../features/blazor-ui.md#systemstatus) verlinkt. Dort ist auch WebDataStudio verlinkt, das Redis ebenfalls öffnet, wenn beide im AppHost sind (Verbindung `REDIS`).

`coworkee new --redis-commander --redis-insight` (Template-Optionen `redisCommander` und `redisInsight`, mit `redis`) oder `coworkee add redisCommander` in einer bestehenden App schreiben die Aufrufe. Rufst du Aspires `redis.WithRedisInsight()` selbst über `ConfigureRedis` auf, bekommst du das Tool ohne Anmeldung, was nur für lokale Läufe geeignet ist.

![Redis Commander nach der Anmeldung am Auth-Server: die Schlüssel der App nach Präfix](../assets/screenshots/rediscommander-light.webp){ .shot loading=lazy }

![RedisInsight nach der Anmeldung am Auth-Server](../assets/screenshots/redisinsight-signed-in-light.webp)

## Wie es funktioniert

- **Caches.** HybridCache hält die Caches mit Tags (Berechtigungen, Einstellungen, Features, Texte, gecachte Abfragen) in jeder Instanz, weil das Entfernen per Tag eine gemeinsame zweite Ebene, die andere Instanzen lesen, nicht erreicht. Jedes Entfernen per Schlüssel oder Tag wird zusätzlich auf dem Kanal `coworkee:cache-invalidation` gemeldet; die anderen Instanzen verwerfen dieselben Einträge aus ihrem lokalen Cache.
- **Anwesenheit.** Jede Instanz schreibt die Benutzer, für die sie Verbindungen hält, in einen eigenen Hash `coworkee:presence:<instanz>`, der nach 30 Sekunden abläuft, wenn die Instanz ihn nicht erneut schreibt (alle 10 Sekunden). Verbindet sich ein Benutzer, wird er nur dann als online gemeldet, wenn ihn noch keine andere Instanz online führt. Geht er, wird er nur dann als offline gemeldet, wenn keine andere Instanz noch eine Verbindung zu ihm hat. Die Benutzer einer abgestürzten Instanz verschwinden, sobald deren Hash abläuft.
- **Web-App.** Die Data-Protection-Schlüssel des Sitzungs-Cookies liegen unter `coworkee:bff:data-protection`, sodass jede Instanz ein Cookie liest, das eine andere geschrieben hat.

Antwortet Redis nicht, laufen die Dienste weiter: Sie protokollieren eine Warnung und arbeiten mit dem, was sie lokal wissen. Redis kann auch erst nach dem Start des Dienstes antworten (Container Apps und Kubernetes starten beide nebeneinander). Die Verbindung versucht es dann weiter, und sobald Redis antwortet, legt der Dienst die inzwischen angeforderten Abonnements an.

## Deployments

| Ziel | Redis | Replikate der Dienste |
|---|---|---|
| Lokal (`coworkee run`) | Container des AppHosts | eines pro Dienst |
| Docker Compose (`coworkee deploy compose`) | Container `redis` | eines pro Dienst |
| Kubernetes (`coworkee deploy k8s`) | Container `redis` | eines pro Dienst; mehr sind hinter Redis in Ordnung |
| Azure Container Apps (`coworkee deploy azure`) | Container-App `redis` (ein Replikat, Volume auf Azure Files) | unter Last mehr (Standard von Container Apps, bis zu 10) hinter Redis, mit Sticky Sessions; **eines** ohne Redis |

Ohne Redis (`options.WithoutRedis()`) hätte ein zweites Replikat eigene Hub-Verbindungen, Caches und Anmeldesitzungen, und ein Ereignis würde nur die Clients des eigenen Replikats erreichen. Auf Container Apps läuft dann deshalb jeder Dienst als ein Replikat; auf Kubernetes lass es bei einem Replikat pro Dienst.

Der Blazor-Client öffnet die Hub-Verbindung als WebSocket ohne Negotiate-Anfrage und braucht deshalb keine Sticky Sessions.

Andere Clients senden eine: `@coworkee/client`, sein Ausweichen auf Server-Sent Events oder Long Polling, wo ein Proxy WebSockets sperrt, oder ein eigenes Frontend. Sie schicken zuerst die Negotiate-Anfrage und öffnen dann die Verbindung, und beide müssen dasselbe Replikat erreichen. Auf Container Apps bekommen die Dienste hinter Redis die Sticky Sessions des Ingress (ein Affinitäts-Cookie, das auch durch den Forwarder der Web-App geht). Auf Kubernetes gibst du dem Ingress Session-Affinität, wenn mehr als ein Replikat läuft.

Betreibst du einen eigenen Proxy vor der Web-App, muss er das Upgrade durchreichen (Header `Upgrade`/`Connection`) und ruhende Verbindungen länger offen halten als die 15 Sekunden zwischen den Pings von SignalR.

So verwendest du statt des Containers ein anderes Redis, z. B. Azure Cache for Redis:

```csharp
builder.AddCoworkeeApp("shop", options =>
{
    // ConnectionStrings:redis des AppHosts, z. B. "myapp.redis.cache.windows.net:6380,ssl=true,password=..."
    options.UseRedis(builder.AddConnectionString("redis"));
});
```

!!! note "Grenzen"
    Die Anwesenheitsabfrage liest den Hash jeder Instanz; für eine Handvoll Instanzen ist das in Ordnung. Benutzer einer abgestürzten Instanz verschwinden aus der Anwesenheitsliste, ein Offline-Ereignis wird für sie aber nicht gesendet.
