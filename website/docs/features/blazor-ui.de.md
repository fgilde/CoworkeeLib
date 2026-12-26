---
title: "Blazor-Admin-Oberfläche mit MudBlazor und Datentabellen"
description: "Eine fertige Admin-Oberfläche mit Blazor WebAssembly und MudBlazor: Navigation, Admin-Seiten, Datentabellen mit Facetten und Ansichten, Themes, Anmeldedesigns."
---

# Blazor-Admin-Oberfläche

![Produkttabelle nach Marke gruppiert, mit dem durchschnittlichen Preis je Gruppe](../assets/screenshots/products-grouped-light.webp){ .shot loading=lazy }

Das ist die Produktliste der Demo, nach Marke gruppiert, mit dem Durchschnitt unter jeder Gruppe. Gruppieren lässt sich jede Tabelle standardmäßig. Die Seite gibt nur den Durchschnitt an, als Aggregat an der Preisspalte.

`Coworkee.Client.Blazor` ist eine Blazor-WebAssembly-Oberfläche auf MudBlazor und MudBlazor.Extensions. Sie bringt das Layout mit, ein Menü, das Berechtigungen beachtet, und die Admin-Seiten (Benutzer, Rollen, Einstellungen, Themes, Übersetzungen, Audit-Log und einige mehr). Deine App ergänzt ihre eigenen Seiten.

```csharp
builder.Services.AddCoworkeeClient(new Uri(builder.HostEnvironment.BaseAddress), options =>
{
    options.AppTitle = "MyApp";
    options.AppLogo = "logo.svg";
});
builder.Services.AddSingleton<INavigationContributor, MyAppNavigation>();
```

## Menü und Formulare

Jedes `CoworkeeNavItem` aus einem `INavigationContributor` nennt seine Berechtigung. Im Menü taucht also nur auf, was der Benutzer öffnen darf. Ändert sich eine Rolle, lädt der Client die Berechtigungen neu, und das Menü passt sich an, ohne dass die Seite neu lädt.

```csharp
public IEnumerable<CoworkeeNavItem> Items =>
[
    new("Products", "/catalog/products", Icons.Material.Outlined.ViewCarousel, CatalogPermissions.Products.View, Group: "Catalog"),
];
```

Das Menü selbst ist ein `MudExTreeView` mit Filterfeld. Benutzer können es als schmale Symbolleiste anheften.

Formulare für einfache Modelle öffnest du mit `Dialogs.ShowEditAsync(title, model, save)`. Das zeigt ein `MudExObjectEditForm` in einem Seitenblatt über die volle Höhe, das von der Seite hereinfährt, auf die geklickt wurde. Lehnt die API das Speichern ab, bleibt der Dialog offen und zeigt die Validierungsmeldungen.

Für einen Fremdschlüssel bekommst du mit einer Zeile Meta-Konfiguration einen `ODataPicker`. Sein `Filter` (ein OData-Filter, z. B. `IsActive eq true`) schränkt die angebotenen Zeilen ein und wird mit der Suche verknüpft.

## Die Datentabelle

`CoworkeeDataTable<T>` ist ein MudBlazor-Grid über einem [OData-Set](data.md). Blättern, Sortieren und Zählen erledigt der Server.

```razor
<CoworkeeDataTable T="ProductDto" EntitySet="Products" Expand="Brand" SearchFields="SearchFields"
                   CreatePermission="@CatalogPermissions.Products.Create" OnCreate="CreateAsync" OnEdit="EditAsync">
    <Columns>
        <PropertyColumn Property="p => p.Name" />
        <PropertyColumn Property="p => p.Brand!.Name" Title="Brand" />
    </Columns>
</CoworkeeDataTable>
```

Mit diesem Markup bekommen Benutzer Facetten (als Pillen über den Zeilen oder in einer Seitenleiste), einen Filter in jeder Spaltenüberschrift, den Query-Builder als *Erweiterten Filter* und die Gruppierung, indem sie eine Überschrift ziehen. Hat eine Spalte eine Facette, zeigt ihr Filter deren Optionen samt Anzahl. Beide zeigen also immer dasselbe.

