---
title: "Externe APIs für Blazor-Apps"
description: "Datensätze einer .NET-App an die APIs anderer Systeme senden: Verbindungen mit geschützten Zugangsdaten, aus OpenAPI importierte Operationen, Bindungen mit Formeln pro Feld, eine Sendeaktion in Listen und auf Datensatzseiten und Server-Jobs mit Wiederholungen, Statusabfrage, Protokoll und KI-Erklärung von Fehlern."
---

# Externe APIs

```csharp
[DependsOn(typeof(CoworkeeExternalApisModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;

builder.Services.AddCoworkeeExternalApis(baseAddress);
```

Das ist die Einrichtung (plus eine Migration). In einer neuen App ist es die Template-Option `--external-apis`, in einer bestehenden `coworkee add externalApis`. Administratoren verbinden dann andere Systeme unter *Administration → System → Externe APIs*: eine Basisadresse und eine Anmeldung (Bearer-Token, API-Schlüssel, Benutzer und Passwort, OAuth-Client-Credentials), das Geheimnis geschützt gespeichert und nie wieder angezeigt.

## Importieren, binden, senden

Ein OpenAPI-3- oder Swagger-2-Dokument (JSON oder YAML; eine Datei, eine Adresse, die der Server abruft, oder eingefügt) liefert die **Operationen** einer Verbindung, mit ihren Pfad-, Abfrage- und Kopfzeilenparametern und den Feldern des Inhalts. Eine **Bindung** legt eine Operation auf ein beliebiges Entity Set, kompiliert oder dynamisch, mit einer Formel pro Parameter und Feld (`body.total = round({Total} * 1.19, 2)`), die nur liest, was der sendende Benutzer lesen darf. Die Formeln nutzen den [Formel-Editor](../modules/dynamic-entities.md#formeln): Vervollständigung der Felder des Sets (Referenzen mit ihren Mitgliedern, `children("…")`) und der Funktionen, eine Prüfung mit dem nächstliegenden Namen, den Feld-Explorer und eine Markierung für Pflichtparameter ohne Formel. Listen und Datensatzseiten dieses Sets bekommen ein Sendemenü, die Bestätigung nennt, wie viele Datensätze wohin gehen.

![Eine Bindung an Umzüge: eine Formel je Kopfzeile und Body-Feld](../assets/screenshots/external-apis-binding-dark.webp){ .shot loading=lazy }

## Jobs auf dem Server

Jeder Aufruf ist ein Job: einer pro Datensatz oder einer für alle Datensätze als Array oder in einem Objekt. Der Server wiederholt, was unterwegs scheitert (Netzwerk, Zeitüberschreitungen, 429, 5xx), mit wachsenden Pausen, fragt bei lang laufender Arbeit nach dem Status, bis sie erledigt ist, und protokolliert jede Anfrage und Antwort mit maskierten Geheimnissen. Ein fehlgeschlagener Job wird aus seinem Dialog erneut gesendet, und das KI-Modell der App erklärt den Fehler in der Sprache des Benutzers. Eine Folgeoperation nimmt das Ergebnis auf: das Dokument einer Meldung holen, eine Buchung stornieren.

![Die Jobs gesendeter Umzüge](../assets/screenshots/external-apis-jobs-light.webp){ .shot loading=lazy }

## Auch aus Code

```csharp
await externalApis.SendAsync("ofd.submit", orders, ct);
```

Jeder Schritt ist ein Dispatcher-Request mit seiner Berechtigung (`ExternalApis.Send`, `ExternalApis.Manage`), also senden auch der MCP-Server, der Assistent und Elsa-Workflows. Aufrufe durchlaufen denselben SSRF-Schutz wie die Webhooks; jeder Mandant hat seine eigenen Verbindungen und sieht seine eigenen Jobs.

Alles im Detail, mit Inhaltsarten, Statusabfrage, Konfiguration und Grenzen: [Externe APIs](../modules/external-apis.md).
