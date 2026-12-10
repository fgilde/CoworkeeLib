---
title: "IP- und Domain-Beschränkungen: API-Schlüssel, anonyme Web-Komponenten und CMS-Seiten"
description: "Die gemeinsamen Regeln der erlaubten IP-Bereiche und erlaubten Domains in Coworkee: CIDR-Schreibweise für IPv4 und IPv6, die Client-Adresse hinter vertrauenswürdigen Proxys, was eine leere Liste bedeutet und wo die Beschränkungen gelten."
---

# IP- und Domain-Beschränkungen

Drei Dinge einer Coworkee-App lassen sich auf Netze beschränken, CMS-Seiten auch auf Domains:

| Wo | Einstellung | Außerhalb der Beschränkung |
|---|---|---|
| [API-Schlüssel](api-keys.md#erlaubte-ip-bereiche), persönliche und veröffentlichbare | *Erlaubte IP-Bereiche* des Schlüssels | `401`: *This key is not allowed from this address.* |
| [Anonyme Web-Komponenten](../web/web-components.md#herkunft-der-web-komponenten) | *Erlaubte IP-Bereiche* der Einstellungsgruppe *Web-Komponenten* (`Widgets.AllowedIpRanges`) | `403` mit `widgets.address_refused` |
| [CMS-Seiten](../modules/cms.md#erlaubte-ip-bereiche-und-domains) | *Erlaubte IP-Bereiche* und *Erlaubte Domains* der Seite | `404`, und die Seite verschwindet aus Navigation, Kopf- und Fußzeile |

Alle drei lesen dieselben Regeln.

## Bereiche

Ein Eintrag pro Zeile (eine Einstellung nimmt auch Kommas), jeder eine Adresse oder ein Bereich in CIDR-Schreibweise:

| Eintrag | Bedeutet |
|---|---|
| `203.0.113.7` | diese IPv4-Adresse (`/32`) |
| `203.0.113.0/24` | 203.0.113.0 bis 203.0.113.255 |
| `2001:db8::1` | diese IPv6-Adresse (`/128`) |
| `2001:db8::/32` | jede Adresse, die mit 2001:db8 beginnt |

IPv4 wird nur in der Form mit vier Zahlen geschrieben: `10/8`, `10.1`, `010.0.0.0/8` oder `0x0A.0.0.0/8` werden abgelehnt, ebenso ein Präfix über 32 (IPv4) oder 128 (IPv6). Einträge werden kanonisch gespeichert (`10.1.2.3/8` wird `10.0.0.0/8`, IPv6 kleingeschrieben). Eine in IPv6 abgebildete IPv4-Adresse (`::ffff:203.0.113.7`) passt zu den IPv4-Bereichen, in beide Richtungen. Ein Schlüssel oder eine Seite hält höchstens 50 Einträge je Liste.

**Eine leere Liste beschränkt nichts.** Eine Beschränkung gibt es erst ab einem Eintrag. Ein gespeicherter Eintrag, der sich nicht lesen lässt (von Hand in die Datenbank geschrieben), lässt niemanden durch und lässt die Anfrage nie scheitern: Bei einem Schlüssel oder einer Seite gelten die übrigen Einträge weiter; in der Einstellung *Erlaubte IP-Bereiche* der Web-Komponenten wird jeder anonyme Aufruf abgelehnt, bis der Wert korrigiert ist, während Anmeldung und das eigene CORS der App weiter funktionieren.

## Die Client-Adresse hinter Proxys

Die Adresse, die eine Regel vergleicht, ist die des Clients, nicht die des Proxys. Coworkee liest `X-Forwarded-For` nur so weit, wie den Gegenstellen, die es geschrieben haben, vertraut wird:

1. Es beginnt mit der Adresse der Verbindung.
2. Solange diese Adresse ein vertrauenswürdiger Proxy ist, nimmt es den nächsten Eintrag von `X-Forwarded-For` von rechts (`ip`, `ip:port` und `[ipv6]:port` werden gelesen).
3. Die erste Adresse, die kein vertrauenswürdiger Proxy ist, ist der Client. Endet die Kette, ist es die letzte Adresse.

Ein eigener `X-Forwarded-For`-Header des Clients entscheidet also nie: Der Header einer nicht vertrauenswürdigen Gegenstelle wird ignoriert, und ein vertrauenswürdiger Proxy hängt die Adresse an, die er gesehen hat. Das Backend for Frontend der Web-App hängt die Adresse, von der es die Anfrage bekam (der Browser oder der Ingress davor, der die des Browsers schon angehängt hat), an die Kette, bevor es eine Anfrage an die API weiterleitet, und ersetzt `X-Forwarded-Host`, `X-Forwarded-Proto` und `X-Forwarded-Prefix` durch eigene Werte.

Die vertrauenswürdigen Proxys stehen in `Coworkee:ForwardedHeaders:TrustedProxies`:

```json title="appsettings.json"
{ "Coworkee": { "ForwardedHeaders": { "TrustedProxies": [ "10.20.0.0/16" ] } } }
```

Ohne Konfiguration gelten die Standards: Loopback (`127.0.0.0/8`, `::1`), die privaten Netze (`10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`, `fc00::/7`) und `100.64.0.0/10`, der Bereich, den Container-Ingresses nutzen. Konfigurierte Einträge **ersetzen** die Standards, eine Liste nur mit Ihrem Load Balancer vertraut also niemandem sonst. Ein Eintrag, der sich nicht lesen lässt, verhindert den Start des Hosts.

!!! warning "Wann die Standards unsicher sind"
    Die Standards sind nur sicher, wenn jede Gegenstelle in diesen Netzen ein Proxy ist, der `X-Forwarded-For` ergänzt oder überschreibt. Erreichen Clients die API direkt von einer privaten Adresse, sendet ein Client `X-Forwarded-For: <eine erlaubte Adresse>` und wird beim Wort genommen: über NAT, einen Load Balancer mit Source-NAT, Docker Desktop oder eine Port-Weiterleitung über den Userland-Proxy oder Kubernetes mit `externalTrafficPolicy: Cluster`. Das hebelt die erlaubten IP-Bereiche von Schlüsseln, CMS-Seiten und anonymen Web-Komponenten aus und lässt einen Client sein Ratenlimit-Budget wählen, die Anmeldung eingeschlossen. Setzen Sie dort `Coworkee:ForwardedHeaders:TrustedProxies` auf die genauen Adressen Ihrer Proxys. Die Standards bleiben, weil ein verwalteter Ingress wie Azure Container Apps von wechselnden privaten Adressen weiterleitet und richtig ergänzt.

Der Host, den eine Domain-Regel vergleicht, und das Schema der eigenen Herkunft der App kommen auf demselben Weg: das linke `X-Forwarded-Host` und `X-Forwarded-Proto` (http oder https) einer vertrauenswürdigen Gegenstelle, sonst die der Anfrage selbst. Der `Forwarded`-Header nach RFC 7239 wird nicht gelesen.

Die [Ratenlimits](rate-limiting.md#partitionen-und-algorithmen) zählen dieselbe Client-Adresse.

## Domains

*Erlaubte Domains* einer CMS-Seite sind schlichte Hostnamen, einer pro Zeile (`tracking.example.com`): kein Schema, kein Pfad, kein Port. Sie werden kleingeschrieben und verlieren einen Punkt am Ende; eine Anfrage passt, wenn ihr Host ohne Port einem davon gleicht. Eine internationalisierte Domain wird in ihrer ASCII-Form geschrieben (`xn--…`): Browser senden diese Form, ein Name mit Umlauten passt also nie. Dasselbe gilt für die Websites veröffentlichbarer Schlüssel und die Einstellung *Herkunft der Web-Komponenten*.

## Domains platzieren, Bereiche schützen

Eine Domain-Regel entscheidet, **wo** eine Seite erscheint: Eine Seite für `tracking.example.com` taucht unter der Hauptadresse der App nicht auf. Sie ist kein Geheimnis und kein Schutz, denn jeder kann dem Server jeden `Host`-Header schicken. IP-Bereiche sind Zugriffskontrolle: Nur Aufrufer aus diesen Netzen bekommen eine Antwort. Kombinieren Sie beides, wenn eine Seite nur unter einer Domain und nur aus einem Netz aufgehen soll.

## Siehe auch

- [Web-Komponenten](../web/web-components.md)
- [API-Schlüssel](api-keys.md)
- [CMS-Seiten](../modules/cms.md)
- [Rate Limiting](rate-limiting.md)