Eine gespeicherte Ansicht speichert die ganze Anordnung unter einem Namen: Filter, Reihenfolge und Breite der Spalten, Gruppierung, Sortierung. Ansichten liegen in den Benutzereinstellungen und sind damit auch auf anderen Geräten da. Die Link-Schaltfläche kopiert eine Adresse, die die Tabelle genau so öffnet, wie sie gerade aussieht.

Geblättert wird mit einem Pager oder per endlosem Scrollen. Den Standard legen Administratoren fest, Benutzer können ihn überschreiben.

Der Export schreibt das ganze gefilterte Ergebnis als CSV, JSON oder Excel (mit den [Dokumentvorlagen](../modules/pdf.md) auch als PDF, Word und HTML), in einem Dialog mit Fortschritt und *Abbrechen*. *Export planen* verschickt ihn regelmäßig per Mail.

Mit `RowHref` oder `OnRowClick` öffnet ein Klick auf eine Zeile den Datensatz. Tabellen über `[Realtime]`-Entities laden neu, sobald jemand anderes eine Zeile ändert.

Zeiten kommen vom Server in UTC, und eine Tabellenspalte rechnet sie nicht um. Mit `<PropertyColumn Property="o => o.CreatedAt.Local()" Format="g" />` (`LocalTimes`, Namespace `Coworkee.Client.Blazor`) zeigst du sie in der Zeitzone des Browsers.

## Weitere Bausteine

- Strg+K öffnet auf jeder Seite die [Befehlspalette](../ui/command-palette.md). Sie findet Seiten, Datensätze aus der globalen Suche und Aktionen und gibt alles andere an den Assistenten weiter.
- `CoworkeeDetailPanel` zeigt die Details eines Listen- oder Board-Eintrags in einem Seitenbereich, gebunden an `?item={id}` ([Detailbereich](../ui/detail-panel.md)).
- `ResourceCalendar` zeigt Ressourcen nach Tagen, mit Balken, halben Tagen, Feiertagen und Tagesauswahl ([Ressourcenkalender](../ui/resource-calendar.md)).
- `CoworkeeBarChart`, `CoworkeeDonut` und `CoworkeeSparkline` zeichnen [kleine Diagramme](../ui/charts.md) ohne das Berichtsmodul.

## Themes, Anmeldung und Ladebildschirm

![Themes-Seite mit den Anmelde-Layouts Card, Split und Slide und einer Kachel pro Theme](../assets/screenshots/themes-light.webp){ .shot loading=lazy }

Coworkee liefert einundzwanzig Themes mit, Standard ist Ocean. Administratoren bearbeiten sie mit Live-Vorschau und veröffentlichen sie; danach sucht sich jeder Benutzer eins aus, dazu hellen oder dunklen Modus. So ergänzt du die eigenen Farben deiner App:

```csharp
context.Services.Configure<ThemingOptions>(themes =>
{
    themes.DefaultTheme = "Shop";
    themes.Themes.Add(new AppTheme("Shop", "Ocean", new Dictionary<string, string> { ["Primary"] = "#0a7d5a" }));
});
```

