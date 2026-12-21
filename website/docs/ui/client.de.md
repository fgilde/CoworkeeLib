# Client und Layout

`Coworkee.Client.Blazor` ist eine vollständige WebAssembly-Shell: Layout, Navigation, Benutzermenü, Benachrichtigungen, Admin-Seiten für Benutzer, Gruppen, Rollen, Einstellungen, Dienste, Themes, Mail-Vorlagen und Audit-Log. Die App ergänzt ihre Seiten und Menüeinträge.

```csharp title="MyApp.Web.Client/Program.cs"
var builder = WebAssemblyHostBuilder.CreateDefault(args);
var baseAddress = new Uri(builder.HostEnvironment.BaseAddress);
builder.Services.AddCoworkeeClient(baseAddress, options =>
{
    options.AppTitle = "MyApp";
    options.AppDescription = "Modular business app for Blazor, built on Coworkee.";
    options.AboutLinks.Add(new AboutLink("Documentation", "https://framework.coworkee.de/"));
});
builder.Services.AddHttpClient<ICatalogApi, CatalogApi>(client => client.BaseAddress = baseAddress);
builder.Services.AddSingleton<INavigationContributor, MyAppNavigation>();
builder.Services.Configure<NavigationMenuOptions>(MyAppNavigation.Order);
var host = builder.Build();
await host.Services.InitializeCoworkeeClientAsync();
await host.RunAsync();
```

```razor title="Routes.razor"
@inject CoworkeeLocalizer L
<Router AppAssembly="typeof(Program).Assembly" AdditionalAssemblies="new[] { typeof(CoworkeeClientOptions).Assembly }">
    <Found Context="routeData">
        <AuthorizeRouteView RouteData="routeData" DefaultLayout="typeof(CoworkeeLayout)">
            <NotAuthorized><NotAllowed PageType="routeData.PageType" /></NotAuthorized>
        </AuthorizeRouteView>
    </Found>
    <NotFound>
        <LayoutView Layout="typeof(CoworkeeLayout)"><MudText>@L["Not found."]</MudText></LayoutView>
    </NotFound>
</Router>
```

![Dashboard des Templates](../assets/screenshots/dashboard.png){ .shot }

## Navigation

```csharp
internal sealed class MyAppNavigation : INavigationContributor
{
    private const string CatalogManagement = "Catalog Management";

    public static void Order(NavigationMenuOptions menu) => menu
        .OrderGroup("Personal", 0)
        .OrderGroup(NavigationGroups.Administration, 2)
        .OrderGroup(CatalogManagement, 3);

    public IEnumerable<CoworkeeNavItem> Items =>
    [
        new("Dashboard", "/dashboard", Icons.Material.Outlined.Dashboard, CatalogPermissions.Dashboards.View, Group: "Personal"),
        new("Products", "/catalog/products", Icons.Material.Outlined.ViewCarousel, CatalogPermissions.Products.View, Group: CatalogManagement),
        new("Brands", "/catalog/brands", Icons.Material.Outlined.Sell, CatalogPermissions.Brands.View, Group: CatalogManagement, Order: 1),
    ];
}
```

| `NavigationMenuOptions` | |
|---|---|
| `OrderGroup(name, order)` | Position einer Gruppe; unbekannte Gruppen kommen zuletzt, nach Namen |
| `Hide(hrefs)` | entfernt Einträge, auch die eingebauten Admin-Seiten |
| `ShowHome`, `HomeTitle` | der Startseiten-Link oben |
| `IconForGroup(name, icon)` | das Symbol eines Gruppenknotens |
| `Place(href, group, title?, order?)` | verschiebt einen Link der Bibliothek in eine andere Gruppe; ein Gruppenpfad wie `Administration/Localization` verschachtelt |

