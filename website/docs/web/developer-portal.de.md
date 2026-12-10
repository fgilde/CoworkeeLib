---
title: "Entwicklerportal: API-Referenz, Ausprobieren und SDK-Downloads"
description: "Das Entwicklerportal einer Coworkee-App: Basisadresse, Authentifizierung mit API-Schlüsseln, Swagger UI, Scalar und Redoc, mit Kiota erzeugte SDKs für TypeScript, C#, Python und Go und die OpenAPI-Dokumente."
---

# Entwicklerportal

Das Entwicklerportal ist eine Seite der App unter `/developer` für die Leute, die auf ihrer API aufbauen: andere Teams, Kunden, Integratoren. Es zeigt, wo die API liegt und wie man sich authentifiziert, bettet die Standard-[Referenz](http-api.md#api-dokumentation) ein, bietet SDKs an, die die App selbst mit [Kiota](https://learn.microsoft.com/openapi/kiota/) erzeugt, und verlinkt die OpenAPI-Dokumente jeder API-Version.

![Das Entwicklerportal einer Template-App: der Kopfbereich mit Basisadresse und Versionen, die beiden Wege der Authentifizierung mit Header- und curl-Beispielen](../assets/screenshots/dev-portal-light.webp){ .shot loading=lazy }

## Einschalten

Das Portal braucht die API-Doku (in Development an, sonst mit `Coworkee:OpenApi:Enabled`) und das Modul `Coworkee.Developer` in der API:

```bash
coworkee new MyApp --developer-portal true          # neue App
coworkee add developerPortal                        # bestehende App
```

Beide fügen das Paket dem API-Projekt hinzu, `typeof(CoworkeeDeveloperModule)` dem `DependsOn` des API-Moduls, `Coworkee:OpenApi:Portal: true` der `appsettings.json` der API und zwei `NuGetAuditSuppress`-Zeilen der `Directory.Build.props`. Von Hand:

```csharp title="MyApp.Api/MyAppApiModule.cs"
[DependsOn(typeof(MyAppDatabaseModule), typeof(Coworkee.Developer.CoworkeeDeveloperModule))]
public sealed class MyAppApiModule : CoworkeeModule, IWebModule
```

```json title="MyApp.Api/appsettings.json"
"Coworkee": { "OpenApi": { "Uis": "swagger,scalar", "DefaultUi": "scalar", "Portal": true } }
```

```xml title="Directory.Build.props"
<!-- der Kiota-Builder von Coworkee.Developer: seine Advisories betreffen die Java- und PHP-Generatoren und Copilot-Plugin-Manifeste, die die SDK-Downloads nicht nutzen -->
<NuGetAuditSuppress Include="https://github.com/advisories/GHSA-rm89-rhwj-9j92" />
<NuGetAuditSuppress Include="https://github.com/advisories/GHSA-6gw6-rv2g-25mg" />
```

Ohne die Unterdrückungen meldet NuGet-Audit den Kiota-Builder, und ein Build, der Warnungen als Fehler behandelt, schlägt fehl. In Coworkee Studio ist das Portal die Karte *Entwicklerportal* unter den Modulen.

Ist das Portal an, öffnen der Eintrag *Übersicht* der [Navigationsgruppe **API**](http-api.md#die-navigationsgruppe-api) und `/api-docs` das Portal statt der Standardreferenz. Das Portal ist eine Bibliotheksseite mit dem Schlüssel `developer`: `options.Pages.Disable("developer")` nimmt es und die Einträge *Übersicht*, *Referenz* und *SDKs* weg, `options.Pages.Replace("developer", "/my/portal")` schickt Übersicht und `/api-docs` auf deine eigene Seite.

## Was es zeigt

- **Überblick**: die Basisadresse der App (der Web-Host leitet die API weiter, Clients rufen also die Adresse der App auf), die API-Versionen und Sprungmarken zu den Abschnitten.
- **Authentifizierung**: Anfragen im Browser laufen mit der Sitzung des angemeldeten Benutzers; Skripte, Server und SDKs senden einen persönlichen [API-Schlüssel](../security/api-keys.md) als `X-Api-Key` oder als Bearer-Token. *Create an API key* öffnet die Schlüssel des Benutzers; der Knopf erscheint nur für Benutzer mit `ApiKeys.Create`, nicht angemeldete Besucher sehen *Sign in to create an API key*.
- **API-Referenz**: eine Karte pro eingeschalteter Oberfläche (Swagger UI, Scalar, Redoc) und die Standardreferenz eingebettet in die Seite, im Farbmodus der App.
- **SDKs**: eine Karte pro Sprache mit Download, Installationsbefehlen und erstem Aufruf, alles mit der Adresse der App ausgefüllt. Bei mehreren API-Versionen wählt eine Auswahl die Version.
- **OpenAPI**: das Dokument jeder Version für Codegeneratoren, Postman oder Insomnia.
- **Web-Komponenten**: mit `Coworkee.Widgets.Server` in der API listet die Seite `/developer/web-components` die [Web-Komponenten](web-components.md) der App und richtet jede ein: Attribute, eine Live-Vorschau mit veröffentlichbarem Schlüssel und *Feindliches CSS*, das Snippet zum Einbetten, Ereignisse und CSS-Hooks. Sie braucht die Portal-Option nicht.

![Die SDK-Karten im Theme Midnight: TypeScript, C#, Python und Go, jede mit Download-Knopf, Installationsbefehlen und erstem Aufruf](../assets/screenshots/dev-portal-sdks-dark.webp){ .shot loading=lazy }

Die Seite funktioniert auf dem Handy; der Titel bricht um und die Karten stapeln sich.

![Das Portal auf einem Handy im Theme Forest](../assets/screenshots/dev-portal-phone-light.webp){ .shot loading=lazy width=300 }

Ist die API nicht erreichbar (ein 500, die API hinter dem Web-Host ausgefallen), sagt die Seite das und bietet *Try again* statt „Not found.“; eine fehlgeschlagene SDK-Liste hat ihr eigenes *Try again*.

## SDK-Downloads

`GET /api/v1/developer/sdks?version=n` listet die Sprachen mit Installationsbefehlen, erstem Aufruf und dem Dateinamen des Downloads; `GET /api/v1/developer/sdks/{language}?version=n` liefert das Zip. Sprachen: `typescript`, `csharp`, `python`, `go` (die Java- und PHP-Generatoren von Kiota bleiben wegen der Advisories oben außen vor). Jedes Zip enthält den generierten Client, eine Projektdatei und eine README mit der Adresse der App und dem API-Schlüssel:

| Sprache | Projekt | Laufzeit |
|---|---|---|
| TypeScript | `package.json`, `tsconfig.json`, Client in `src/` | `@microsoft/kiota-bundle` |
| C# | `MyApp.Sdk.csproj` (.NET 8) | `Microsoft.Kiota.Bundle` |
| Python | `requirements.txt`, Paket `myapp_sdk` | `microsoft-kiota-bundle` |
| Go | `go.mod` | die Go-Bibliotheken von Kiota |

Die App erzeugt ein SDK, wenn es zum ersten Mal verlangt wird, aus ihrem eigenen OpenAPI-Dokument dieser Version, und behält es im Speicher pro Dokument-Hash, Sprache und Version: Gleichzeitige Downloads derselben Sprache warten auf eine Erzeugung, ein neues Deployment mit geänderter API erzeugt neu. Eine Erzeugung ist auf 60 Sekunden (danach `503` mit Problem-Antwort) und 64 MB begrenzt; ein Fehler antwortet `500` mit Problem-Antwort und wird von einer Anfrage nach einer Minute erneut versucht (bis dahin dieselbe Antwort, damit eine Sprache, die jedes Mal scheitert, Kiota nicht dauernd beschäftigt). Die README eines C#-Downloads ist ein lauffähiges Programm:

```csharp
var auth = new ApiKeyAuthenticationProvider(Environment.GetEnvironmentVariable("MYAPP_API_KEY")!, "X-Api-Key", ApiKeyAuthenticationProvider.KeyLocation.Header);
var adapter = new DefaultRequestAdapter(auth) { BaseUrl = "https://myapp.example" };
var client = new MyAppClient(adapter);
var result = await client.Api.V1.Audit.GetAsync();
```

Die Basisadresse in READMEs und Beispielen ist `Coworkee:Notifications:PublicAppUrl`, wenn gesetzt, sonst die Adresse, unter der die Anfrage kam (über den Web-Host dessen weitergeleiteter Host).

## Wer es lesen darf

Das Portal folgt der Regel der Referenzen, der Einstellung **Developer.PortalAccess** (*Administration → Einstellungen → System*, Gruppe *API-Dokumentation*):

| Wert | Wer |
|---|---|
| Angemeldet (Standard) | angemeldete Benutzer mit der Berechtigung `ApiDocs.View`; andere sehen, warum sie nicht dürfen |
| Öffentlich | alle, auch ohne Anmeldung: Portal, Referenzen, OpenAPI-Dokumente und SDK-Downloads |

Im öffentlichen Modus probiert ein nicht angemeldeter Besucher Anfragen mit einem API-Schlüssel aus, den er in der Referenz eingibt; der Web-Host sendet für ihn nie eine Sitzung, und eine Anfrage mit eigenem Schlüssel handelt als dieser Schlüssel, nie mit der Sitzung eines angemeldeten Benutzers. Der öffentliche Modus zeigt nichts, was das OpenAPI-Dokument nicht ohnehin zeigt: Was eine Anfrage darf, entscheiden weiterhin die Berechtigungen ihres Benutzers oder Schlüssels.

## Siehe auch

- [HTTP-APIs: API-Dokumentation](http-api.md#api-dokumentation) — die Referenzen, die Konfiguration und der Navigationseintrag
- [Web-Komponenten](web-components.md) — Blazor-Komponenten auf fremden Websites, Liste und Detailseite
- [SDKs](sdk.md) — Clients von Hand, die Kopie des Dokuments, `@coworkee/client`
- [API-Schlüssel](../security/api-keys.md)
