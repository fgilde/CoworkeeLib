---
title: "IP and domain restrictions: API keys, anonymous web components and CMS pages"
description: "The shared rules of Coworkee's allowed IP ranges and allowed domains: CIDR syntax for IPv4 and IPv6, the client address behind trusted proxies, what an empty list means, and where the restrictions apply."
---

# IP and domain restrictions

In a Coworkee app you can limit three things to networks, and CMS pages also to domains:

| Where | Setting | Outside the restriction |
|---|---|---|
| [API keys](api-keys.md#allowed-ip-ranges), personal and publishable | *Allowed IP ranges* of the key | `401`: *This key is not allowed from this address.* |
| [Anonymous web components](../web/web-components.md#web-component-origins) | *Allowed IP ranges* of the setting group *Web components* (`Widgets.AllowedIpRanges`) | `403` with `widgets.address_refused` |
| [CMS pages](../modules/cms.md#allowed-ip-ranges-and-domains) | *Allowed IP ranges* and *Allowed domains* of the page | `404`, and the page leaves the navigation, the header and the footer |

The same rules apply to all three.

## Ranges

One entry per line (in a setting you can also separate them with commas). An entry is an address or a range in CIDR notation:

| Entry | Means |
|---|---|
| `203.0.113.7` | this IPv4 address (`/32`) |
| `203.0.113.0/24` | 203.0.113.0 to 203.0.113.255 |
| `2001:db8::1` | this IPv6 address (`/128`) |
| `2001:db8::/32` | every address starting with 2001:db8 |

IPv4 is written in the four-number form only: `10/8`, `10.1`, `010.0.0.0/8` or `0x0A.0.0.0/8` are refused, as is a prefix beyond 32 (IPv4) or 128 (IPv6). Entries are stored in canonical form (`10.1.2.3/8` becomes `10.0.0.0/8`, IPv6 lower case). An IPv4 address mapped into IPv6 (`::ffff:203.0.113.7`) matches the IPv4 ranges, and the other way round. A key or a page can have at most 50 entries per list.

**An empty list restricts nothing.** A restriction exists only once the list has an entry. A stored entry that cannot be read (written into the database by hand) admits nobody, but it never makes the request fail:

- On a key or a page the other entries still apply.
- In the setting *Allowed IP ranges* of the web components, every anonymous call is refused until the value is fixed. Sign-in and the app's own CORS keep working.

## The client address behind proxies

A rule compares the address of the client, not that of the proxy. Coworkee reads `X-Forwarded-For` only as far as it trusts the peers that wrote it:

1. It starts with the address of the connection.
2. While that address is a trusted proxy, it takes the next entry of `X-Forwarded-For` from the right (`ip`, `ip:port` and `[ipv6]:port` can all be read).
3. The first address that is not a trusted proxy is the client. If the chain ends before that, the client is the last address.

This means a client cannot decide the result with an `X-Forwarded-For` header of its own: the header of an untrusted peer is ignored, and a trusted proxy appends the address it saw.

Before the backend for frontend of the web app forwards a request to the API, it appends the address it received the request from to the chain. That is the browser, or the ingress in front of it, which has already appended the browser's address. It also replaces `X-Forwarded-Host`, `X-Forwarded-Proto` and `X-Forwarded-Prefix` with its own values.

You set the trusted proxies in `Coworkee:ForwardedHeaders:TrustedProxies`:

```json title="appsettings.json"
{ "Coworkee": { "ForwardedHeaders": { "TrustedProxies": [ "10.20.0.0/16" ] } } }
```

Without configuration the defaults apply: loopback (`127.0.0.0/8`, `::1`), the private networks (`10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`, `fc00::/7`) and `100.64.0.0/10`, the range that container ingresses use. Configured entries **replace** the defaults, so a list with only your load balancer trusts nothing else. If an entry cannot be read, the host does not start.

!!! warning "When the defaults are unsafe"
    The defaults are safe only when every peer in those networks is a proxy that appends to or overwrites `X-Forwarded-For`. If clients can reach the API directly from a private address, a client can send `X-Forwarded-For: <an allowed address>` and Coworkee believes it. This happens through NAT, a load balancer with source NAT, Docker Desktop or a port mapping through the userland proxy, or Kubernetes with `externalTrafficPolicy: Cluster`. It defeats the allowed IP ranges of keys, CMS pages and anonymous web components, and it lets a client pick its rate limit budget, sign-in included.

    In these cases, set `Coworkee:ForwardedHeaders:TrustedProxies` to the exact addresses of your proxies. The defaults are the way they are because a managed ingress such as Azure Container Apps forwards from changing private addresses and appends correctly.

The host for a domain rule and the scheme of the app's own origin are determined in the same way: Coworkee takes the leftmost `X-Forwarded-Host` and `X-Forwarded-Proto` (http or https) from a trusted peer, otherwise those of the request itself. The RFC 7239 `Forwarded` header is not read.

The [rate limits](rate-limiting.md#how-a-request-is-limited) use the same client address.

## Domains

*Allowed domains* of a CMS page are plain host names, one per line (`tracking.example.com`), without scheme, path or port. They are converted to lower case, and a trailing dot is removed. A request matches when its host, without the port, equals one of them.

Write an internationalised domain in its ASCII form (`xn--…`). Browsers send that form, so a name with umlauts never matches. The same applies to the sites of publishable keys and the setting *Web component origins*.

## Domain rules are not access control

A domain rule decides **where** a page is shown: a page meant for `tracking.example.com` does not appear under the app's main address. This neither hides nor protects the page, because anyone can send any `Host` header to the server. IP ranges are access control: only callers from those networks get an answer. Combine the two when a page must only open on one domain and only from one network.

## Related

- [Web components](../web/web-components.md)
- [API keys](api-keys.md)
- [CMS pages](../modules/cms.md)
- [Rate limiting](rate-limiting.md)
