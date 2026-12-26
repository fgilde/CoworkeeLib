---
title: "Web-Komponenten: Blazor-Widgets auf jeder Website"
description: "Web-Komponenten einer Coworkee-App: Blazor-Komponenten als Custom Elements auf fremden Websites mit einem Script-Tag, Ereignisse, Theme und Texte der App, veröffentlichbare Schlüssel oder die Anmeldung des Benutzers, anonyme Nutzung mit Ratenlimits und Captcha, CSS-Isolation und die Seite im Entwicklerportal."
---

# Web-Komponenten

Eine Web-Komponente ist eine Blazor-Komponente der App, die als Custom Element auf jeder Seite läuft, auch auf einer Website, die nicht die App ist: in einem Shop, einem Kundenportal, einer CMS-Seite oder einer einfachen HTML-Datei. Ein Script-Tag lädt die Komponenten, und jedes Tag (`<cw-data-table>`, `<myapp-product>`) wird zu einer davon. Die Seite arbeitet über Attribute und Ereignisse mit ihr.

Die Komponenten lesen die API der App mit einem veröffentlichbaren Schlüssel der Website oder mit der eigenen Anmeldung des Besuchers. Sie übernehmen Theme und Texte der App und behalten ihr Aussehen auch dann, wenn das CSS der Seite ihrem widerspricht.

![Eine Seite, die nicht Coworkee ist, mit eigenem aggressivem CSS, darin eine Datentabelle und ein Datensatz der App, dunkel und auf Deutsch](../assets/screenshots/web-components-hostile-dark.webp){ .shot loading=lazy }

Es gibt drei Pakete:

| Paket | Wo | Was |
|---|---|---|
| `Coworkee.Widgets` | die Komponenten und die Widgets-App | `CoworkeeWidget`, die Registry, das Overlay (Theme, Texte, Popover), die Bibliothekskomponenten, der CSS-Build-Schritt |
| `Coworkee.Widgets.Server` | die API | liefert die Widgets-App und den Loader `cw.js`, das Manifest, den Vorschau-Frame, die Popup-Anmeldung, den Boot-Aufruf, `AllowWidgetAnonymous` und die Einstellungen *Web-Komponenten* |
| `Coworkee.Widgets.Testing` | Tests | `WidgetTestContext` für bUnit |

Im Code heißen sie weiterhin `Widget*`; in der Oberfläche steht *Web-Komponenten*.

## Einschalten

```bash
coworkee new MyApp --widgets true      # neue App
coworkee add widgets                   # bestehende App
```

Die Option `widgets` (Standard aus; in Coworkee Studio die Karte *Web Components* unter den Modulen) legt zwei Projekte an und bindet sie in API und AppHost ein:

| Projekt | |
|---|---|
| `MyApp.Widgets` | die Widgets-App: eine Blazor-WebAssembly-App mit `<CoworkeeWidgetsApp>true</CoworkeeWidgetsApp>` und `StaticWebAssetBasePath` `widgets`; die API liefert ihre Dateien unter `/widgets` aus |
| `MyApp.Widgets.Components` | die Komponenten der App und der `WidgetCatalog`, den beide Seiten registrieren (ohne MudBlazor.Extensions, damit das Bundle klein bleibt) |

Das API-Projekt referenziert beide. Sein Modul hängt von `CoworkeeWidgetsServerModule` ab und ruft `AddCoworkeeWidgetsHost(WidgetCatalog.Register)` auf. Der AppHost ruft `app.WithWidgets(api)` nach `AddWeb` auf (siehe [Aspire](../hosting/aspire.md)).

