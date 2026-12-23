---
title: "Blazor-Admin-Oberfläche mit MudBlazor und Datentabellen"
description: "Eine fertige Admin-Oberfläche mit Blazor WebAssembly und MudBlazor: Navigation, Admin-Seiten, Datentabellen mit Facetten und Ansichten, Themes, Anmeldedesigns."
---

# Blazor-Admin-Oberfläche

![Produkttabelle nach Marke gruppiert, mit dem durchschnittlichen Preis je Gruppe](../assets/screenshots/products-grouped-light.webp){ .shot loading=lazy }

Die Produktliste der Demo, nach Marke gruppiert, unter jeder Gruppe der Durchschnitt. Gruppieren kann jede Tabelle von Haus aus; selbst angegeben hat die Seite nur den Durchschnitt, als Aggregat an der Preisspalte.

`Coworkee.Client.Blazor` ist eine Blazor-WebAssembly-Oberfläche auf MudBlazor und MudBlazor.Extensions. Layout, ein Menü, das Berechtigungen beachtet, und die Admin-Seiten (Benutzer, Rollen, Einstellungen, Themes, Übersetzungen, Audit-Log und noch ein paar mehr) sind dabei. Deine App hängt ihre eigenen Seiten daneben.

```csharp
builder.Services.AddCoworkeeClient(new Uri(builder.HostEnvironment.BaseAddress), options =>
{
    options.AppTitle = "MyApp";
    options.AppLogo = "logo.svg";
});
builder.Services.AddSingleton<INavigationContributor, MyAppNavigation>();
```

## Menü und Formulare

Jedes `CoworkeeNavItem` aus einem `INavigationContributor` nennt seine Berechtigung. Im Menü taucht also nur auf, was der Benutzer öffnen darf. Ändert sich eine Rolle, lädt der Client die Berechtigungen neu, und das Menü zieht ohne Neuladen der Seite nach.

```csharp
public IEnumerable<CoworkeeNavItem> Items =>
[
    new("Products", "/catalog/products", Icons.Material.Outlined.ViewCarousel, CatalogPermissions.Products.View, Group: "Catalog"),
];
```

Das Menü selbst ist ein `MudExTreeView` mit Filterfeld. Wer mag, heftet es als schmale Symbolleiste an.

Formulare für einfache Modelle kommen aus `Dialogs.ShowEditAsync(title, model, save)`: ein `MudExObjectEditForm` in einem Seitenblatt über die volle Höhe, das von der Seite hereinfährt, auf die geklickt wurde. Lehnt die API das Speichern ab, bleibt der Dialog offen und zeigt die Validierungsmeldungen. Ein Fremdschlüssel bekommt mit einer Zeile Meta-Konfiguration einen `ODataPicker`. Sein `Filter` (ein OData-Filter, z. B. `IsActive eq true`) schränkt die angebotenen Zeilen ein und wird mit der Suche verknüpft.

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

Aus diesem Markup bekommen Benutzer Facetten (als Pillen über den Zeilen oder in einer Seitenleiste), einen Filter in jeder Spaltenüberschrift, den Abfrage-Editor als *Erweiterten Filter* und Gruppierung per Ziehen einer Überschrift. Hat eine Spalte eine Facette, zeigt ihr Filter deren Optionen samt Anzahl. Die beiden können sich also nie widersprechen.

Gespeicherte Ansichten merken sich die ganze Anordnung unter einem Namen: Filter, Reihenfolge und Breite der Spalten, Gruppierung, Sortierung. Sie liegen in den Benutzereinstellungen und sind damit auch auf dem nächsten Gerät da. Der Link-Knopf kopiert eine Adresse, die die Tabelle genau so öffnet, wie sie gerade aussieht.

Geblättert wird mit Pager oder per endlosem Scrollen; den Standard legen Administratoren fest, Benutzer können ihn überschreiben. Der Export liefert CSV, JSON und Excel mit dem ganzen gefilterten Ergebnis (mit den [Dokumentvorlagen](../modules/pdf.md) auch PDF, Word und HTML), in einem Dialog mit Fortschritt und *Abbrechen*; *Export planen* verschickt ihn regelmäßig per Mail. `RowHref` oder `OnRowClick` öffnen eine Zeile per Klick. Tabellen über `[Realtime]`-Entities laden neu, sobald jemand anderes eine Zeile ändert. Meistens praktisch, manchmal überraschend.

Zeiten kommen vom Server in UTC, und eine Tabellenspalte formatiert ihren Wert so, wie er ist: `<PropertyColumn Property="o => o.CreatedAt.Local()" Format="g" />` (`LocalTimes`, Namespace `Coworkee.Client.Blazor`) zeigt sie in der Zeitzone des Browsers.

