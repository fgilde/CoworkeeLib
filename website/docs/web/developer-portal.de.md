---
title: "Entwicklerportal: API-Referenz, Ausprobieren und SDK-Downloads"
description: "Das Entwicklerportal einer Coworkee-App: Basisadresse, Authentifizierung mit API-Schlüsseln, Swagger UI, Scalar und Redoc, mit Kiota erzeugte SDKs für TypeScript, C#, Python und Go und die OpenAPI-Dokumente."
---

# Entwicklerportal

Das Entwicklerportal ist eine Seite der App unter `/developer` für alle, die auf ihrer API aufbauen: andere Teams, Kunden, Integratoren. Es zeigt die Adresse der API und wie man sich authentifiziert, und es bettet die Standard-[Referenz](http-api.md#api-dokumentation) ein. Außerdem bietet es SDKs an, die die App selbst mit [Kiota](https://learn.microsoft.com/openapi/kiota/) erzeugt, und verlinkt die OpenAPI-Dokumente jeder API-Version.

![Das Entwicklerportal einer Template-App: der Kopfbereich mit Basisadresse und Versionen, die beiden Wege der Authentifizierung mit Header- und curl-Beispielen](../assets/screenshots/dev-portal-light.webp){ .shot loading=lazy }

## Einschalten

Das Portal braucht die API-Doku (in Development an, sonst mit `Coworkee:OpenApi:Enabled`) und das Modul `Coworkee.Developer` in der API:

```bash
coworkee new MyApp --developer-portal true          # neue App
coworkee add developerPortal                        # bestehende App
```

Beide Befehle ergänzen das Paket im API-Projekt, `typeof(CoworkeeDeveloperModule)` im `DependsOn` des API-Moduls, `Coworkee:OpenApi:Portal: true` in der `appsettings.json` der API und zwei `NuGetAuditSuppress`-Zeilen in der `Directory.Build.props`. Von Hand geht es so:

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

Ohne diese Zeilen meldet NuGet-Audit den Kiota-Builder, und ein Build, der Warnungen als Fehler behandelt, schlägt fehl. In Coworkee Studio schaltest du die Karte *Entwicklerportal* unter den Modulen ein.

Ist das Portal an, öffnen `/api-docs` und der Eintrag *Übersicht* der [Navigationsgruppe **API**](http-api.md#die-navigationsgruppe-api) das Portal statt der Standardreferenz. Das Portal ist eine Bibliotheksseite mit dem Schlüssel `developer`. `options.Pages.Disable("developer")` entfernt es zusammen mit den Einträgen *Übersicht*, *Referenz* und *SDKs*. `options.Pages.Replace("developer", "/my/portal")` leitet Übersicht und `/api-docs` auf eine eigene Seite.

## Was es zeigt

- **Überblick**: die Basisadresse der App (der Web-Host leitet die API weiter, Clients rufen also die Adresse der App auf), die API-Versionen und Links zu den Abschnitten.
- **Authentifizierung**: Anfragen im Browser laufen mit der Sitzung des angemeldeten Benutzers. Skripte, Server und SDKs senden einen persönlichen [API-Schlüssel](../security/api-keys.md) als `X-Api-Key` oder als Bearer-Token. *API-Schlüssel erstellen* öffnet die Schlüssel des Benutzers. Die Schaltfläche erscheint nur für Benutzer mit `ApiKeys.Create`; nicht angemeldete Besucher sehen *Anmelden, um einen API-Schlüssel zu erstellen*.
- **API-Referenz**: eine Karte pro eingeschalteter Oberfläche (Swagger UI, Scalar, Redoc) und die Standardreferenz eingebettet in die Seite, im Farbmodus der App.
- **SDKs**: eine Karte pro Sprache mit Download, Installationsbefehlen und erstem Aufruf, alles mit der Adresse der App ausgefüllt. Bei mehreren API-Versionen kannst du die Version wählen.
- **OpenAPI**: das Dokument jeder Version für Codegeneratoren, Postman oder Insomnia.
- **Web-Komponenten**: Mit `Coworkee.Widgets.Server` in der API listet die Seite `/developer/web-components` die [Web-Komponenten](web-components.md) der App auf. Dort kannst du jede einrichten: Attribute, eine Live-Vorschau mit veröffentlichbarem Schlüssel und *Feindliches CSS*, das Snippet zum Einbetten, Ereignisse und CSS-Hooks. Die Seite braucht die Portal-Option nicht.

![Die SDK-Karten im Theme Midnight: TypeScript, C#, Python und Go, jede mit Download-Schaltfläche, Installationsbefehlen und erstem Aufruf](../assets/screenshots/dev-portal-sdks-dark.webp){ .shot loading=lazy }

Die Seite funktioniert auf dem Smartphone; der Titel bricht um und die Karten stapeln sich.

![Das Portal auf einem Smartphone im Theme Forest](../assets/screenshots/dev-portal-phone-light.webp){ .shot loading=lazy width=300 }

Ist die API nicht erreichbar (ein 500, oder die API hinter dem Web-Host ist ausgefallen), sagt die Seite das und bietet *Erneut versuchen* an statt „Nicht gefunden.“. Lässt sich nur die SDK-Liste nicht laden, hat sie ein eigenes *Erneut versuchen*.

## SDK-Downloads

`GET /api/v1/developer/sdks?version=n` liefert die Liste der Sprachen mit Installationsbefehlen, erstem Aufruf und dem Dateinamen des Downloads. `GET /api/v1/developer/sdks/{language}?version=n` liefert das Zip. Die Sprachen sind `typescript`, `csharp`, `python` und `go`; die Java- und PHP-Generatoren von Kiota fehlen wegen der Advisories oben. Jedes Zip enthält den generierten Client, eine Projektdatei und eine README, die auf die Adresse der App und den API-Schlüssel eingeht:

| Sprache | Projekt | Laufzeit |
|---|---|---|
| TypeScript | `package.json`, `tsconfig.json`, Client in `src/` | `@microsoft/kiota-bundle` |
| C# | `MyApp.Sdk.csproj` (.NET 8) | `Microsoft.Kiota.Bundle` |
| Python | `requirements.txt`, Paket `myapp_sdk` | `microsoft-kiota-bundle` |
| Go | `go.mod` | die Go-Bibliotheken von Kiota |

Die App erzeugt ein SDK, wenn es zum ersten Mal angefordert wird, aus ihrem eigenen OpenAPI-Dokument dieser Version. Das Ergebnis behält sie im Speicher, pro Dokument-Hash, Sprache und Version. Gleichzeitige Downloads derselben Sprache warten auf eine gemeinsame Erzeugung, und ein neues Deployment mit geänderter API erzeugt das SDK neu.

Eine Erzeugung darf höchstens 60 Sekunden dauern (danach kommt `503` mit einer Problem-Antwort) und 64 MB groß sein. Schlägt sie fehl, kommt `500` mit einer Problem-Antwort. Eine Minute lang bekommt jede Anfrage dieselbe Antwort, die nächste danach versucht es erneut. So beschäftigt eine Sprache, die immer scheitert, Kiota nicht dauernd.

Die README eines C#-Downloads ist ein lauffähiges Programm:

```csharp
var auth = new ApiKeyAuthenticationProvider(Environment.GetEnvironmentVariable("MYAPP_API_KEY")!, "X-Api-Key", ApiKeyAuthenticationProvider.KeyLocation.Header);
var adapter = new DefaultRequestAdapter(auth) { BaseUrl = "https://myapp.example" };
var client = new MyAppClient(adapter);
var result = await client.Api.V1.Audit.GetAsync();
```

Die Basisadresse in READMEs und Beispielen ist `Coworkee:Notifications:PublicAppUrl`, falls gesetzt. Sonst ist es die Adresse, unter der die Anfrage ankam (über den Web-Host dessen weitergeleiteter Host).

## Wer es lesen darf

Für das Portal gilt dieselbe Regel wie für die Referenzen, die Einstellung **Developer.PortalAccess** (*Administration → Einstellungen → System*, Gruppe *API-Dokumentation*):

| Wert | Wer |
|---|---|
| Angemeldet (Standard) | angemeldete Benutzer mit der Berechtigung `ApiDocs.View`; andere sehen, warum sie keinen Zugriff haben |
| Öffentlich | alle, auch ohne Anmeldung: Portal, Referenzen, OpenAPI-Dokumente und SDK-Downloads |

Im öffentlichen Modus können nicht angemeldete Besucher Anfragen mit einem API-Schlüssel ausprobieren, den sie in der Referenz eingeben. Der Web-Host sendet für sie nie eine Sitzung, und eine Anfrage mit eigenem Schlüssel läuft als dieser Schlüssel, nie mit der Sitzung eines angemeldeten Benutzers. Der öffentliche Modus zeigt nichts, was das OpenAPI-Dokument nicht ohnehin zeigt. Was eine Anfrage darf, hängt weiterhin von den Berechtigungen ihres Benutzers oder Schlüssels ab.

## Siehe auch

- [HTTP-APIs: API-Dokumentation](http-api.md#api-dokumentation) — die Referenzen, die Konfiguration und der Navigationseintrag
- [Web-Komponenten](web-components.md) — Blazor-Komponenten auf fremden Websites, Liste und Detailseite
- [SDKs](sdk.md) — von Hand geschriebene Clients, die Kopie des Dokuments, `@coworkee/client`
- [API-Schlüssel](../security/api-keys.md)
