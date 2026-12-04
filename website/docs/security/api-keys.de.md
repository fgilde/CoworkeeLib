# API-Schlüssel

Persönliche API-Schlüssel lassen Skripte und KI-Clients als ihr Benutzer mit der App arbeiten: mit den REST-Endpunkten, OData, dem Realtime-Hub und dem [MCP-Server](../modules/mcp.md). Ein Schlüssel handelt höchstens mit den Berechtigungen seines Benutzers und nur mit denen, die er bekommen hat.

## Einen Schlüssel anlegen

Benutzer mit `ApiKeys.Create` öffnen *Mein Profil › API-Schlüssel* (`/profile/api-keys`) und legen einen Schlüssel an mit

- einem Namen und optional einer Beschreibung, z. B. *Claude Desktop auf meinem Laptop*,
- einer Laufzeit von 7 bis 365 Tagen (die API nimmt höchstens 366),
- den Berechtigungen des Schlüssels, ausgewählt aus dem, was der Benutzer gerade darf: mit einer in der App gewählten aktiven Rolle nur aus deren Berechtigungen. Andere Berechtigungen werden nicht angeboten, und die API lehnt sie ab.

Ein Benutzer hat höchstens 20 Schlüssel, die weder widerrufen noch abgelaufen sind (`Coworkee:ApiKeys:MaxActivePerUser`, darüber `409 api_keys.limit`), und das Anlegen ist in der Rate begrenzt (Policy `apiKeys`, 10 pro Minute und Benutzer). Wer als anderer Benutzer angemeldet ist ([Anmelden als](../features/identity.md#als-anderer-benutzer-anmelden)), legt für ihn keine Schlüssel an (`403 auth.impersonating`).

Der Schlüssel wird einmal angezeigt: `cwk_` und 64 Hex-Zeichen (256 Zufallsbits). Der Server speichert nur seinen SHA-256-Hash und vergleicht Hashes in fester Zeit; die ersten 10 Zeichen bleiben sichtbar, damit man seine Schlüssel unterscheiden kann. Ein verlorener Schlüssel lässt sich nicht erneut anzeigen: widerrufen und einen neuen anlegen.

Die Seite nutzt diese Endpunkte; alle brauchen `ApiKeys.Create`:

```http
GET  /api/v1/identity/api-keys                → [ApiKeyDto]  eigene Schlüssel
GET  /api/v1/identity/api-keys/scopes         → [PermissionGroupDto]  was ein neuer Schlüssel bekommen darf
POST /api/v1/identity/api-keys                { name, description, expiresAt, scopes } → { key, secret }
POST /api/v1/identity/api-keys/{id}/revoke
```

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

Die Liste zeigt, wann und von welcher IP-Adresse jeder Schlüssel zuletzt genutzt wurde (höchstens einmal pro Minute aktualisiert). Anlegen und Widerrufen landen im Audit-Trail, der Hash des Geheimnisses nie. MCP-Werkzeugaufrufe halten den Schlüssel im Audit der KI-Werkzeugaufrufe fest. Ratenlimits zählen Aufrufe mit einem Schlüssel pro Schlüssel, jeder Schlüssel hat also ein eigenes Budget (siehe [Rate Limiting](rate-limiting.md#partitionen-und-algorithmen)).

Administratoren mit `ApiKeys.Manage` (enthält `ApiKeys.Create`) sehen die Schlüssel aller Benutzer ihres Mandanten unter *Administration › Identität › API-Schlüssel* (`/cw/admin/api-keys`, das OData-Set `ApiKeys` ohne den Hash): Besitzer, Berechtigungen, angelegt, Ablauf, letzte Nutzung und Status, mit Suche, Filtern, Export und Live-Aktualisierung, und widerrufen sie. Schlüssel anderer Mandanten bleiben unsichtbar.

Der Export der personenbezogenen Daten enthält die Schlüssel des Benutzers im Abschnitt `apiKeys` (Name, Präfix, Berechtigungen, Daten, letzte Adresse), ohne Geheimnisse; das Löschen des Kontos löscht sie.

![Alle Schlüssel des Mandanten für Administratoren](../assets/screenshots/mcp-admin-api-keys-dark.png){ .shot }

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