## Weitere Bausteine

Strg+K öffnet auf jeder Seite die [Befehlspalette](../ui/command-palette.md): Seiten, Datensätze aus der globalen Suche, Aktionen und den Assistenten als Rückfall. `CoworkeeDetailPanel` zeigt die Details eines Listen- oder Board-Eintrags in einer Schublade, gebunden an `?item={id}` ([Detailbereich](../ui/detail-panel.md)). `ResourceCalendar` stellt Ressourcen Tagen gegenüber, mit Balken, halben Tagen, Feiertagen und Tagesauswahl ([Ressourcenkalender](../ui/resource-calendar.md)), und `CoworkeeBarChart`, `CoworkeeDonut` und `CoworkeeSparkline` zeichnen [kleine Diagramme](../ui/charts.md) ohne das Berichtsmodul.

## Themes, Anmeldung und Ladebildschirm

![Themes-Seite mit den Anmelde-Layouts Card, Split und Slide und einer Kachel pro Theme](../assets/screenshots/themes-light.webp){ .shot loading=lazy }

Einundzwanzig Themes sind eingebaut, Standard ist Ocean. Administratoren bearbeiten sie mit Live-Vorschau und veröffentlichen sie; danach sucht sich jeder Benutzer eins aus, dazu hellen oder dunklen Modus. Eigene Farben bringt die App so mit:

```csharp
context.Services.Configure<ThemingOptions>(themes =>
{
    themes.DefaultTheme = "Shop";
    themes.Themes.Add(new AppTheme("Shop", "Ocean", new Dictionary<string, string> { ["Primary"] = "#0a7d5a" }));
});
```

Die Anmeldeseiten des Auth-Servers übernehmen Farben, Schrift und Logo des Standard-Themes. Zur Wahl stehen `Card`, `Split` (Bild oder Video neben dem Formular) und `Slide`, bei dem ein farbiges Feld zwischen Anmeldung und Registrierung die Seite wechselt. Ein eigenes Layout ist eine einzelne Razor-Datei im Auth-Host.

Solange WebAssembly lädt, zeigt `CoworkeeLoadingScreen` einen vom Server gerenderten Bildschirm in den Farben des Themes, mit dem echten Downloadfortschritt als Ring ums Logo. Klappt der Start nicht, wird daraus eine Fehlermeldung mit *Neu laden*.

Alles in der Oberfläche lässt sich mit `builder.Services.ReplaceComponent<CoworkeeUserMenu, MyUserMenu>()` austauschen. Das Layout ist in Teile wie `CoworkeeAppBar` und `CoworkeeNavMenu` zerlegt, du ersetzt also nur das Stück, das anders sein soll.

Dieselben Apps laufen auf Wunsch auch in einem Web-Desktop: `coworkee new Shop --airworks` legt einen [AirWorks](../web/airworks.md)-Client mit Fenstern und Taskleiste an, der sich am selben Auth-Server anmeldet und mit derselben API spricht.

## Systemstatus

*Administration → Überwachung → Systemstatus* (`/cw/admin/system-status`, Berechtigung `Settings.Manage`, nur im System-Mandanten) zeigt die Installation auf einen Blick: Versionen von Bibliothek, App und .NET, die Datenbank mit ausstehenden Migrationen und dem Outbox-Rückstand, Hintergrundjobs mit den letzten Fehlern und einem Link aufs Job-Dashboard, wartende und in den letzten sieben Tagen fehlgeschlagene Mails, Echtzeit-Verbindungen, Redis, Dateispeicher, maschinelle Übersetzung und den KI-Assistenten. Jedes Modul steuert seine eigene Karte über `ISystemStatusContributor` bei (`services.AddSystemStatus<T>()`), deine App kann das auch.

Karten führen zu den Tools dahinter, nur zu denen, die die App hat (`Coworkee:Services:{tool}:Url`, ein Anmelde-Proxy `{tool}-signin` zuerst): Ein Link ist ein Icon-Button, mehrere öffnen ein kleines Menü mit Icon und Titel je Tool.

