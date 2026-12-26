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
| `Hide(hrefs)` | entfernt Einträge, auch die der eingebauten Admin-Seiten |
| `ShowHome`, `HomeTitle` | der Startseiten-Link oben |
| `IconForGroup(name, icon)` | das Symbol eines Gruppenknotens |
| `Place(href, group, title?, order?)` | verschiebt einen Link der Bibliothek in eine andere Gruppe; ein Gruppenpfad wie `Administration/Localization` verschachtelt |

Die Bibliothek ordnet ihre Admin-Seiten in Gruppen unter **Administration** ein:

- `NavigationGroups.Identity`: Benutzer, Rollen, Gruppen, eigene Berechtigungen, Anwendungen, Scopes, API-Schlüssel
- `NavigationGroups.System`: Einstellungen, Mail-Einstellungen, Dienste, Mandanten, Editionen, Backups
- `NavigationGroups.Communication`: Mail-Vorlagen, Mail-Log
- `NavigationGroups.Localization`: Sprachen, Übersetzungen
- `NavigationGroups.Monitoring`: Audit-Log, Sicherheitsprotokoll, Request-Log, KI-Werkzeugaufrufe
- `NavigationGroups.UserInterface`: Themes, Kopfzeile

Die oberste Gruppe `NavigationGroups.Api` (**API**) enthält die Einträge für Entwickler: Übersicht, Referenz, SDKs, API-Schlüssel, Webhooks, MCP und Web-Komponenten (siehe [die Navigationsgruppe API](../web/http-api.md#die-navigationsgruppe-api)). Verschachtelte Gruppen werden innerhalb ihrer obersten Gruppe sortiert, die ihren Platz aus `OrderGroup` behält.

Das Menü ist ein `MudExTreeView`: Gruppen sind Knoten, das Filterfeld hebt Treffer hervor und öffnet ihre Gruppen, und die Ansicht lässt sich zwischen Baum, Liste und flacher Liste umschalten. Ist die Navigation angeheftet, bleibt sie als Symbolstreifen unter der App-Leiste stehen, und die Menüschaltfläche verbreitert sie. Ist sie nicht angeheftet, öffnet sie sich als Overlay und verschwindet wieder. Ein zweiter Schalter legt fest, ob eine oder mehrere Gruppen offen bleiben. Beides speichert der Browser.

Einträge mit `HostOnly: true` betreffen die ganze Installation und erscheinen nur für Benutzer des System-Mandanten. In der Bibliothek sind das Mandanten, Editionen, Anwendungen, Scopes, Dienste und Backups. Auch die Einstellungsseite zeigt ihre typisierten Reiter und den Reiter System nur dort. Den Mandanten erfährt der Client aus `/bff/user` (`SystemTenant`, aus dem Claim `system_tenant` des Auth-Servers); Sitzungen aus der Zeit vor diesem Claim zeigen alles wie bisher.

Geht es nur um die Oberfläche, kann ein Eintrag selbst entscheiden: `Visible: sp => sp.GetRequiredService<MyTips>().HasAnyAsync()` blendet ihn aus, wenn der Callback false liefert. Menü und Befehlspalette rufen ihn bei jedem Aufbau auf (nach der Anmeldung, nach Änderungen an Berechtigungen und Features). Er sollte deshalb schnell sein und zwischenspeichern, was er lädt. Das blendet den Eintrag nur aus. Muss der Server die Regel durchsetzen, verwende eine [berechnete Berechtigung](../security/permissions.md#berechnete-berechtigungen).

![Eingeklappte Navigation](../assets/screenshots/mini-drawer.png){ .shot }

### Navigationseditor

Unter *Administration → Benutzeroberfläche → Navigation* (`/cw/admin/navigation`, dieselbe Berechtigung wie die Kopfzeilen-Seite) ordnet ein Administrator das Menü ohne Code. Der Editor zeigt das Menü als Baum (`MudExTreeEdit` aus MudBlazor.Extensions). Seine Ordner sind die **Bereiche** (die Gruppen des Menüs), verschachtelte Bereiche sind Unterordner. Jeder Link aus dem Code und jeder eigene Eintrag ist ein Blatt mit Symbol, Titel, Adresse und der Zusammenfassung von *Sichtbar für*, dazu ein Zeichen, wenn der Link ausgeblendet ist oder sich in einem neuen Tab öffnet. Der Editor sagt *Bereich* für die Gruppen des Menüs; *Gruppe* meint immer eine Identitätsgruppe.

**Verschieben**: Zieh Links und Bereiche an ihren Platz, in einen Bereich hinein oder aus ihm heraus, oder nutz die Tastatur oder das Menü des Knotens:

- Strg+↑ und Strg+↓ verschieben den Eintrag mit dem Fokus zwischen seinen Nachbarn, Strg+→ schiebt einen Bereich in den Bereich darüber, Strg+← holt den Eintrag aus seinem Bereich heraus.
- Das Menü jedes Knotens hat *Nach oben*, *Nach unten*, *Einrücken*, *Ausrücken*, *Auf die oberste Ebene verschieben* und *Verschieben nach* mit jedem Bereich als Untermenü. Die letzten beiden gibt es auch für Links.
- Wie im Menü stehen die Links eines Bereichs vor seinen Unterbereichen.

**Bearbeiten**: Das Menü eines Knotens hat außerdem diese Befehle:

- *Bearbeiten…* ändert Titel und Symbol, bei einem eigenen Link auch die Adresse und wie er sich öffnet, siehe [Wie ein Eintrag öffnet](#wie-ein-eintrag-offnet).
- *Sichtbar für…* beschränkt den Eintrag auf Berechtigungen und Identitätsgruppen, im selben Sheet wie bei der Kopfzeile.
- *Ausblenden*/*Anzeigen*: Ein ausgeblendeter Link behält Bereich und Platz und verschwindet nur aus dem Menü.
- *Löschen* (oder die Entf-Taste) entfernt eigene Einträge; Links aus dem Code lassen sich nur ausblenden. Ein Bereich lässt sich nur löschen, wenn er keinen Unterbereich und keinen sichtbaren Link enthält. Darin ausgeblendete Links rücken in den übergeordneten Bereich.

**Hinzufügen**: *Bereich hinzufügen*, *Link hinzufügen* (eine beliebige Adresse) und *Eintrag hinzufügen* fügen in den ausgewählten Bereich ein. *Eintrag hinzufügen* bietet einen Bericht, eine CMS-Seite oder ein anderes Ziel eines Moduls an, jeweils mit dem Hinweis unter dem Titel, wer es öffnen darf. Ein neuer Bereich bekommt einen Namen, den es daneben noch nicht gibt. *Alle aufklappen* und *Alle zuklappen* stehen über dem Baum. Menüs schließen sich, bevor sich ihre Dialoge öffnen.

**Speichern**: *Speichern*, *Änderungen verwerfen* und *Auf Standard zurücksetzen* stehen in einer Leiste, die am unteren Fensterrand bleibt, während der Baum scrollt.

- *Speichern* speichert den Baum, *Änderungen verwerfen* kehrt zum gespeicherten zurück.
- *Auf Standard zurücksetzen* fragt vorher und lädt dann den Standardbaum in den Editor; *Speichern* speichert ihn danach als leere Einstellung.
- Speichert ein anderer Administrator, zeigt die Seite das sofort, außer sie enthält ungespeicherte Änderungen. Solange ein Dialog *Bearbeiten…* oder *Sichtbar für…* offen ist, wartet sie, bis er geschlossen wird.
- Beim Speichern bleibt erhalten, was dieser Client nicht kennt. Zeilen von Links, deren Modul in diesem Client-Build fehlt, bleiben an ihrem Platz. Eigenschaften, die eine neuere Version in eine Zeile geschrieben hat, bleiben ebenfalls erhalten, auch wenn die Zeile unter einer früheren Adresse des Links (`FormerHrefs`) gespeichert ist.

Ein Link aus dem Code, der in dieser App gar nicht verfügbar ist (kein Modul der App definiert seine Berechtigung oder sein Feature), erscheint ausgegraut mit *Nicht verfügbar*. Du kannst ihn trotzdem verschieben und ausblenden, damit sein Platz bereitsteht, wenn das Modul zurückkommt. Die Navigation gilt für die ganze Installation. Die Markierung hängt deshalb nie vom Mandanten des Administrators (seinen Feature-Werten) ab und auch nicht davon, was die eigene `Visible`-Prüfung eines Links für diesen Administrator ergibt. Aus demselben Grund öffnet sich der Editor wie die Kopfzeilen-Seite nur für Benutzer des System-Mandanten (`HostOnly`): Die Einstellung ist global.

*Sichtbar für* kann nur einschränken: Ein Link behält seine Prüfungen auf Berechtigung, Feature, `HostOnly` und `Visible`, ein Berichtseintrag erscheint nur für Benutzer, die den Bericht öffnen dürfen, und ein leerer Bereich wird nicht angezeigt. Ausblenden ist kosmetisch, Seiten und APIs behalten ihre eigenen Prüfungen. Home steht immer an erster Stelle und ist nicht konfigurierbar. Eine gespeicherte Navigation erreicht alle angemeldeten Benutzer sofort.

Die Gruppen von *Sichtbar für* gehören zu dem Mandanten, in dem die Einstellung ausgewertet wird. In einer Installation mit mehreren Mandanten blendet eine Beschränkung auf Gruppen den Eintrag deshalb in jedem anderen Mandanten aus.

Die [Befehlspalette](command-palette.md) listet dieselben Einträge auf, die der Benutzer im Menü sieht (`VisibleNavigation`), und sowohl die Palette als auch *navigate* des Assistenten öffnen einen Eintrag wie das Menü (siehe [Wie ein Eintrag öffnet](#wie-ein-eintrag-offnet)). Die Seitenliste des Assistenten nennt die Links aus dem Code weiterhin so, wie sie dort deklariert sind.

Die Anordnung steht in der globalen Einstellung `Navigation.Items`, einer JSON-Liste in Menüreihenfolge:

- Eine Zeile ohne `key` ist eine Bereichszeile. `section` ist ihr Pfad (`A/B` verschachtelt), `title` der Anzeigename.
- Eine Zeile mit `key` platziert einen Link. Der `key` eines Links aus dem Code ist sein `Href`; eigene Einträge nutzen `link:<n>` (mit `href`) oder `kind:id` wie `report:7` (mit `target`). Eine Linkzeile ohne `section` steht auf oberster Ebene.
- Die `href` eines eigenen Links ist eine relative Adresse (`/docs`) oder beginnt mit `http://` oder `https://`. Eine Zeile mit einer anderen Adresse (`javascript:`, `data:`, `//host`) wird ignoriert.

Eine Bereichszeile braucht `section`, eine Linkzeile `key`; alles andere ist optional.

Symbole (hier, in der Kopfzeile und auf CMS-Seiten, `NavIcons.Safe`) kannst du auf drei Arten angeben:

- ein MudBlazor-Symbol-String (einfache SVG-Formen)
- der Name eines Material-Symbols, gezeichnet als dessen SVG: `HelpOutline` im Outlined-Stil der Bibliothek, `Filled.Help`, `Rounded.Help`, `Sharp.Help`, `TwoTone.Help`, auch `Icons.Material.Filled.Help`; Groß- und Kleinschreibung ist egal
- Klassen einer Symbolschrift mit Bindestrich oder Leerzeichen (`fas fa-home`, `bi-house`)

Ein einzelnes Wort, das kein Name eines Material-Symbols ist, bekommt das Standardsymbol, ebenso jedes andere Markup. Ein Beispiel für die Einstellung:

```json
[
  {"section": "Insights", "icon": "..."},
  {"key": "/shipments", "section": "Shipping", "title": "Sendungen", "hidden": false,
   "permissions": ["Shipping.Shipments.View"], "match": "Any", "groups": ["<Gruppen-Id>"]},
  {"key": "report:7", "target": "report:7", "section": "Insights", "title": "Mengen 2026"},
  {"key": "link:2", "href": "https://example.com", "openMode": "InLayout", "title": "Hilfe"}
]
```

`openMode` (`Default`, `InLayout`, `Standalone`; ohne Angabe `Default`) legt fest, wie sich der Eintrag einer Zeile öffnet, bei Links aus dem Code, Zielen und eigenen Links gleichermaßen. Ältere Zeilen mit `"newTab": true` werden als `Standalone` gelesen; das nächste Speichern schreibt nur noch `openMode`.

Einige Regeln gelten, wenn Liste und Code voneinander abweichen:

- Links, die nicht in der Liste stehen, behalten ihren Platz aus dem Code, neben ihrem Standard-Nachbarn.
- Namen von Links, die es nicht mehr gibt, werden ignoriert.
- Links aus dem Code mit derselben Adresse sind ein einziger Eintrag; verwendet wird der erste.
- Bei einer leeren oder ungültigen Einstellung gilt die Navigation aus dem Code.

Die `NavigationMenuOptions` im Code (`Place`, `Hide`, `OrderGroup`, `IconForGroup`) bleiben die Standardwerte. Eine App deklariert ihr Menü also weiter im Code, und Administratoren weichen nur davon ab.

Mit einem `INavigationTargetProvider` fügt ein Modul eigene Arten von Einträgen hinzu. Der Reporting-Client tut das für `report`, der [CMS-Client](../modules/cms.md#navigation-kopfzeile-und-fuzeile) für `page`; jede Art wird einmal registriert. Der Provider liefert die Art, was der Administrator auswählen darf, welche der übergebenen Ids der aktuelle Benutzer öffnen darf, die Adresse zu einer Id und ein Ereignis bei Änderungen (ein Bericht geteilt oder gelöscht).

`OpenMode(id)` sagt, wie sich ein Eintrag des Ziels standardmäßig öffnet (eine Default-Interface-Methode: im Layout). Es wird nach `PickableAsync` oder `OpenableAsync` aufgerufen. Ein Provider antwortet also aus dem, was er schon geladen hat, und löst `Changed` aus, wenn sich das ändert. Navigation und Kopfzeile nutzen beide alle registrierten Provider. `Access` ist ein schreibgeschützter Text dazu, wer ein Ziel öffnen darf, angezeigt in *Sichtbar für…*; null heißt: alle, die das Modul nutzen dürfen.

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

    // einmal aufrufen (z. B. beim ersten PickableAsync): wird ein Dokument geteilt oder gelöscht, werden Navigation und Kopfzeile neu aufgebaut
    public Task FollowAsync() => realtime.SubscribeAsync(RealtimeTopics.Type("Document"), _ =>
    {
        Changed?.Invoke();
        return Task.CompletedTask;
    });
}

services.AddScoped<INavigationTargetProvider, DocumentTargets>();
```

#### Wie ein Eintrag öffnet

Jeder Eintrag hat einen Öffnungsmodus (`NavOpenMode`): *Standard*, *Im Layout* oder *In neuem Tab*, gewählt unter *Öffnet* im Bearbeiten-Dialog des Eintrags. *Standard* zeigt auch, was das gerade bedeutet, z. B. *Standard (im Layout)*, und richtet sich nach dem Ziel:

| Eintrag | Standard |
|---|---|
| eine Seite der App | im Layout |
| ein Link aus dem Code | wie dort deklariert (`new CoworkeeNavItem(..., OpenMode: NavOpenMode.Standalone)`); ohne Deklaration richtet er sich wie ein eigener Link nach seiner Adresse; *Referenz* (API) und *Workflow-Designer* der Bibliothek öffnen sich in neuem Tab |
| ein Ziel eines Moduls | wie sein Provider es festlegt (`INavigationTargetProvider.OpenMode(id)`, im Layout, solange der Provider es nicht überschreibt): eine [CMS-Seite ohne das Layout der App](../modules/cms.md#ohne-layout) öffnet sich in neuem Tab, und der Eintrag passt sich an, wenn sich die Seite ändert |
| ein eigener Link | zu einer anderen Website (`https://…`) in neuem Tab, zu einer Seite der App (`/docs`) im Layout |

*In neuem Tab* öffnet den Eintrag in einem neuen Tab (`noopener`), und das Menü zeigt am Ende des Eintrags ein kleines Zeichen für „in neuem Tab öffnen“, im Baum, in der Mini-Leiste und deren Bereichsmenüs. Eine Seite der App öffnet sich mit `embed=1` (ihre übrigen Query-Parameter bleiben), erscheint also [ohne App-Leiste, Navigation und Fußzeile](#eingebettete-seiten); eine Seite des Servers (`ForceLoad`) und eine andere Website öffnen sich so, wie sie sind.

*Im Layout* führt wie gewohnt zu einer Seite der App. Eine Seite des Servers oder eine andere Website erscheint in einem Rahmen im Layout, auf der Seite `/view?entry=<key>` (Seitenschlüssel `view`), mit Symbol und Titel des Eintrags und *In neuem Tab öffnen* oben rechts.

Aus der Adresse übernimmt die Seite nur den Schlüssel des Eintrags und zeigt dessen Ziel aus der Navigation des aktuellen Benutzers. Eine Adresse aus dem Query-String wird nie in den Rahmen geladen. *Diesen Eintrag der Navigation gibt es nicht, oder Sie dürfen ihn nicht öffnen.* erscheint in diesen Fällen: Der Benutzer darf den Eintrag nicht sehen (*Sichtbar für*, Berechtigungen, ein Ziel, das er nicht öffnen darf), der Schlüssel ist unbekannt, oder der Eintrag öffnet sich nicht im Layout.

Der Rahmen bekommt die Sandbox des Einbettungs-Widgets (`allow-scripts allow-same-origin allow-popups allow-forms`; eine andere Website bekommt außerdem keinen Referrer). Nur eine im Code angelegte Seite des eigenen Servers der App läuft ohne Sandbox, damit die API-Referenz funktioniert. Eigene Links laufen immer in der Sandbox, auch auf dem Origin der App.

Die Seite folgt der Navigation: Wird ein Eintrag geändert oder entfernt, aktualisiert sie sich sofort. Wie jede Seite der Bibliothek kannst du sie mit `Pages.Replace("view", "/frame")` verlegen. Mit `Pages.Disable("view")` öffnen sich solche Einträge so, wie sie sind, im selben Tab.

Eine andere Website erscheint nur im Rahmen, wenn sie das erlaubt (`X-Frame-Options`, `frame-ancestors` ihrer Content-Security-Policy). Der Bearbeiten-Dialog weist darauf hin, wenn sich ein solcher Link im Layout öffnet.

Auch die Content-Security-Policy der App-Seiten muss es erlauben. `UseCoworkeeSecurityHeaders` ergänzt `frame-src` für angemeldete Benutzer um die Origins aller Einträge, die nach dem Willen des Administrators eine andere Website im Layout zeigen: eigene Links, Links aus dem Code und eigene Elemente der App-Leiste (siehe [Sicherheits-Header der Web-App](../security/authentication.md#sicherheits-header-der-web-app)). Deklariert der Code einen Link so, dass er sich im Layout öffnet, muss die App dessen Origin selbst in `Coworkee:Bff:SecurityHeaders:Sources` (`frame-src`) eintragen.

Eine Seite, die vor der Änderung geladen wurde, behält ihre frühere Policy. Blockiert der Browser den Rahmen oder lädt dieser nicht binnen 15 Sekunden, sagt die Rahmenseite das und bietet *Neu laden* und *In neuem Tab öffnen* an.

Eigene Elemente der App-Leiste folgen denselben Regeln (siehe [App-Leiste](#app-leiste)), ebenso die [Befehlspalette](command-palette.md), *navigate* des Assistenten und die [Fußzeile](#fuzeile): Ein Eintrag für einen neuen Tab öffnet sich dort, eine andere Website oder eine Seite des Servers im Layout auf der Rahmenseite.

Der Assistent antwortet erst einige Zeit nach dem Klick des Benutzers, deshalb kann der Browser seinen neuen Tab als Popup blockieren. Die aktuelle Seite bleibt dann, wie sie ist, und die Notiz des Assistenten im Chat ist ein Link *… in neuem Tab öffnen*, der den Eintrag öffnet, wenn der Benutzer ihn anklickt. Der Assistent öffnet auf diesem Weg nur Seiten der App, nie eine andere Website.

Wechselt die Rahmenseite zu einem anderen Eintrag, verschwindet der Hinweis, dass der Browser den vorigen Rahmen blockiert hat.

![Der Bearbeiten-Dialog eines Navigationslinks mit seinem Öffnungsmodus und das Zeichen an den Einträgen, die sich in neuem Tab öffnen](../assets/screenshots/nav-open-mode-light.webp){ .shot loading=lazy }

![Eine andere Website im Layout auf der Rahmenseite, mit In neuem Tab öffnen](../assets/screenshots/nav-open-mode-frame-dark.webp){ .shot loading=lazy }

![Der Navigationseditor als Baum: Bereiche mit ihren Links, das Menü eines Links mit Verschieben nach, die Speicherleiste am unteren Fensterrand](../assets/screenshots/nav-tree-editor-light.webp){ .shot loading=lazy }

![Links, deren Modul nicht Teil dieser App ist, als Nicht verfügbar markiert, und das Menü Eintrag hinzufügen mit einem Bericht und CMS-Seiten, jeweils mit der Angabe, wer sie öffnen darf](../assets/screenshots/cms-nav-add-entry-dark.webp){ .shot loading=lazy }

## App-Leiste

Die App-Leiste zeigt die Suchschaltfläche der [Befehlspalette](command-palette.md) (Strg+K), das Theme-Menü, den Rechts-nach-links-Schalter, den Dunkelmodus, Benachrichtigungen, das Benutzermenü und den Info-Dialog. Dazu kommt *In neuem Tab ohne Layout öffnen* (Id `standalone`): Es öffnet die aktuelle Seite mit `embed=1` in einem neuen Tab, auf der Rahmenseite die gerahmte Seite selbst. Eine Seite ohne Layout hat keine App-Leiste, dort erscheint die Schaltfläche also nie. Auf dem Smartphone teilen sich die Nebeneinträge ein Menü, siehe [Smartphones, installierbare App und Push](phones-and-pwa.md). Eigene Komponenten fügst du so hinzu:

```csharp
internal sealed class LanguageBar : IAppBarContributor
{
    public IEnumerable<AppBarItem> Items => [new AppBarItem(typeof(LanguageSwitch), Order: 10, Id: "language-switch", Title: "Language switch")];
}
```

App-Elemente stehen zwischen Suche und Sprachmenü, sortiert nach `Order`. `Id` ist der Schlüssel des Elements in der Kopfzeilen-Konfiguration (ohne Angabe der Typname der Komponente; ändere ihn später nicht mehr), `Title` sein Name auf der Admin-Seite.

### Verwaltete Kopfzeile

Unter *Administration → Benutzeroberfläche → Kopfzeile* (`/cw/admin/header`, `Settings.Manage`, nur System-Mandant) wählt ein Administrator zuerst den Fensterrand für die App-Leiste: oben, rechts, unten oder links (links und rechts sind es schmale Spalten aus Symbolen). Auf Wunsch gibt es eine zweite App-Leiste an einem anderen Rand. Ein kleines Bild des Fensters zeigt das Ergebnis.

Danach kommt jedes Element der Leisten, ob aus der Bibliothek oder aus den Apps, in eine Leiste, in deren Überlaufmenü (⋮) oder nirgendwohin. Die Elemente bilden einen Baum (`MudExTreeEdit`), dessen Ordner die festen Bereiche sind: *App-Leiste*, *Mehr-Menü der App-Leiste*, dasselbe für die zweite Leiste und *Ausgeblendet*. Ein Element lässt sich innerhalb der Bereiche und zwischen ihnen ziehen, mit Strg und den Pfeiltasten verschieben oder über sein Menü (*Nach oben*, *Nach unten*, ein Bereich, *Bearbeiten…*, *Sichtbar für…*). Löschen lassen sich nur Abstandhalter und eigene Elemente; die Bereiche bleiben an ihrem Platz. Mit einem eigenen Element wird auch sein *Sichtbar für* gelöscht. Menüs schließen sich, bevor sich ihre Dialoge öffnen.

*Sichtbar für…* öffnet von rechts ein Sheet, in dem du das Element auf Benutzer mit bestimmten Berechtigungen beschränkst. Bei mehreren legst du fest, ob eine davon reicht oder alle nötig sind. Ohne Berechtigungen sieht jeder das Element. Die Beschränkung kommt zu den eigenen Regeln eines Elements hinzu (Benachrichtigungen und Assistent brauchen weiterhin einen angemeldeten Benutzer) und reagiert sofort, wenn sich die Berechtigungen des Benutzers ändern. Das Benutzermenü bleibt immer in einer der Leisten und für alle sichtbar.

*Auf Standard zurücksetzen*, *Änderungen verwerfen* und *Speichern* stehen in einer Leiste am unteren Fensterrand, die beim Scrollen der Liste sichtbar bleibt. *Auf Standard zurücksetzen* fragt vorher und kehrt dann zu einer einzigen Leiste oben mit der eingebauten Reihenfolge zurück (gespeichert mit *Speichern*). Speichert ein anderer Administrator, zeigt die Seite das sofort, außer sie enthält ungespeicherte Änderungen; ist ein Dialog offen, wartet sie, bis er geschlossen wird. Eigenschaften eines Elements, die eine neuere Version gespeichert hat (`HeaderItemSetting.Extra`), bleiben beim Speichern erhalten.

![Der Editor der App-Leiste: die Bereiche der Leisten als Baum, eine zweite Leiste rechts, die Speicherleiste am unteren Fensterrand](../assets/screenshots/header-tree-editor-dark.webp){ .shot loading=lazy }

Die Ränder sind die globalen Einstellungen `Header.Position` und `Header.SecondPosition` (`Top`, `Bottom`, `Left`, `Right`; ohne zweite Position gibt es keine zweite Leiste). Die Elemente sind die globale Einstellung `Header.Items`, eine JSON-Liste in der Reihenfolge der Leiste. Ihre Plätze heißen `Bar`, `Overflow`, `SecondBar`, `SecondOverflow` und `Hidden` (ohne zweite Leiste bleiben deren Elemente in der ersten):

```json
[{"id":"search","placement":"Bar"},{"id":"about","placement":"Overflow","permissions":["Settings.Manage","Audit.View"],"match":"All"},{"id":"rtl","placement":"Hidden"}]
```

`permissions` und `match` (`Any`, der Standard, oder `All`) sind optional; Werte, die ohne sie gespeichert wurden, gelten weiter.

*Sichtbar für…* kennt auch Identitätsgruppen. Das Element sehen dann nur Mitglieder einer der gewählten Gruppen oder einer ihrer Untergruppen: Wer Mitglied einer Kindgruppe von *Liebherr (Global)* ist, sieht, was auf *Liebherr (Global)* beschränkt ist. Gibst du Berechtigungen und Gruppen an, muss beides erfüllt sein. Das hängt nicht von der Einstellung *Mitgliedschaft umfasst die Untergruppen* ab, denn die betrifft den Zugriff auf Daten.

*Sichtbar für…* kann nur einschränken. Es zeigt nie, was die eigenen Regeln des Elements verbergen, und ersetzt nie die Prüfungen der Seite oder API dahinter. Die Gruppen des Benutzers und ihre Vorfahren holt der Client von `GET /api/v1/identity/groups/mine/lineage` (`GroupLineage`, scoped, lädt bei den Identitäts-Signalen neu). `groups` ist im JSON wie `permissions` optional: `{"id":"about","placement":"Bar","groups":["<Gruppen-Id>"]}`.

Mit *Eintrag hinzufügen* und *Link hinzufügen* bringst du eigene Elemente in die Leisten: einen Bericht, eine CMS-Seite oder ein anderes Ziel eines Moduls (das Menü zeigt unter dem Titel, wer es öffnen darf) oder eine beliebige Adresse, intern oder extern. In einer Leiste erscheint das Element als Symbolschaltfläche mit Tooltip, im Überlaufmenü als Menüeintrag.

*Bearbeiten…* im Menü eines Elements ändert Titel, Symbol, Adresse und wie es sich öffnet. Dabei gelten die Regeln der Navigation ([Wie ein Eintrag öffnet](#wie-ein-eintrag-offnet)): Standardmäßig öffnet sich eine andere Website in neuem Tab, eine Seite der App im Layout und ein Ziel so, wie sein Provider es festlegt. Ein Element für einen neuen Tab zeigt das Zeichen dafür. Ein Element, das eine andere Website im Layout zeigt, führt zur Rahmenseite mit dem Schlüssel `header:<id>`.

In `Header.Items` sind das Elemente mit den Ids `report:<id>` und `link:<n>` und einem `link`-Objekt, z. B. `{"id":"link:1","placement":"Bar","link":{"title":"Hilfe","icon":"...","href":"https://example.com","openMode":"Standalone"}}` oder `"link":{"title":"Mengen","icon":"...","target":"report:7"}`. Ein Berichts-Element erscheint nur für Benutzer, die den Bericht öffnen dürfen. *Sichtbar für…* schränkt das weiter ein und zeigt die eigene Freigabe des Berichts schreibgeschützt über der Auswahl.

Die Adresse eines Links ist wie in der Navigation relativ oder http(s); ein Link mit einer anderen Adresse wird nicht angezeigt. Das Symbol ist ein MudBlazor-Symbol-String oder der Name aus einer Symbolschrift; bei anderem Symbol-Markup erscheint das Link-Symbol.

Die Ids der Bibliothek sind `search`, `language`, `theme`, `rtl`, `dark-mode`, `notifications`, `role`, `user`, `assistant` und `about`. `role` ist der Umschalter der [aktiven Rolle](../modules/realtime.md#aktive-rolle), sichtbar für Benutzer mit mehreren Rollen. Elemente, die nicht in der Liste stehen (etwa eine später hinzugefügte App), erscheinen hinter dem Element, das in der Standardreihenfolge vor ihnen steht. Namen von Elementen, die es nicht mehr gibt, werden ignoriert, und ein ungültiger Wert ergibt die Standard-Kopfzeile. Gespeicherte Werte erreichen offene Seiten sofort. Auch wenn die Suche ausgeblendet ist oder im Überlaufmenü steht, funktioniert Strg+K weiter.

**Abstandhalter**: *Abstandhalter hinzufügen* setzt einen Abstandhalter in die erste Leiste. Zieh ihn an seinen Platz, und er schiebt die Elemente danach ans andere Ende der Leiste. So stehen Elemente ganz links und ganz rechts (bei einer Seitenleiste ganz oben und ganz unten). Eine Leiste kann mehrere Abstandhalter haben. Im Überlaufmenü ist ein Abstandhalter eine Linie. Entfernen lässt er sich über sein Menü. Ohne Abstandhalter stehen die Elemente einer waagrechten Leiste an ihrem Ende, hinter dem Namen der App, die einer Seitenleiste oben. Abstandhalter sind Einträge in `Header.Items` mit den Ids `spacer`, `spacer-2` usw.

**Menüs und Tooltips** öffnen sich weg vom Rand ihrer Leiste und weg von dem Ende der Leiste, an dem ihr Element steht. In einer oberen Leiste öffnet sich ein Menü unter seinem Element, bei einem Element am Anfang von der linken Kante aus, bei einem am Ende von der rechten. Aus einer unteren Leiste öffnen sich Menüs nach oben, aus einer Seitenleiste zur Seite. Diese Richtungen stehen in `HeaderMenuOrigins`, das die Leiste an jedes Element weiterreicht. Hat ein Element der App ein eigenes Menü, liest es sie als `[CascadingParameter] HeaderMenuOrigins? Origins` und nutzt `Origins.Anchor` und `Origins.Transform`. Tooltips einer Seitenleiste öffnen sich neben dem Symbol, weg vom Rand, die von oberen und unteren Leisten darunter; ein Element der App mit Tooltip setzt `Placement="@Origins.Tooltip"`.

**Anordnung**: Der schwebende Assistent und die Chat-Leiste halten Abstand zu Leisten an der Seite und unten. In einem Rechts-nach-links-Layout wird alles gespiegelt: Eine Leiste am linken Rand steht rechts, und ihre Menüs öffnen sich nach links. Auf Smartphones gibt es eine Leiste oben; Sprache, Theme, Schreibrichtung, Farbmodus und Info wandern weiterhin ins Überlaufmenü, die Elemente der zweiten Leiste ebenso. Ohne waagrechte Leiste oben oder mit der Theme-Option `NavBesideAppBar` stehen der Name der App und die Menüschaltfläche im Kopf der Navigation.

Dieselbe Seite legt fest, wo der [Assistent](../modules/ai.md#wo-der-assistent-erscheint) erscheint.

Das Benutzermenü enthält *Mein Profil*, *Meine Einstellungen*, *Passwort und Sicherheit* (die Kontoseiten des Auth-Servers), *App installieren*, solange der Browser es anbietet, und *Abmelden*. Solange jemand [als anderer Benutzer angemeldet](../features/identity.md#als-anderer-benutzer-anmelden) ist, zeigt die App-Leiste *Angemeldet durch …* und das Menü *Zurück zu meinem Konto*.

![Info-Dialog](../assets/screenshots/about.png){ .shot }

## Fußzeile

`CoworkeeLayout` zeigt unter jeder Seite eine Fußzeile, wenn ein Modul Links dafür hat, auch für Besucher, die nicht angemeldet sind. Ohne Links wird nichts gerendert. Ein Modul trägt mit einem `IFooterContributor` (scoped) bei, der seine Links für den aktuellen Benutzer liefert und ein Ereignis auslöst, wenn sie sich ändern. Die [CMS-Seiten](../modules/cms.md#navigation-kopfzeile-und-fuzeile) tragen die Seiten mit *Link in der Fußzeile* bei.

Die Fußzeile sortiert die Links aller Beitragenden nach `FooterLink.Order`, dann nach Titel. Scheitert ein Beitragender, fehlen nur seine eigenen Links. Ändern sich die Links zweimal kurz hintereinander, gilt die neueste Antwort. Auf einer kurzen Seite steht die Fußzeile am unteren Fensterrand: Der Hauptinhalt (`.cw-main`) ist eine Flex-Spalte, die mindestens so hoch ist wie das Fenster, und die Seite (`.cw-page`) nimmt den übrigen Platz ein. Eine Seite ohne Layout behält ihre einfache Darstellung.

`FooterLink.OpenMode` folgt den Regeln der Navigation ([Wie ein Eintrag öffnet](#wie-ein-eintrag-offnet)):

- `Default` öffnet eine andere Website in neuem Tab und eine Seite der App im selben Tab.
- `Standalone` öffnet eine Seite der App mit `embed=1` in neuem Tab.
- `InLayout` öffnet eine Seite der App im selben Tab und eine andere Website auf der Rahmenseite mit dem Schlüssel `footer:<adresse>`. Die Rahmenseite akzeptiert die Adresse nur, wenn sie zu den Links der Fußzeile gehört, die der aktuelle Benutzer sieht.

Eine CMS-Seite ohne das Layout der App öffnet sich in neuem Tab. Links mit `NewTab = true` werden als `Standalone` gelesen (veraltet). Links der Fußzeile kommen aus Code im Browser, deshalb kann der Server ihre Origins nicht selbst zu `frame-src` hinzufügen. Trag jede solche Website in `Coworkee:Bff:SecurityHeaders:Sources` (`frame-src`) ein, sonst meldet die Rahmenseite, dass der Browser sie blockiert hat.

```csharp
internal sealed class LegalLinks(CoworkeeLocalizer l) : IFooterContributor
{
    public Task<IReadOnlyList<FooterLink>> LinksAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<FooterLink>>([
            new(l["Status"], "https://status.example.com", Order: 10),   // wird so gezeigt: im Beitragenden lokalisieren; eine andere Website öffnet sich in neuem Tab
            new(l["Contact"], "/contact", Order: 20),
        ]);

    public event Action? Changed;   // auslösen, wenn sich die Links ändern (z. B. bei einem Realtime-Signal): die Fußzeile fragt dann neu ab
}

builder.Services.AddScoped<IFooterContributor, LegalLinks>();
```

Eine Seite ohne Layout (`LayoutState.Bare`, `?embed=1`) zeigt keine Fußzeile.

## Dialoge

Jeder Dialog der Bibliothek bekommt seine Optionen (`DialogOptionsEx` von MudBlazor.Extensions) je nach Art (`DialogPart`) von einer einzigen Stelle, dem `DialogOptionsContributor`:

| Teil | Für | Standard der Bibliothek |
|---|---|---|
| `SideSheet` | Bearbeitungsformulare (`ShowEditAsync`), `ShowSideSheetAsync`, Dateivorschau, Verlauf | volle Höhe, gleitet von der Seite herein, auf der geklickt wurde |
| `RightSheet` | Info-Dialog, Versionsverlauf, Mail-Vorschau | schmal, volle Höhe, gleitet von rechts herein |
| `Small` | Rückfragen (`ConfirmAsync`) und andere kleine zentrierte Dialoge | klappt herein |
| `Fullscreen` | Code-Editor | ganzer Bildschirm |
| `Progress` | Export-Fortschritt | nicht schließbar |
| `ListItem` | ein Listeneintrag in einem Einstellungsformular | in der Größe veränderbar, verschiebbar |

Um Teile zu ändern, leitest du vom Contributor ab und registrierst deine Klasse (das Template bringt ein leeres `MyAppDialogOptions` mit):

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

Mit `public override bool AdminEditable => true;` bekommt die Navigation *Administration → Benutzeroberfläche → Dialogoptionen* (`/cw/admin/dialog-options`, `Settings.Manage`, nur System-Mandant). Die Seite hat je Teil einen Reiter mit allen Optionen in einem Objekteditor. *Vorschau* öffnet einen Dialog damit, *Auf die Optionen der App zurücksetzen* macht die Änderungen rückgängig.

Gespeichert werden nur Teile, die von der App abweichen, in der globalen Einstellung `Dialogs.Options` (JSON je Teil, z. B. `{"Small":{"maxWidth":"Large"}}`). Ein gespeicherter Teil ersetzt den Teil der App ganz, ein Side-Sheet öffnet sich trotzdem auf der angeklickten Seite. Gespeicherte Werte erreichen offene Seiten sofort. Ohne `AdminEditable` (Standard) erscheint die Seite nicht im Menü, und die Einstellung wird ignoriert.

### Lokale Kopien für Administratoren

Apps mit [Client-Entities](client-entities.de.md) bekommen die Seite *Administration → System → Datentypen* (`/cw/admin/local-copies`, Seitenschlüssel `local-copies`, `Settings.Manage`, nur System-Mandant). Sie listet jedes Entity-Set auf, das eine Kopie im Browser haben könnte, mit Kopie (nur Server, Speicher, SQLite), Zeilenlimit, Paketgröße, parallelen Seiten, Aktualisierungsintervall und Standardmodus. Zu jedem Wert steht dabei, wodurch er festgelegt ist. Du kannst die Werte je Set bearbeiten und auf den Code zurücksetzen. Siehe [Zur Laufzeit ändern](client-entities.de.md#zur-laufzeit-andern-die-seite-lokale-kopien).

## Head-Skript

Mit `AddCoworkeeHeadScript()` auf dem Server pflegen Administratoren ein Skript wie einen Tag-Manager in einer Einstellung ([Einstellungen](../modules/settings.md#head-skript)), und `CoworkeeLayout` setzt es in die Seite ein. Im Client musst du nichts ändern. Sobald die App gestartet ist (Theme und Client-Einstellungen geladen), übergibt das Layout das HTML einmal pro Seitenaufruf an `coworkee.js`, vorausgesetzt, `HeadScript.Enabled` ist an und `HeadScript.Value` nicht leer:

- Inline-JavaScript (`<script>` ohne `src`, ohne Typ oder mit einem JavaScript-Typ) läuft per `eval` im globalen Gültigkeitsbereich; ein Fehler landet als Warnung in der Browserkonsole und hält die App nicht an,
- `<script src>` und Skripte anderer Typen werden neue Tags in `<head>` mit ihren Attributen (`async`, `id`, ...),
- `<noscript>` und `<iframe>` kommen ans Ende von `<body>`.

Eine Markierung (`<meta name="cw-head-script">`) sorgt dafür, dass das Skript pro Seitenaufruf nur einmal eingefügt wird. Ein geändertes Skript gilt also erst nach dem Neuladen. Seiten mit `?embed=1` bekommen es ebenfalls. Das Skript läuft, nachdem die App gerendert hat: Snippets, die sich auf `document.write` oder `document.currentScript` verlassen, funktionieren nicht.

**Content-Security-Policy**: Die Policy von `UseCoworkeeSecurityHeaders` erlaubt keine Inline-Skripte, wohl aber `'unsafe-eval'`, weil die Bibliotheken von Blazor es brauchen. Deshalb läuft Inline-Code über `eval`. Ein Skript von einem anderen Host (`https://www.googletagmanager.com`) braucht diesen Host in `script-src`, und was es sendet oder anzeigt, braucht `connect-src`, `img-src` oder `frame-src`: `Coworkee:Bff:SecurityHeaders:Sources`, siehe [Sicherheits-Header der Web-App](../security/authentication.md#sicherheits-header-der-web-app). Mit einer eigenen Policy ohne `'unsafe-eval'` laufen keine Inline-Skripte im Head.

## Eingebettete Seiten

Mit `?embed=1` an der ersten Adresse erscheint nur die Seite: ohne App-Leiste, Menü und Assistent, mit weniger Rand. Fenster eines anderen Clients nutzen das, etwa [Seiten der Web-App in AirWorks](../web/airworks.md#seiten-der-web-app-embedapp). Der Modus bleibt erhalten, während der Benutzer im Rahmen navigiert.

Eine Seite kann das auch selbst über den scoped `LayoutState` anfordern: `SetBare(true)` blendet App-Leiste, Navigation, Fußzeile und Assistent aus, bis der Benutzer zu einer anderen Seite wechselt (eine andere Query auf derselben Seite ändert daran nichts); eine CMS-Seite ohne Layout macht das so.

```csharp
[Inject] private LayoutState Layout { get; set; } = null!;

protected override void OnParametersSet() => Layout.SetBare(true);   // nur diese Seite, ohne Rahmen der App
```

Manche Seiten wissen erst nach dem Laden, ob sie das Layout wollen; eine CMS-Seite zum Beispiel fragt den Server. Eine solche Seite bekommt `[LayoutAfterLoad]` (eine Seite der App oder der Bibliothek; es zählt die Seite, die der Router unter der Adresse rendert). Startet die App auf ihr, zeigt das Layout nur die Seite, bis sie `SetBare` aufruft. Eine Seite ohne Layout startet App-Leiste und Navigation also nie, und auch deren Daten werden nicht geladen. Kommt der Benutzer erst später innerhalb der App auf die Seite, bleibt der Rahmen, bis sie entscheidet.

Ist niemand angemeldet (eine öffentliche CMS-Seite), fragt das Layout beim Server nichts ab, was eine Anmeldung braucht: keine Client-Einstellungen, keine Themes zur Auswahl, keine Berechtigungen (`PermissionStore` liefert keine), keine Gruppen (`GroupScopeState`) und keinen Realtime-Hub (`RealtimeClient` verbindet sich nicht und versucht es auch nicht erneut; eine Anmeldung lädt die App neu). Das Theme des Mandanten (`/api/v1/themes/current`) und die anonymen Lesezugriffe einer Seite laden weiterhin, eine öffentliche Seite hat also das Aussehen des Mandanten.

## Die eigene API aufrufen

Typisierte Clients leiten von `ApiClientBase` ab. Sie senden den CSRF-Header, den der BFF verlangt, und machen aus Problem Details eine `ApiException`:

```csharp
internal sealed class CatalogApi(HttpClient http) : ApiClientBase(http), ICatalogApi
{
    public Task<DashboardDto> GetDashboardAsync(CancellationToken cancellationToken = default) => GetAsync<DashboardDto>("api/v1/dashboard", cancellationToken);

    public Task DeleteBrandsAsync(IReadOnlyList<Guid> ids, CancellationToken cancellationToken = default) =>
        SendAsync(HttpMethod.Post, "api/v1/brands/delete", new IdsRequest(ids), cancellationToken);
}
```

Request- und Response-Bodys nutzen `CoworkeeJson.Web`: Enums werden mit Namen geschrieben und aus Namen oder Zahlen gelesen, so wie die Minimal APIs der API sie annehmen und senden (siehe [OData aus dem Blazor-Client](../web/odata.md#aus-dem-blazor-client)). Ein eigener Controller (MVC) liest Enum-Namen in einem Body nur, wenn seine `JsonOptions` einen `JsonStringEnumConverter` haben.

`Snackbar.RunAsync(() => api.SaveAsync(...), "Saved")` führt einen Aufruf aus und zeigt Erfolg oder die Validierungsmeldungen eines Fehlers.

Die Meldung einer `ApiException` kannst du so anzeigen, wie sie ist. Sie besteht aus den Validierungsmeldungen (`errors`), sonst dem `title` des Problems, sonst seinem `code`, sonst dem Status (*Request failed with status 413.*). Eine Komponente, die nur `exception.Message` zeigt, wie die Fehlerzeile von `MudExFileManager`, nennt deshalb die Regel, die den Aufruf abgelehnt hat, etwa *The file is larger than 10 MB.* statt *validation*. `Code`, `Errors`, `Title` und `Status` sind für Code da, der Fehler unterscheiden muss.

## Aktueller Benutzer

`ClientUser.From(user)` liest den angemeldeten Benutzer aus einem `ClaimsPrincipal` (`IsAuthenticated`, `UserId`, `TenantId`, `Email`, `DisplayName`); mit dem kaskadierenden Authentifizierungszustand ist das alles, was eine Seite braucht. Dienste und Seiten ohne ihn injizieren das scoped `CurrentUserInfo` (registriert von `AddCoworkeeClient`):

```csharp
var me = await currentUser.GetAsync();
if (me.UserId is { } userId) { ... }
currentUser.Changed += user => ...; // Anmeldung, Abmeldung, neu ausgestellte Berechtigungen
```

Parse den Claim `sub` nicht selbst.

## Personen

`UserAvatar` zeigt das Bild eines Benutzers oder seine Initialen mit dem Anwesenheitspunkt (`ShowPresence`), `UserCard` zeigt Bild und Name mit optionaler zweiter Zeile. Bei anderen Personen öffnet der Avatar ein Menü mit *Chat* und *Profil*, wenn der Benutzer chatten darf; setz `OfferChat="false"`, wenn er in etwas steckt, das selbst auf Klicks reagiert. Beide laden gebündelt. Ändert jemand Name oder Bild auf der Profilseite, sehen es alle sofort (Realtime-Topic `tenant:users`).

Wurde kein Bild hochgeladen, zeigt der Avatar den [Gravatar](https://gravatar.com) des Benutzers, wenn es einen gibt, sonst die Initialen. Der Server schreibt den SHA-256 der getrimmten, kleingeschriebenen E-Mail-Adresse in die Benutzerkarte (`UserCardDto.GravatarHash`, keinen für Benutzer mit Bild), und der Browser lädt `https://gravatar.com/avatar/{hash}?s=256&d=404`. Bei 404 bleiben die Initialen. gravatar.com erfährt dabei diesen Hash und die IP-Adresse des Betrachters. Mit der Einstellung `Theme.Gravatar` (*Gravatar-Bilder*, standardmäßig an; System, Mandant oder Benutzer, siehe [Theming](../modules/theming.md#einstellungen-berechtigung-und-endpunkte)) schaltest du das ab. Dann fragt kein Browser bei gravatar.com an, und offene Seiten übernehmen die Änderung sofort.

![Profilseite](../assets/screenshots/profile.png){ .shot }

```razor
<UserCard UserId="entry.ActorId">@entry.CreatedAt.ToString("g")</UserCard>
<UserAvatar UserId="message.FromUserId" Size="Size.Small" ShowTooltip="true" />
```

## Stellen, die der Assistent zeigen kann

Der [Assistent](../modules/ai.md#den-nutzer-fuhren) zeigt dem Benutzer mit einer Markierung (`highlight`), wo etwas ist. Das Layout kennzeichnet dafür diese Stellen:

- Menüeinträge und -gruppen (`data-nav`, `data-nav-group`; die Navigation und die Gruppen über einem Eintrag öffnen sich zuerst)
- Elemente der App-Leiste (`appbar:<id>`)
- die Reiter von Einstellungen, Konto und Benutzerdetail (`data-guide-tabs`, Reiter-Schaltflächen `cw-guide-tab-<reiter>`)
- jedes Feld der Einstellungen (`setting:<reiter>:<name>`; der Reiter ist der Abschnitt einer App-Einstellung, `system`, `tenant` oder `user`)
- die Schaltflächen *Neu* der Admin-Seiten (`action:<seite>:new`)

Eigene Stellen markierst du mit `GuideAnchor`. Es rendert `display: contents` und lässt das Layout unverändert:

```razor
<GuideAnchor Key="action:orders:import" Label="@L["Import orders"]">
    <MudButton OnClick="ImportAsync">@L["Import"]</MudButton>
</GuideAnchor>
```

`SettingsFormRules.Apply(meta, anchorOf)` markiert die Felder eines eigenen Einstellungsformulars.

## Kontoseite

`/profile` enthält die Reiter Profil (Bild, Name, Telefon, Adresse), Sicherheit, Benachrichtigungen, Einstellungen und Datenschutz (Schlüssel `security`, `notifications`, `settings`, `privacy`); `/profile/{key}` öffnet einen direkt. Mit einem `ProfileTab` fügst du eigene hinzu:

```csharp
builder.Services.AddSingleton(new ProfileTab("Documents", "documents", typeof(MyDocuments), DocumentPermissions.Documents.View));
```

## Bausteine

| Komponente | Zweck |
|---|---|
| `PageHeader` | Titel, Beschreibung, Aktionen rechts; setzt den Browsertitel. Übergib Textschlüssel (`Title="Brands"`), die Komponente übersetzt sie selbst, wie `CoworkeeDataTable` bei `CreateText` |
| `StickyMergeTabs` | umschließt ein `<MudTabs>`: dessen Reiterleiste klebt an `--cw-sticky-top` (unter der oberen App-Leiste, ganz oben, wenn die Kopfleiste links, rechts oder unten sitzt, dazu die Notch eines Smartphones), mit der Oberflächenfarbe als Hintergrund und einem Schatten, solange sie klebt. Erreicht eine klebende `MudExObjectEditForm`-Toolbar des offenen Panels dieselbe Linie, schrumpfen die Reiter auf ihre Breite und sitzen am Anfang der Toolbar, so hoch wie sie, die ihnen Platz lässt; auf Smartphones klebt nur diese Toolbar. Inhalt der Reiterleiste (`<Header>` von `MudTabs`, z. B. eine Speicherleiste) klebt mit |
| `StickyActions` | die Schaltflächen Speichern, Verwerfen und Zurücksetzen einer langen Einstellungsseite in einer Toolbar, die am unteren Fensterrand klebt (`Label` benennt sie für Screenreader, `Class` ergänzt Klassen): `<StickyActions Label="@L["Actions"]"><MudButton …>@L["Save"]</MudButton></StickyActions>`. Navigations- und Kopfzeilen-Editor sowie die Seiten für KI, Mail, Dialoge und Webhook-Einstellungen nutzen sie |
| `SettingField` | eine Einstellung eines `SettingsModel` als Bedienelement ihres Typs für Seiten, die Einstellungen selbst anordnen: Schalter, Zahl mit `Unit`, `Min` und `Max`, Auswahl (`ChoiceLabels`), Text. Rendert nichts, wenn die App die Einstellung für den Bereich nicht definiert; ein vom Host festgelegter Wert erscheint schreibgeschützt mit dem Grund |
| `PermissionGate`, `PermissionView` | rendern Inhalt nur mit einer Berechtigung |
| `PermissionPicker` | wählt Berechtigungen aus, siehe unten |
| `FeatureGate` | rendert Inhalt nur, solange ein boolesches Feature an ist (`Disabled` für den anderen Fall) |
| `GroupScopePicker` | lässt Benutzer Listen auf einige ihrer Gruppen eingrenzen, siehe [Gruppenbaum und Geltungsbereich](../features/identity.md#gruppenbaum-und-geltungsbereich) |
| `RealtimeSubscription` | ruft einen Callback auf, wenn der Server auf einem Topic veröffentlicht, z. B. `type:Brand` |
| `EntityWatch` | hält eine Detailseite auf dem Stand ihres Eintrags und geht zurück, wenn er gelöscht wird |
| `NotAllowed` | was der Router statt einer verbotenen Seite zeigt, mit Wechsel zu einer Rolle, die sie erlaubt |
| `ActiveRoleMenu` | das Kopfzeilen-Element `role`: die [aktive Rolle](../modules/realtime.md#aktive-rolle) (`Nested` im Überlaufmenü) |
| `CoworkeeDataTable<T>` | [Datentabellen](data-table.md) |
| `ShowEditAsync` | aus einem Modell erzeugter Bearbeitungsdialog |
| `AuditTimeline`, `VersionHistory` | Änderungshistorie einer Entity |
| `ResourcePermissionsPanel` | Berechtigungen auf einer einzelnen Ressource |
| `LocalizedTextField` | ein Text je Sprache in einer Eingabe, siehe unten |
| `FormulaField`, `FormulaFieldExplorer` | eine Formel mit Vervollständigung, Prüfung und Feld-Explorer, siehe [Formeln](../modules/dynamic-entities.md#formeln) |

### Texte in mehreren Sprachen

Mit `LocalizedTextField` (`Coworkee.Client.Blazor.Components.Fields`) bearbeiten Benutzer einen Text je Sprache in einem Eingabefeld (`IReadOnlyDictionary<string, string>`, eine Sprache ohne Text hat keinen Eintrag). Es zeigt zuerst die Sprache der Oberfläche. Die Flaggen-Schaltfläche am Anfang öffnet die Sprachen der App und markiert die, die einen Text haben. Mit der Flaggenreihe darunter wechselst du zwischen ihnen; ein Punkt heißt, dass noch kein Text da ist. Eine leere Sprache zeigt grau als Platzhalter den Text, der stattdessen verwendet wird (Englisch, sonst den ersten).

Hat die App einen Übersetzungsdienst (*Einstellungen → Übersetzung*), bietet das Menü *Fehlende übersetzen* an (`POST /api/v1/localization/translate`, für Benutzer mit `Localization.Translate`, in die Sprachen der App, unter der Rate-Limit-Richtlinie `ai`). Mit `Lines` > 1 wird daraus ein mehrzeiliges Feld, das mit dem Text mitwächst; `Required` verlangt mindestens eine Sprache.

```razor
<LocalizedTextField @bind-Value="_titles" Label="@L["Title"]" Required="true" />
<LocalizedTextField @bind-Value="_descriptions" Label="@L["Description"]" Lines="3" MaxLength="2000" />
```

![Eine Eingabe für den Titel in jeder Sprache: das Flaggenmenü mit Markierung der gefüllten Sprachen, darunter die Chips](../assets/screenshots/localized-text-field-dark.webp){ .shot loading=lazy }

### Berechtigungsauswahl

`PermissionPicker` listet die Berechtigungsdefinitionen des Servers nach Gruppe auf, mit Anzeigenamen und einer Suche (`GetPermissionDefinitionsAsync`, dieselbe Liste wie auf der Rollenseite, eigene eingeschlossen). Die gewählten erscheinen als entfernbare Chips, nicht mehr vorhandene mit ihrem Namen. Mit `ShowMatch` und ab zwei gewählten fragt die Komponente zusätzlich, ob eine oder alle nötig sind. `PermissionStore.HasAsync(permissions, match)` prüft eine solche Auswahl für den angemeldeten Benutzer.

```razor
<PermissionPicker @bind-Value="_permissions" ShowMatch="true" @bind-Match="_match" />

@code {
    private IReadOnlyList<string> _permissions = [];
    private PermissionMatch _match;
}
```