# API-Schlüssel

Persönliche API-Schlüssel lassen Skripte und KI-Clients als ihr Benutzer mit der App arbeiten; [veröffentlichbare Schlüssel](#veroffentlichbare-schlussel) lassen Seiten fremder Websites ihre Web-Komponenten zeigen. Persönliche Schlüssel erreichen die REST-Endpunkte, OData, dem Realtime-Hub und dem [MCP-Server](../modules/mcp.md). Ein Schlüssel handelt höchstens mit den Berechtigungen seines Benutzers und nur mit denen, die er bekommen hat.

## Einen Schlüssel anlegen

Benutzer mit `ApiKeys.Create` öffnen *Mein Profil › API-Schlüssel* (`/profile/api-keys`) und legen einen Schlüssel an mit

- einem Namen und optional einer Beschreibung, z. B. *Claude Desktop auf meinem Laptop*,
- einer Laufzeit von 7 bis 365 Tagen (die API nimmt höchstens 366),
- den Berechtigungen des Schlüssels, ausgewählt aus dem, was der Benutzer gerade darf: mit einer in der App gewählten aktiven Rolle nur aus deren Berechtigungen. Andere Berechtigungen werden nicht angeboten, und die API lehnt sie ab (`403 api_keys.scopes`),
- optional den Gruppen, auf die der Schlüssel [beschränkt](#auf-gruppen-beschrankt) ist.

Ein Benutzer hat höchstens 20 Schlüssel, die weder widerrufen noch abgelaufen sind (`Coworkee:ApiKeys:MaxActivePerUser`, darüber `409 api_keys.limit`), und das Anlegen ist in der Rate begrenzt (Policy `apiKeys`, 10 pro Minute und Benutzer). Wer als anderer Benutzer angemeldet ist ([Anmelden als](../features/identity.md#als-anderer-benutzer-anmelden)), legt für ihn keine Schlüssel an, ändert, widerruft und löscht keine (`403 auth.impersonating`).

Der Schlüssel wird einmal angezeigt: `cwk_` und 64 Hex-Zeichen (256 Zufallsbits). Der Server speichert nur seinen SHA-256-Hash und vergleicht Hashes in fester Zeit; die ersten 10 Zeichen bleiben sichtbar, damit man seine Schlüssel unterscheiden kann. Ein verlorener Schlüssel lässt sich nicht erneut anzeigen: widerrufen und einen neuen anlegen.

Die Seite nutzt diese Endpunkte; alle brauchen `ApiKeys.Create`:

```http
GET  /api/v1/identity/api-keys                → [ApiKeyDto]  eigene Schlüssel
GET  /api/v1/identity/api-keys/scopes?kind=Personal|Publishable  → [PermissionGroupDto]  was ein neuer Schlüssel bekommen darf
POST /api/v1/identity/api-keys                { name, description, expiresAt, scopes, kind, origins, allowedIpRanges, groupIds } → { key, secret }
PUT  /api/v1/identity/api-keys/{id}           { scopes, groupIds } → ApiKeyDto   einen eigenen aktiven Schlüssel ändern
POST /api/v1/identity/api-keys/{id}/revoke
DELETE /api/v1/identity/api-keys/{id}         einen widerrufenen Schlüssel löschen
```

## Einen Schlüssel ändern und löschen

*Bearbeiten* an einem eigenen aktiven Schlüssel öffnet den Dialog mit seinen Berechtigungen und Gruppen: ändern und speichern. Die nächste Anfrage mit dem Schlüssel hat die neuen; Geheimnis, Name und Ablauf bleiben. Es gilt dieselbe Regel wie beim Anlegen: nur Berechtigungen, die Sie gerade haben (`403 api_keys.scopes`), und nur Gruppen, die Sie erreichen (`403 api_keys.groups`). Ein widerrufener oder abgelaufener Schlüssel lässt sich nicht ändern (`409 api_keys.inactive`), Schlüssel anderer werden nicht gefunden (`404`), und ein Schlüssel kann keine Schlüssel ändern.

Ein widerrufener Schlüssel lässt sich endgültig löschen: *Löschen* (nach einer Rückfrage) auf Ihrer Seite oder auf der Administrationsseite für die Schlüssel des Mandanten (`ApiKeys.Manage`). Ein aktiver Schlüssel wird zuerst widerrufen (`409 api_keys.active`). Der Audit-Trail behält Anlegen, Änderungen, Widerruf und Löschen des Schlüssels.

## Auf Gruppen beschränkt

Ein Schlüssel lässt sich auf [Gruppen](../features/identity.md#gruppenbaum-und-geltungsbereich) beschränken (Organisationen, Niederlassungen, Teams; höchstens 100): Anfragen mit ihm sehen nur die Daten dieser Gruppen, als hätte der Benutzer genau sie in der Gruppenauswahl gewählt, und die Auswahl kann das nicht erweitern. Ohne Gruppen erreicht der Schlüssel jede Gruppe, die sein Benutzer erreicht. Der Dialog bietet die Gruppen an, die Sie erreichen; ein Administrator, der jede Gruppe sehen darf (`Identity.Groups.ScopeAll`), kann einen Schlüssel auf jede Gruppe des Mandanten beschränken. Gruppen eines anderen Mandanten oder solche, die Sie nicht erreichen, werden abgelehnt (`403 api_keys.groups`).

Die Beschränkung verengt den Gruppen-Geltungsbereich (`IGroupScope.AccessibleAsync`, `SelectedAsync`, `ActiveAsync`) und ist eine feste Auswahl, auch für Benutzer, deren Listen ohne Auswahl alle Datensätze zeigen; eine leere oder fremde Auswahl darunter (die gespeicherte Auswahl eines Jobs, `GroupScope.Selection`) sind ihre Gruppen, nie alle. Sie erweitert nie: Eine Gruppe, die der Benutzer verlässt, fällt aus dem Schlüssel heraus, und ein Schlüssel, dessen Benutzer keine seiner Gruppen mehr erreicht oder dessen Gruppen alle gelöscht wurden, wird abgewiesen (`401`).

Was eine Ansicht sonst erweitern würde, folgt ihr ebenfalls: `Identity.Groups.ScopeAll` und Gruppen-Zeilenquellen, die alles sehen, überspringen die Gruppen-Datenfilter ihrer Gruppen nicht, die Administration (Benutzer, Gruppen, deren Datenfilter) reicht nur auf ihre Gruppen und deren Untergruppen, auch für einen Administrator und ob gruppenbezogene Administration an ist oder nicht, die Gruppenauswahl listet ihre Gruppen, der Chat nur die Chats ihrer Gruppen, und ein beschränkter Schlüssel startet keinen Identitätswechsel (`403`). Eigener Code, der `Identity.Groups.ScopeAll` prüft oder eine Ansicht selbst erweitert, prüft vorher `IGroupScope.RestrictionAsync`. Die Beschränkung gehört zum Benutzer des Schlüssels: Code, der in der Anfrage als anderer Benutzer handelt (Benachrichtigungen, Verteilung), bekommt dessen Gruppen. Mitgliedschaften (Ratenlimits) bleiben die des Benutzers.

Die Beschränkung gilt nur für API-Schlüssel: OAuth-Tokens (der BFF, MCP-Clients wie ChatGPT und Claude) tragen keine Gruppenbeschränkung und erreichen, was ihr Benutzer erreicht.

![Berechtigungen und Gruppen eines Schlüssels ändern](../assets/screenshots/api-key-edit-light.png){ .shot }

![Gruppen aus dem Gruppenbaum, auf die ein Schlüssel beschränkt wird](../assets/screenshots/api-key-groups-picker-light.png){ .shot }

![Schlüssel mit ihren Gruppen: aktive bearbeiten, widerrufene löschen](../assets/screenshots/api-keys-groups-light.png){ .shot }

![Neuer API-Schlüssel mit Berechtigungen aus den eigenen](../assets/screenshots/mcp-api-key-dialog-light.png){ .shot }

![Der Schlüssel wird einmal angezeigt, mit der MCP-Einrichtung](../assets/screenshots/mcp-api-keys-light.png){ .shot }

## Einen Schlüssel nutzen

```bash
curl -H "Authorization: Bearer cwk_..." https://api.myapp.example/api/v1/identity/permissions/me
curl -H "X-Api-Key: cwk_..." https://api.myapp.example/odata/Products?$top=5
```

Beide Header funktionieren gegen den API-Host und über den Web-Host; ein leerer `X-Api-Key`-Header wird ignoriert. Der Web-Host leitet eine Anfrage mit Schlüssel (`/api`, `/odata`, `/openapi`, die API-Doku) ohne die Browser-Sitzung weiter und verlangt dafür keinen CSRF-Header: Sie handelt allein als der Schlüssel, auch in einem angemeldeten Browser. Skripte und die SDKs des [Entwicklerportals](../web/developer-portal.md) rufen also die Adresse der App auf; der MCP-Server ist unter beiden Adressen erreichbar.

### In der API-Doku

Swagger UI, Scalar und Redoc führen neben dem Bearer-Token das Schema *ApiKey* (Header `X-Api-Key`). Angemeldet laufen ausprobierte Anfragen mit deiner Sitzung und brauchen nichts. Hat ein Administrator die Doku öffentlich gemacht (Einstellung `Developer.PortalAccess`), geben nicht angemeldete Besucher unter *Authorize* (Swagger UI) oder *Authentication* (Scalar) einen Schlüssel ein; der Web-Host sendet für sie nie die Sitzung von jemandem. Gib nur Schlüssel mit den Berechtigungen ein, die du ausprobieren willst, und widerrufe einen Schlüssel, der an einem fremden Rechner eingetippt wurde.

`AddCoworkeeApiAuthentication` richtet die Schlüssel im API-Host ein. Hosts mit eigener Authentifizierung und Tests fügen sie mit `services.AddCoworkeeApiKeys()` hinzu: Anfragen mit Schlüssel gehen an den Schlüssel-Handler, alle anderen behalten das Standardschema.

## Was ein Schlüssel darf

Die wirksamen Berechtigungen eines Schlüssels sind seine Berechtigungen (mit den darin enthaltenen) geschnitten mit den **aktuellen** Berechtigungen seines Benutzers, geprüft bei jeder Anfrage. Nimmt ein Administrator dem Benutzer eine Rolle weg, verliert auch der Schlüssel sie. Der Schlüssel funktioniert sofort nicht mehr, wenn

- er widerrufen oder abgelaufen ist,
- sein Benutzer deaktiviert oder gesperrt ist oder der Mandant deaktiviert ist,
- sein Benutzer `ApiKeys.Create` verliert.

Ein Schlüssel entsteht nie mit mehr, als die anlegende Sitzung in diesem Moment hat, aktive Rolle eingeschlossen. Danach ignorieren Schlüssel die aktive Rolle, die der Benutzer in der App wählt, und arbeiten mit allen Rollen des Benutzers: ein Schlüssel ist für einen Zweck gemacht, seine Berechtigungen sind schon die Einschränkung, und ein Schlüssel, der sich mit jedem Rollenwechsel im Browser ändert, würde die Skripte brechen, die ihn nutzen. Seine Grenzen gelten auch in Code, der in einem eigenen Benutzer-Scope für den Aufrufer handelt.

Schlüssel können keine Schlüssel anlegen oder widerrufen, auch nicht mit `ApiKeys.Create` unter ihren Berechtigungen: dafür meldet sich der Benutzer in der App an. Die Requests für Schlüssel sind nie KI-Werkzeuge, ein Geheimnis erreicht also nie ein Modell.

## Übersicht und Audit

Die Liste zeigt, wann und von welcher IP-Adresse jeder Schlüssel zuletzt genutzt wurde (höchstens einmal pro Minute aktualisiert) und die Gruppen, auf die ein Schlüssel beschränkt ist. Anlegen, Ändern, Widerrufen und Löschen landen im Audit-Trail, der Hash des Geheimnisses nie. MCP-Werkzeugaufrufe halten den Schlüssel im Audit der KI-Werkzeugaufrufe fest. Ratenlimits zählen Aufrufe mit einem Schlüssel pro Schlüssel, jeder Schlüssel hat also ein eigenes Budget (siehe [Rate Limiting](rate-limiting.md#partitionen-und-algorithmen)).

Administratoren mit `ApiKeys.Manage` (enthält `ApiKeys.Create`) sehen die Schlüssel aller Benutzer ihres Mandanten unter *Administration › Identität › API-Schlüssel* (`/cw/admin/api-keys`, das OData-Set `ApiKeys` ohne den Hash): Besitzer, Berechtigungen, angelegt, Ablauf, letzte Nutzung und Status, mit Suche, Filtern, Export und Live-Aktualisierung, widerrufen sie und löschen widerrufene. Schlüssel anderer Mandanten bleiben unsichtbar.

Der Export der personenbezogenen Daten enthält die Schlüssel des Benutzers im Abschnitt `apiKeys` (Name, Präfix, Berechtigungen, Daten, letzte Adresse), ohne Geheimnisse; das Löschen des Kontos löscht sie.

![Alle Schlüssel des Mandanten für Administratoren](../assets/screenshots/mcp-admin-api-keys-dark.png){ .shot }

## Veröffentlichbare Schlüssel

Ein **veröffentlichbarer Schlüssel** ist für eine Seite gedacht, die die [Web-Komponenten](../web/web-components.md) der App einbettet: Er steht im `data-key` der Seite, für jeden Besucher lesbar, und ist deshalb absichtlich begrenzt.

- Er beginnt mit `pk_` und 64 Hex-Zeichen und funktioniert nur von den Herkünften, die unter **Herkunft** stehen (1 bis 20, `https://shop.example.com`, normalisiert: kleingeschrieben, ohne Standard-Port, ohne Pfad). Der `Origin`-Header der Anfrage muss eine davon sein, sonst die Herkunft ihres `Referer`; die eigene Adresse der API zählt auch. Eine Anfrage ohne beides wird abgelehnt.
- Er trägt **nur Leserechte der App**: die `.View`-Berechtigungen außerhalb der Berechtigungsgruppen der Bibliothek (`Coworkee:ApiKeys:PublishableDeniedGroups`, standardmäßig jede Gruppe der Bibliothek: `Identity`, `ApiKeys`, `Settings`, `Audit`, `Backups`, `Features`, `RateLimits`, `Retention`, `Jobs`, `Ai`, `Mail`, `Files`, `Alerts`, `ApiDocs`, `Chat`, `Cms`, `DataFilters`, `DataTransfer`, `DynamicEntities`, `Elsa`, `ExternalApis`, `Extraction`, `Localization`, `Notifications`, `Pdf`, `PdfTools`, `Realtime`, `Reports`, `Social`, `Texts`, `Themes`, `Webhooks`, `Workflows`, weil jede Verwaltungs- oder personenbezogene Daten enthält, etwa `Files.Registrations.View`, die Registrierungsdokumente aller Benutzer), dazu, was `Coworkee:ApiKeys:PublishableScopes` nennt: Dort holt eine App eine Berechtigung der Bibliothek mit ihrem Namen zurück (`"PublishableScopes": ["Reports.View"]`). Der Dialog bietet nur diese an (`GET …/scopes?kind=Publishable`), und die API lehnt andere ab. Die Regel wird beim Anlegen und bei jeder Anfrage erneut geprüft: Ein Scope, den die Regel jetzt ablehnt (eine App hat eine Berechtigung in eine verbotene Gruppe verschoben, oder eine Gruppe kam zur Liste), zählt sofort nicht mehr, auch bei früher angelegten Schlüsseln. Außerdem treffen seine Berechtigungen, wie bei jedem Schlüssel, bei jeder Anfrage auf die aktuellen seines Besitzers. In `Coworkee:ApiKeys:PublishableDeniedGroups` konfigurierte Gruppen kommen zur Standardliste dazu, Konfiguration kann also nur mehr verbieten; eine App, die eine Gruppe zurückwill, entfernt sie im Code (`services.PostConfigure<ApiKeyOptions>(o => o.PublishableDeniedGroups.Remove("Mail"))`).
- Er funktioniert an den **Endpunkten der App** (auch an Requests, die aus ihrem `[Get]`/`[Post]`/... entstehen), an den **OData-Sets** der Bibliothek, an den Endpunkten der Web-Komponenten und an `GET /api/v1/identity/permissions/me`. Die übrigen Endpunkte der Bibliothek antworten `401` (*This key does not work here.*): Chats, Dateien, Suche, Benachrichtigungen und der Rest handeln ohne Berechtigung mit den eigenen Daten des Besitzers. Der Dispatcher sendet einen Request eines solchen Schlüssels nur, wenn er `[RequiresPermission]` trägt (oder ein Ressourcen-Request ist) oder `[NoPermissionRequired]`; jeder andere Request antwortet `403` (`auth.publishable_key`), Methoden von Application Services ohne `[RequiresPermission]` ebenso. Die Regel gilt für das, was der Schlüssel sendet: Requests, die ein Handler selbst sendet, und Arbeit über `ISystemDispatcher` gehen durch. Am Realtime-Hub folgt er nur Zeilen (Topics `type:` und `entity:`, gegen seine Scopes geprüft), nie den eigenen Nachrichten seines Besitzers oder den Ereignissen des Mandanten, und seine Verbindung zeigt den Besitzer nicht online.
- Anlegen braucht `ApiKeys.CreatePublishable` (enthält `ApiKeys.Create`); nur damit zeigt der Dialog den Schalter *Persönlich / Veröffentlichbar*. Ein Schlüssel verliert seine Wirkung, wenn sein Besitzer diese Berechtigung verliert.
- Sein Geheimnis bleibt für den Besitzer lesbar: Die Liste hat einen Kopieren-Button, weil der Schlüssel ohnehin öffentlich ist. Persönliche Schlüssel bleiben nur als Hash gespeichert.
- Wie jeder Schlüssel legt er keine Schlüssel an und widerruft keine. Anfragen tragen den Claim `coworkee:api_key_kind` (`Publishable`), und `ICurrentUser.IsPublishableKey` sagt dem Code, dass der Aufrufer eine Seite ist, keine Person (die Berechtigungsprüfung hält so einen Schlüssel mit `ApiKeys.CreatePublishable` seines Besitzers am Leben, nicht mit `ApiKeys.Create`). Eigene `ICurrentUser`-Implementierungen hinter veröffentlichbaren Schlüsseln überschreiben es.

Die Herkunftsprüfung vergleicht Schema, Host und Port der Herkunft des Browsers mit der Liste und mit der eigenen Adresse der API (eine Seite auf einem anderen Port des API-Hosts ist eine andere Herkunft). Hinter einem Proxy muss die API das weitergeleitete Schema, den Host und den Port sehen: Von einem vertrauenswürdigen Proxy liest sie `X-Forwarded-Proto`, `X-Forwarded-Host` und den Port dieses Hosts, sonst `X-Forwarded-Port`, sonst den Standard-Port des Schemas (siehe [IP- und Domain-Beschränkungen](ip-and-domain-restrictions.md#die-client-adresse-hinter-proxys)). Eine internationalisierte Domain wird in ihrer ASCII-Form eingetragen (`xn--…`).

!!! warning "Was ein veröffentlichbarer Schlüssel erreicht, läuft als sein Besitzer"
    Der Schlüssel ist öffentlich, und seine Herkunftsprüfung hält nur Browser auf. Jeder Endpunkt, den er erreicht, läuft als der Besitzer des Schlüssels, für jeden. Die Prüfungen des Dispatchers schützen Requests; Code, der sie umgeht, schützt nichts. Prüfen Sie, was Ihre App anbietet:

    - Endpunkte, die keinen Request senden (ein rohes `MapGet`, das `ICurrentUser` oder den `DbContext` liest), MVC-Actions und Assemblys anderer Bibliotheken, die Endpunkte abbilden (`$metadata` von OData, `MapOpenApi` in Development);
    - Handler, die das Ergebnis eines inneren Requests ohne Berechtigung zurückgeben: Der innere Request geht durch, weil er nicht der des Schlüssels ist.

    Schützen Sie solche Endpunkte mit einer Berechtigung (`RequireAuthorization` mit einer Berechtigungs-Policy, `IPermissionChecker`) oder lehnen Sie `ICurrentUser.IsPublishableKey` ab. Middleware, die ohne Endpunkt antwortet, sieht den Besitzer nie: Dort zählt der Schlüssel als keine Anmeldung.

![Die API-Schlüssel des Profils mit einem veröffentlichbaren Schlüssel, seiner Herkunft und erlaubten IP-Bereichen, dunkel](../assets/screenshots/web-components-keys-dark.webp){ .shot loading=lazy }

## Erlaubte IP-Bereiche

Jeder Schlüssel, persönlich oder veröffentlichbar, kann **Erlaubte IP-Bereiche** nennen: eine Adresse oder einen CIDR-Bereich pro Zeile (`203.0.113.0/24`, `2001:db8::/32`), höchstens 50. Von jeder anderen Adresse antwortet der Schlüssel `401` (*This key is not allowed from this address.*); eine leere Liste erlaubt jede Adresse. Die Client-Adresse wird hinter vertrauenswürdigen Proxys ermittelt, und ein Eintrag, der sich nicht lesen lässt, lässt niemanden durch. Siehe [IP- und Domain-Beschränkungen](ip-and-domain-restrictions.md).

![Der Schlüsseldialog mit der Art Veröffentlichbar, der Herkunft und den erlaubten IP-Bereichen, hell](../assets/screenshots/web-components-keys-light.webp){ .shot loading=lazy }

## Schlüssel für die Tools des Systems

Der AppHost kann einem Tool des Systems einen Schlüssel geben, etwa seinem [n8n](../hosting/n8n.md): `Coworkee:ApiKeys:Provisioned:{name}` mit `Secret` (`cwk_` und mindestens 32 weitere Zeichen, ein erzeugtes Geheimnis des AppHosts; nur an den Migrationen), `ServiceUser` (Standard `{name}@service.invalid`), `Permissions`, optional `Scopes` (Berechtigungsnamen, auf die der Schlüssel zusätzlich beschränkt ist) und `Description`. Bei jedem Lauf halten die Migrationen einen **Service-Benutzer** der System-Organisation mit diesem Benutzernamen (ohne Passwort, niemand meldet sich als er an), geben ihm genau `Permissions` und `ApiKeys.Create`, ohne das kein Schlüssel eines Benutzers funktioniert (direkte Berechtigungen, andere werden entfernt; Schlüssel legen nie Schlüssel an), und halten einen Schlüssel namens `{name}` von ihm mit diesem Geheimnis, beschränkt auf `Scopes` oder sonst auf `Permissions`: gespeichert wird nur der Hash, ein neues Geheimnis ersetzt das alte, und ein auf der Admin-Seite widerrufener Schlüssel bleibt widerrufen, bis sich das Geheimnis ändert. Schlüssel anderer Benutzer bleiben unberührt, auch einer, den eine Person genauso genannt hat; ein Benutzername, der in einer anderen Organisation vergeben ist, stoppt den Schlüssel mit einer Warnung. Die laufende App (jeder Host mit dem Identitätsmodul und konfiguriertem `ServiceUser`, ohne Geheimnis) erneuert zweimal am Tag Schlüssel, die binnen eines Monats ablaufen, so behält auch ein nicht neu ausgerolltes Deployment seinen Schlüssel.

```json
{
  "Coworkee": {
    "ApiKeys": {
      "Provisioned": {
        "n8n": { "Secret": "cwk_…", "ServiceUser": "n8n@service.invalid", "Permissions": [ "Catalog.Products.View" ], "Description": "n8n of the app host" }
      }
    }
  }
}
```

`options.UseN8n()` richtet das für n8n mit den Berechtigungen von `options.WithN8nPermissions(...)` ein und gibt n8n dasselbe Geheimnis als Header-Auth-Zugangsdaten.
