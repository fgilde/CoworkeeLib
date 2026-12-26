---
title: "Features des Anwendungsframeworks für .NET"
description: "Was Coworkee einer Blazor- und ASP.NET-Core-App mitbringt: Module, Identity, Mandanten, Daten, Admin-Oberfläche, Realtime, KI, Berichte, Sprachen und Aspire."
---

# Features

Anmeldung, Benutzerliste, Rollen, Einstellungsseite, Audit-Log, eine Tabelle mit Filtern. Coworkee liefert das als NuGet-Pakete für ASP.NET Core und Blazor, und ein Aspire-AppHost startet alles zusammen.

Die Seiten unten gehen Bereich für Bereich durch, mit Code aus den echten APIs und Screenshots aus der Demo-App (Katalog, Dokumente und 100.000 Aufträge).

Zwei Dinge ziehen sich durch alle Bereiche: Sicherheit und Geschwindigkeit.

Berechtigungen prüft der Server, und sie reichen bis auf einzelne Felder ([`HideUnless`](../web/odata.md#eigenschaften-hinter-einer-berechtigung)) und Zeilen (Zeilenfilter und [gestaffelte Datenfilter](data-filters.md)). Dieselben Regeln gelten für Listen, Suche, Export, Berichte, lokale Kopien, den Assistenten und Webhooks.

Große Listen bleiben schnell, weil der Browser [lokale Kopien](../ui/client-entities.md) hält, im Speicher oder in SQLite, und weil der Server zuerst die [Schlüssel der sichtbaren Zeilen liest](../web/odata.md#listen-nach-schlussel). Das alles funktioniert auch auf einer Datenbank, die der App nicht gehört: [Auf einer bestehenden Datenbank aufbauen](../guides/existing-database.md).

<div class="grid cards" markdown>

-   **[Modulare Architektur](architecture.md)**

    Module mit `[DependsOn]`, eine Request-Pipeline mit Validierung, Berechtigungen und Caching, die CLI `coworkee` und Coworkee Studio.

-   **[Identity und Sicherheit](identity.md)**

    Benutzer, Rollen, ein Gruppenbaum, Berechtigungen bis auf einen einzelnen Datensatz, ein OpenIddict-Auth-Server mit Passkeys, Keycloak oder jeder OpenID-Connect-Anbieter, *Anmelden als* für andere Benutzer, persönliche API-Schlüssel.

-   **[Mandanten und Einstellungen](multi-tenancy.md)**

    Mandanten mit getrennten Daten, Einstellungen für Host, Mandant und Benutzer, Features und Editionen für ein SaaS-Produkt.

-   **[Daten und Abfragen](data.md)**

    EF Core auf PostgreSQL, SQL Server oder SQLite, Audit auf Feldebene, OData mit Facetten, ein Query-Builder und Client-Entities, die im Browser antworten.

-   **[Gestaffelte Datenfilter](data-filters.md)**

    Filter pro System, Mandant, Gruppe und Rolle, die Administratoren festlegen und Benutzer nie sehen, angewendet auf Listen, Zähler, Facetten, Suche, Berichte, Exporte und lokale Kopien.

-   **[Auf einer bestehenden Datenbank aufbauen](../guides/existing-database.md)**

    Ein ERP oder eine Betriebsdatenbank, die einem anderen Team gehört: ein einfacher EF-Core-Context, OData-Sets mit Berechtigungen und Zeilenfiltern, lokale Kopien, Realtime-Watches, Alarme und Webhooks auf ihren Zeilen, Migrationen nur für die eigene Datenbank der App.

-   **[Blazor-Admin-Oberfläche](blazor-ui.md)**

    Eine MudBlazor-Shell mit Navigation, Admin-Seiten, Datentabellen, Formularen aus dem Modell, Themes und sieben Anmelde-Designs.

-   **[Realtime und Zusammenarbeit](realtime.md)**

    Live-Änderungen an Entities, Benachrichtigungen mit eigenen Einstellungen und der Möglichkeit, Datensätzen zu folgen, Präsenz, Gruppenchats mit Panels, Chat-App, `@AI` und Audio- und Videoanrufen, Kommentare, Bewertungen und Reaktionen, Mail-Kampagnen und Hintergrundjobs.

-   **[Workflows und Automatisierung](../modules/workflows.md)**

    Zustandsautomaten mit Genehmigungen, [Elsa-Workflows](../modules/workflows-elsa.md) mit Timern und Signalen, [Regelalarme](../modules/alerts.md) für jedes Entity-Set, signierte [Webhooks](../modules/webhooks.md) und [n8n](../hosting/n8n.md) neben der App.

-   **[KI-Assistent und MCP](ai.md)**

    Ein Assistent, der mit den Berechtigungen des Benutzers arbeitet, 14 Modellanbieter, ein MCP-Server in jeder App und [Dokumentextraktion](../modules/extraction.md) aus PDFs, Scans und Bildern.

-   **[Mit KI bauen](building-with-ai.md)**

    Ein Coding-Agent schreibt nur den Fachcode. Dafür bekommt er die CLI als MCP-Server, App-Spezifikationen als JSON und eine `AGENTS.md` in jeder neuen App.

-   **[Berichte und Dashboards](reporting.md)**

    Dashboards, die du im Browser auf deinen OData-Sets baust. Die Datenbank aggregiert in Millisekunden, und du teilst sie mit Rollen, Gruppen oder dem Mandanten oder verschickst sie als Abonnement per Mail.

-   **[CMS-Seiten](cms.md)**

    Impressum, Hilfe und Startseiten in Markdown oder HTML mit Versionen und Zugriffsregeln, mit oder ohne Layout, in Navigation, Kopfzeile und Fußzeile.

-   **[Dynamische Entitäten](dynamic-entities.md)**

    Kunden, Fälle oder Geräte, die Administratoren zur Laufzeit anlegen: mit typisierten Eigenschaften, Versionen und Datensätzen, die zu anderen gehören. Jedes Schema ist ein OData-Set mit Listen, Dialogen, Datensatzseiten, Verlauf und Dateien.

-   **[Externe APIs](external-apis.md)**

    Datensätze an die APIs anderer Systeme senden: Verbindungen aus OpenAPI, Bindungen mit Formeln, eine Sendeaktion in Listen und auf Datensatzseiten, Server-Jobs mit Wiederholungen, Statusabfrage und Protokoll.

-   **[Lokalisierung](localization.md)**

    23 mitgelieferte Sprachen, Texte zur Laufzeit bearbeiten und maschinell übersetzen mit LibreTranslate, DeepL und anderen.

-   **[Aspire und Observability](observability.md)**

    Ein AppHost für Datenbank, Redis, Keycloak, Grafana mit Logs, Metriken und Traces, WebDataStudio, AspireUI, n8n, den Debugging-Proxy [Midway](../hosting/midway.md), [Uptime Kuma](../hosting/uptime-kuma.md) mit Statusseite und die [PDF-Werkzeuge](../hosting/stirling-pdf.md) (Stirling-PDF) für die Benutzer.

-   **[Dateien und Suche](files.md)**

    Eine Dateiablage mit Vorschau, öffentlichen und befristeten Links auf Blob-Storage, Anhänge an Datensätzen, eine globale Suche und Volltextsuche.

-   **[Einsatzbeispiele](use-cases.md)**

    Backoffice, B2B-SaaS, Kundenportal und Sharemee, die Asset-Plattform, für die dieses Framework entstanden ist.

</div>

Lohnt sich ein Framework überhaupt, verglichen mit einem schlichten ASP.NET-Core-Template? [Warum Coworkee](why-coworkee.md) stellt beides nebeneinander, auch da, wo das Template besser abschneidet.
