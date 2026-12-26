---
title: "Mandantenfähige SaaS-Basis für .NET"
description: "Mandantenfähigkeit für ASP.NET Core und Blazor: Mandantenfilter in EF Core, Einstellungen pro Installation, Mandant und Benutzer, typisierte Konfiguration, Editionen."
---

# Mandanten und Einstellungen

```csharp
public sealed class Brand : AuditedEntity, IMultiTenant
{
    public Guid TenantId { get; set; }
    public required string Name { get; set; }
}
```

Du brauchst nur ein Marker-Interface. Ab dann liefert `db.Set<Brand>()` nur noch die Zeilen des Mandanten des Aufrufers, denn `CoworkeeDbContext` legt auf jede `IMultiTenant`-Entity einen benannten Query-Filter für den aktuellen Mandanten. Beim Einfügen wird `TenantId` aus dem aktuellen Benutzer gesetzt, und wer eine Zeile in einen fremden Mandanten speichern will, bekommt eine Exception.

Entities aus `coworkee entity add` implementieren das Interface standardmäßig, und ihre eindeutigen Indizes gelten pro Mandant. Bei den Marken im Template gilt das für den Namen: Zwei Mandanten dürfen also beide eine Marke „Acme“ haben.

`ICurrentUser` kennt Benutzer, Mandant und Berechtigungen des Requests. Hintergrundjobs und Outbox laufen unter dem Benutzer und dem Mandanten, die sie angestoßen haben. Muss Code im Namen eines anderen handeln, etwa ein Seed, öffnet er einen Scope:

```csharp
using (CurrentUserScope.Begin(new ImpersonatedUser(adminId, tenantId)))
{
    // queries and inserts run as this user and tenant
}
```

Die Ergebnisse gecachter Queries teilen sich standardmäßig alle Benutzer eines Mandanten (`CacheScope.Tenant`).

## Mandanten und der Host

Ein Mandant hat einen Namen, eine Kennung und einen Aktiv-Status. Einer davon ist der System-Mandant, der die Installation verwaltet. Seine Administratoren legen unter *Administration > Mandanten* Mandanten an, auf Wunsch gleich mit einem ersten Administrator, und deaktivieren sie. Ist ein Mandant deaktiviert, funktionieren auch die API-Schlüssel seiner Benutzer nicht mehr.

Die Module können [Seed-Contributors](../fundamentals/persistence.md#seed-contributors) haben, die je Mandant laufen. Für einen neuen Mandanten laufen sie gleich nach dem Anlegen (von der API aus, im Hintergrund nach dem Commit, mit `context.IsNew` gleich true). Jeder spätere Migrationslauf führt sie für jeden Mandanten aus, auch für inaktive. Contributors des Migrationsprojekts laufen für einen neuen Mandanten erst mit dem nächsten Migrationslauf.

Berechtigungen wie `Features.Tenants` und `Identity.Clients.Manage` gehören dem Host. Jeder Administrator hat sie, nutzen können sie aber nur die Administratoren des System-Mandanten.

## Einstellungen auf drei Ebenen

```csharp
context.Group("Billing", "Billing")
    .Add("Billing.Currency", "Currency", SettingType.Choice, [SettingScope.Tenant], "EUR", choices: ["EUR", "USD", "CHF"])
    .Add("Billing.ApiKey", "API key", SettingType.Secret, [SettingScope.Global]);
```

Es gibt die Ebenen `Global`, `Tenant` und `User`, und der spezifischste Wert hat Vorrang: Ein Mandant kann die Standardsprache der Installation überschreiben, ein Benutzer beide. Sobald der `ISettingDefinitionContributor` registriert ist, erscheint die Einstellung auf der Admin-Seite im Reiter ihrer Ebene, ohne dass du ein Formular schreibst. Geheimnisse werden mit ASP.NET Core Data Protection verschlüsselt und landen nie im Browser. Eine Einstellung kann zusätzlich zur Regel ihrer Ebene eine eigene Berechtigung verlangen (`Add(..., permission: ...)`). Geprüft wird sie auf der Admin-Seite und bei `PUT /api/v1/settings/{scope}`.

`services.AddCoworkeeHeadScript()` bringt eine solche Einstellung mit: HTML mit Script-Tags (etwa ein Tag-Manager), das vom Layout in jede Seite eingefügt wird, sobald es eingeschaltet ist. Ändern können es nur Benutzer mit `Settings.HeadScript`. Der System-Mandant legt es für alle fest, mit `AddCoworkeeHeadScript(perOrganisation: true)` jeder Mandant für sich; siehe [Head-Skript](../modules/settings.md#head-skript).

![Einstellungsseite mit den Reitern App-Einstellungen, System und Mandant](../assets/screenshots/app-configuration-light.webp){ .shot loading=lazy }

Größere Konfigurationsblöcke beschreibst du stattdessen als typisierte Klasse. Die Werte kommen aus appsettings; was Administratoren in der Anwendung ändern, liegt in der Datenbank und wird über `IOptionsMonitor<T>` gelesen. Regeln legen fest, was sich im Browser ändern lässt:

```csharp
context.Services.AddCoworkeeSettings<MyAppSettings>(context.Configuration, rules => rules
    .Lock(s => s.Billing.Currency)          // shown disabled, never changed
    .Protect(s => s.Billing.WebhookUrl)     // editable once its lock button is pressed
    .Hide(s => s.Billing.WebhookSecret));   // never leaves the server
```

**Stand:** Version 0.0.1.x. Typisierte App-Einstellungen gelten nur für die ganze Installation (für Werte pro Mandant nimmst du normale Einstellungen), und MySQL wird nicht unterstützt, weil es dafür noch keinen EF-Core-10-Provider gibt.

## Features und Editionen

`Coworkee.Features` schaltet Teile der Anwendung pro Mandant ein und aus. Module definieren Features (`Bool`, `Int` oder `String`), Editionen bündeln Werte, und jeder Mandant bekommt eine Edition und dazu eigene abweichende Werte. Zuerst zählt der abweichende Wert, dann die Edition, dann der Standardwert.

```csharp
[RequiresFeature("Reports.Enabled")]
public sealed record CreateReport(string Name) : ICommand<Result<Guid>>;
```

Solange das Feature aus ist, antwortet der Dispatcher mit `403` und `feature.disabled`. In Blazor blenden `FeatureGate` und Navigationseinträge mit `Feature` aus, was nicht zur Edition gehört, und offene Clients bekommen Änderungen über Realtime mit.

Referenz: [Persistenz](../fundamentals/persistence.md#mandanten-und-aktueller-benutzer), [Einstellungen und App-Konfiguration](../modules/settings.md), [Features und Editionen](../modules/features.md), [Berechtigungen nur für den Host](../security/permissions.md#berechtigungen-nur-fur-den-host).