Die Admin-Seiten der Bibliothek liegen in Gruppen unter **Administration**: `NavigationGroups.Identity` (Benutzer, Rollen, Gruppen, eigene Berechtigungen, Anwendungen, Scopes, API-Schlüssel), `NavigationGroups.System` (Einstellungen, Mail-Einstellungen, Dienste, Mandanten, Editionen, Sicherungen), `NavigationGroups.Communication` (Mail-Vorlagen, Mail-Log), `NavigationGroups.Localization` (Sprachen, Übersetzungen) `NavigationGroups.Monitoring` (Audit-Log, Sicherheitsprotokoll, Request-Log, KI-Werkzeugaufrufe) und `NavigationGroups.UserInterface` (Themes, Kopfzeile). Die oberste Gruppe `NavigationGroups.Api` (**API**) enthält die Einträge für Entwickler: Übersicht, Referenz, SDKs, API-Schlüssel, Webhooks, MCP und Web-Komponenten (siehe [die Navigationsgruppe API](../web/http-api.md#die-navigationsgruppe-api)). Verschachtelte Gruppen sortieren sich innerhalb ihrer obersten Gruppe, die ihren Platz aus `OrderGroup` behält.

Das Menü ist ein `MudExTreeView`: Gruppen sind Knoten, das Filterfeld hebt Treffer hervor und öffnet ihre Gruppen, und die Ansicht wechselt zwischen Baum, Liste und flacher Liste. Angeheftet bleibt die Leiste als Symbolstreifen unter der App-Leiste, der Menüknopf verbreitert sie; nicht angeheftet öffnet sie sich als Überlagerung und verschwindet wieder. Ob eine oder mehrere Gruppen offen bleiben, ist ein zweiter Schalter. Beides speichert der Browser.

Einträge mit `HostOnly: true` dienen der ganzen Installation und erscheinen nur Benutzern des System-Mandanten; die Bibliothek markiert so Mandanten, Editionen, Anwendungen, Scopes, Dienste und Sicherungen, und die Einstellungsseite zeigt ihre typisierten Reiter und den Reiter System nur dort. Der Mandant kennt der Client aus `/bff/user` (`SystemTenant`, aus dem Claim `system_tenant` des Auth-Servers); Anmeldungen von vor diesem Claim zeigen alles wie bisher.

Für reine Oberflächenfälle entscheidet ein Eintrag selbst: `Visible: sp => sp.GetRequiredService<MyTips>().HasAnyAsync()` blendet ihn aus, wenn der Callback false liefert. Menü und Befehlspalette fragen ihn bei jedem Aufbau (nach der Anmeldung, nach Rechte- und Feature-Änderungen), halte ihn also billig und cache, was er lädt. Er blendet nur aus; muss der Server zustimmen, nimm eine [berechnete Berechtigung](../security/permissions.md#berechnete-berechtigungen).

![Eingeklappte Navigation](../assets/screenshots/mini-drawer.png){ .shot }

### Navigationseditor

Unter *Administration → Benutzeroberfläche → Navigation* (`/admin/navigation`, dieselbe Berechtigung wie die Kopfzeilen-Seite) ordnet ein Administrator das Menü ohne Code. Der Editor ist ein Baum, wie das Menü ihn zeigt (`MudExTreeEdit` aus MudBlazor.Extensions): **Bereiche** (die Gruppen des Menüs) sind seine Ordner, geschachtelte Bereiche deren Unterordner, jeder Link der Beiträger und jeder eigene Eintrag ein Blatt mit Symbol, Titel, Adresse, Zusammenfassung von *Sichtbar für*, einem Zeichen für einen ausgeblendeten Link und dem Zeichen für einen neuen Tab. Links und Bereiche werden in ihre Reihenfolge gezogen, in einen Bereich hinein oder aus ihm heraus; Strg und die Pfeiltasten verschieben den Eintrag mit dem Fokus (Strg+↑ und Strg+↓ zwischen seinen Nachbarn, Strg+→ einen Bereich in den Bereich darüber, Strg+← aus seinem Bereich heraus), und das Menü jedes Knotens kann dasselbe (*Nach oben*, *Nach unten*, *Einrücken*, *Ausrücken*, *Auf die oberste Ebene verschieben*, *Verschieben nach* mit jedem Bereich als Untermenü; die letzten beiden auch für Links), dazu *Bearbeiten…* (Titel und Symbol; bei einem eigenen Link auch Adresse und wie er öffnet, siehe [Wie ein Eintrag öffnet](#wie-ein-eintrag-offnet)), *Sichtbar für…* (Berechtigungen und Identitätsgruppen, dasselbe Blatt wie in der Kopfzeile) und *Ausblenden*/*Anzeigen*. Ein ausgeblendeter Link behält Bereich und Platz und verschwindet nur aus dem Menü; beigetragene Links lassen sich nur ausblenden, eigene Einträge werden gelöscht (*Löschen* oder die Entf-Taste). Ein Bereich lässt sich nur löschen, wenn er keinen Unterbereich und keinen sichtbaren Link hält; in ihm ausgeblendete Links rücken in den übergeordneten Bereich. Wie im Menü stehen die Links eines Bereichs vor seinen Unterbereichen. *Bereich hinzufügen*, *Link hinzufügen* (eine beliebige Adresse) und *Eintrag hinzufügen* (ein Bericht, eine CMS-Seite oder ein anderes Ziel eines Moduls, jeweils mit dem Hinweis, wer es öffnen darf, unter dem Titel) fügen in den ausgewählten Bereich ein; ein neuer Bereich bekommt einen Namen, den es daneben noch nicht gibt. *Alle aufklappen* und *Alle zuklappen* stehen über dem Baum. Menüs schließen, bevor ihre Dialoge öffnen. *Speichern* speichert den Baum, *Änderungen verwerfen* kehrt zum gespeicherten zurück, *Auf Standard zurücksetzen* fragt vorher und legt dann den Standardbaum in den Editor (*Speichern* speichert ihn als leere Einstellung); die drei sitzen in einer Leiste, die am unteren Fensterrand klebt, während der Baum scrollt. Speichert ein anderer Administrator, zeigt die Seite das sofort, außer sie hält ungespeicherte Änderungen; solange ein Dialog *Bearbeiten…* oder *Sichtbar für…* offen ist, wartet sie und zeigt das Speichern, wenn der Dialog schließt. Ein Speichern behält, was dieser Client nicht kennt: Zeilen von Links, deren Modul in diesem Client-Build fehlt, bleiben an ihrem Platz, und Eigenschaften einer Zeile, die eine neuere Version geschrieben hat, bleiben an ihr, auch wenn die Zeile unter einer früheren Adresse des Links (`FormerHrefs`) gespeichert ist. Ein beigetragener Link, der in dieser App gar nicht verfügbar ist (kein Modul der App definiert seine Berechtigung oder sein Feature), erscheint ausgegraut mit *Nicht verfügbar*; er lässt sich weiter verschieben und ausblenden, damit sein Platz bereitsteht, wenn das Modul zurückkommt. Die Navigation gilt für die ganze Installation, daher hängt die Markierung nie vom Mandanten des Administrators (seinen Feature-Werten) oder von der eigenen `Visible`-Prüfung eines Links für ihn ab. Der Editor sagt *Bereich* für die Gruppen des Menüs; *Gruppe* meint immer eine Identitätsgruppe. Wie die Kopfzeilen-Seite öffnet sich der Editor nur Benutzern des System-Mandanten (`HostOnly`): Die Einstellung ist global.

Sichtbar für schränkt nur ein: Ein Link behält seine Prüfungen auf Berechtigung, Feature, `HostOnly` und `Visible`, ein Berichtseintrag zeigt sich nur Benutzern, die den Bericht öffnen dürfen, und ein geleerter Bereich wird nicht angezeigt. Ausblenden ist kosmetisch, Seiten und APIs behalten ihre eigenen Prüfungen. Home bleibt zuerst und ist nicht konfigurierbar. Eine gespeicherte Navigation erreicht alle angemeldeten Benutzer sofort. Die Gruppen von *Sichtbar für* sind Gruppen des Mandanten, in dem die Einstellung ausgewertet wird: In einer Installation mit mehreren Mandanten blendet eine Gruppenbeschränkung den Eintrag in jedem anderen Mandanten aus. Die [Befehlspalette](command-palette.md) listet dieselben Einträge, die der Benutzer im Menü sieht (`VisibleNavigation`), und Palette wie *navigate* des Assistenten öffnen einen Eintrag wie das Menü (siehe [Wie ein Eintrag öffnet](#wie-ein-eintrag-offnet)); die Seitenliste des Assistenten nennt die beigetragenen Links weiter so, wie der Code sie deklariert.

Die Anordnung ist die globale Einstellung `Navigation.Items`, eine JSON-Liste in Menüreihenfolge. Eine Zeile ohne `key` ist eine Bereichszeile (`section` ist ihr Pfad, `A/B` schachtelt; `title` der Anzeigename), eine Zeile mit `key` platziert einen Link: Der `key` eines Links ist sein `Href`, eigene Einträge nutzen `link:<n>` (mit `href`) oder `kind:id` wie `report:7` (mit `target`). Die `href` eines eigenen Links ist eine relative Adresse (`/docs`) oder beginnt mit `http://` oder `https://`; eine Zeile mit anderer Adresse (`javascript:`, `data:`, `//host`) wird ignoriert. Eine Linkzeile ohne `section` steht auf oberster Ebene. Eine Bereichszeile braucht `section`, eine Linkzeile `key`; alles andere ist optional. Symbole (hier, in der Kopfzeile und auf CMS-Seiten, `NavIcons.Safe`) sind eines von: ein MudBlazor-Symbol-String (einfache SVG-Formen); der Name eines Material-Symbols, gezeichnet als sein SVG (`HelpOutline` im umrandeten Stil der Bibliothek, `Filled.Help`, `Rounded.Help`, `Sharp.Help`, `TwoTone.Help`, auch `Icons.Material.Filled.Help`; Groß- und Kleinschreibung egal); oder Klassen einer Symbolschrift mit Bindestrich oder Leerzeichen (`fas fa-home`, `bi-house`). Ein einzelnes Wort, das kein Material-Symbol nennt, bekommt das Standardsymbol, ebenso anderes Markup:

```json
[
  {"section": "Insights", "icon": "..."},
  {"key": "/shipments", "section": "Shipping", "title": "Sendungen", "hidden": false,
   "permissions": ["Shipping.Shipments.View"], "match": "Any", "groups": ["<Gruppen-Id>"]},
  {"key": "report:7", "target": "report:7", "section": "Insights", "title": "Mengen 2026"},
  {"key": "link:2", "href": "https://example.com", "openMode": "InLayout", "title": "Hilfe"}
]
```

`openMode` (`Default`, `InLayout`, `Standalone`; weggelassen: `Default`) ist, wie der Eintrag einer Zeile öffnet, für beigetragene Links, Ziele und eigene Links gleichermaßen. Vor ihm gespeicherte Zeilen mit `"newTab": true` lesen sich als `Standalone`; das nächste Speichern schreibt nur noch `openMode`.

Links, die die Liste nicht nennt, behalten ihren Platz aus dem Code und folgen ihrem Standard-Nachbarn; Namen von Links, die es nicht mehr gibt, werden ignoriert; beigetragene Links auf derselben Adresse sind ein Eintrag (der erste gewinnt); eine leere oder ungültige Einstellung ist die Navigation aus dem Code. Die `NavigationMenuOptions` im Code (`Place`, `Hide`, `OrderGroup`, `IconForGroup`) bleiben die Standards, von denen die Einstellung ausgeht: Eine App deklariert ihr Menü weiter im Code, Administratoren weichen nur davon ab.

Ein Modul fügt eigene Arten von Einträgen hinzu (der Reporting-Client tut das für `report`, der [CMS-Client](../modules/cms.md#navigation-kopfzeile-und-fuzeile) für `page`; jede Art wird einmal registriert) mit einem `INavigationTargetProvider`: die Art, was der Administrator wählen darf, welche der übergebenen Ids der aktuelle Benutzer öffnen darf, die Adresse einer Id und ein Ereignis bei Änderungen (ein Bericht geteilt oder gelöscht). `OpenMode(id)` ist, wie ein Eintrag des Ziels standardmäßig öffnet (eine Default-Interface-Methode: im Layout); es wird nach `PickableAsync` oder `OpenableAsync` gefragt, ein Provider antwortet also aus dem Geladenen und löst `Changed` aus, wenn es sich ändert. Navigation und Kopfzeile nutzen alle registrierten Provider; `Access` ist ein schreibgeschützter Text, wer ein Ziel öffnen darf, angezeigt in *Sichtbar für…*, und null heißt alle, die das Modul nutzen dürfen.

```csharp
internal sealed class DocumentTargets(IDocumentsApi documents, RealtimeClient realtime) : INavigationTargetProvider
{
    public string Kind => "document";
    public string Label => "Document";
    public string Icon => Icons.Material.Outlined.Article;
    public event Action? Changed;

    public async Task<IReadOnlyList<NavigationTarget>> PickableAsync(CancellationToken ct = default) =>
        (await documents.ListAsync(ct)).Select(d => new NavigationTarget(d.Id, d.Title, d.AccessText)).ToList();

    public async Task<IReadOnlySet<string>> OpenableAsync(IEnumerable<string> ids, CancellationToken ct = default) =>
        (await documents.OpenableAsync(ids, ct)).ToHashSet();

    public string Href(string id) => $"/documents/{id}";

    // einmal aufrufen (z. B. beim ersten PickableAsync): ein geteiltes oder gelöschtes Dokument baut Navigation und Kopfzeile neu
    public Task FollowAsync() => realtime.SubscribeAsync(RealtimeTopics.Type("Document"), _ =>
    {
        Changed?.Invoke();
        return Task.CompletedTask;
    });
}

services.AddScoped<INavigationTargetProvider, DocumentTargets>();
```

#### Wie ein Eintrag öffnet

Jeder Eintrag hat einen Öffnungsmodus (`NavOpenMode`): *Standard*, *Im Layout* oder *In neuem Tab*, gewählt unter *Öffnet* im Bearbeiten-Dialog des Eintrags. *Standard* zeigt, worauf er hinausläuft, z. B. *Standard (im Layout)*, und folgt dem Ziel:

| Eintrag | Standard |
|---|---|
| eine Seite der App | im Layout |
| ein beigetragener Link | wie der Code ihn deklariert (`new CoworkeeNavItem(..., OpenMode: NavOpenMode.Standalone)`); ohne Deklaration wie ein eigener Link, nach seiner Adresse; *Referenz* (API) und *Workflow-Designer* der Bibliothek öffnen in neuem Tab |
| ein Ziel eines Moduls | wie sein Provider sagt (`INavigationTargetProvider.OpenMode(id)`, im Layout, solange der Provider es nicht überschreibt): eine [CMS-Seite ohne das Layout der App](../modules/cms.md#ohne-layout) öffnet in neuem Tab und folgt der Seite, wenn sie sich ändert |
| ein eigener Link | zu einer anderen Website (`https://…`) in neuem Tab, zu einer Seite der App (`/docs`) im Layout |

*In neuem Tab* öffnet den Eintrag in einem neuen Tab (`noopener`), und das Menü zeigt am Ende des Eintrags ein kleines Zeichen für „in neuem Tab öffnen“, im Baum, in der Mini-Leiste und deren Bereichsmenüs. Eine Seite der App öffnet mit `embed=1` (ihre übrigen Query-Parameter bleiben), zeigt sich also [ohne App-Leiste, Navigation und Fußzeile](#eingebettete-seiten); eine Seite des Servers (`ForceLoad`) und eine andere Website öffnen so, wie sie sind.

*Im Layout* geht wie gewohnt zu einer Seite der App. Eine Seite des Servers oder eine andere Website erscheint in einem Rahmen im Layout, auf der Seite `/view?entry=<key>` (Seitenschlüssel `view`), mit Symbol und Titel des Eintrags und *In neuem Tab öffnen* oben rechts. Die Seite nimmt aus der Adresse nur den Schlüssel des Eintrags und zeigt, worauf dieser Eintrag der Navigation zeigt, die der aktuelle Benutzer sieht; ein Eintrag, den er nicht sehen darf (*Sichtbar für*, Berechtigungen, ein Ziel, das er nicht öffnen darf), ein unbekannter Schlüssel und ein Eintrag, der nicht im Layout öffnet, zeigen *Diesen Eintrag der Navigation gibt es nicht, oder Sie dürfen ihn nicht öffnen.* Eine Adresse aus dem Query-String wird nie gerahmt. Der Rahmen bekommt die Sandbox des Einbettungs-Widgets (`allow-scripts allow-same-origin allow-popups allow-forms`; eine andere Website außerdem keinen Referrer); nur eine beigetragene Seite des eigenen Servers der App läuft ohne, damit die API-Referenz funktioniert. Eigene Links laufen immer in der Sandbox, auch auf der Herkunft der App. Die Seite folgt der Navigation: Ein geänderter oder entfernter Eintrag aktualisiert sie sofort. Wie jede Seite der Bibliothek zieht sie mit `Pages.Replace("view", "/frame")` um; mit `Pages.Disable("view")` öffnen solche Einträge so, wie sie sind, im selben Tab.

Eine andere Website erscheint im Rahmen nur, wenn sie das erlaubt (`X-Frame-Options`, `frame-ancestors` ihrer Content-Security-Policy); der Bearbeiten-Dialog sagt das, wenn ein solcher Link im Layout öffnet. Auch die Content-Security-Policy der Seiten der App muss es erlauben: `UseCoworkeeSecurityHeaders` ergänzt `frame-src` der Seiten der App für angemeldete Benutzer um die Herkünfte der Einträge, die der Administrator eine andere Website im Layout zeigen lässt, eigene Links, beigetragene Links und eigene Elemente der App-Leiste (siehe [Sicherheits-Header der Web-App](../security/authentication.md#sicherheits-header-der-web-app)). Ein beigetragener Link, den der Code im Layout deklariert, bekommt seine Herkunft von der App: in `Coworkee:Bff:SecurityHeaders:Sources` (`frame-src`). Eine vor der Änderung geladene Seite behält ihre frühere Policy: Blockiert der Browser den Rahmen (oder lädt er nicht binnen 15 Sekunden), sagt die Rahmenseite das und bietet *Neu laden* und *In neuem Tab öffnen* an.

Eigene Elemente der App-Leiste folgen denselben Regeln (siehe [App-Leiste](#app-leiste)), ebenso die [Befehlspalette](command-palette.md), *navigate* des Assistenten und die [Fußzeile](#fuzeile): Ein Eintrag für einen neuen Tab öffnet dort, eine andere Website oder eine Seite des Servers im Layout auf der Rahmenseite. Der Assistent antwortet nach dem Klick, der gefragt hat, daher kann der Browser seinen neuen Tab als Popup blockieren: Die aktuelle Seite bleibt dann, wie sie ist, und die Notiz des Assistenten im Chat ist ein Link *… in neuem Tab öffnen*, der den Eintrag auf Klick des Benutzers öffnet. Der Assistent öffnet so nur Seiten der App; eine andere Website öffnet nie aus seiner Antwort. Geht die Rahmenseite zu einem anderen Eintrag, verschwindet ein Hinweis, dass der Browser den vorigen Rahmen blockiert hat, mit ihm.

![Der Bearbeiten-Dialog eines Navigationslinks mit seinem Öffnungsmodus und das Zeichen an den Einträgen, die in neuem Tab öffnen](../assets/screenshots/nav-open-mode-light.webp){ .shot loading=lazy }

![Eine andere Website im Layout auf der Rahmenseite, mit In neuem Tab öffnen](../assets/screenshots/nav-open-mode-frame-dark.webp){ .shot loading=lazy }

![Der Navigationseditor als Baum: Bereiche mit ihren Links, das Menü eines Links mit Verschieben nach, die Speicherleiste am unteren Fensterrand](../assets/screenshots/nav-tree-editor-light.webp){ .shot loading=lazy }

![Links, deren Modul nicht Teil dieser App ist, als Nicht verfügbar markiert, und das Menü Eintrag hinzufügen mit einem Bericht und CMS-Seiten, jeweils mit dem Zugriff](../assets/screenshots/cms-nav-add-entry-dark.webp){ .shot loading=lazy }

## App-Leiste

Die App-Leiste zeigt den Suchknopf der [Befehlspalette](command-palette.md) (Strg+K), Theme-Menü, Rechts-nach-links-Schalter, Dunkelmodus, Benachrichtigungen, Benutzermenü, *In neuem Tab ohne Layout öffnen* (Id `standalone`: die aktuelle Seite mit `embed=1` in neuem Tab, auf der Rahmenseite die gerahmte Seite selbst; eine Seite ohne Layout hat keine App-Leiste, dort erscheint es also nie) und den Info-Dialog; auf dem Smartphone teilen sich die Nebeneinträge ein Menü, siehe [Smartphones, installierbare App und Push](phones-and-pwa.md). Eigene Komponenten kommen so dazu:

```csharp
internal sealed class LanguageBar : IAppBarContributor
{
    public IEnumerable<AppBarItem> Items => [new AppBarItem(typeof(LanguageSwitch), Order: 10, Id: "language-switch", Title: "Language switch")];
}
```

App-Elemente stehen zwischen Suche und Sprachmenü, sortiert nach `Order`. `Id` ist der Schlüssel des Elements in der Kopfzeilen-Konfiguration (ohne Angabe der Typname der Komponente; stabil halten), `Title` sein Name auf der Admin-Seite.

### Verwaltete Kopfzeile

Unter *Administration → Benutzeroberfläche → Kopfzeile* (`/admin/header`, `Settings.Manage`, nur System-Mandant) wählt ein Administrator zuerst den Fensterrand der App-Leiste (oben, rechts, unten oder links; links und rechts sind schmale Spalten aus Symbolen) und auf Wunsch eine zweite App-Leiste an einem anderen Rand; ein kleines Bild des Fensters zeigt das Ergebnis. Dann kommt jedes Element der Leisten, die der Bibliothek wie die der Apps, in eine Leiste, deren Überlaufmenü (⋮) oder nirgends hin. Die Elemente sind ein Baum (`MudExTreeEdit`), dessen Ordner die festen Bereiche sind (*App-Leiste*, *Mehr-Menü der App-Leiste*, dasselbe für die zweite Leiste, *Ausgeblendet*): Ein Element wird innerhalb und zwischen ihnen gezogen, mit Strg und den Pfeiltasten verschoben oder mit seinem Menü (*Nach oben*, *Nach unten*, ein Bereich, *Bearbeiten…*, *Sichtbar für…*). Gelöscht werden nur Abstandhalter und eigene Elemente; die Bereiche bleiben an ihrem Platz. Menüs schließen, bevor ihre Dialoge öffnen, und das Speichern eines anderen Administrators zeigt sich sofort, außer die Seite hält ungespeicherte Änderungen (bei offenem Dialog, nachdem er schließt). Das Löschen eines eigenen Elements löscht auch sein *Sichtbar für*. Eigenschaften eines Elements, die eine neuere Version gespeichert hat (`HeaderItemSetting.Extra`), bleiben beim Speichern an ihm. *Sichtbar für…* öffnet ein Blatt von rechts, in dem das Element auf Benutzer mit Berechtigungen beschränkt wird: bei mehreren ist wahlweise eine oder sind alle nötig. Ohne Berechtigungen sieht es jeder; die Beschränkung kommt zu den eigenen Regeln eines Elements hinzu (Benachrichtigungen und Assistent brauchen weiterhin einen angemeldeten Benutzer) und folgt Änderungen der Berechtigungen des Benutzers sofort. Das Benutzermenü bleibt immer in der Leiste und für alle sichtbar. *Auf Standard zurücksetzen* fragt vorher und stellt dann die eingebaute Reihenfolge wieder her (gespeichert mit *Speichern*); es sitzt mit *Änderungen verwerfen* und *Speichern* in einer Leiste am unteren Fensterrand, die beim Scrollen der Liste sichtbar bleibt.

![Der Editor der App-Leiste: die Bereiche der Leisten als Baum, eine zweite Leiste rechts, die Speicherleiste am unteren Fensterrand](../assets/screenshots/header-tree-editor-dark.webp){ .shot loading=lazy }

Die Wahl ist die globale Einstellung `Header.Items`, eine JSON-Liste in Leistenreihenfolge:

```json
[{"id":"search","placement":"Bar"},{"id":"about","placement":"Overflow","permissions":["Settings.Manage","Audit.View"],"match":"All"},{"id":"rtl","placement":"Hidden"}]
```

`permissions` und `match` (`Any`, der Standard, oder `All`) sind optional; ohne sie gespeicherte Werte gelten weiter.

*Sichtbar für…* nimmt auch Identitätsgruppen: Das Element zeigt sich dann nur Mitgliedern einer der gewählten Gruppen oder einer ihrer Untergruppen (wer in einer Kindgruppe von *Liebherr (Global)* Mitglied ist, sieht, was auf *Liebherr (Global)* beschränkt ist). Mit Berechtigungen und Gruppen müssen beide erfüllt sein. Das hängt nicht von der Einstellung *Mitgliedschaft umfasst die Untergruppen* ab, die den Datenzugriff betrifft. Es schränkt nur ein: Es zeigt nie, was die eigenen Regeln des Elements verbergen, und ersetzt nie die Prüfungen der Seite oder API dahinter. Die Gruppen des Benutzers und ihre Vorfahren kennt der Client von `GET /api/v1/identity/groups/mine/lineage` (`GroupLineage`, scoped, lädt bei den Identitäts-Signalen neu). `groups` ist im JSON wie `permissions` optional: `{"id":"about","placement":"Bar","groups":["<Gruppen-Id>"]}`.

*Eintrag hinzufügen* und *Link hinzufügen* legen eigene Elemente in die Leisten: einen Bericht, eine CMS-Seite oder ein anderes Ziel eines Moduls (das Menü zeigt unter dem Titel, wer es öffnen darf) oder eine beliebige Adresse (intern oder extern) als Symbolschaltfläche mit Tooltip, im Überlaufmenü als Menüeintrag. *Bearbeiten…* im Menü eines Elements ändert Titel, Symbol, Adresse und wie es öffnet, nach den Regeln der Navigation ([Wie ein Eintrag öffnet](#wie-ein-eintrag-offnet)): eine andere Website standardmäßig in neuem Tab, eine Seite der App im Layout, ein Ziel wie sein Provider sagt; ein Element für einen neuen Tab zeigt das Zeichen dafür, und eines, das eine andere Website im Layout zeigt, geht zur Rahmenseite mit dem Schlüssel `header:<id>`. Es sind Elemente mit den Ids `report:<id>` und `link:<n>` und einem `link`-Objekt in `Header.Items`, z. B. `{"id":"link:1","placement":"Bar","link":{"title":"Hilfe","icon":"...","href":"https://example.com","openMode":"Standalone"}}` oder `"link":{"title":"Mengen","icon":"...","target":"report:7"}`. Ein Berichts-Element zeigt sich nur Benutzern, die den Bericht öffnen dürfen; *Sichtbar für…* schränkt weiter ein und zeigt die eigene Freigabe des Berichts schreibgeschützt über der Auswahl. Die Adresse eines Links ist relativ oder http(s) wie in der Navigation, sein Symbol ein MudBlazor-Symbol-String oder der Name einer Symbolschrift; ein Link mit anderer Adresse wird nicht angezeigt, anderes Symbol-Markup fällt auf das Link-Symbol zurück.

Die Ids der Bibliothek sind `search`, `language`, `theme`, `rtl`, `dark-mode`, `notifications`, `role`, `user`, `assistant` und `about`; `role` ist der Umschalter der [aktiven Rolle](../modules/realtime.md#aktive-rolle), sichtbar für Benutzer mit mehreren Rollen. Elemente, die die Liste nicht nennt (etwa eine später hinzugefügte App), erscheinen hinter dem Element, das in der Standardreihenfolge vor ihnen steht; Namen verschwundener Elemente werden ignoriert; ein ungültiger Wert ergibt die Standard-Kopfzeile. Gespeicherte Werte erreichen offene Seiten sofort. Ausgeblendet oder im Überlaufmenü behält die Suche Strg+K. *Abstandhalter hinzufügen* setzt einen Abstandhalter in die erste Leiste; an seinen Platz gezogen schiebt er die Elemente danach ans andere Ende der Leiste, so stehen Elemente ganz links und ganz rechts (bei einer Seitenleiste ganz oben und ganz unten). Eine Leiste kann mehrere haben, im Überlaufmenü ist ein Abstandhalter eine Linie, und das Menü eines Abstandhalters entfernt ihn. Ohne Abstandhalter stehen die Elemente einer Leiste quer über das Fenster an ihrem Ende, hinter dem Namen der App, die einer Seitenleiste oben. Abstandhalter sind Einträge in `Header.Items` mit den Ids `spacer`, `spacer-2` usw. Menüs öffnen sich weg vom Rand ihrer Leiste und vom Ende der Leiste, an dem ihr Element steht: unter einem Element am Anfang einer oberen Leiste von seiner linken Kante, am Ende von seiner rechten, aus einer unteren Leiste nach oben, aus einer Seitenleiste zur Seite. Das sagt ihnen `HeaderMenuOrigins`, das die Leiste an jedes Element weiterreicht; ein App-Element mit eigenem Menü liest es als `[CascadingParameter] HeaderMenuOrigins? Origins` und nutzt `Origins.Anchor` und `Origins.Transform`. Tooltips einer Seitenleiste öffnen sich neben dem Symbol, weg vom Rand (bei oberen und unteren Leisten darunter); ein App-Element mit Tooltip setzt `Placement="@Origins.Tooltip"`. Der schwebende Assistent und die Chat-Leiste halten Abstand zu Seiten- und unteren Leisten. Von rechts nach links wird alles gespiegelt: Eine Leiste am linken Rand steht rechts, ihre Menüs öffnen sich nach links. Auf Smartphones gibt es eine Leiste oben: Sprache, Design, Schreibrichtung, Farbmodus und Info wandern weiterhin ins Überlaufmenü, die Elemente der zweiten Leiste ebenso. Die Ränder sind die globalen Einstellungen `Header.Position` und `Header.SecondPosition` (`Top`, `Bottom`, `Left`, `Right`; ohne zweite Position keine zweite Leiste), die Plätze in `Header.Items` heißen `Bar`, `Overflow`, `SecondBar`, `SecondOverflow` und `Hidden` (ohne zweite Leiste bleiben ihre Elemente in der ersten). Ohne Leiste quer oben oder mit der Theme-Option `NavBesideAppBar` trägt die Navigation Namen der App und Menüknopf in ihrem Kopf.

Dieselbe Seite legt fest, wo der [Assistent](../modules/ai.md#wo-der-assistent-erscheint) erscheint.

Das Benutzermenü enthält *Mein Profil*, *Meine Einstellungen*, *Passwort und Sicherheit* (die Kontoseiten des Auth-Servers), *App installieren*, solange der Browser es anbietet, und *Abmelden*. Solange jemand [als anderer Benutzer angemeldet](../features/identity.md#als-anderer-benutzer-anmelden) ist, zeigt die App-Leiste *Angemeldet durch …* und das Menü *Zurück zu meinem Konto*.

![Info-Dialog](../assets/screenshots/about.png){ .shot }

## Fußzeile

`CoworkeeLayout` zeigt unter jeder Seite eine Fußzeile, wenn ein Modul Links dafür hat, auch für Besucher, die nicht angemeldet sind; ohne Links wird nichts gerendert. Ein Modul trägt mit einem `IFooterContributor` (scoped) bei: seine Links für den aktuellen Benutzer und ein Ereignis, wenn sie sich ändern. Die Fußzeile sortiert die Links aller Beitragenden nach `FooterLink.Order`, dann nach Titel; ein Beitragender, der scheitert, lässt nur seine eigenen Links weg, und ändern sich die Links zweimal kurz hintereinander, gilt die neueste Antwort. Auf einer kurzen Seite steht die Fußzeile am unteren Fensterrand: Der Hauptinhalt (`.cw-main`) ist eine Flex-Spalte mindestens so hoch wie das Fenster, und die Seite (`.cw-page`) nimmt den Platz ein; eine Seite ohne Layout behält ihr schlichtes Layout. Die [CMS-Seiten](../modules/cms.md#navigation-kopfzeile-und-fuzeile) tragen die Seiten mit *Link in der Fußzeile* bei. `FooterLink.OpenMode` folgt den Regeln der Navigation ([Wie ein Eintrag öffnet](#wie-ein-eintrag-offnet)): *Default* öffnet eine andere Website in neuem Tab und eine Seite der App an Ort und Stelle, `Standalone` eine Seite der App mit `embed=1` in neuem Tab, `InLayout` an Ort und Stelle; eine andere Website im Layout erscheint auf der Rahmenseite mit dem Schlüssel `footer:<adresse>`, die sie nur aus den Links der Fußzeile nimmt, die der aktuelle Benutzer sieht. Links der Fußzeile kommen aus Code im Browser, daher kann der Server ihre Origins nicht selbst zu `frame-src` hinzufügen: Jede solche Website gehört in `Coworkee:Bff:SecurityHeaders:Sources` (`frame-src`), sonst sagt die Rahmenseite, dass der Browser sie blockiert hat. Eine CMS-Seite ohne das Layout der App öffnet in neuem Tab. Mit `NewTab = true` geschriebene Links lesen sich als `Standalone` (veraltet).

```csharp
internal sealed class LegalLinks(CoworkeeLocalizer l) : IFooterContributor
{
    public Task<IReadOnlyList<FooterLink>> LinksAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<FooterLink>>([
            new(l["Status"], "https://status.example.com", Order: 10),   // wird so gezeigt: im Beitragenden lokalisieren; eine andere Website öffnet in neuem Tab
            new(l["Contact"], "/contact", Order: 20),
        ]);

    public event Action? Changed;   // auslösen, wenn sich die Links ändern (z. B. bei einem Realtime-Signal): die Fußzeile fragt neu
}

builder.Services.AddScoped<IFooterContributor, LegalLinks>();
```

Eine Seite ohne Layout (`LayoutState.Bare`, `?embed=1`) zeigt keine Fußzeile.

## Dialoge

Jeder Dialog der Bibliothek holt seine Optionen (`DialogOptionsEx` von MudBlazor.Extensions) an einer Stelle, `DialogOptionsContributor`, nach Art (`DialogPart`):

| Teil | Für | Standard der Bibliothek |
|---|---|---|
| `SideSheet` | Bearbeitungsformulare (`ShowEditAsync`), `ShowSideSheetAsync`, Dateivorschau, Verlauf | volle Höhe, gleitet von der Seite herein, auf die geklickt wurde |
| `RightSheet` | Info-Dialog, Versionsverlauf, Mail-Vorschau | schmal, volle Höhe, gleitet von rechts herein |
| `Small` | Rückfragen (`ConfirmAsync`) und andere kleine zentrierte Dialoge | klappt herein |
| `Fullscreen` | Code-Editor | ganzer Bildschirm |
| `Progress` | Export-Fortschritt | nicht schließbar |
| `ListItem` | ein Listeneintrag in einem Einstellungsformular | in der Größe veränderbar, verschiebbar |

Eine App ändert Teile, indem sie vom Contributor ableitet und ihn registriert (die Vorlage bringt ein leeres `MyAppDialogOptions` mit):

```csharp
internal sealed class MyAppDialogOptions : DialogOptionsContributor
{
    public override DialogOptionsEx Small() => Perspective(base.Small());
    public override DialogOptionsEx Fullscreen() => Perspective(base.Fullscreen());
    public override DialogOptionsEx Progress() => Perspective(base.Progress());
    public override DialogOptionsEx ListItem() => Perspective(base.ListItem());

    private static DialogOptionsEx Perspective(DialogOptionsEx options)
    {
        options.Animations = [AnimationType.Perspective3d];
        return options;
    }
}

builder.Services.AddSingleton<DialogOptionsContributor, MyAppDialogOptions>();
```

Jede Methode liefert eine neue Instanz. Eigene Dialoge bekommen dieselben Optionen mit `EditDialogExtensions.Small()`, `RightSheet()`, `await SideSheetAsync()` oder `CoworkeeDialogOptions.For(DialogPart.X)`.

### Dialogoptionen für Administratoren

Mit `public override bool AdminEditable => true;` bekommt die Navigation *Administration → Benutzeroberfläche → Dialogoptionen* (`/admin/dialog-options`, `Settings.Manage`, nur System-Mandant): ein Tab je Teil mit allen Optionen in einem Objekteditor, *Vorschau* öffnet einen Dialog damit, *Auf die Optionen der App zurücksetzen*. Gespeichert werden nur Teile, die von der App abweichen, in der globalen Einstellung `Dialogs.Options` (JSON je Teil, z. B. `{"Small":{"maxWidth":"Large"}}`); ein gespeicherter Teil ersetzt den Teil der App ganz, ein Side-Sheet öffnet sich trotzdem auf der geklickten Seite. Gespeicherte Werte erreichen offene Seiten sofort. Ohne `AdminEditable` (Standard) ist die Seite nicht gelistet und die Einstellung wird ignoriert.

### Lokale Kopien für Administratoren

Apps mit [Client-Entities](client-entities.de.md) bekommen *Administration → System → Datentypen* (`/admin/local-copies`, Seitenschlüssel `local-copies`, `Settings.Manage`, nur System-Mandant): jede Entitätsmenge, die eine Kopie im Browser haben könnte, mit Kopie (nur Server, Speicher, SQLite), Zeilenlimit, Paketgröße, parallelen Seiten, Aktualisierungsintervall und Standardmodus, jeweils mit dem, was sie entschieden hat, je Set bearbeitbar und auf den Code zurücksetzbar. Siehe [Zur Laufzeit ändern](client-entities.de.md#zur-laufzeit-andern-die-seite-lokale-kopien).

## Head-Skript

Mit `AddCoworkeeHeadScript()` auf dem Server pflegen Administratoren ein Skript wie einen Tag-Manager in einer Einstellung ([Einstellungen](../modules/settings.md#head-skript)), und `CoworkeeLayout` setzt es in die Seite; der Client braucht nichts. Sobald die App gestartet ist (Theme und Client-Einstellungen geladen) und wenn `HeadScript.Enabled` an und `HeadScript.Value` nicht leer ist, übergibt das Layout das HTML einmal pro Seitenaufruf an `coworkee.js`:

- Inline-JavaScript (`<script>` ohne `src`, ohne Typ oder mit einem JavaScript-Typ) läuft per `eval` im globalen Gültigkeitsbereich; ein Fehler landet als Warnung in der Browserkonsole und hält die App nicht an,
- `<script src>` und Skripte anderer Typen werden neue Tags in `<head>` mit ihren Attributen (`async`, `id`, ...),
- `<noscript>` und `<iframe>` kommen ans Ende von `<body>`.

Eine Markierung (`<meta name="cw-head-script">`) begrenzt es auf ein Einfügen pro Seitenaufruf, ein geändertes Skript gilt also nach dem Neuladen. Seiten mit `?embed=1` bekommen es ebenfalls. Das Skript läuft, nachdem die App gerendert hat: Snippets, die sich auf `document.write` oder `document.currentScript` verlassen, funktionieren nicht.

**Content-Security-Policy**: die Richtlinie von `UseCoworkeeSecurityHeaders` erlaubt kein Inline-Skript, aber `'unsafe-eval'` (Blazors Bibliotheken brauchen es); deshalb läuft Inline-Code über `eval`. Ein Skript von einem anderen Host (`https://www.googletagmanager.com`) braucht diesen Host in `script-src`, und was es sendet oder anzeigt, braucht `connect-src`, `img-src` oder `frame-src`: `Coworkee:Bff:SecurityHeaders:Sources`, siehe [Sicherheits-Header der Web-App](../security/authentication.md#sicherheits-header-der-web-app). Eine eigene Richtlinie ohne `'unsafe-eval'` führt kein Inline-Head-Skript aus.

## Eingebettete Seiten

`?embed=1` an der ersten Adresse zeigt nur die Seite: ohne App-Leiste, Menü und Assistent, mit weniger Rand. Fenster eines anderen Clients nutzen das, etwa [Seiten der Web-App in AirWorks](../web/airworks.md#seiten-der-web-app-embedapp). Das Layout behält den Modus, während der Benutzer im Rahmen navigiert.

Eine Seite verlangt dasselbe selbst über den scoped `LayoutState`: `SetBare(true)` blendet App-Leiste, Navigation, Fußzeile und Assistent aus, bis der Benutzer zu einer anderen Seite wechselt (eine andere Query auf derselben Seite behält es); eine CMS-Seite ohne Layout macht das so.

```csharp
[Inject] private LayoutState Layout { get; set; } = null!;

protected override void OnParametersSet() => Layout.SetBare(true);   // nur diese Seite, ohne Rahmen der App
```

Eine Seite, die erst nach einem Ladevorgang weiß, ob sie das Layout will (eine CMS-Seite fragt den Server), trägt `[LayoutAfterLoad]` (eine Seite der App oder der Bibliothek; es zählt die Seite, die der Router unter der Adresse rendert). Startet die App auf ihr, zeigt das Layout nur die Seite, bis sie `SetBare` aufruft: Eine Seite ohne Layout startet App-Leiste und Navigation nie, auch nicht deren Ladevorgänge. Erst später innerhalb der App erreicht, bleibt der Rahmen, bis die Seite entscheidet.

Abgemeldet (eine öffentliche CMS-Seite) fragt das Layout den Server nichts, was eine Anmeldung braucht: keine Client-Einstellungen, keine Themes zur Auswahl, keine Rechte (`PermissionStore` antwortet mit keinen), keine Gruppen (`GroupScopeState`) und keinen Realtime-Hub (`RealtimeClient` verbindet sich weder noch versucht er es erneut; eine Anmeldung lädt die App neu). Das Theme der Organisation (`/api/v1/themes/current`) und die anonymen Lesezugriffe einer Seite laden weiter, eine öffentliche Seite behält also das Aussehen des Mandanten.

## Die eigene API aufrufen

Typisierte Clients erben von `ApiClientBase`. Sie senden den CSRF-Header, den der BFF verlangt, und machen aus Problem Details eine `ApiException`:

```csharp
internal sealed class CatalogApi(HttpClient http) : ApiClientBase(http), ICatalogApi
{
    public Task<DashboardDto> GetDashboardAsync(CancellationToken cancellationToken = default) => GetAsync<DashboardDto>("api/v1/dashboard", cancellationToken);

    public Task DeleteBrandsAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, "api/v1/brands/delete", new IdsRequest(ids), cancellationToken);
}
```

Bodies gehen mit `CoworkeeJson.Web` hinaus und kommen damit zurück: Enums werden mit Namen geschrieben und aus Namen oder Zahlen gelesen, so wie die Minimal APIs der API sie annehmen und senden (siehe [OData aus dem Blazor-Client](../web/odata.md#aus-dem-blazor-client)). Ein eigener Controller (MVC) der App liest Namen in einem Body nur, wenn seine `JsonOptions` einen `JsonStringEnumConverter` haben.

`Snackbar.RunAsync(() => api.SaveAsync(...), "Saved")` führt einen Aufruf aus und zeigt Erfolg oder die Validierungsmeldungen eines Fehlers.

Die Meldung einer `ApiException` ist so, wie sie ist, lesbar: die Validierungsmeldungen (`errors`), sonst der `title` des Problems, sonst sein `code`, sonst der Status (*Request failed with status 413.*). Eine Komponente, die nur `exception.Message` zeigt, wie die Fehlerzeile von `MudExFileManager`, nennt die Regel, die den Aufruf abgelehnt hat, etwa *The file is larger than 10 MB.* statt *validation*. `Code`, `Errors`, `Title` und `Status` bleiben für Code, der danach entscheidet.

## Aktueller Benutzer

`ClientUser.From(user)` liest den angemeldeten Benutzer aus einem `ClaimsPrincipal` (`IsAuthenticated`, `UserId`, `TenantId`, `Email`, `DisplayName`); mit dem kaskadierenden Authentifizierungszustand braucht eine Seite nicht mehr. Dienste und Seiten ohne ihn injizieren das scoped `CurrentUserInfo` (registriert von `AddCoworkeeClient`):

```csharp
var me = await currentUser.GetAsync();
if (me.UserId is { } userId) { ... }
currentUser.Changed += user => ...; // Anmeldung, Abmeldung, neu ausgestellte Rechte
```

Den Claim `sub` nicht selbst parsen.

## Personen

`UserAvatar` zeigt das Bild eines Benutzers oder seine Initialen mit dem Anwesenheitspunkt (`ShowPresence`), `UserCard` Bild und Name mit optionaler zweiter Zeile. Bei anderen Personen öffnet der Avatar ein Menü mit *Chat* und *Profil*, wenn der Benutzer chatten darf; setze `OfferChat="false"`, wo er in etwas sitzt, das auf Klicks reagiert. Beide laden gebündelt und aktualisieren sich für alle, sobald jemand Name oder Bild auf der Profilseite ändert (Realtime-Topic `tenant:users`). Ohne hochgeladenes Bild zeigt der Avatar den [Gravatar](https://gravatar.com) des Benutzers, wenn es einen gibt, sonst die Initialen. Der Server legt den SHA-256 der getrimmten, kleingeschriebenen E-Mail-Adresse in die Benutzerkarte (`UserCardDto.GravatarHash`, keinen für Benutzer mit Bild), und der Browser lädt `https://gravatar.com/avatar/{hash}?s=256&d=404`; bei 404 bleiben die Initialen. gravatar.com erfährt dabei diesen Hash und die IP-Adresse des Betrachters. Die Einstellung `Theme.Gravatar` (*Gravatar-Bilder*, standardmäßig an; System, Mandant oder Benutzer, siehe [Theming](../modules/theming.md#einstellungen-berechtigung-und-endpunkte)) schaltet das ab: Dann fragt kein Browser bei gravatar.com an, und offene Seiten folgen der Änderung sofort.

![Profilseite](../assets/screenshots/profile.png){ .shot }

```razor
<UserCard UserId="entry.ActorId">@entry.CreatedAt.ToString("g")</UserCard>
<UserAvatar UserId="message.FromUserId" Size="Size.Small" ShowTooltip="true" />
```

## Stellen, die der Assistent zeigen kann

Der [Assistent](../modules/ai.md#den-nutzer-fuhren) zeigt dem Benutzer mit einer Markierung (`highlight`), wo etwas ist. Das Layout kennzeichnet seine Stellen: Menüeinträge und -gruppen (`data-nav`, `data-nav-group`; die Navigation und die Gruppen über einem Eintrag öffnen zuerst), Elemente der App-Leiste (`appbar:<id>`), die Reiter von Einstellungen, Konto und Benutzerdetail (`data-guide-tabs`, Reiter-Knöpfe `cw-guide-tab-<reiter>`), jedes Feld der Einstellungen (`setting:<reiter>:<name>`; der Reiter ist der Abschnitt einer App-Einstellung, `system`, `tenant` oder `user`) und die *Neu*-Knöpfe der Admin-Seiten (`action:<seite>:new`). Eigene Stellen markiert `GuideAnchor`; es rendert `display: contents` und lässt das Layout unverändert:

```razor
<GuideAnchor Key="action:orders:import" Label="@L["Import orders"]">
    <MudButton OnClick="ImportAsync">@L["Import"]</MudButton>
</GuideAnchor>
```

`SettingsFormRules.Apply(meta, anchorOf)` markiert die Felder eines eigenen Einstellungsformulars.

## Kontoseite

`/profile` enthält die Tabs Profil (Bild, Name, Telefon, Adresse), Sicherheit, Benachrichtigungen, Einstellungen und Datenschutz (Schlüssel `security`, `notifications`, `settings`, `privacy`); `/profile/{key}` öffnet einen direkt. Mit einem `ProfileTab` fügst du eigene hinzu:

```csharp
builder.Services.AddSingleton(new ProfileTab("Documents", "documents", typeof(MyDocuments), DocumentPermissions.Documents.View));
```

## Bausteine

| Komponente | Zweck |
|---|---|
| `PageHeader` | Titel, Beschreibung, Aktionen rechts; setzt den Browsertitel. Übergib Textschlüssel (`Title="Brands"`), es übersetzt sie selbst; ebenso `CreateText` von `CoworkeeDataTable` |
| `StickyMergeTabs` | umschließt ein `<MudTabs>`: dessen Tab-Leiste klebt an `--cw-sticky-top` (unter der oberen App-Leiste, ganz oben, wenn die Kopfleiste links, rechts oder unten sitzt, dazu die Notch eines Telefons), mit der Oberflächenfarbe als Hintergrund und einem Schatten, solange sie klebt. Erreicht eine klebende `MudExObjectEditForm`-Toolbar des offenen Panels dieselbe Linie, schrumpfen die Tabs auf ihre Breite und sitzen am Anfang der Toolbar, so hoch wie sie, die ihnen Platz lässt; auf Telefonen klebt nur diese Toolbar. Inhalt der Tab-Leiste (`<Header>` von `MudTabs`, z. B. eine Speicherleiste) klebt mit |
| `StickyActions` | die Buttons Speichern, Verwerfen und Zurücksetzen einer langen Einstellungsseite in einer Toolbar, die am unteren Fensterrand klebt (`Label` benennt sie für Screenreader, `Class` ergänzt Klassen): `<StickyActions Label="@L["Actions"]"><MudButton …>@L["Save"]</MudButton></StickyActions>`. Navigations- und Kopfzeilen-Editor sowie die Seiten für KI, Mail, Dialoge und Webhook-Einstellungen nutzen sie |
| `SettingField` | eine Einstellung eines `SettingsModel` als Bedienelement ihres Typs für Seiten, die Einstellungen selbst anordnen: Schalter, Zahl mit `Unit`, `Min` und `Max`, Auswahl (`ChoiceLabels`), Text. Rendert nichts, wenn die App die Einstellung für den Bereich nicht definiert; ein vom Host festgelegter Wert erscheint schreibgeschützt mit dem Grund |
| `PermissionGate`, `PermissionView` | rendern Inhalt nur mit einer Berechtigung |
| `PermissionPicker` | wählt Berechtigungen aus, siehe unten |
| `FeatureGate` | rendert Inhalt nur, solange ein boolesches Feature an ist (`Disabled` für den anderen Fall) |
| `GroupScopePicker` | lässt Benutzer Listen auf einige ihrer Gruppen eingrenzen, siehe [Gruppenbaum und Geltungsbereich](../features/identity.md#gruppenbaum-und-geltungsbereich) |
| `RealtimeSubscription` | ruft zurück, wenn der Server auf einem Thema veröffentlicht, z. B. `type:Brand` |
| `EntityWatch` | hält eine Detailseite mit ihrem Eintrag gleich, geht zurück, wenn er gelöscht wird |
| `NotAllowed` | was der Router statt einer verbotenen Seite zeigt, mit Wechsel zu einer Rolle, die sie erlaubt |
| `ActiveRoleMenu` | das Kopfzeilen-Element `role`: die [aktive Rolle](../modules/realtime.md#aktive-rolle) (`Nested` im Überlaufmenü) |
| `CoworkeeDataTable<T>` | [Datentabellen](data-table.md) |
| `ShowEditAsync` | aus einem Modell erzeugter Bearbeitungsdialog |
| `AuditTimeline`, `VersionHistory` | Änderungshistorie einer Entity |
| `ResourcePermissionsPanel` | Berechtigungen auf einer einzelnen Ressource |
| `LocalizedTextField` | ein Text je Sprache in einer Eingabe, siehe unten |
| `FormulaField`, `FormulaFieldExplorer` | eine Formel mit Vervollständigung, Prüfung und Feld-Explorer, siehe [Formeln](../modules/dynamic-entities.md#formeln) |

### Texte in mehreren Sprachen

`LocalizedTextField` (`Coworkee.Client.Blazor.Components.Fields`) bearbeitet einen Text je Sprache (`IReadOnlyDictionary<string, string>`, eine Sprache ohne Text hat keinen Eintrag) in einer Eingabe. Es zeigt zuerst die Sprache der Oberfläche; der Flaggen-Knopf am Anfang öffnet die Sprachen der App mit einer Markierung für die, die einen Text haben, die Flaggenreihe darunter wechselt zwischen ihnen (ein Punkt: noch kein Text), und eine leere Sprache zeigt den Text, der für sie einspringt (Englisch, sonst den ersten), grau als Platzhalter. Hat die App einen Übersetzungsdienst (*Einstellungen → Übersetzung*), bietet das Menü *Fehlende übersetzen* an (`POST /api/v1/localization/translate`, für Benutzer mit `Localization.Translate`, in die Sprachen der App, unter der Rate-Limit-Policy `ai`). `Lines` > 1 macht daraus eine mitwachsende mehrzeilige Eingabe; `Required` verlangt mindestens eine Sprache.

```razor
<LocalizedTextField @bind-Value="_titles" Label="@L["Title"]" Required="true" />
<LocalizedTextField @bind-Value="_descriptions" Label="@L["Description"]" Lines="3" MaxLength="2000" />
```

![Eine Eingabe für den Titel in jeder Sprache: das Flaggenmenü mit Markierung der gefüllten Sprachen, darunter die Chips](../assets/screenshots/localized-text-field-dark.webp){ .shot loading=lazy }

### Berechtigungsauswahl

`PermissionPicker` listet die Berechtigungsdefinitionen des Servers (`GetPermissionDefinitionsAsync`, dieselben wie auf der Rollenseite, eigene eingeschlossen) nach Gruppe mit ihren Anzeigenamen und einer Suche; die gewählten erscheinen als entfernbare Chips, nicht mehr vorhandene mit ihrem Namen. Mit `ShowMatch` und ab zwei gewählten fragt sie zusätzlich, ob eine oder alle nötig sind. `PermissionStore.HasAsync(permissions, match)` prüft eine solche Auswahl für den angemeldeten Benutzer.

```razor
<PermissionPicker @bind-Value="_permissions" ShowMatch="true" @bind-Match="_match" />

@code {
    private IReadOnlyList<string> _permissions = [];
    private PermissionMatch _match;
}
```