Die Anmeldeseiten des Auth-Servers übernehmen Farben, Schrift und Logo des Standard-Themes. Zur Wahl stehen [sieben Layouts](../security/sign-in-pages.md#layouts), darunter `Card`, `Split` (Bild oder Video neben dem Formular) und `Slide`, bei dem ein farbiges Feld zwischen Anmeldung und Registrierung die Seite wechselt. Ein eigenes Layout ist eine einzelne Razor-Datei im Auth-Host.

Solange WebAssembly lädt, zeigt `CoworkeeLoadingScreen` einen vom Server gerenderten Bildschirm in den Farben des Themes, mit dem echten Downloadfortschritt als Ring ums Logo. Klappt der Start nicht, wird daraus eine Fehlermeldung mit *Neu laden*.

Alles in der Oberfläche lässt sich mit `builder.Services.ReplaceComponent<CoworkeeUserMenu, MyUserMenu>()` austauschen. Das Layout ist in Teile wie `CoworkeeAppBar` und `CoworkeeNavMenu` zerlegt, du ersetzt also nur das Stück, das anders sein soll.

Dieselben Apps laufen auf Wunsch auch in einem Web-Desktop: `coworkee new Shop --airworks` legt einen [AirWorks](../web/airworks.md)-Client mit Fenstern und Taskleiste an, der sich am selben Auth-Server anmeldet und dieselbe API nutzt.

## Systemstatus

*Administration → Überwachung → Systemstatus* (`/cw/admin/system-status`, Berechtigung `Settings.Manage`, nur im System-Mandanten) zeigt den Zustand der Installation auf einer Seite:

- die Versionen von Bibliothek, App und .NET
- die Datenbank mit ausstehenden Migrationen und dem Outbox-Rückstand
- Hintergrundjobs mit den letzten Fehlern und einem Link zum Job-Dashboard
- Mails, die warten oder in den letzten sieben Tagen fehlgeschlagen sind
- Realtime-Verbindungen, Redis, Dateispeicher, maschinelle Übersetzung und den KI-Assistenten

Jedes Modul steuert seine eigene Karte über `ISystemStatusContributor` bei (`services.AddSystemStatus<T>()`), deine App kann das auch.

Die Karten verlinken auf die passenden Tools, soweit die App sie hat (`Coworkee:Services:{tool}:Url`; ein Anmelde-Proxy `{tool}-signin` wird zuerst verwendet). Ein einzelner Link ist eine Icon-Schaltfläche. Mehrere Links öffnen ein kleines Menü mit Icon und Titel je Tool.

| Karte | Zeigt | Links |
|---|---|---|
| Datenbank | Provider, Server-Version, ausstehende Migrationen, der Outbox-Rückstand (Nachrichten, die noch rausgehen), die nach einem Fehler erneut versuchten und die toten (Versuche aufgebraucht), die letzten fehlerhaften Nachrichten | WebDataStudio |
| Cache | Redis-Verbindung und ihre Latenz | WebDataStudio, Redis Commander, RedisInsight |
| Nachrichtenbus (mit `Coworkee.EventBus.RabbitMq`) | verbunden oder nicht, Server-Version, die Queue der App mit wartenden Nachrichten, Consumern und Dead Letters (`{Queue}.dead`) | RabbitMQ-Verwaltung |
| Virenschutz (mit Virenscan, `ConnectionStrings:antivirus`) | ob clamd antwortet, ClamAV-Version, Signaturdatenbank und ihr Datum; eine Warnung, solange ClamAV nach einem Start seine Signaturen lädt | keine: ClamAV hat keine Weboberfläche |

In einer eigenen Karte setzt du `Links` (`StatusLink(Title, Url, Icon, External)`, das Icon gibst du über einen Namen wie `rabbitmq` an). `services.ToolLinks(("rediscommander", "Redis Commander"), ...)` auf `CoworkeeServicesOptions` lässt die Tools weg, die die App nicht hat. Der ältere einzelne `Link` (eine Seite der App, `ExternalLink` für eine außerhalb) funktioniert weiter; sind beide gesetzt, gilt `Links`.

**Aufräumen.** Tote Outbox-Nachrichten und fehlgeschlagene Hintergrundjobs bleiben, bis sich jemand darum kümmert. Die Karten Datenbank und Hintergrund-Jobs haben dafür Schaltflächen: *Alle toten Nachrichten erneut versuchen* / *Alle toten Nachrichten löschen* und *Alle fehlgeschlagenen Jobs erneut versuchen* / *Alle fehlgeschlagenen Jobs löschen* (mit ihrer Anzahl) sowie *Erneut versuchen* / *Löschen* an jedem aufgeführten Fehler.

Jede Aktion fragt vorher nach und braucht `Settings.Manage` im System-Mandanten. Sie schreibt einen Eintrag ins Audit-Log (`SystemStatus.database` oder `SystemStatus.jobs`, die ID der Nachricht oder des Jobs oder `*`, die Anzahl) und lädt jede offene Statusseite neu. Eine erneut versuchte Nachricht kommt zurück in die Outbox, und ihre Versuche zählen wieder von vorn. Jobs laufen über Hangfire (`Requeue` und `Delete`, nie direkt über seine Tabellen).

Die API ist `POST /api/v1/system/status/actions` mit `SystemStatusActionRequest(Section, Action, Key)`. Damit eine eigene Karte Aktionen anbietet, implementierst du `ISystemStatusActions` (`Section`, `RunAsync(action, key)`) und setzt `Actions` sowie den `Key` der Probleme.

![Systemstatus mit dem Tool-Menü der Karte Cache](../assets/screenshots/system-status-tools-light.webp)

![Karten Virenschutz und Nachrichtenbus](../assets/screenshots/system-status-antivirus-messagebus-dark.webp)

## Umgebung

*Administration → Überwachung → Umgebung* (`/cw/admin/environment`) listet alle Umgebungsvariablen und Secrets des Deployments auf. Pro Ressource (Projekte, Container, Jobs) gibt es eine Karte mit ihrem Image und einer Tabelle aus Name, Wert und Herkunft. Du kannst Namen und Klartextwerte durchsuchen und mit einem Chip je Art filtern.

Die Seite ist nur für Administratoren des System-Mandanten. Es zählt ihre Rolle `admin` im System-Mandanten, nicht eine Berechtigung, die ein Administrator an andere vergeben könnte. Der Navigationseintrag erscheint sonst niemandem.

Außerdem muss das Token vom eigenen Web-Client der App kommen (`Coworkee:EnvironmentView:Clients`, vom AppHost auf den Client von `AddWeb` gesetzt). Anfragen mit einem API-Schlüssel, einem Service-Client, „Anmelden als“ oder einem Token für einen anderen Client bekommen 403 mit dem Code `environment.system_admin_only`, wie alle anderen. Gehört ein solches Token einem Administrator des System-Mandanten, lautet der Code stattdessen `environment.wrong_client`, und die Seite bittet darum, sie in der Administrations-App zu öffnen.

**Erneut anmelden.** Die Seite ist beim Öffnen gesperrt. *Entsperren* schickt den Browser über `/bff/login?returnUrl=...&prompt=login&max_age=0`, und der Benutzer meldet sich erneut an: mit dem Passwort, dann mit dem zweiten Faktor oder Passkey, falls eingerichtet. Ein externer OpenID-Connect-Anbieter wird mit `max_age=0` gefragt, das akzeptiert auch Google. Es zählt nur eine Anmeldung, bei der Zugangsdaten geprüft wurden. *Anmelden als* und *Zurück zu meinem Konto* setzen keinen neuen Zeitpunkt; letzteres stellt den eigenen des Administrators wieder her.

Der Auth-Server schreibt den Zeitpunkt dieser Anmeldung als `auth_time` in Access- und ID-Token, und eine Erneuerung behält ihn. Die API antwortet nur, solange er höchstens 5 Minuten alt ist. Danach liefert sie 401 mit dem Code `environment.step_up_required` und `WWW-Authenticate: Bearer error="insufficient_user_authentication", max_age="300"` (RFC 9470), was der BFF weiterreicht, ohne die Sitzung zu beenden.

Ein Countdown zeigt die verbleibende Zeit. Ist er bei 0 oder war der Tab länger als eine Minute verborgen, entfernt die Seite alle geladenen Werte aus dem Speicher und sperrt sich wieder. Eine stille Verlängerung gibt es nicht.

**Maskierung.** Die Liste enthält nie den Wert eines Secrets. Das gilt für:

- ein Secret einer Container-App (`secretRef`)
- eine Variable, deren Name nach Secret aussieht (`PASSWORD`, `SECRET`, `TOKEN`, `PWD`, `KEY`, `KEYS`, `HEADER`, `URI`, `CONNECTIONSTRING`, `CREDENTIAL`, alles, was mit `IDENTITY_` oder `MSI_` beginnt)
- einen Wert mit Zugangsdaten in einer Adresse (`schema://user:pass@host`)

Das Augen-Symbol holt den Wert einmal (`POST /api/v1/admin/environment/{resource}/value` mit der Art der Ressource (`kind`) und `purpose: "reveal"`; 404, wenn die Ressource das Secret nicht mehr hat) und behält ihn im Speicher, bis die Seite sich sperrt. Beim Kopieren eines Secrets wird der Wert jedes Mal geholt (`purpose: "copy"`), das Kopieren eines Klartextwerts löst keinen Aufruf aus.

*Als .env kopieren* auf einer Karte kopiert ihre Variablen im `.env`-Format. Ein Wert mit `$` steht in einfachen Anführungszeichen, damit ihn nichts expandiert. Ein `'` in so einem Wert wird `\'` geschrieben, die Form, die Docker Compose dokumentiert. Keine Form liest sich in Compose und in jedem dotenv-Parser gleich: Das Node-Paket `dotenv` behält diesen Backslash. Eine Key-Vault-Referenz wird als Kommentar mit ihrer URL kopiert.

Die Spalte Herkunft sagt, woher ein Wert kommt: *Variable*, *Secret* (ein Secret der Container-App) oder *Key Vault* (statt eines Werts steht dort seine URL). Die Seite hat keine Realtime-Updates; die Schaltfläche zum Aktualisieren lädt die Liste neu.

**Sicherheitsprotokoll.** Das Öffnen der Seite schreibt den Eintrag `EnvironmentViewed` mit der Quelle und der Zahl der Ressourcen. Jeder geholte Wert schreibt `EnvironmentValueRead` mit Ressource, Name und Zweck, nie mit dem Wert. Wird ein Administrator eines anderen Mandanten abgewiesen, wird ein fehlgeschlagenes `EnvironmentViewed` geschrieben. Die Endpunkte erscheinen nicht im Anfrageprotokoll und antworten mit `Cache-Control: no-store`.

**Woher die Werte kommen.** Lokal zeigt die Seite die Variablen des eigenen API-Prozesses. Die übrigen Ressourcen stehen im Aspire-Dashboard, das die Seite verlinkt. Setzt du in Azure Container Apps `options.EnvironmentView.Azure = true` im AppHost, zeigt sie jede Container-App und jeden Job der Ressourcengruppe der App (siehe [Deployment: die Umgebungsansicht](../hosting/deployment.md#die-umgebungsansicht)). Ohne diese Option zeigt die Seite die eigenen Variablen der API und erklärt, wie du die Azure-Quelle einschaltest.

![Die Seite Umgebung, bevor du dich neu anmeldest](../assets/screenshots/environment-locked-light.webp)

![Die Umgebung eines Deployments mit einem aufgedeckten Connection-String](../assets/screenshots/environment-dark.webp)

**Stand:** Die Admin-Seiten der Bibliothek liegen unter `/cw/admin/...` (siehe [Seiten der Bibliothek](../ui/customizing.md#seiten-der-bibliothek)). Gruppierte Zeilen lassen sich nicht virtualisieren, eine gruppierte Tabelle fällt deshalb auf den Pager zurück.

Referenz: [Client und Layout](../ui/client.md), [Datentabellen](../ui/data-table.md), [Smartphones, installierbare App und Push](../ui/phones-and-pwa.md), [Komponenten ersetzen](../ui/customizing.md), [Themes](../modules/theming.md), [Anmeldeseiten](../security/sign-in-pages.md).