| Karte | Zeigt | Links |
|---|---|---|
| Datenbank | Provider, Server-Version, ausstehende Migrationen, der Outbox-Rückstand (Nachrichten, die noch rausgehen), die nach einem Fehler erneut versuchten und die toten (Versuche aufgebraucht), die letzten fehlerhaften Nachrichten | WebDataStudio |
| Cache | Redis-Verbindung und ihre Latenz | WebDataStudio, Redis Commander, RedisInsight |
| Nachrichtenbus (mit `Coworkee.EventBus.RabbitMq`) | verbunden oder nicht, Server-Version, die Queue der App mit wartenden Nachrichten, Consumern und Dead Letters (`{Queue}.dead`) | RabbitMQ-Verwaltung |
| Virenschutz (mit Virenscan, `ConnectionStrings:antivirus`) | ob clamd antwortet, ClamAV-Version, Signaturdatenbank und ihr Datum; eine Warnung, solange ClamAV nach einem Start seine Signaturen lädt | keine: ClamAV hat keine Weboberfläche, diese Karte ist alles |

Eine eigene Karte setzt `Links` (`StatusLink(Title, Url, Icon, External)`, das Icon über einen Namen wie `rabbitmq`); `services.ToolLinks(("rediscommander", "Redis Commander"), ...)` auf `CoworkeeServicesOptions` lässt die Tools weg, die die App nicht hat. Der ältere einzelne `Link` (eine Seite der App, `ExternalLink` für eine außerhalb) funktioniert weiter; `Links` gewinnen, wenn beide gesetzt sind.

**Aufräumen.** Tote Outbox-Nachrichten und fehlgeschlagene Hintergrund-Jobs bleiben, bis jemand etwas mit ihnen tut, deshalb bieten die Karten Datenbank und Hintergrund-Jobs es an: *Alle toten Nachrichten erneut versuchen* / *Alle toten Nachrichten löschen* und *Alle fehlgeschlagenen Jobs erneut versuchen* / *Alle fehlgeschlagenen Jobs löschen* (mit ihrer Anzahl) sowie *Erneut versuchen* / *Löschen* an jedem aufgeführten Fehler. Jede Aktion fragt vorher nach, braucht `Settings.Manage` im System-Mandanten, schreibt einen Eintrag ins Audit-Log (`SystemStatus.database` oder `SystemStatus.jobs`, die ID der Nachricht oder des Jobs oder `*`, die Anzahl) und lädt jede offene Statusseite neu. Eine erneut versuchte Nachricht kommt mit frischen Versuchen zurück in die Outbox; Jobs gehen über Hangfire (`Requeue` und `Delete`, nie über seine Tabellen). Die API ist `POST /api/v1/system/status/actions` mit `SystemStatusActionRequest(Section, Action, Key)`; eine eigene Karte bietet Aktionen an, indem sie `ISystemStatusActions` implementiert (`Section`, `RunAsync(action, key)`) und `Actions` sowie den `Key` ihrer Probleme setzt.

![Karten Datenbank und Hintergrund-Jobs mit toten Nachrichten und fehlgeschlagenen Jobs](../assets/screenshots/system-status-cleanup-light.webp)

![Systemstatus mit dem Tool-Menü der Karte Cache](../assets/screenshots/system-status-tools-light.webp)

![Karten Virenschutz und Nachrichtenbus](../assets/screenshots/system-status-antivirus-messagebus-dark.webp)

## Umgebung

*Administration → Überwachung → Umgebung* (`/cw/admin/environment`) listet jede Umgebungsvariable und jedes Secret der Bereitstellung: eine Karte je Ressource (Projekte, Container, Jobs) mit ihrem Image, einer Tabelle aus Name, Wert und Herkunft, einer Suche über Namen und Klartextwerte und einem Chip je Art. Sie ist nur für die Administratoren des System-Mandanten: Geprüft wird ihre Rolle `admin` im System-Mandanten, keine Berechtigung, die ein Administrator an andere vergeben könnte, und der Navigationseintrag erscheint sonst niemandem. Das Token muss vom eigenen Web-Client der App kommen (`Coworkee:EnvironmentView:Clients`, das der App-Host auf den Client von `AddWeb` setzt): Ein Token, das der Administrator für einen anderen Client bekommen hat, ein API-Schlüssel, ein Service-Client oder "Anmelden als" bekommt 403 mit dem Code `environment.system_admin_only`, wie alle anderen; ein Administrator des System-Mandanten mit einem solchen Token bekommt stattdessen `environment.wrong_client`, und die Seite sagt ihm, sie in der Administrations-App zu öffnen.

