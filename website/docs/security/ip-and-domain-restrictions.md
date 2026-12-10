---
title: "IP and domain restrictions: API keys, anonymous web components and CMS pages"
description: "The shared rules of Coworkee's allowed IP ranges and allowed domains: CIDR syntax for IPv4 and IPv6, the client address behind trusted proxies, what an empty list means, and where the restrictions apply."
---

# IP and domain restrictions

Three things of a Coworkee app can be limited to networks, and CMS pages also to domains:

| Where | Setting | Outside the restriction |
|---|---|---|
| [API keys](api-keys.md#allowed-ip-ranges), personal and publishable | *Allowed IP ranges* of the key | `401`: *This key is not allowed from this address.* |
| [Anonymous web components](../web/web-components.md#web-component-origins) | *Allowed IP ranges* of the setting group *Web components* (`Widgets.AllowedIpRanges`) | `403` with `widgets.address_refused` |
| [CMS pages](../modules/cms.md#allowed-ip-ranges-and-domains) | *Allowed IP ranges* and *Allowed domains* of the page | `404`, and the page leaves the navigation, the header and the footer |

All three read the same rules.

## Ranges

One entry per line (a setting also takes commas), each an address or a range in CIDR notation:

| Entry | Means |
|---|---|
| `203.0.113.7` | this IPv4 address (`/32`) |
| `203.0.113.0/24` | 203.0.113.0 to 203.0.113.255 |
| `2001:db8::1` | this IPv6 address (`/128`) |
| `2001:db8::/32` | every address starting with 2001:db8 |

IPv4 is written in the four-number form only: `10/8`, `10.1`, `010.0.0.0/8` or `0x0A.0.0.0/8` are refused, as is a prefix beyond 32 (IPv4) or 128 (IPv6). Entries are stored canonical (`10.1.2.3/8` becomes `10.0.0.0/8`, IPv6 lower case). An IPv4 address mapped into IPv6 (`::ffff:203.0.113.7`) matches the IPv4 ranges, both ways round. A key or a page holds at most 50 entries per list.

**An empty list restricts nothing.** A restriction exists only once one entry is there. A stored entry that does not read (written into the database by hand) admits nobody, it never fails the request: on a key or a page the other entries still apply; in the setting *Allowed IP ranges* of the web components every anonymous call is refused until the value is fixed, while sign-in and the app's own CORS keep working.

## The client address behind proxies

The address a rule compares is the client's, not the proxy's. Coworkee reads `X-Forwarded-For` only as far as the peers that wrote it are trusted:

1. It starts with the address of the connection.
2. While that address is a trusted proxy, it takes the next entry of `X-Forwarded-For` from the right (`ip`, `ip:port` and `[ipv6]:port` all read).
3. The first address that is not a trusted proxy is the client. When the chain ends, the last address is.

A client's own `X-Forwarded-For` header therefore never decides: an untrusted peer's header is ignored, and a trusted proxy appends the address it saw. The backend for frontend of the web app appends the address it received the request from (the browser, or the ingress in front of it, which has appended the browser's) to the chain before it forwards a request to the API, and it replaces `X-Forwarded-Host`, `X-Forwarded-Proto` and `X-Forwarded-Prefix` with its own values.

The trusted proxies are `Coworkee:ForwardedHeaders:TrustedProxies`:

```json title="appsettings.json"
{ "Coworkee": { "ForwardedHeaders": { "TrustedProxies": [ "10.20.0.0/16" ] } } }
```

Without configuration the defaults apply: loopback (`127.0.0.0/8`, `::1`), the private networks (`10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`, `fc00::/7`) and `100.64.0.0/10`, the range container ingresses use. Configured entries **replace** the defaults, so a list with only your load balancer trusts nothing else. An entry that does not read stops the start of the host.

!!! warning "When the defaults are unsafe"
    The defaults are safe only when every peer in those networks is a proxy that appends to or overwrites `X-Forwarded-For`. When clients can reach the API from a private address directly, a client sends `X-Forwarded-For: <an allowed address>` and is taken at its word: through NAT, a load balancer with source NAT, Docker Desktop or a port mapping through the userland proxy, or Kubernetes with `externalTrafficPolicy: Cluster`. That defeats the allowed IP ranges of keys, CMS pages and anonymous web components and lets a client pick its rate limit budget, sign-in included. Set `Coworkee:ForwardedHeaders:TrustedProxies` to the exact addresses of your proxies there. The defaults stay because a managed ingress such as Azure Container Apps forwards from changing private addresses and appends correctly.

The host a domain rule compares, and the scheme of the app's own origin, come the same way: the leftmost `X-Forwarded-Host` and `X-Forwarded-Proto` (http or https) from a trusted peer, else the request's own. The RFC 7239 `Forwarded` header is not read.

The [rate limits](rate-limiting.md#how-a-request-is-limited) count the same client address.

## Domains

*Allowed domains* of a CMS page are plain host names, one per line (`tracking.example.com`): no scheme, path or port. They are lower-cased and lose a trailing dot; a request matches when its host, without port, equals one of them. An internationalised domain is written in its ASCII form (`xn--…`): browsers send that form, so a name with umlauts never matches. The same holds for the sites of publishable keys and the setting *Web component origins*.

## Domains place, ranges protect

A domain rule decides **where** a page is shown: a page meant for `tracking.example.com` does not appear under the app's main address. It is no secret and no protection, because anyone can send any `Host` header to the server. IP ranges are access control: only callers from those networks get an answer. Combine them when a page must only open on one domain and only from one network.

## Related

- [Web components](../web/web-components.md)
- [API keys](api-keys.md)
- [CMS pages](../modules/cms.md)
- [Rate limiting](rate-limiting.md)
