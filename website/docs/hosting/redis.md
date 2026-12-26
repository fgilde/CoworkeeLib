# Scaling out with Redis

Redis is optional. A service that has a `redis` connection string shares its state with the other instances through it; without one, everything stays in the process and works the same for a single instance.

| What | With Redis | Without |
|---|---|---|
| SignalR | backplane: an event reaches the connections of every instance | the connections of this instance |
| Presence | a user counts once, whichever instances hold connections | per instance |
| Permission, setting, feature and text caches | a change drops the entries on every instance at once | other instances notice within the cache lifetime |
| Session stamps and session changes | shared stamp cache, pub/sub to every instance ([Clients and sessions](../security/clients.md)) | own instance, the others within a minute |
| Topics after permission changes | every instance checks its connections again ([Realtime](../modules/realtime.md)) | own instance |
| Sign-in sessions of the web app | session store and the key ring of the cookie in Redis: shared by the instances, they survive restarts | memory and the local key ring |
| Distributed lock | `Coworkee:DistributedLock:Provider = Redis` ([Events and locks](../fundamentals/events.md)) | the database: a Postgres advisory lock, a SQL Server application lock, a file lock with SQLite |

## Aspire

The app host gives every service that references `Coworkee.Realtime` (directly or through `Coworkee.Identity`) a Redis container, and the web app as well. You can also use your own Redis, or none:

```csharp
builder.AddCoworkeeApp("shop", options =>
{
    // production: an existing Redis
    options.UseRedis(builder.AddConnectionString("redis"));

    // or: one instance per service, no container
    options.WithoutRedis();
});
```

`coworkee new --redis false` generates the app host with `WithoutRedis()`. With Redis (the default), the generated service defaults also call `AddRedisClient("redis")` from `Aspire.StackExchange.Redis`: a health check and traces for the connection, which the Coworkee services reuse.

## Redis Commander and RedisInsight

You can look into the Redis container with two tools. Both are off unless you switch them on:

```csharp
builder.AddCoworkeeApp("shop", options =>
{
    options.UseRedisCommander();  // keys, values and a console
    options.UseRedisInsight();    // Redis' own UI: key browser, memory analysis, profiler, workbench
});
```

They use Aspire's `WithRedisCommander` and `WithRedisInsight` (images pinned, no `latest`). They are only available with the Redis container, not with `UseRedis(...)` or `WithoutRedis()`. Each takes a callback for its resource, e.g. `options.UseRedisInsight(insight => insight.WithDataVolume())`; `WithoutRedisCommander()` and `WithoutRedisInsight()` switch them off again.

| | With an auth server | Without |
|---|---|---|
| Sign-in | [oauth2-proxy](https://oauth2-proxy.github.io/oauth2-proxy/) in front (`rediscommander-signin`, `redisinsight-signin`) signs in at the app's auth server; administrators of the system tenant only | none: the tools have no login of their own |
| Address | the proxy; the tool itself has none in the dashboard (no *Manage* link on the Redis container) or under Services | the tool, local runs only |
| Deployment | the proxy is published (Docker Compose `127.0.0.1:8099` and `8100`, Azure an external ingress), the tool stays on the container network; `coworkee deploy --without rediscommander` (or `redisinsight`) leaves it out | left out (Aspire's own rule) |

Both are listed under Services and linked on the cache card of the [System status](../features/blazor-ui.md#system-status). WebDataStudio is linked there too: it also opens Redis when both are in the app host (connection `REDIS`).

`coworkee new --redis-commander --redis-insight` (template options `redisCommander` and `redisInsight`, with `redis`) or `coworkee add redisCommander` in an existing app write the calls. If you call Aspire's `redis.WithRedisInsight()` yourself through `ConfigureRedis`, you get the plain tool without the sign-in, which is fine for a local run only.

![Redis Commander after the sign-in at the auth server: the keys of the app by prefix](../assets/screenshots/rediscommander-light.webp){ .shot loading=lazy }

![RedisInsight after the sign-in at the auth server](../assets/screenshots/redisinsight-signed-in-light.webp)

## How it works

- **Caches.** HybridCache keeps the tagged caches (permissions, settings, features, texts, cached queries) in each instance, because a removal by tag does not reach a shared second level that other instances read. Every removal by key or tag also goes out on the channel `coworkee:cache-invalidation`; the other instances drop the same entries from their local cache.
- **Presence.** Each instance writes the users it holds connections for into its own hash `coworkee:presence:<instance>`, which expires after 30 seconds unless the instance writes it again (every 10 seconds). A user who connects is announced only when no other instance has them online; a user who leaves is announced offline only when no other instance still holds a connection. The users of a crashed instance disappear when its hash expires.
- **Web app.** The data protection keys of the session cookie are kept under `coworkee:bff:data-protection`, so any instance reads a cookie another one wrote.

If Redis does not answer, the services keep running: they log a warning and fall back to what they know locally. Redis may also answer only after the service has started (Container Apps and Kubernetes start them side by side). The connection then keeps trying, and once Redis answers, the service makes the subscriptions requested in the meantime.

## Deployments

| Target | Redis | Replicas of the services |
|---|---|---|
| Local (`coworkee run`) | container of the app host | one per service |
| Docker Compose (`coworkee deploy compose`) | container `redis` | one per service |
| Kubernetes (`coworkee deploy k8s`) | container `redis` | one per service; more are fine behind Redis |
| Azure Container Apps (`coworkee deploy azure`) | container app `redis` (one replica, volume on Azure Files) | scale out under load (Container Apps' default, up to 10) behind Redis, with sticky sessions; **one** without Redis |

Without Redis (`options.WithoutRedis()`) a second replica would have its own hub connections, caches and sign-in sessions, and an event would only reach the clients of its own replica. So on Container Apps every service then runs as one replica; on Kubernetes keep one replica per service.

The Blazor client opens the hub connection as a WebSocket without a negotiate request, so it needs no sticky sessions.

Other clients do negotiate: `@coworkee/client`, its fallback to server-sent events or long polling where a proxy blocks WebSockets, or a frontend of your own. They send the negotiate request first and then open the connection, and both must reach the same replica. On Container Apps the services behind Redis get the ingress' sticky sessions (an affinity cookie, which passes through the web app's forwarder too). On Kubernetes give the ingress session affinity when you run more than one replica.

If you put a proxy of your own in front of the web app, it has to pass the upgrade on (`Upgrade`/`Connection` headers) and keep idle connections open longer than the 15 seconds between SignalR's pings.

To use another Redis instead of the container, e.g. Azure Cache for Redis:

```csharp
builder.AddCoworkeeApp("shop", options =>
{
    // ConnectionStrings:redis of the app host, e.g. "myapp.redis.cache.windows.net:6380,ssl=true,password=..."
    options.UseRedis(builder.AddConnectionString("redis"));
});
```

!!! note "Limits"
    The presence query reads the hash of every instance; that is fine for a handful of instances. Users of a crashed instance turn offline in the presence list, but no offline event is sent for them.
