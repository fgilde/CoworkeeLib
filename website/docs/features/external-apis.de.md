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

Das ist die ganze Einrichtung, dazu kommt eine Migration. Für eine neue App nimmst du die Template-Option `--external-apis`, in einer bestehenden rufst du `coworkee add externalApis` auf. Administratoren verbinden dann andere Systeme unter *Administration → System → Externe APIs*: eine Basisadresse und eine Anmeldung (Bearer-Token, API-Schlüssel, Benutzer und Passwort, OAuth-Client-Credentials). Das Geheimnis wird geschützt gespeichert und nie wieder angezeigt.

## Importieren, binden und senden

Die **Operationen** einer Verbindung importierst du aus einem OpenAPI-3- oder Swagger-2-Dokument in JSON oder YAML: aus einer Datei, von einer Adresse, die der Server abruft, oder aus eingefügtem Text. Jede Operation bringt ihre Pfad-, Abfrage- und Header-Parameter und die Felder ihres Bodys mit.

Eine **Bindung** verknüpft eine Operation mit einem beliebigen Entity-Set, kompiliert oder dynamisch. Sie hat eine Formel pro Parameter und Feld (`body.total = round({Total} * 1.19, 2)`), die nur liest, was der sendende Benutzer lesen darf. Die Formeln schreibst du im [Formel-Editor](../modules/dynamic-entities.md#formeln). Er vervollständigt Funktionen und die Felder des Sets (Referenzen mit ihren Eigenschaften, `children("…")`), schlägt bei einem Tippfehler den ähnlichsten Namen vor, hat einen Feld-Explorer und markiert Pflichtparameter ohne Formel.

Listen und Datensatzseiten dieses Sets bekommen ein Sendemenü. Die Bestätigung nennt, wie viele Datensätze wohin gehen.

![Eine Bindung an Umzüge: eine Formel je Header und Body-Feld](../assets/screenshots/external-apis-binding-dark.webp){ .shot loading=lazy }

## Jobs auf dem Server

Jeder Aufruf ist ein Job: einer pro Datensatz oder einer für alle Datensätze als Array oder in einem Objekt. Scheitert ein Aufruf unterwegs (Netzwerk, Zeitüberschreitungen, 429, 5xx), wiederholt ihn der Server mit wachsenden Pausen. Bei lang laufender Arbeit fragt er den Status ab, bis sie erledigt ist. Jede Anfrage und Antwort wird mit maskierten Geheimnissen protokolliert.

Einen fehlgeschlagenen Job kannst du aus seinem Dialog erneut senden, und das KI-Modell der App erklärt den Fehler in der Sprache des Benutzers. Eine Folgeoperation arbeitet mit dem Ergebnis weiter, etwa um das Dokument einer Meldung zu holen oder eine Buchung zu stornieren.

![Die Jobs gesendeter Umzüge](../assets/screenshots/external-apis-jobs-light.webp){ .shot loading=lazy }

## Aus dem Code senden

```csharp
await externalApis.SendAsync("ofd.submit", orders, ct);
```

Jeder Schritt ist ein Dispatcher-Request mit seiner Berechtigung (`ExternalApis.Send`, `ExternalApis.Manage`), also können auch der MCP-Server, der Assistent und Elsa-Workflows senden. Für Aufrufe gilt derselbe SSRF-Schutz wie für die Webhooks. Jeder Mandant hat seine eigenen Verbindungen und sieht seine eigenen Jobs.

Body-Arten, Statusabfrage, Konfiguration und Grenzen beschreibt die Modulreferenz im Detail: [Externe APIs](../modules/external-apis.md).
