---
title: "IP- und Domain-Beschränkungen: API-Schlüssel, anonyme Web-Komponenten und CMS-Seiten"
description: "Die gemeinsamen Regeln der erlaubten IP-Bereiche und erlaubten Domains in Coworkee: CIDR-Schreibweise für IPv4 und IPv6, die Client-Adresse hinter vertrauenswürdigen Proxys, was eine leere Liste bedeutet und wo die Beschränkungen gelten."
---

# IP- und Domain-Beschränkungen

In einer Coworkee-App kannst du drei Dinge auf Netze beschränken, CMS-Seiten auch auf Domains:

| Wo | Einstellung | Außerhalb der Beschränkung |
|---|---|---|
| [API-Schlüssel](api-keys.md#erlaubte-ip-bereiche), persönliche und veröffentlichbare | *Erlaubte IP-Bereiche* des Schlüssels | `401`: *This key is not allowed from this address.* |
| [Anonyme Web-Komponenten](../web/web-components.md#herkunft-der-web-komponenten) | *Erlaubte IP-Bereiche* der Einstellungsgruppe *Web-Komponenten* (`Widgets.AllowedIpRanges`) | `403` mit `widgets.address_refused` |
| [CMS-Seiten](../modules/cms.md#erlaubte-ip-bereiche-und-domains) | *Erlaubte IP-Bereiche* und *Erlaubte Domains* der Seite | `404`, und die Seite verschwindet aus Navigation, Kopf- und Fußzeile |

Für alle drei gelten dieselben Regeln.

## Bereiche

Ein Eintrag pro Zeile (in einer Einstellung kannst du auch mit Kommas trennen). Ein Eintrag ist eine Adresse oder ein Bereich in CIDR-Schreibweise:

| Eintrag | Bedeutet |
|---|---|
| `203.0.113.7` | diese IPv4-Adresse (`/32`) |
| `203.0.113.0/24` | 203.0.113.0 bis 203.0.113.255 |
| `2001:db8::1` | diese IPv6-Adresse (`/128`) |
| `2001:db8::/32` | jede Adresse, die mit 2001:db8 beginnt |

IPv4 wird nur in der Form mit vier Zahlen geschrieben: `10/8`, `10.1`, `010.0.0.0/8` oder `0x0A.0.0.0/8` werden abgelehnt, ebenso ein Präfix über 32 (IPv4) oder 128 (IPv6). Einträge werden in kanonischer Form gespeichert (aus `10.1.2.3/8` wird `10.0.0.0/8`, IPv6 wird kleingeschrieben). Eine in IPv6 abgebildete IPv4-Adresse (`::ffff:203.0.113.7`) passt zu den IPv4-Bereichen und umgekehrt. Ein Schlüssel oder eine Seite kann höchstens 50 Einträge je Liste haben.

**Eine leere Liste beschränkt nichts.** Eine Beschränkung gibt es erst ab einem Eintrag. Ein gespeicherter Eintrag, der sich nicht lesen lässt (von Hand in die Datenbank geschrieben), lässt niemanden durch, führt aber nie zu einem Fehler in der Anfrage:

- Bei einem Schlüssel oder einer Seite gelten die übrigen Einträge weiter.
- In der Einstellung *Erlaubte IP-Bereiche* der Web-Komponenten wird jeder anonyme Aufruf abgelehnt, bis der Wert korrigiert ist. Die Anmeldung und das eigene CORS der App funktionieren weiter.

## Die Client-Adresse hinter Proxys

Eine Regel vergleicht die Adresse des Clients, nicht die des Proxys. Coworkee liest `X-Forwarded-For` nur so weit, wie es den Gegenstellen vertraut, die den Header geschrieben haben:

1. Coworkee beginnt mit der Adresse der Verbindung.
2. Solange diese Adresse ein vertrauenswürdiger Proxy ist, nimmt es den nächsten Eintrag von `X-Forwarded-For` von rechts (lesbar sind `ip`, `ip:port` und `[ipv6]:port`).
3. Die erste Adresse, die kein vertrauenswürdiger Proxy ist, ist der Client. Endet die Kette vorher, ist der Client die letzte Adresse.

Ein Client kann das Ergebnis also nicht mit einem eigenen `X-Forwarded-For`-Header bestimmen: Der Header einer nicht vertrauenswürdigen Gegenstelle wird ignoriert, und ein vertrauenswürdiger Proxy hängt die Adresse an, die er gesehen hat.

Bevor das Backend for Frontend der Web-App eine Anfrage an die API weiterleitet, hängt es die Adresse an die Kette, von der es die Anfrage bekommen hat. Das ist der Browser oder der Ingress davor, der die Adresse des Browsers schon angehängt hat. Außerdem ersetzt es `X-Forwarded-Host`, `X-Forwarded-Proto` und `X-Forwarded-Prefix` durch eigene Werte.

Die vertrauenswürdigen Proxys trägst du in `Coworkee:ForwardedHeaders:TrustedProxies` ein:

```json title="appsettings.json"
{ "Coworkee": { "ForwardedHeaders": { "TrustedProxies": [ "10.20.0.0/16" ] } } }
```

Ohne Konfiguration gelten die Standards: Loopback (`127.0.0.0/8`, `::1`), die privaten Netze (`10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`, `fc00::/7`) und `100.64.0.0/10`, der Bereich, den Container-Ingresses nutzen. Konfigurierte Einträge **ersetzen** die Standards, mit einer Liste, die nur deinen Load Balancer enthält, wird also niemandem sonst vertraut. Lässt sich ein Eintrag nicht lesen, startet der Host nicht.

!!! warning "Wann die Standards unsicher sind"
    Die Standards sind nur sicher, wenn jede Gegenstelle in diesen Netzen ein Proxy ist, der `X-Forwarded-For` ergänzt oder überschreibt. Können Clients die API direkt von einer privaten Adresse erreichen, kann ein Client `X-Forwarded-For: <eine erlaubte Adresse>` senden, und Coworkee glaubt ihm. Das passiert über NAT, einen Load Balancer mit Source-NAT, Docker Desktop oder eine Port-Weiterleitung über den Userland-Proxy oder Kubernetes mit `externalTrafficPolicy: Cluster`. Damit sind die erlaubten IP-Bereiche von Schlüsseln, CMS-Seiten und anonymen Web-Komponenten ausgehebelt, und ein Client kann sich sein Ratenlimit-Budget aussuchen, auch bei der Anmeldung.

    Setz `Coworkee:ForwardedHeaders:TrustedProxies` in diesen Fällen auf die genauen Adressen deiner Proxys. Die Standards sind so gewählt, weil ein verwalteter Ingress wie Azure Container Apps von wechselnden privaten Adressen weiterleitet und die Adresse richtig anhängt.

Der Host für eine Domain-Regel und das Schema der eigenen Herkunft der App werden genauso ermittelt: Coworkee nimmt den am weitesten links stehenden Wert von `X-Forwarded-Host` und `X-Forwarded-Proto` (http oder https) einer vertrauenswürdigen Gegenstelle, sonst die Werte der Anfrage selbst. Der `Forwarded`-Header nach RFC 7239 wird nicht gelesen.

Die [Ratenlimits](rate-limiting.md#partitionen-und-algorithmen) verwenden dieselbe Client-Adresse.

## Domains

*Erlaubte Domains* einer CMS-Seite sind einfache Hostnamen, einer pro Zeile (`tracking.example.com`), ohne Schema, Pfad und Port. Sie werden in Kleinbuchstaben umgewandelt, und ein Punkt am Ende wird entfernt. Eine Anfrage passt, wenn ihr Host ohne Port mit einem davon übereinstimmt.

Eine internationalisierte Domain schreibst du in ihrer ASCII-Form (`xn--…`). Browser senden diese Form, ein Name mit Umlauten passt also nie. Dasselbe gilt für die Websites veröffentlichbarer Schlüssel und die Einstellung *Herkunft der Web-Komponenten*.

## Domain-Regeln sind kein Zugriffsschutz

Eine Domain-Regel entscheidet, **wo** eine Seite erscheint: Eine Seite für `tracking.example.com` taucht unter der Hauptadresse der App nicht auf. Das hält die Seite weder geheim, noch schützt es sie, denn jeder kann dem Server jeden `Host`-Header schicken. IP-Bereiche sind Zugriffskontrolle: Nur Aufrufer aus diesen Netzen bekommen eine Antwort. Kombinier beides, wenn eine Seite nur unter einer Domain und nur aus einem Netz erreichbar sein soll.

## Siehe auch

- [Web-Komponenten](../web/web-components.md)
- [API-Schlüssel](api-keys.md)
- [CMS-Seiten](../modules/cms.md)
- [Rate Limiting](rate-limiting.md)