**Eine frische Anmeldung.** Die Seite öffnet gesperrt. *Entsperren* schickt den Browser über `/bff/login?returnUrl=...&prompt=login&max_age=0`: Der Benutzer meldet sich erneut an (Passwort, dann der zweite Faktor oder Passkey, falls eingerichtet; ein externer OpenID-Connect-Anbieter wird mit `max_age=0` gefragt, das auch Google annimmt). Es zählt nur eine Anmeldung, die einen Nachweis geprüft hat: *Anmelden als* und *Zurück zu meinem Konto* bringen keinen neuen Zeitpunkt, letzteres stellt den eigenen des Administrators wieder her. Der Auth-Server schreibt den Zeitpunkt dieser Anmeldung als `auth_time` in Access- und ID-Token (eine Erneuerung behält ihn), und die API antwortet nur, solange er höchstens 5 Minuten alt ist; sonst 401 mit dem Code `environment.step_up_required` und `WWW-Authenticate: Bearer error="insufficient_user_authentication", max_age="300"` (RFC 9470), das der BFF weiterreicht, ohne die Sitzung zu beenden. Ein Countdown zeigt die verbleibende Zeit; bei 0 oder wenn der Tab länger als eine Minute verborgen war, verwirft die Seite alle geladenen Werte aus dem Speicher und sperrt wieder. Eine stille Verlängerung gibt es nicht.

**Maskierung.** Ein Secret einer Container-App (`secretRef`) und eine Variable, deren Name nach Secret aussieht (`PASSWORD`, `SECRET`, `TOKEN`, `PWD`, `KEY`, `KEYS`, `HEADER`, `URI`, `CONNECTIONSTRING`, `CREDENTIAL`, alles, was mit `IDENTITY_` oder `MSI_` beginnt) und ein Wert mit Zugangsdaten in einer Adresse (`schema://user:pass@host`) kommen ohne Wert: Die Liste trägt nie einen. Das Auge holt den Wert einmal (`POST /api/v1/admin/environment/{resource}/value` mit der Art der Ressource (`kind`) und `purpose: "reveal"`; ein Secret, das die Ressource nicht mehr hat, ist 404) und behält ihn im Speicher, bis die Seite sperrt; Kopieren eines Secrets holt ihn jedes Mal (`purpose: "copy"`), Kopieren eines Klartextwerts ruft nichts auf. *Als .env kopieren* auf einer Karte kopiert ihre Variablen im `.env`-Format (ein Wert mit `$` in einfachen Anführungszeichen, damit ihn nichts expandiert; ein `'` in so einem Wert wird `'` geschrieben, die Form, die Docker Compose dokumentiert. Keine Form liest sich in Compose und in jedem dotenv-Parser gleich: Das Node-Paket `dotenv` behält diesen Backslash), eine Key-Vault-Referenz als Kommentar mit ihrer URL. Die Spalte Herkunft sagt, woher ein Wert kommt: *Variable*, *Secret* (ein Secret der Container-App) oder *Key Vault* (statt eines Werts steht seine URL da). Werte werden bei Bedarf gelesen: kein Echtzeit-Update, der Aktualisieren-Button lädt die Liste neu.

**Sicherheitsprotokoll.** Das Öffnen der Seite schreibt `EnvironmentViewed` (die Quelle und die Zahl der Ressourcen), jeder geholte Wert `EnvironmentValueRead` (Ressource, Name und Zweck, nie den Wert); ein abgewiesener Administrator eines anderen Mandanten schreibt ein fehlgeschlagenes `EnvironmentViewed`. Die Endpunkte bleiben aus dem Anfrageprotokoll heraus und antworten mit `Cache-Control: no-store`.

**Woher die Werte kommen.** Lokal der eigene Prozess der API; die übrigen Ressourcen stehen im Aspire-Dashboard, das die Seite verlinkt. In Azure Container Apps mit `options.EnvironmentView.Azure = true` im App-Host jede Container-App und jeder Job der Ressourcengruppe der App (siehe [Deployment: die Umgebungsansicht](../hosting/deployment.md#die-umgebungsansicht)); ohne das zeigt die Seite die eigenen Variablen der API und sagt, wie man die Azure-Quelle einschaltet.

![Die Seite Umgebung vor der frischen Anmeldung](../assets/screenshots/environment-locked-light.webp)

![Die Umgebung einer Bereitstellung mit einem aufgedeckten Connection String](../assets/screenshots/environment-dark.webp)

**Stand:** Die Admin-Seiten der Bibliothek liegen unter `/cw/admin/...` (siehe [Seiten der Bibliothek](../ui/customizing.md#seiten-der-bibliothek)). Gruppierte Zeilen lassen sich nicht virtualisieren, eine gruppierte Tabelle fällt deshalb auf den Pager zurück.

Referenz: [Client und Layout](../ui/client.md), [Datentabellen](../ui/data-table.md), [Smartphones, installierbare App und Push](../ui/phones-and-pwa.md), [Komponenten ersetzen](../ui/customizing.md), [Themes](../modules/theming.md), [Anmeldeseiten](../security/sign-in-pages.md).