Mit den Beispielen enthält der Katalog die Bibliothekskomponenten und `myapp-product`, eine Produktkarte, die die Zeile zeigt, die in einer `cw-data-table set="Products"` ihrer Gruppe ausgewählt ist. Ist auch das CMS an, ruft der Web-Client `AddCoworkeeCmsWidgets` auf (siehe [Web-Komponenten auf CMS-Seiten](#web-komponenten-auf-cms-seiten)).

## Eine Komponente registrieren

Eine Komponente erbt von `CoworkeeWidget` und rendert ihr äußerstes Element mit `@ref="Root"` und der Klasse `cw-root`:

```razor title="MyApp.Widgets.Components/OrderList.razor"
@inherits CoworkeeWidget
<div @ref="Root" class="cw-root cw-order-list">
    <CwAccessError Status="_status" />
    @foreach (var order in _orders)
    {
        <MudButton OnClick="() => Emit(new OrderSelected(order.Id))">@order.Number</MudButton>
    }
</div>

@code {
    private List<OrderDto> _orders = [];
    private HttpStatusCode? _status;

    [Parameter, Description("Rows per page")] public int PageSize { get; set; } = 10;
    [Parameter] public bool Dense { get; set; }

    protected override void OnInitialized() => On<CustomerSelected>(e => LoadAsync(e.Id));

    private async Task LoadAsync(Guid customer)
    {
        using var response = await Api.GetAsync($"api/v1/orders?customer={customer}&take={PageSize}");
        _status = response.IsSuccessStatusCode ? null : response.StatusCode;
        _orders = response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync(MyJson.Default.ListOrderDto) ?? [] : [];
    }
}
```

Der Katalog registriert jede Komponente unter ihrem Tag, einmal für die Widgets-App und einmal für das Manifest der API:

```csharp title="MyApp.Widgets.Components/WidgetCatalog.cs"
public static class WidgetCatalog
{
    public static void Register(WidgetRegistry w) => w
        .AddLibraryWidgets()
        .Add<OrderList>("myapp-order-list", o => o.Title("Orders").Group("Sales")
            .Description("The orders of a customer; a click selects one.").Emits<OrderSelected>())
        .Add<QuoteForm>("myapp-quote", o => o.Anonymous(submitRequires: WidgetAuth.Login).Title("Quote"))
        .UseJson(MyJson.Default);
}
```

```csharp title="MyApp.Widgets/Program.cs"
var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.AddCoworkeeWidgets(WidgetCatalog.Register);
await builder.Build().RunCoworkeeWidgetsAsync();
```

| `WidgetRegistry` / `WidgetOptionsBuilder` | |
|---|---|
| `Add<T>(tag, options)` | registriert `T` als Custom Element `tag`: ASCII-Kleinbuchstaben, Ziffern und Bindestriche, vorn ein Buchstabe und innen ein Bindestrich, kein SVG- oder MathML-Name wie `font-face` (`WidgetRegistry.IsTag`); ein Tag zweimal zu registrieren wirft eine Exception |
| `Title`, `Group`, `Description` | wie das [Entwicklerportal](#die-seite-im-entwicklerportal) und das CMS die Komponente auflisten. Schreib sie auf Englisch; angezeigt werden sie über die Lokalisierung der App, trag also ihre Übersetzungen in die Sprachdateien der App ein (`MyApp.Contracts/Localization/<culture>.json`). Die Komponenten der Bibliothek bringen ihre in allen mitgelieferten Sprachen mit |
| `Anonymous(submitRequires)` | auch Besucher ohne Schlüssel oder Anmeldung dürfen sie nutzen; `submitRequires` (`WidgetAuth.Login`, `WidgetAuth.ApiKey`) sagt, was das Absenden ihres Formulars braucht. Ohne `Anonymous` braucht eine Komponente einen veröffentlichbaren Schlüssel oder eine Anmeldung |
| `Emits<TEvent>()` | die Komponente sendet `TEvent`; das Manifest führt dessen Felder auf |
| `UseJson(context)` | der quellgenerierte `JsonSerializerContext` der App für Ereignisse und JSON-Attribute, kombiniert mit dem der Bibliothek, damit das Trimmen sie nicht entfernt |

`[WidgetEvent("picked")]` an einem Ereignis-Record legt den Namen des Ereignisses fest. Ohne das Attribut ist es der Typname in Kebab-Case (`OrderSelected` → `order-selected`). `[WidgetCssPart("cw-order-list__row")]` an der Komponente führt die Klassen auf, die eine Seite gestalten darf.

`[WidgetFormat(...)]` an einem String-Parameter sagt, woher sein Wert kommt, damit [Entwicklerportal](#die-seite-im-entwicklerportal) und CMS eine Auswahl statt eines Textfelds anbieten:

- `WidgetFormats.ODataSet`: eines der OData-Sets, die der Benutzer lesen darf.
- `WidgetFormats.ODataColumns + "set"`: Eigenschaften des Sets, das das Attribut `set` nennt, der Reihe nach gewählt und kommagetrennt geschrieben.
- `WidgetFormats.Languages`: in der App eingeschaltete Sprachen, in ihrem eigenen Namen, der Reihe nach gewählt und als kommagetrennte Kulturcodes geschrieben.

Im Manifest steht es als `format`. `cw-data-table` und `cw-record` nutzen die ersten beiden, `cw-language-switch` das letzte.

```csharp
[Parameter, WidgetFormat(WidgetFormats.ODataSet)] public string? Set { get; set; }
[Parameter, WidgetFormat(WidgetFormats.ODataColumns + "set")] public string? Columns { get; set; }
```

### Was `CoworkeeWidget` bietet

| Member | |
|---|---|
| `Group` | das Attribut `group`: Komponenten einer Gruppe tauschen Ereignisse aus; ohne das Attribut ist die Gruppe `default` |
| `Root` | das äußerste Element; Ereignisse werden von ihm aus ausgelöst |
| `Api` | ein `HttpClient` für die API der App, mit dem Token des angemeldeten Benutzers oder dem veröffentlichbaren Schlüssel der Seite |
| `Emit(e)` | sendet `e` als DOM-Ereignis am Element und an die Komponenten und Seiten-Listener der Gruppe |
| `On<TEvent>(handler)` | ruft den Handler für `TEvent` der Gruppe auf und rendert danach neu. Registriere ihn in `OnInitialized` oder in `OnInitializedAsync` vor dem ersten `await`. Dort wird zum ersten Mal gerendert, und der Bus abonniert; eine spätere Registrierung wirft deshalb eine Exception |
| `IsAnonymous` | true, wenn es weder Schlüssel noch Anmeldung gibt; zeig dann die anonyme Ansicht |
| `RequireLoginAsync()` | liefert true, wenn der Benutzer angemeldet ist, sonst startet es die Anmeldung. Ruf es aus einem Klick auf, denn der Loader öffnet ein Popup |
| `OnSessionChangedAsync()` | läuft, wenn sich ein Benutzer an- oder abmeldet oder ein anderer sich anmeldet; lade deine Daten dort neu |
| `SubscribeAsync(topic, changed)` | Realtime für angemeldete Benutzer, siehe [unten](#realtime) |
| `CaptchaTokenAsync()` | das Token des Captchas der Web-Komponenten für einen anonymen Schreibzugriff, siehe [anonyme Nutzung](#anonyme-nutzung) |
| `L["Text"]` | die Texte der App in der Sprache der Seite |
| `Culture`, `Theme` | `data-culture` (eine bekannte Kultur, sonst Englisch) und `data-theme` der Seite |

Der Bus startet nach dem ersten Rendern, vor deinem `OnAfterRenderAsync`. Überschreibst du diese Methode, musst du die Basis nicht aufrufen. `<CwAccessError Status="..." />` zeigt dieselbe Zeile wie die Bibliothekskomponenten bei einem abgelehnten Schlüssel, einem 401 oder einem 403, mit einer Schaltfläche zum Anmelden.

## Auf einer Seite einbetten

```html
<script src="https://api.myapp.example/widgets/cw.js" data-key="pk_…" data-culture="de" data-theme="auto"></script>

<cw-data-table set="Products" columns="Name,Price" filter="Price gt 5" page-size="5" group="shop"></cw-data-table>
<cw-record set="Products" fields="Name,Price,Description" group="shop"></cw-record>
```

| Script-Attribut | |
|---|---|
| `data-key` | ein [veröffentlichbarer Schlüssel](#veroffentlichbare-schlussel); ohne ihn sind die Komponenten anonym, bis sich der Besucher anmeldet |
| `data-culture` | die Sprache von Texten, Zahlen und Datumsangaben (`de`, `de-CH`); standardmäßig die des Browsers. Eine Sprache, die der Besucher gewählt hat ([`cw-language-switch`](#bibliothekskomponenten), `cw.setCulture`), hat Vorrang, solange die App sie anbietet: Sie bleibt im `localStorage` der Seite (`cw.culture`) und wird verworfen, wenn die App diese Sprache inzwischen ausgeschaltet hat |
| `data-theme` | `light` (Standard), `dark`, `auto` (folgt dem Gerät) oder der Name eines eingebauten Themes (`Midnight`, `Ocean`), im hellen Modus gezeigt; die ersten drei verwenden das aktuelle Theme der App |
| `data-api` | die Adresse der API (http oder https), standardmäßig die Herkunft des Scripts |

Der Loader hat etwa 17 KB (6 KB komprimiert). Er liest das Manifest, setzt in jedes leere Komponenten-Element ein Skelett und startet die Widgets-App einmal für alle Komponenten der Seite. Er rendert auch Tags, die später hinzukommen, und übernimmt Properties, die vor dem Start gesetzt wurden. Ein zweites `cw.js` derselben API wird ignoriert; eines einer anderen API meldet einen Fehler und lädt nichts.

**Attribute** sind die Parameter der Komponente in Kebab-Case (`PageSize` → `page-size`):

- Texte, Zahlen und Schlüssel (`Guid`, `product-id="1b4e28ba-…"`) als Text; lässt sich eine Zahl oder ein Schlüssel nicht lesen, entfällt der Wert (null bei einem Nullable-Parameter);
- Booleans dadurch, dass das Attribut da ist: `dense` ist true, `dense="false"` false; ein fehlendes Attribut behält den Standard der Komponente;
- Enums über ihren Namen (`sort="price"`, Groß- und Kleinschreibung egal);
- alles andere als JSON (`columns='["Name","Price"]'`); fehlerhaftes JSON setzt den Parameter auf null, und das Element bekommt `cw-error="<Attribut>"`, bis ein gültiger Wert ihn ersetzt.

Änderst du ein Attribut zur Laufzeit, wird nur dieser Parameter aktualisiert. Entfernst du es, gilt wieder der Standard aus dem Manifest.

**Ereignisse** erreichen die Seite auf zwei Wegen:

```js
// ein DOM-Ereignis am Element (bubbelt, überquert Shadow Roots)
document.querySelector('cw-data-table').addEventListener('row-selected', e => console.log(e.detail.id));

// der Bus einer Gruppe: zuhören und die Komponenten steuern, wie sie sich gegenseitig steuern
const off = cw.on('row-selected', detail => showOrder(detail.id), 'shop');
cw.emit('row-selected', { set: 'Products', id: '42', row: {} }, 'shop');
off();
```

`cw-rendered` wird an jedem Element ausgelöst, wenn seine Komponente zum ersten Mal gerendert hat. `cw.ready` wird erfüllt, sobald die Komponenten gestartet sind. Scheitert der Start, wird es abgelehnt und nennt die Datei, falls eine nicht geladen wurde (das Manifest, `blazor.webassembly.js` oder ein Skript der App): `cw.ready.catch(e => showFallback(e.message))`.

**Anmeldung von der Seite aus**: Ruf `cw.login()` aus einem Klick auf, denn der Browser öffnet ein Popup nur nach einer Aktion des Benutzers. Das Promise liefert `{ name }` und wird abgelehnt, wenn der Benutzer das Fenster schließt oder ablehnt oder wenn sich die Website nicht anmelden darf. `cw.login({ silent: true })` erneuert die Anmeldung ohne Rückfrage, `cw.logout()` meldet ab. Die Komponenten folgen beidem.

**Sprache von der Seite aus**: `cw.setCulture('de')` schaltet alle Komponenten der Seite ohne Neuladen um. Sie laden die Texte der Sprache und rendern neu, mit Zahlen und Datumsangaben in ihrem Format. Es funktionieren nur Sprachen, die in der App eingeschaltet sind, in der Form, in der die App sie hat (`de-AT` findet `de`). Bei jeder anderen wird das Promise abgelehnt, und nichts ändert sich.

Die Wahl bleibt im `localStorage` der Seite und hat beim nächsten Laden Vorrang vor `data-culture`, solange die App die Sprache noch anbietet (sonst wird sie entfernt und `data-culture` gilt). `cw-culture-changed` wird am Dokument mit `{ culture }` ausgelöst, auch wenn `cw-language-switch` umgeschaltet hat. Rufst du `cw.setCulture` auf, bevor die Komponenten gestartet sind, starten sie in dieser Sprache.

Eine Website mit einer URL je Sprache (`/de/…`, `/en/…`) hört auf das Ereignis und navigiert. Die gespeicherte Wahl passt dann zur Seite, auf der der Besucher landet:

```js
document.addEventListener('cw-culture-changed', e => document.documentElement.lang = e.detail.culture);
languageButton.onclick = () => cw.setCulture('fr');   // löst auf, sobald die Komponenten die neuen Texte zeigen
// eine Website mit einer URL je Sprache
document.addEventListener('cw-culture-changed', e => location.assign(`/${e.detail.culture}/`));
```

## Anmeldung und Zugriff

Eine Komponente kann auf drei Wegen Daten lesen.

### Anonyme Nutzung

Eine mit `Anonymous()` registrierte Komponente funktioniert ohne Schlüssel und Anmeldung. Sie startet mit einem öffentlichen Aufruf, `GET /api/v1/widgets/boot` (Theme und Texte), und liest nur Endpunkte, die die App für sie öffnet:

```csharp
app.MapCoworkeeApi("/api/v1/quotes")
   .MapPost("/", (QuoteRequest r, IDispatcher d, CancellationToken ct) => d.SendAsync(new RequestQuote(r), ct).ToHttpResult())
   .AllowWidgetAnonymous(captcha: true);
```

`AllowWidgetAnonymous` macht Folgendes:

- Es erlaubt anonyme Aufrufer und wendet die CORS-Policy der Web-Komponenten an.
- Es wendet die Ratenlimits `widgets` (60 pro Minute je IP-Adresse) und `widgetsOrigin` (600 pro Minute je Website) an.
- Es antwortet mit `403` und `widgets.origin_refused` bei einer Website, die keine anonymen Komponenten nutzen darf, und mit `widgets.address_refused` bei einer Adresse außerhalb der Einstellung *Erlaubte IP-Bereiche*.

Bei Aufrufern mit Schlüssel oder Token entfällt die Prüfung von Website und Adresse; es gelten die Regeln ihres Schlüssels. Eine Anfrage ohne `Origin`-Header (nicht aus einem Browser) besteht die Website-Prüfung, IP-Bereiche und Ratenlimits gelten aber trotzdem.

Mit `captcha: true` verlangt der Endpunkt außerdem ein Captcha-Token im Header `X-Captcha-Token`. Es gilt das Captcha, das auf der Seite Anmeldung als *Captcha bei Web-Komponenten* gewählt ist (Einstellung `Captcha.Widgets`, standardmäßig aus). Ein abgelehntes Token bekommt ein `400 captcha_failed`. Die Komponente holt das Token direkt vor dem Schreiben:

```csharp
var token = await CaptchaTokenAsync();   // null: kein Captcha gewählt, geschlossen oder abgelehnt
var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/quotes") { Content = JsonContent.Create(quote, MyJson.Default.QuoteRequest) };
if (token is not null) request.Headers.Add(WidgetCaptchaDto.Header, token);
using var response = await Api.SendAsync(request);
```

Das Widget des Anbieters öffnet sich in einem Dialog über der Seite. Die Captcha-Anbieter sind externe Dienste, siehe [Captcha](../security/captcha.md). Die Ausnahme ist der selbst gehostete [Proof of Work](../security/captcha.md#proof-of-work): Der Browser löst im Dialog ein Rätsel, und nichts wird von einem Drittanbieter geladen.

### Veröffentlichbare Schlüssel

Einen veröffentlichbaren Schlüssel (`pk_` und 64 Hex-Zeichen) kann jeder Besucher in der Seite lesen. Deshalb ist er absichtlich begrenzt:

- Er funktioniert nur von den Herkünften, die bei ihm eingetragen sind.
- Er hat nur die Ansichtsberechtigungen der App und keine Berechtigung der Bibliothek, außer die App gibt sie dafür frei.
- Er erreicht nur die Endpunkte der App, die OData-Sets und die Endpunkte der Web-Komponenten. Requests ohne Berechtigungsprüfung lehnen ihn ab.

Benutzer mit `ApiKeys.CreatePublishable` legen ihn unter *Mein Profil › API-Schlüssel* mit der Art *Veröffentlichbar* an, siehe [API-Schlüssel](../security/api-keys.md#veroffentlichbare-schlussel). Trag ihn im Script als `data-key` ein; die Komponenten schicken ihn dann bei jedem Aufruf mit.

!!! warning "Prüfe, was ein Schlüssel erreicht"
    Jeder Endpunkt, den ein veröffentlichbarer Schlüssel erreicht, läuft als der Besitzer des Schlüssels, für jeden, der den Schlüssel aus der Seite kopiert. Bei Endpunkten, die keinen Request senden, bei MVC-Actions und bei Handlern, die Ergebnisse innerer Requests ohne Berechtigung zurückgeben, prüft der Schlüssel nichts zusätzlich. Schütze sie oder lehne `ICurrentUser.IsPublishableKey` ab. Siehe [Was ein veröffentlichbarer Schlüssel erreicht, läuft als sein Besitzer](../security/api-keys.md#veroffentlichbare-schlussel).

![Die API-Schlüssel des Profils mit einem veröffentlichbaren Schlüssel: Art, Herkunft, erlaubte IP-Bereiche und die Schaltfläche zum Kopieren, dunkel](../assets/screenshots/web-components-keys-dark.webp){ .shot loading=lazy }

### Die Anmeldung des Benutzers

Eine Komponente, die persönliche Daten des Besuchers zeigt (Aufträge, Einstellungen), braucht eine Anmeldung. Sie öffnet sich in einem Popup und startet mit `RequireLoginAsync()` aus einem Klick, mit `cw-sign-in` oder mit `cw.login()` von der Seite aus.

1. Das Popup (`/widgets/login`, neben `cw.js`) fragt die API, ob sich die Website anmelden darf. Sie muss unter *Herkunft der Web-Komponenten* stehen, zu einem aktiven veröffentlichbaren Schlüssel irgendeines Mandanten gehören (dessen Besitzer und Organisation aktiv sind) oder die eigene der App sein. Sonst zeigt das Popup *Diese Website darf sich nicht bei {App} anmelden* und bricht ab. Beachte: Ein Benutzer eines Mandanten mit `ApiKeys.CreatePublishable` kann eine Website damit für die Benutzer aller Mandanten zulassen. Diese schützt ihre eigene Zustimmung in Schritt 3.
2. Es meldet den Benutzer mit Code und PKCE am Auth-Server an (öffentlicher Client `widgets`), zuerst ohne Rückfrage, dann mit der Anmeldeseite im selben Fenster.
3. Beim ersten Mal je Website fragt es *{Website} möchte {App} als {Nutzer} verwenden* mit *Erlauben* und *Ablehnen*. Die Zustimmung gilt nur für diesen Benutzer. Niemand kann für andere zustimmen, auch kein Administrator. Benutzer sehen die erlaubten Websites in ihrem Profil unter *Erlaubte Websites* und können sie dort widerrufen. Eine widerrufene Website fragt bei der nächsten Anmeldung erneut.
4. Es schickt das Token nur an das Fenster dieser Website und schließt sich.

Die Website hat dann das normale API-Token des Benutzers, nur im Speicher, und die Komponenten arbeiten mit seinen Berechtigungen. Genau das sagt der Zustimmungstext. Ein Abmelden (`cw.logout()`) verwirft das Token. Das Popup sendet `frame-ancestors 'none'`, keine Seite kann es also in einem Frame anzeigen und den Benutzer zu einem Klick verleiten.

### Realtime

Ist ein Benutzer angemeldet, laden Komponenten neu, wenn sich Daten ändern, genau wie die Seiten der App:

```csharp
private IAsyncDisposable? _live;

protected override async Task OnAfterRenderAsync(bool firstRender)
{
    if (firstRender) _live = await SubscribeAsync(RealtimeTopics.Type("Order"), LoadAsync);
}

protected override async Task OnSessionChangedAsync()
{
    if (_live is not null) await _live.DisposeAsync();
    _live = await SubscribeAsync(RealtimeTopics.Type("Order"), LoadAsync);
    await LoadAsync();
}
```

`SubscribeAsync` liefert null, wenn niemand angemeldet ist, der Host kein Realtime bietet oder der Hub nicht erreichbar ist. Ein Abmelden verwirft alle Themen, abonniere sie also in `OnSessionChangedAsync` neu. Eine Verbindung mit einem veröffentlichbaren Schlüssel kann nur Themen mit `type:` und `entity:` folgen.

Über den Loader öffnen die Komponenten einen WebSocket zum Hub mit dem Token in der Query (`access_token`, nur auf dem Pfad des Hubs gelesen). Das Token ist dann Teil von Anfrage-URLs, halte `access_token` also aus Proxy- und Zugriffsprotokollen heraus. Die SignalR-Assemblies werden mit dem ersten Abonnement heruntergeladen.

Setzt deine App `JwtBearerOptions.EventsType`, ersetzt sie die Events, die Coworkee ergänzt. Sie muss `access_token` für `/hubs/realtime` dann selbst lesen.

## Herkunft der Web-Komponenten

Diese globalen Einstellungen findest du unter *Administration → Einstellungen*, Gruppe *Web-Komponenten*, oder unten auf der Seite *Web-Komponenten* des Entwicklerportals (Berechtigung `Settings.Manage`):

| Einstellung | |
|---|---|
| **Herkunft der Web-Komponenten** (`Widgets.Origins`) | die Herkünfte, die die Komponenten einbetten und sich anmelden dürfen, eine pro Zeile (`https://shop.example.com`) |
| **Nur aufgeführte Herkünfte** (`Widgets.OnlyListedOrigins`) | aus (Standard): anonyme Komponenten funktionieren auf jeder Website. An: nur auf den aufgeführten Herkünften, denen der aktiven veröffentlichbaren Schlüssel und der eigenen der App |
| **Erlaubte IP-Bereiche** (`Widgets.AllowedIpRanges`) | die Netze, die anonyme Komponenten nutzen dürfen; leer: jede Adresse. Siehe [IP- und Domain-Beschränkungen](../security/ip-and-domain-restrictions.md) |

CORS folgt den Einstellungen und den Herkünften aktiver veröffentlichbarer Schlüssel sofort, ohne Neustart. Für *Nur aufgeführte Herkünfte* zählen die Herkünfte der veröffentlichbaren Schlüssel aller Mandanten, weil der Preflight eines Browsers keinen Schlüssel enthält. CORS selbst gibt keine Daten frei: Der Schlüssel wird bei jeder Anfrage geprüft.

*Erlaubte IP-Bereiche* gilt nicht für Aufrufe mit einem veröffentlichbaren Schlüssel; dort gelten die Bereiche des Schlüssels. Die eigene Herkunft der App wird an Schema und Host erkannt, der Port wird nicht verglichen. Die Policy `WidgetCors.Anonymous` baut das Modul; registriert die App eine Policy mit demselben Namen, wird sie nicht verwendet.

## Theme und das CSS der Seite

Das Overlay (`<cw-overlay>`, vom Loader eingefügt) lädt Theme und Texte einmal und enthält die Popovers, Dialoge und Snackbars aller Komponenten. Das Wurzelelement jeder Komponente hat das Theme als MudBlazor-Variablen. Um die Komponenten umzugestalten, setzt eine Seite ein paar Variablen auf `.cw-root` oder auf einer einzelnen Komponente:

```css
cw-data-table .cw-root { --cw-primary: #0f766e; --cw-radius: 12px; --cw-font: "Inter", sans-serif; }
.cw-data-table__title { letter-spacing: .02em; }
```

| Variable | Setzt |
|---|---|
| `--cw-primary` | die Primärfarbe (`--mud-palette-primary`) |
| `--cw-radius` | den Eckenradius (`--mud-default-borderradius`) |
| `--cw-font` | jede Schriftfamilie des Themes |
| `--mud-palette-*` | jede andere Farbe der MudBlazor-Palette |

Die CSS-Teile jeder Komponente (`cw-data-table__row`, `cw-record__label`) sind stabile Klassennamen. Die Isolation hat Grenzen: Eine Regel der Seite mit ID-Selektor oder `!important` kann die Komponenten weiterhin verändern, und das Popover-Script von MudBlazor gilt für die ganze Seite.

![Die Detailseite von cw-data-table im Entwicklerportal: Eigenschaften, Vorschau mit dem Schalter für feindliches CSS, Snippet, Ereignisse und CSS-Hooks, dunkel](../assets/screenshots/web-components-detail-dark.webp){ .shot loading=lazy }

### Der CSS-Build-Schritt

Die Widgets-App schreibt beim Build `wwwroot/css/widgets.css`, ohne Node. Die Datei enthält einen Schutz (`.cw-root{all:initial…}`), das Stylesheet von MudBlazor und das eigene Komponenten-CSS der App. Jeder Selektor gilt nur unterhalb von `.cw-root`, und `rem` wird in `px` umgerechnet, damit die Schriftgröße am Wurzelelement der Seite die Komponenten nicht verkleinert. Die Stylesheets der App fügst du als Items der Widgets-App hinzu:

```xml title="MyApp.Widgets/MyApp.Widgets.csproj"
<ItemGroup>
  <CoworkeeWidgetCss Include="wwwroot/app-widgets.css" />
</ItemGroup>
```

CSS-Isolationsdateien (`.razor.css`) werden nicht geladen. Schreib die Styles der Komponenten stattdessen in diese Stylesheets. Das Manifest nennt das Script von MudBlazor mit einem Pfad ab der Wurzel (`/_content/MudBlazor/MudBlazor.min.js`), die API muss die Dateien der Pakete also dort ausliefern. Im gehosteten Aufbau erledigt das `MapStaticAssets` der API.

## Größe und Sprache

Ein Kaltstart des Beispiels (Bibliothekskomponenten, eine Auswahl, eine Liste mit Popover) lädt **2.887 KB Brotli**. Die End-to-End-Tests stellen sicher, dass es höchstens 3.000 KB sind. Ein zweiter Besuch kommt aus dem Browser-Cache. Zwei Paket-Properties der Widgets-App halten die Größe klein, beide standardmäßig an:

| Property | |
|---|---|
| `CoworkeeWidgetsLazySignalR` | die SignalR-Assemblies werden mit dem ersten Realtime-Abonnement heruntergeladen, eine Seite, deren Besucher sich nie anmelden, lädt sie also nicht. Einige sind allgemeine Assemblies (`System.Threading.Channels`, `System.Net.WebSockets`, `System.Net.WebSockets.Client`, `System.Net.ServerSentEvents`, `Microsoft.Extensions.Features`): Eine Komponente, die eine davon vor einer Anmeldung nutzt, scheitert an einer fehlenden Assembly. Mit `false` laden alle beim Start (etwa 145 KB mehr) |
| `CoworkeeWidgetsTrimContracts` | trimmt `Coworkee.Contracts` auf das, was die Komponenten nutzen. Setz `false`, wenn eine Komponente ihre Typen per Reflection statt über quellgeneriertes JSON erreicht (etwa 270 KB mehr) |

Die Widgets-App liefert ICU mit (`InvariantGlobalization` false), weil Komponenten Datum, Zahlen und Einheiten in der Sprache der Seite formatieren. Die Runtime lädt den ICU-Teil der Browsersprache (EFIGS für Englisch, Französisch, Italienisch, Deutsch und Spanisch). Zeigen deine Komponenten keine kulturabhängigen Werte, kannst du `<InvariantGlobalization>true</InvariantGlobalization>` setzen. Das spart etwa 600 KB, und jeder Wert erscheint dann im invarianten Format.

Wird die Sprache zur Laufzeit (`cw.setCulture`) auf eine aus einem anderen ICU-Teil umgeschaltet (Japanisch nach Englisch), erscheinen ihre Texte sofort. Zahlen und Datumsangaben folgen ab dem nächsten Laden.

## Bibliothekskomponenten

`w.AddLibraryWidgets()` (Namespace `Coworkee.Widgets.Library`) registriert vier:

| Tag | Attribute | Ereignisse | CSS-Teile |
|---|---|---|---|
| `cw-data-table` | `set` (Pflicht, ein OData-Set), `columns` (kommagetrennt; leer: jede Spalte), `filter` (`$filter`), `order-by` (`$orderby`), `page-size` (10), `dense`, `title` | `row-selected` (`set`, `id`, `row`) | `cw-data-table__title`, `__row`, `__pager` |
| `cw-record` | `set` (Pflicht), `id`, `fields` (kommagetrennt), `hide-empty-values`, `layout` (`List`, `Grid`, `Groups`, `Tabs`), `groups` | | `cw-record__field`, `__label`, `__value`, `__grid`, `__groups`, `__group`, `__tabs`, `__tab` |
| `cw-sign-in` (anonym) | `text` (Standard *Anmelden*), `outlined` | `signed-in` (`name`) | `cw-sign-in__button` |
| `cw-language-switch` (anonym) | `languages` (Kulturcodes in ihrer Reihenfolge, z. B. `de,en,fr`; leer: alle), `outlined` | `culture-changed` (`culture`) | `cw-language-switch__button` |

Die Tabelle liest seitenweise und sortiert, wenn du auf einen Spaltenkopf klickst. Sie sendet `row-selected` mit der `Id` der Zeile, die auch gelesen wird, wenn sie keine Spalte ist. `cw-record` zeigt einen Datensatz und danach die Zeile, die eine Tabelle derselben Gruppe und desselben Sets auswählt. Beide brauchen einen veröffentlichbaren Schlüssel oder eine Anmeldung, und beide laden für angemeldete Benutzer live nach. Ein Text-Schlüssel nur aus Ziffern wird als Zahl an OData gesendet.

Kennt die API das Set nicht (404), zeigt die Komponente *Es gibt keinen Datenbestand …*. Lehnt die API eine Spalte, einen Filter oder eine Sortierung ab (400), zeigt sie *Der Datenbestand … hat keine solche Spalte, oder Filter oder Sortierung sind ungültig*. Bei anderen Fehlern zeigt sie *Die Daten konnten nicht geladen werden*.

Die Sprachauswahl ist ein Menü der Sprachen, die in der App eingeschaltet sind (*Administration → Sprachen*; der Boot-Aufruf liefert sie). Jede Sprache steht dort mit ihrem eigenen Namen, die aktuelle hat einen Haken. `languages` schränkt sie ein und ordnet sie: Nur eingeschaltete Codes erscheinen, und ein Code findet eine andere Form derselben Sprache (`de` findet `de-DE`). Stehen weniger als zwei Sprachen zur Wahl, rendert sie nichts, wie das Sprachmenü der App.

Eine Wahl sendet `culture-changed` und schaltet dann alle Komponenten der Seite über `cw.setCulture` um (die Wahl bleibt gespeichert, die Seite lädt nicht neu, und `cw-culture-changed` wird am Dokument ausgelöst):

```html
<cw-language-switch languages="de,en,fr"></cw-language-switch>
```

![Die Sprachauswahl mit geöffnetem Menü auf einer fremden Seite, hell](../assets/screenshots/web-components-language-switch-light.webp){ .shot loading=lazy }

In der App (auf einer [CMS-Seite](#web-komponenten-auf-cms-seiten)) schaltet dasselbe Tag die Sprache der App um, wie ihr Sprachmenü. Die Wahl wird auf dem Gerät gemerkt und, wenn du angemeldet bist, als Einstellung des Benutzers gespeichert. Die Seite lädt dann in der neuen Sprache neu, mit ihrer [Übersetzung](../modules/cms.md#sprachen), wenn sie eine hat. Eine eigene Komponente liest und wechselt die Sprache über `IWidgetLanguages` (`Languages`, `Culture`, `UseAsync`, `Changed`). Jedes `CoworkeeWidget` rendert nach einem Wechsel neu.

### Layouts von Datensätzen

`cw-record` hat vier Layouts:

- `layout="List"` (Standard) zeigt die Felder untereinander.
- `layout="Grid"` legt sie in Karten, auf breitem Bildschirm zwei pro Zeile.
- `layout="Groups"` zeigt je Gruppe ein Aufklappfeld.
- `layout="Tabs"` zeigt je Gruppe einen Reiter.

Die Gruppen legst du in `groups` fest, geschrieben als `Gruppe A:Name,Price;Gruppe B:Notes`. Spalten, die der Datensatz nicht zeigt, werden ignoriert, eine Spalte in zwei Gruppen bleibt in der ersten, und die übrigen Felder folgen in einer letzten Gruppe *Sonstige*. Ohne `groups` gibt es eine Gruppe *Details*; `List` und `Grid` ignorieren `groups`. Enthält ein Name oder eine Spalte `:` `;` `,` oder `\`, setzt du einen Backslash davor (`\:`). Gruppen mit demselben Namen werden zusammengeführt, und ein Name ohne Doppelpunkt ist eine Gruppe ohne Spalten.

`fields` wählt und ordnet die Felder weiterhin. `hide-empty-values` lässt Felder ohne Wert (leerer Text, keine Einträge) samt Beschriftung weg.

```html
<cw-record set="Products" id="7" layout="Tabs" hide-empty-values
           groups="Basics:Name,Price;Logistics:Weight,Stock"></cw-record>
```

Im Entwicklerportal und im CMS-Dialog bearbeitest du `groups` in einem kleinen Builder: je Gruppe ein Name und die Spalten des Sets, mit Hinzufügen und Entfernen.

## Web-Komponenten auf CMS-Seiten

HTML-Seiten des [CMS](../modules/cms.md#web-komponenten-auf-seiten) rendern die registrierten Tags als echte Komponenten in der App, mit der eigenen Anmeldung und dem Realtime der App. Ein Redakteur schreibt `<cw-data-table set="Products"></cw-data-table>` oder nutzt *Web-Komponente einfügen*. Der Web-Client braucht:

```csharp
builder.Services.AddCoworkeeCms(baseAddress);
builder.Services.AddCoworkeeCmsWidgets(baseAddress, WidgetCatalog.Register);   // mit einer Referenz auf MyApp.Widgets.Components
```

![Eine CMS-Seite mit einer Datentabelle und einem Datensatz der Beispiele, in der App gerendert, hell](../assets/screenshots/web-components-cms-page-light.webp){ .shot loading=lazy }

## Die Seite im Entwicklerportal

Das [Entwicklerportal](developer-portal.md) listet die Komponenten unter `/developer/web-components` auf (Eintrag *Web-Komponenten* der Navigationsgruppe API, sichtbar, solange die API Komponenten ausliefert). Es gibt je Komponente eine Karte, gruppiert nach `Group`, mit Tag, Beschreibung, wer sie nutzen darf und *Einrichten*.

![Die Liste der Web-Komponenten im Entwicklerportal, gruppiert, mit ihren Zugriffs-Chips, hell](../assets/screenshots/web-components-list-light.webp){ .shot loading=lazy }

Auf der Detailseite (`/developer/web-components/{tag}`) kannst du:

- die Attribute in einem Formular bearbeiten
- die Komponente live in einem abgeschotteten Frame sehen, mit Schaltern für Theme, Sprache, einen veröffentlichbaren Schlüssel des Benutzers und *Feindliches CSS* (ein aggressives Stylesheet, das die Isolation testet)
- das HTML-Snippet kopieren, das nur die geänderten Attribute enthält
- die Ereignisse verfolgen, die die Komponente sendet, und die CSS-Hooks nachschlagen

Die Seitenschlüssel sind `web-components` und `web-component`.

Set und Spalten von `cw-data-table` und `cw-record` wählst du aus einer Liste, wie jeden Parameter mit einem [`WidgetFormat`](#eine-komponente-registrieren). Zur Wahl stehen die Sets, die der Benutzer lesen darf. Die Spalten sind die Eigenschaften dieses Sets, die `$select` annimmt, ohne die, die vor dem Benutzer verborgen sind. Ein Wert, der nicht mehr angeboten wird, bleibt gewählt; ein anderes Set leert die Spalten. Die `languages` von `cw-language-switch` wählst du genauso aus den Sprachen der App. `filter` und `order-by` bleiben Textfelder.

Die Vorschau läuft in einem von zwei Modi:

| Modus | |
|---|---|
| *Als ich* (Standard, wenn angemeldet) | die Komponente läuft mit der Anmeldung des Benutzers und zeigt, was er sehen darf. Einzelheiten stehen unten |
| *Fremde Seite* | wie auf einer fremden Website: Der Frame liegt auf der Adresse der Web-Komponenten, ohne Sitzung, mit dem gewählten veröffentlichbaren Schlüssel oder ohne |

Im Modus *Als ich* liefert das Backend der App die Frame-Seite auf der eigenen Herkunft der App aus (`GET /bff/widgets/frame`, weitergeleitet an `/widgets/frame?bff=1` ohne die Sitzung). Das funktioniert nur in einem Frame der eigenen Seiten der App. Ohne `Sec-Fetch-Dest: iframe` und `Sec-Fetch-Site: same-origin` antwortet es mit 400, eine andere Website kann die Seite also weder direkt noch als Popup öffnen. Browser senden diese Header nur an https und localhost.

Die Komponente ruft die API über die Weiterleitungen des Backends auf, mit dem Sitzungs-Cookie und dem `X-CSRF`-Header, wie die App selbst. Kein Token erreicht ein Skript, die Regeln des Backends (CSRF-Prüfung, Abmelden nach einem 401, Impersonation) gelten unverändert, und die Popup-Anmeldung des Loaders ist aus. Die Laufzeitdateien kommen weiterhin von der Adresse der Web-Komponenten. Der Benutzer ist der des Backends (`/bff/user`).

*Extern in neuem Tab öffnen* öffnet den externen Frame für sich, ohne das Portal drumherum.

## Testen

```csharp
await using var ctx = new WidgetTestContext(WidgetCatalog.Register)
{
    Api = new HttpClient(new StubHandler()) { BaseAddress = new("http://app/") },
    Anonymous = false,           // die Komponenten bekommen einen veröffentlichbaren Schlüssel
    Culture = "de",
};
var cut = ctx.Render<OrderList>(p => p.Add(w => w.Group, "sales"));
cut.Find("button").Click();
ctx.Emitted[0].Name.ShouldBe("order-selected");

await ctx.PublishAsync(new CustomerSelected(id), "sales");
ctx.CompleteLogin("Ann", "token");
await ctx.PushAsync(RealtimeTopics.Type("Order"));
```

| `WidgetTestContext` | |
|---|---|
| `Api`, `Anonymous`, `Culture`, `Theme` | der HTTP-Client der Komponente, kein Schlüssel (Standard) oder ein veröffentlichbarer, Sprache und Theme der Seite; setz sie vor dem ersten `Render`. Ohne `Api` antwortet jeder Aufruf mit 404 |
| `Emitted` | die gesendeten Ereignisse mit Name, Gruppe und Detail |
| `PublishAsync(e, group)` | ein Ereignis der Gruppe an die Komponenten, die zuhören |
| `LoginRequests`, `CompleteLogin`, `RefuseLogin`, `LogoutRequests` | die Anmeldung ohne Popup |
| `PushAsync(topic)`, `RealtimeSubscriptions` | Realtime-Nachrichten an angemeldete Komponenten |
| `Languages`, `CultureSwitches` | die eingeschalteten Sprachen (Standard Englisch und Deutsch) und die Sprachwechsel der Komponenten der Reihe nach; nach jedem rendern die Komponenten neu |

Gib den Kontext mit `await using` frei. Die eigenen End-to-End-Tests der Bibliothek führen den Loader in Chromium auf einer fremden Herkunft mit feindlichem Stylesheet aus.

## Endpunkte

| Endpunkt | |
|---|---|
| `GET /widgets/cw.js`, `GET /widgets/manifest.json` | der Loader und die Komponenten mit ihren Attributen, Ereignissen und CSS-Teilen (jede Herkunft) |
| `GET /widgets/_framework/…`, `GET /_content/…` | die Dateien der Widgets-App; jede Antwort hat `Access-Control-Allow-Origin: *`, auch bei einer Anfrage ohne `Origin`, weil der Browser seine zwischengespeicherte Kopie einer Datei mit Fingerprint für jede Seite derselben Site verwendet. Der Frame *Als ich* fragt mit `?cw-cors=1` und hat damit einen eigenen Cache-Eintrag; er bekommt nie Kopien, die ohne den Header zwischengespeichert wurden (bis 0.1.54) |
| `GET /widgets/frame?tag=&attrs=&key=&theme=&culture=&hostile=1&events=&bff=1` | die Vorschauseite einer Komponente; nur die eigenen Seiten der App dürfen sie einbetten; `bff=1` (vom Backend unter `/bff/widgets/frame` ausgeliefert) ruft die API über das Backend der App mit dessen Cookie auf, ohne Schlüssel oder Token |
| `GET /widgets/login?origin=&key=&silent=&culture=` | die Popup-Anmeldung |
| `GET /api/v1/widgets?columns=true` | Basisadresse, Manifest und die OData-Sets, die der Aufrufer lesen darf, mit ihren Entity-Typen (`WidgetsInfoDto`; ein anonymer Aufrufer bekommt nur Sets ohne Berechtigung); mit `columns=true` auch die Eigenschaften jedes Sets, die `$select` vom Aufrufer annimmt (`Columns`) |
| `GET /api/v1/widgets/boot?culture=&theme=` | Theme, Texte und die eingeschalteten Sprachen (`WidgetBootDto`), anonym; bei einem Sprachwechsel wird er erneut aufgerufen |
| `GET /api/v1/widgets/captcha` | Anbieter und öffentlicher Site-Key des Captchas (beim Proof of Work sein Rätsel in `proofOfWork`), oder nichts |
| `GET /api/v1/widgets/origins/check?origin=` | ob sich die Website anmelden darf |
| `GET`, `PUT /api/v1/widgets/consents?origin=` | die eigene Zustimmung des angemeldeten Benutzers für eine Website |

Einstellungen im Abschnitt `Coworkee:Widgets`:

| Schlüssel | |
|---|---|
| `PublicUrl` | die öffentliche Adresse der API, siehe unten |
| `BasePath` | standardmäßig `/widgets` |
| `AppOrigins` | die Herkünfte der Web-App; sie zählen als eigene der App |
| `ClientId` | standardmäßig `widgets` |
| `AppName` | der Name der App im Anmelde-Popup |
| `Anonymous:PermitLimit` | standardmäßig 60 |
| `Anonymous:OriginPermitLimit` | standardmäßig 600 |

Ohne `PublicUrl` kommen die Adressen in `GET /api/v1/widgets`, in den Snippets und für die Weiterleitung der Anmeldung aus der Anfrage (hinter vertrauenswürdigen Proxys aus ihrem weitergeleiteten Schema und Host, ohne Port). Wo es keine Anfrage gibt, wie beim MCP-Server und in Jobs, sind sie relativ: `/widgets/cw.js`, das nur auf den eigenen Seiten der App funktioniert.

`app.WithWidgets(api)` schreibt diese Einstellungen. Es registriert die Weiterleitung `/widgets/login` unabhängig von `BasePath` und setzt `AppOrigins:0`, trag eigene Herkünfte also ab Index 1 ein.

## Siehe auch

- [IP- und Domain-Beschränkungen](../security/ip-and-domain-restrictions.md)
- [API-Schlüssel](../security/api-keys.md#veroffentlichbare-schlussel)
- [Ratenlimits](../security/rate-limiting.md#partitionen-und-algorithmen)
- [CMS-Seiten](../modules/cms.md#web-komponenten-auf-seiten)
- [Entwicklerportal](developer-portal.md)
