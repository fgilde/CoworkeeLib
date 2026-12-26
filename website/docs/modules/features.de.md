# Features und Editionen

`Coworkee.Features` schaltet Teile der App pro Mandant ein und aus. Module definieren Features, Editionen bündeln Feature-Werte. Jeder Mandant hat eine Edition und kann einzelne Werte überschreiben. Das Paket enthält außerdem die Mandantenverwaltung des Hosts.

```csharp
[DependsOn(typeof(CoworkeeFeaturesModule))]
public sealed class AppModule : CoworkeeModule;
```

## Features definieren

```csharp
internal sealed class ReportFeatures : IFeatureDefinitionContributor
{
    public void Define(FeatureDefinitionContext context) =>
        context.Group("Reports", "Reports")
            .Add("Reports.Enabled", "Reports")
            .Add("Reports.MaxPerMonth", "Reports per month", FeatureType.Int, "10");
}

services.AddSingleton<IFeatureDefinitionContributor, ReportFeatures>();
```

Ein Feature hat den Typ `Bool` (Standard `false`), `Int` oder `String`. Der Wert für einen Mandanten ergibt sich in dieser Reihenfolge: seine eigene Überschreibung, der Wert seiner Edition, der Standardwert der Definition. Ohne Mandant gelten die Standardwerte.

## Features prüfen

```csharp
if (await features.IsEnabledAsync("Reports.Enabled", ct)) { ... }
var max = await features.GetValueAsync("Reports.MaxPerMonth", ct);
```

`IFeatureChecker` nutzt HybridCache als Cache. Sobald eine Edition oder die Features eines Mandanten gespeichert werden, wird er geleert.

Commands und Queries geben das Feature, das sie brauchen, genauso an wie eine Berechtigung. Solange das Feature aus ist, antwortet der Dispatcher mit `403` und dem Code `feature.disabled`:

```csharp
[RequiresFeature("Reports.Enabled")]
public sealed record CreateReport(string Name) : ICommand<Result<Guid>>;
```

Minimal APIs außerhalb des Dispatchers nutzen den Endpunktfilter:

```csharp
app.MapGet("/api/v1/reports/export", Export).RequireFeature("Reports.Enabled");
```

## Blazor

`FeatureStore` lädt die Features des aktuellen Mandanten einmal und lädt sie neu, sobald der Server per Realtime eine Änderung meldet (Topic `global:features`).

```razor
<FeatureGate Feature="Reports.Enabled">
    <ChildContent><ReportList /></ChildContent>
    <Disabled>Reports gibt es in der Pro-Edition.</Disabled>
</FeatureGate>
```

Navigationseinträge sind ausgeblendet, solange ihr Feature aus ist:

```csharp
new CoworkeeNavItem("Reports", "/reports", Icons.Material.Outlined.Assessment, Feature: "Reports.Enabled")
```

## Verwaltung

Beide Seiten gehören zum System-Mandanten. Weil jeder Administrator die Berechtigungen hat, prüft der Server zusätzlich, ob der Benutzer zum Host gehört.

- *Administration > Mandanten* (`Features.Tenants`) führt alle Mandanten mit ihrer Benutzeranzahl auf. Hier legst du Mandanten an (auf Wunsch mit einem ersten Administrator), bearbeitest, aktivierst und deaktivierst sie, weist eine Edition zu und überschreibst einzelne Features.
- Unter *Administration > Editionen* (`Features.Editions`) legst du Editionen an, benennst sie um, löschst sie und setzt ihre Feature-Werte. Löschst du eine Edition, gelten für ihre Mandanten wieder die Standardwerte.

| Endpunkt | Zweck |
|---|---|
| `GET /api/v1/features` | Werte des aktuellen Mandanten |
| `GET /api/v1/features/definitions` | alle Definitionen, gruppiert |
| `GET/POST/PUT/DELETE /api/v1/editions` | Editionen |
| `POST /api/v1/tenants`, `PUT /api/v1/tenants/{id}` | Mandanten anlegen und ändern |
| `POST /api/v1/tenants/details` | Edition, Überschreibungen und Benutzeranzahl je Mandant |
| `PUT /api/v1/tenants/{id}/features` | Edition und Überschreibungen eines Mandanten |
| OData `Tenants` | die Mandantentabelle |

## Datenbank

Das Modul ergänzt `cw.Editions` (Werte als JSON, `jsonb` unter PostgreSQL) und `cw.TenantFeatures` (Edition und Überschreibungen je Mandant). Lege eine Migration an, nachdem du das Modul hinzugefügt hast.
