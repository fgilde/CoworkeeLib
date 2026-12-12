---
title: "Web-Komponenten: Blazor-Widgets auf jeder Website"
description: "Web-Komponenten einer Coworkee-App: Blazor-Komponenten als Custom Elements auf fremden Websites mit einem Script-Tag, Ereignisse, Theme und Texte der App, veröffentlichbare Schlüssel oder die Anmeldung des Nutzers, anonyme Nutzung mit Ratenlimits und Captcha, CSS-Isolation und die Seite im Entwicklerportal."
---

# Web-Komponenten

Eine Web-Komponente ist eine Blazor-Komponente der App, die als Custom Element auf jeder Seite läuft, auch auf einer Website, die nicht die App ist: ein Shop, ein Kundenportal, eine CMS-Seite, eine schlichte HTML-Datei. Ein Script-Tag lädt sie, jedes Tag (`<cw-data-table>`, `<myapp-product>`) wird zur Komponente, und die Seite spricht über Attribute und Ereignisse mit ihr. Die Komponenten lesen die API der App mit einem veröffentlichbaren Schlüssel der Website oder mit der eigenen Anmeldung des Besuchers, übernehmen Theme und Texte der App und behalten ihr Aussehen auch auf einer Seite, deren CSS gegen sie arbeitet.

![Eine Seite, die nicht Coworkee ist, mit eigenem aggressivem CSS, darin eine Datentabelle und ein Datensatz der App, dunkel und auf Deutsch](../assets/screenshots/web-components-hostile-dark.webp){ .shot loading=lazy }

Drei Pakete tragen das:

| Paket | Wo | Was |
|---|---|---|
| `Coworkee.Widgets` | die Komponenten und die Widgets-App | `CoworkeeWidget`, die Registry, das Overlay (Theme, Texte, Popover), die Bibliothekskomponenten, der CSS-Build-Schritt |
| `Coworkee.Widgets.Server` | die API | liefert die Widgets-App und den Loader `cw.js`, das Manifest, den Vorschau-Frame, die Popup-Anmeldung, den Boot-Aufruf, `AllowWidgetAnonymous` und die Einstellungen *Web-Komponenten* |
| `Coworkee.Widgets.Testing` | Tests | `WidgetTestContext` für bUnit |

Im Code heißen sie weiter `Widget*`; die Oberfläche sagt *Web-Komponenten*.

## Einschalten

```bash
coworkee new MyApp --widgets true      # neue App
coworkee add widgets                   # bestehende App
```

Die Option `widgets` (Standard aus; in Coworkee Studio die Karte *Web Components* unter den Modulen) legt zwei Projekte an und verdrahtet sie in API und App-Host:

| Projekt | |
|---|---|
| `MyApp.Widgets` | die Widgets-App: eine Blazor-WebAssembly-App mit `<CoworkeeWidgetsApp>true</CoworkeeWidgetsApp>` und `StaticWebAssetBasePath` `widgets`; die API liefert ihre Dateien unter `/widgets` |
| `MyApp.Widgets.Components` | die Komponenten der App und der `WidgetCatalog`, den beide Seiten registrieren (ohne MudBlazor.Extensions, damit das Bundle klein bleibt) |

Das API-Projekt referenziert beide, sein Modul hängt von `CoworkeeWidgetsServerModule` ab und ruft `AddCoworkeeWidgetsHost(WidgetCatalog.Register)` auf; der App-Host ruft `app.WithWidgets(api)` nach `AddWeb` auf (siehe [Aspire](../hosting/aspire.md)). Mit den Beispielen enthält der Katalog die Bibliothekskomponenten und `myapp-product`, eine Produktkarte, die der Zeile folgt, die eine `cw-data-table set="Products"` ihrer Gruppe auswählt. Ist auch das CMS an, ruft der Web-Client `AddCoworkeeCmsWidgets` auf (siehe [Web-Komponenten auf CMS-Seiten](#web-komponenten-auf-cms-seiten)).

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
| `Add<T>(tag, options)` | registriert `T` als Custom Element `tag`: ASCII-Kleinbuchstaben, Ziffern und Bindestriche, vorn ein Buchstabe und innen ein Bindestrich, kein SVG- oder MathML-Name wie `font-face` (`WidgetRegistry.IsTag`); eine zweite Registrierung des Tags wirft |
| `Title`, `Group`, `Description` | wie das [Entwicklerportal](#die-seite-im-entwicklerportal) und das CMS die Komponente listen; englische Texte, angezeigt über die Lokalisierung der App, also ihre Übersetzungen in die Sprachdateien der App eintragen (`MyApp.Contracts/Localization/<culture>.json`). Die Komponenten der Bibliothek bringen ihre in allen mitgelieferten Sprachen mit |
| `Anonymous(submitRequires)` | auch Besucher ohne Schlüssel oder Anmeldung dürfen sie nutzen; `submitRequires` (`WidgetAuth.Login`, `WidgetAuth.ApiKey`) sagt, was das Absenden ihres Formulars braucht. Ohne braucht eine Komponente einen veröffentlichbaren Schlüssel oder eine Anmeldung |
| `Emits<TEvent>()` | die Komponente sendet `TEvent`; das Manifest listet seine Felder |
| `UseJson(context)` | der quellgenerierte `JsonSerializerContext` der App für Ereignisse und JSON-Attribute, kombiniert mit dem der Bibliothek, damit sie das Trimmen überstehen |

`[WidgetEvent("picked")]` an einem Ereignis-Record benennt das Ereignis; ohne ist der Typname in Kebab-Case der Name (`OrderSelected` → `order-selected`). `[WidgetCssPart("cw-order-list__row")]` an der Komponente listet die Klassen, die eine Seite gestalten darf.

`[WidgetFormat(...)]` an einem String-Parameter sagt, woher sein Wert kommt, sodass [Entwicklerportal](#die-seite-im-entwicklerportal) und CMS eine Auswahl statt eines Textfelds anbieten: `WidgetFormats.ODataSet` (eines der OData-Sets, die der Nutzer lesen darf) und `WidgetFormats.ODataColumns + "set"` (Eigenschaften des Sets, das das Attribut `set` nennt, in Reihenfolge gewählt und kommagetrennt geschrieben) und `WidgetFormats.Languages` (in der App eingeschaltete Sprachen, in ihrem eigenen Namen, in Reihenfolge gewählt und als kommagetrennte Kulturcodes geschrieben). Das Manifest trägt es als `format`; `cw-data-table` und `cw-record` nutzen die ersten beiden, `cw-language-switch` das letzte.

```csharp
[Parameter, WidgetFormat(WidgetFormats.ODataSet)] public string? Set { get; set; }
[Parameter, WidgetFormat(WidgetFormats.ODataColumns + "set")] public string? Columns { get; set; }
```

### Was `CoworkeeWidget` bietet

| Member | |
|---|---|
| `Group` | das Attribut `group`: Komponenten einer Gruppe sprechen miteinander, keine Gruppe ist `default` |
| `Root` | das äußerste Element; Ereignisse werden von ihm aus ausgelöst |
| `Api` | ein `HttpClient` für die API der App, mit dem Token des angemeldeten Nutzers oder dem veröffentlichbaren Schlüssel der Seite |
| `Emit(e)` | sendet `e` als DOM-Ereignis am Element und an die Komponenten und Seiten-Listener der Gruppe |
| `On<TEvent>(handler)` | ruft den Handler für `TEvent` der Gruppe und rendert danach neu; in `OnInitialized` registrieren oder in `OnInitializedAsync` vor dem ersten `await` (dort geschieht das erste Rendern; später wirft, der Bus hat dann schon abonniert) |
| `IsAnonymous` | weder Schlüssel noch Anmeldung: die anonyme Ansicht zeigen |
| `RequireLoginAsync()` | true, wenn angemeldet, sonst meldet es an (aus einem Klick: der Loader öffnet ein Popup) |
| `OnSessionChangedAsync()` | läuft, wenn sich ein Nutzer an- oder abmeldet oder ein anderer sich anmeldet; dort neu lesen |
| `SubscribeAsync(topic, changed)` | Echtzeit für angemeldete Nutzer, siehe [unten](#echtzeit) |
| `CaptchaTokenAsync()` | das Token des Captchas der Web-Komponenten für einen anonymen Schreibzugriff, siehe [anonyme Nutzung](#anonyme-nutzung) |
| `L["Text"]` | die Texte der App in der Sprache der Seite |
| `Culture`, `Theme` | `data-culture` (eine bekannte Kultur, sonst Englisch) und `data-theme` der Seite |

Der Bus startet nach dem ersten Rendern, vor Ihrem `OnAfterRenderAsync`; eine Überschreibung muss die Basis nicht aufrufen. `<CwAccessError Status="..." />` zeigt die Zeile, die die Bibliothekskomponenten bei einem abgelehnten Schlüssel, einem 401 oder einem 403 zeigen, mit einem Anmelde-Button.

## Auf einer Seite einbetten

```html
<script src="https://api.myapp.example/widgets/cw.js" data-key="pk_…" data-culture="de" data-theme="auto"></script>

<cw-data-table set="Products" columns="Name,Price" filter="Price gt 5" page-size="5" group="shop"></cw-data-table>
<cw-record set="Products" fields="Name,Price,Description" group="shop"></cw-record>
```

| Script-Attribut | |
|---|---|
| `data-key` | ein [veröffentlichbarer Schlüssel](#veroffentlichbare-schlussel); ohne sind die Komponenten anonym, bis sich der Besucher anmeldet |
| `data-culture` | die Sprache von Texten, Zahlen und Datumsangaben (`de`, `de-CH`); Standard die des Browsers. Eine Sprache, die der Besucher gewählt hat ([`cw-language-switch`](#bibliothekskomponenten), `cw.setCulture`), hat Vorrang, solange die App sie anbietet: Sie bleibt im `localStorage` der Seite (`cw.culture`); eine gespeicherte Sprache, die die App inzwischen ausgeschaltet hat, wird verworfen |
| `data-theme` | `light` (Standard), `dark`, `auto` (folgt dem Gerät) oder der Name eines eingebauten Themes (`Midnight`, `Ocean`), hell gezeigt; die Modi nehmen das aktuelle Theme der App |
| `data-api` | die Adresse der API (http oder https), Standard die Herkunft des Scripts |

Der Loader hat etwa 17 KB (6 KB komprimiert). Er liest das Manifest, setzt in jedes leere Komponenten-Element ein Skelett, startet die Widgets-App einmal für alle Komponenten der Seite und rendert auch später hinzugefügte Tags und vor dem Start gesetzte Properties. Ein zweites `cw.js` derselben API wird ignoriert; eines einer anderen API meldet einen Fehler und lädt nichts.

**Attribute** sind die Parameter der Komponente in Kebab-Case (`PageSize` → `page-size`):

- Texte, Zahlen und Schlüssel (`Guid`, `product-id="1b4e28ba-…"`) als Text; eine Zahl oder ein Schlüssel, die sich nicht lesen lassen, entfällt (null bei einem nullbaren Parameter);
- Booleans über ihr Vorhandensein: `dense` ist true, `dense="false"` false; ein fehlendes Attribut behält den Standard der Komponente;
- Enums über ihren Namen (`sort="price"`, Groß- und Kleinschreibung egal);
- alles andere als JSON (`columns='["Name","Price"]'`); fehlerhaftes JSON setzt den Parameter auf null, und das Element bekommt `cw-error="<Attribut>"`, bis ein gültiger Wert ihn ersetzt.

Ein zur Laufzeit geändertes Attribut schiebt nur diesen Parameter nach; ein entferntes bringt den Standard aus dem Manifest zurück.

**Ereignisse** erreichen die Seite auf zwei Wegen:

```js
// ein DOM-Ereignis am Element (bubbelt, überquert Shadow Roots)
document.querySelector('cw-data-table').addEventListener('row-selected', e => console.log(e.detail.id));

// der Bus einer Gruppe: zuhören und die Komponenten steuern, wie sie sich gegenseitig steuern
const off = cw.on('row-selected', detail => showOrder(detail.id), 'shop');
cw.emit('row-selected', { set: 'Products', id: '42', row: {} }, 'shop');
off();
```

`cw-rendered` feuert an jedem Element, wenn seine Komponente zum ersten Mal gerendert hat. `cw.ready` löst auf, sobald die Komponenten gestartet sind, und lehnt ab, wenn der Start scheitert, mit dem Namen der Datei, wenn eine nicht geladen wurde (das Manifest, `blazor.webassembly.js` oder ein Skript der App): `cw.ready.catch(e => showFallback(e.message))`.

**Anmeldung von der Seite aus**: `cw.login()` (aus einem Klick: ein Popup braucht die Geste des Nutzers) löst mit `{ name }` auf und lehnt ab, wenn der Nutzer das Fenster schließt, ablehnt oder die Website sich nicht anmelden darf; `cw.login({ silent: true })` erneuert ohne Rückfrage; `cw.logout()` meldet ab. Die Komponenten folgen beidem.

**Sprache von der Seite aus**: `cw.setCulture('de')` schaltet alle Komponenten der Seite ohne Neuladen um: Sie laden die Texte der Sprache und rendern neu, Zahlen und Datumsangaben in ihrem Format. Nur in der App eingeschaltete Sprachen werden übernommen, in der Form, in der die App sie hat (`de-AT` findet `de`); jede andere lehnt das Promise ab und ändert nichts. Die Wahl bleibt im `localStorage` der Seite und hat beim nächsten Laden Vorrang vor `data-culture`, solange die App sie noch anbietet (sonst wird sie entfernt und `data-culture` gilt); `cw-culture-changed` feuert am Dokument mit `{ culture }`, auch wenn `cw-language-switch` umgeschaltet hat. Ein Aufruf, bevor die Komponenten gestartet sind, bleibt erhalten: Sie starten in dieser Sprache. Eine Website mit einer URL je Sprache (`/de/…`, `/en/…`) hört auf das Ereignis und navigiert; die gespeicherte Wahl passt dann zur Seite, auf der sie landet:

```js
document.addEventListener('cw-culture-changed', e => document.documentElement.lang = e.detail.culture);
languageButton.onclick = () => cw.setCulture('fr');   // löst auf, sobald die Komponenten die neuen Texte zeigen
// eine Website mit einer URL je Sprache
document.addEventListener('cw-culture-changed', e => location.assign(`/${e.detail.culture}/`));
```

## Anmeldung und Zugriff

Eine Komponente kommt auf drei Wegen an Daten.

### Anonyme Nutzung

Eine mit `Anonymous()` registrierte Komponente funktioniert ohne Schlüssel und Anmeldung. Sie startet mit einem öffentlichen Aufruf, `GET /api/v1/widgets/boot` (Theme und Texte), und liest nur Endpunkte, die die App für sie öffnet:

```csharp
app.MapCoworkeeApi("/api/v1/quotes")
   .MapPost("/", (QuoteRequest r, IDispatcher d, CancellationToken ct) => d.SendAsync(new RequestQuote(r), ct).ToHttpResult())
   .AllowWidgetAnonymous(captcha: true);
```

`AllowWidgetAnonymous` erlaubt anonyme Aufrufer, wendet die CORS-Policy der Web-Komponenten und die Ratenlimits `widgets` (60 pro Minute je IP-Adresse) und `widgetsOrigin` (600 pro Minute je Website) an und antwortet `403` mit `widgets.origin_refused` für eine Website, die keine anonymen Komponenten nutzen darf, und `widgets.address_refused` für eine Adresse außerhalb der Einstellung *Erlaubte IP-Bereiche*. Aufrufer mit Schlüssel oder Token überspringen die Prüfung von Website und Adresse; es gelten die Regeln ihres Schlüssels. Eine Anfrage ohne `Origin`-Header (kein Browser) besteht die Website-Prüfung; IP-Bereiche und Ratenlimits gelten trotzdem.

Mit `captcha: true` will der Endpunkt außerdem das Token des Captchas, das auf der Seite Anmeldung als *Captcha bei Web-Komponenten* gewählt ist (Einstellung `Captcha.Widgets`, Standard aus), im Header `X-Captcha-Token`; ein abgelehntes Token antwortet `400 captcha_failed`. Die Komponente holt es direkt vor dem Schreiben:

```csharp
var token = await CaptchaTokenAsync();   // null: kein Captcha gewählt, geschlossen oder abgelehnt
var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/quotes") { Content = JsonContent.Create(quote, MyJson.Default.QuoteRequest) };
if (token is not null) request.Headers.Add(WidgetCaptchaDto.Header, token);
using var response = await Api.SendAsync(request);
```

Das Widget des Anbieters erscheint in einem Dialog über der Seite. Die Captcha-Anbieter sind externe Dienste, siehe [Captcha](../security/captcha.md); der selbst gehostete [Proof of Work](../security/captcha.md#proof-of-work) nicht: Der Browser löst im Dialog ein Rätsel, und nichts kommt von einem Drittanbieter.

### Veröffentlichbare Schlüssel

Ein veröffentlichbarer Schlüssel (`pk_` und 64 Hex-Zeichen) steht für jeden Besucher lesbar in der Seite und ist deshalb absichtlich begrenzt: Er funktioniert nur von den bei ihm eingetragenen Herkünften, trägt nur Leserechte der App (keine Berechtigung der Bibliothek, außer die App holt sie zurück) und erreicht nur die Endpunkte der App, die OData-Sets und die Endpunkte der Web-Komponenten; Requests ohne Berechtigungsprüfung lehnen ihn ab. Nutzer mit `ApiKeys.CreatePublishable` legen ihn unter *Mein Profil › API-Schlüssel* mit der Art *Veröffentlichbar* an, siehe [API-Schlüssel](../security/api-keys.md#veroffentlichbare-schlussel). Das `data-key` der Seite schickt ihn bei jedem Aufruf der Komponenten mit.

!!! warning "Prüfen, was ein Schlüssel erreicht"
    Jeder Endpunkt, den ein veröffentlichbarer Schlüssel erreicht, läuft als der Besitzer des Schlüssels, für jeden, der den Schlüssel aus der Seite kopiert. Endpunkte, die keinen Request senden, MVC-Actions und Handler, die Ergebnisse innerer Requests ohne Berechtigung zurückgeben, bekommen durch den Schlüssel keine Prüfung: Schützen Sie sie oder lehnen Sie `ICurrentUser.IsPublishableKey` ab. Siehe [Was ein veröffentlichbarer Schlüssel erreicht, läuft als sein Besitzer](../security/api-keys.md#veroffentlichbare-schlussel).

![Die API-Schlüssel des Profils mit einem veröffentlichbaren Schlüssel: Art, Herkunft, erlaubte IP-Bereiche und der Kopieren-Button, dunkel](../assets/screenshots/web-components-keys-dark.webp){ .shot loading=lazy }

### Die Anmeldung des Nutzers

Eine Komponente, die den Besucher selbst braucht (seine Aufträge, seine Einstellungen), meldet über ein Popup an: `RequireLoginAsync()` aus einem Klick, `cw-sign-in` oder `cw.login()` von der Seite.

1. Das Popup (`/widgets/login`, neben `cw.js`) fragt die API, ob sich die Website anmelden darf: Sie muss unter *Herkunft der Web-Komponenten* stehen, Herkunft eines aktiven veröffentlichbaren Schlüssels irgendeines Mandanten sein (dessen Besitzer und Organisation aktiv sind) oder die eigene der App. Ein Benutzer eines Mandanten mit `ApiKeys.CreatePublishable` macht eine Website also für die Benutzer jedes Mandanten anmeldefähig; sie schützt ihre eigene Zustimmung in Schritt 3. Sonst sagt es *Diese Website darf sich nicht bei {App} anmelden* und hört auf.
2. Es meldet mit Code und PKCE am Auth-Server an (öffentlicher Client `widgets`), zuerst ohne Rückfrage, dann mit der Anmeldeseite im selben Fenster.
3. Beim ersten Mal je Website fragt es *{Website} möchte {App} als {Nutzer} verwenden* mit *Erlauben* und *Ablehnen*. Die Zustimmung gilt nur für diesen Nutzer; niemand stimmt für andere zu, auch kein Administrator. Nutzer sehen die erlaubten Websites in ihrem Profil unter *Erlaubte Websites* und widerrufen sie dort; eine widerrufene Website fragt bei der nächsten Anmeldung erneut.
4. Es schickt das Token nur an das Fenster dieser Website und schließt sich.

Die Website hält dann das normale API-Token des Nutzers, nur im Speicher, und die Komponenten handeln mit seinen Rechten; genau das sagt der Zustimmungstext. Ein Abmelden (`cw.logout()`) verwirft es. Das Popup sendet `frame-ancestors 'none'`, keine Seite kann es also einbetten und anklicken lassen.

### Echtzeit

Angemeldete Komponenten laden neu, wenn sich Daten ändern, wie die Seiten der App:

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

`SubscribeAsync` ist null ohne Anmeldung, wenn der Host keine Echtzeit bietet oder der Hub nicht erreichbar ist; ein Abmelden verwirft alle Themen, also in `OnSessionChangedAsync` neu abonnieren. Eine Verbindung mit veröffentlichbarem Schlüssel folgt nur Themen `type:` und `entity:`. Über den Loader öffnen die Komponenten einen WebSocket zum Hub mit dem Token in der Query (`access_token`, nur auf dem Pfad des Hubs gelesen; das Token steht dann in Anfrage-URLs, also `access_token` aus Proxy- und Zugriffsprotokollen heraushalten); die SignalR-Assemblies kommen mit dem ersten Abonnement. Eine App, die `JwtBearerOptions.EventsType` setzt, ersetzt die Events, die Coworkee verkettet, und liest `access_token` für `/hubs/realtime` dann selbst.

## Herkunft der Web-Komponenten

*Administration → Einstellungen*, Gruppe *Web-Komponenten*, oder unten auf der Seite *Web-Komponenten* des Entwicklerportals (globale Einstellungen, `Settings.Manage`):

| Einstellung | |
|---|---|
| **Herkunft der Web-Komponenten** (`Widgets.Origins`) | die Herkünfte, die die Komponenten einbetten und sich anmelden dürfen, eine pro Zeile (`https://shop.example.com`) |
| **Nur aufgeführte Herkünfte** (`Widgets.OnlyListedOrigins`) | aus (Standard): anonyme Komponenten funktionieren auf jeder Website. An: nur auf den aufgeführten Herkünften, denen der aktiven veröffentlichbaren Schlüssel und der eigenen der App |
| **Erlaubte IP-Bereiche** (`Widgets.AllowedIpRanges`) | die Netze, denen anonyme Komponenten antworten; leer: jede Adresse. Siehe [IP- und Domain-Beschränkungen](../security/ip-and-domain-restrictions.md) |

CORS folgt den Einstellungen und den Herkünften aktiver veröffentlichbarer Schlüssel sofort, ohne Neustart. Für *Nur aufgeführte Herkünfte* zählen die Herkünfte der veröffentlichbaren Schlüssel aller Mandanten, weil der Preflight eines Browsers keinen Schlüssel trägt; CORS gibt keine Daten frei, der Schlüssel selbst wird bei jeder Anfrage geprüft. *Erlaubte IP-Bereiche* schützt keine Aufrufe mit einem veröffentlichbaren Schlüssel: Dort gelten die Bereiche des Schlüssels. Die eigene Herkunft der App wird an Schema und Host erkannt; der Port wird nicht verglichen. Die Policy `WidgetCors.Anonymous` baut das Modul; eine gleichnamige Policy der App wird nicht verwendet.

## Theme und das CSS der Seite

Das Overlay (`<cw-overlay>`, vom Loader eingefügt) lädt Theme und Texte einmal und beherbergt Popover, Dialoge und Snackbars aller Komponenten. Die Wurzel jeder Komponente trägt das Theme als MudBlazor-Variablen, eine Seite gestaltet sie also mit ein paar Variablen auf `.cw-root` oder einer einzelnen Komponente um:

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

Die CSS-Teile, die jede Komponente listet (`cw-data-table__row`, `cw-record__label`), sind stabile Klassennamen. Die Isolation hat Grenzen: Eine Regel der Seite mit ID-Selektor oder `!important` kann noch hineinwirken, und das Popover-Script von MudBlazor gilt für die ganze Seite.

![Die Detailseite von cw-data-table im Entwicklerportal: Eigenschaften, Vorschau mit dem Schalter für feindliches CSS, Snippet, Ereignisse und CSS-Hooks, dunkel](../assets/screenshots/web-components-detail-dark.webp){ .shot loading=lazy }

### Der CSS-Build-Schritt

Die Widgets-App schreibt beim Build `wwwroot/css/widgets.css`, ohne Node: einen Schutz (`.cw-root{all:initial…}`), das Stylesheet von MudBlazor und das eigene Komponenten-CSS der App, jeder Selektor unter `.cw-root` eingeschlossen und `rem` in `px` umgerechnet (die Wurzel-Schriftgröße der Seite kann die Komponenten nicht schrumpfen). Die Stylesheets der App kommen als Items der Widgets-App dazu:

```xml title="MyApp.Widgets/MyApp.Widgets.csproj"
<ItemGroup>
  <CoworkeeWidgetCss Include="wwwroot/app-widgets.css" />
</ItemGroup>
```

CSS-Isolationsdateien (`.razor.css`) werden nicht geladen; Komponentenstile gehören stattdessen in diese Stylesheets. Das Manifest nennt das Script von MudBlazor wurzelrelativ (`/_content/MudBlazor/MudBlazor.min.js`), die API liefert die Dateien der Pakete also an ihrer Wurzel; `MapStaticAssets` der API erledigt das im gehosteten Aufbau.

## Größe und Sprache

Ein Kaltstart des Beispiels (Bibliothekskomponenten, eine Auswahl, eine Liste mit Popover) lädt **2.887 KB Brotli**, innerhalb des Budgets von 3.000 KB, das die End-to-End-Tests halten; ein zweiter Besuch kommt aus dem Browser-Cache. Zwei Paket-Properties der Widgets-App halten es dort, beide standardmäßig an:

| Property | |
|---|---|
| `CoworkeeWidgetsLazySignalR` | die SignalR-Assemblies kommen mit dem ersten Echtzeit-Abonnement, eine Seite, deren Besucher sich nie anmelden, lädt sie also nicht. Einige sind allgemeine Assemblies (`System.Threading.Channels`, `System.Net.WebSockets`, `System.Net.WebSockets.Client`, `System.Net.ServerSentEvents`, `Microsoft.Extensions.Features`): Eine Komponente, die eine davon vor einer Anmeldung nutzt, scheitert an einer fehlenden Assembly; mit `false` laden alle beim Start (etwa 145 KB mehr) |
| `CoworkeeWidgetsTrimContracts` | trimmt `Coworkee.Contracts` auf das, was die Komponenten nutzen. Eine Komponente, die ihre Typen per Reflection statt über quellgeneriertes JSON erreicht, setzt `false` (etwa 270 KB mehr) |

Die Widgets-App liefert ICU mit (`InvariantGlobalization` false), weil Komponenten Datum, Zahlen und Einheiten in der Sprache der Seite formatieren; die Runtime lädt den ICU-Teil der Browsersprache (EFIGS für Englisch, Französisch, Italienisch, Deutsch und Spanisch). Eine App, deren Komponenten keine kulturabhängigen Werte zeigen, kann `<InvariantGlobalization>true</InvariantGlobalization>` setzen: etwa 600 KB weniger, jeder Wert dann im invarianten Format. Ein Sprachwechsel zur Laufzeit (`cw.setCulture`) in eine Sprache eines anderen ICU-Teils (Japanisch nach Englisch) zeigt ihre Texte sofort; Zahlen und Datumsangaben folgen ab dem nächsten Laden.

## Bibliothekskomponenten

`w.AddLibraryWidgets()` (Namespace `Coworkee.Widgets.Library`) registriert vier:

| Tag | Attribute | Ereignisse | CSS-Teile |
|---|---|---|---|
| `cw-data-table` | `set` (Pflicht, ein OData-Set), `columns` (kommagetrennt; leer: jede Spalte), `filter` (`$filter`), `order-by` (`$orderby`), `page-size` (10), `dense`, `title` | `row-selected` (`set`, `id`, `row`) | `cw-data-table__title`, `__row`, `__pager` |
| `cw-record` | `set` (Pflicht), `id`, `fields` (kommagetrennt), `hide-empty-values`, `layout` (`List`, `Grid`, `Groups`, `Tabs`), `groups` | | `cw-record__field`, `__label`, `__value`, `__grid`, `__groups`, `__group`, `__tabs`, `__tab` |
| `cw-sign-in` (anonym) | `text` (Standard *Anmelden*), `outlined` | `signed-in` (`name`) | `cw-sign-in__button` |
| `cw-language-switch` (anonym) | `languages` (Kulturcodes in ihrer Reihenfolge, z. B. `de,en,fr`; leer: alle), `outlined` | `culture-changed` (`culture`) | `cw-language-switch__button` |

Die Tabelle liest seitenweise, sortiert per Klick auf einen Spaltenkopf und sendet `row-selected` mit der `Id` der Zeile, die auch gelesen wird, wenn sie keine Spalte ist. Der Datensatz zeigt einen Datensatz und danach die Zeile, die eine Tabelle seiner Gruppe und seines Sets auswählt. Beide brauchen einen veröffentlichbaren Schlüssel oder eine Anmeldung und laden für angemeldete Nutzer live nach. Ein Text-Schlüssel nur aus Ziffern geht als Zahl an OData. Ein Set, das die API nicht kennt (404), zeigt *Es gibt keinen Datenbestand …*, eine Spalte, ein Filter oder eine Sortierung, die sie ablehnt (400), *Der Datenbestand … hat keine solche Spalte, oder Filter oder Sortierung sind ungültig*; andere Fehler *Die Daten konnten nicht geladen werden*.

Die Sprachauswahl ist ein Menü der in der App eingeschalteten Sprachen (*Administration → Sprachen*; der Boot-Aufruf bringt sie mit), jede in ihrem eigenen Namen, die aktuelle mit Haken. `languages` schränkt sie ein und ordnet sie: Nur eingeschaltete Codes erscheinen, und ein Code findet eine andere Form derselben Sprache (`de` findet `de-DE`). Mit weniger als zwei Sprachen zur Wahl rendert sie nichts, wie das Sprachmenü der App. Eine Wahl sendet `culture-changed` und schaltet dann alle Komponenten der Seite über `cw.setCulture` um (gemerkt, ohne Neuladen, `cw-culture-changed` am Dokument):

```html
<cw-language-switch languages="de,en,fr"></cw-language-switch>
```

![Die Sprachauswahl mit geöffnetem Menü auf einer fremden Seite, hell](../assets/screenshots/web-components-language-switch-light.webp){ .shot loading=lazy }

In der App (auf einer [CMS-Seite](#web-komponenten-auf-cms-seiten)) schaltet dasselbe Tag die Sprache der App um wie ihr Sprachmenü: auf dem Gerät gemerkt, angemeldet als Einstellung des Nutzers gespeichert, und die Seite lädt in der neuen Sprache neu, mit ihrer [Übersetzung](../modules/cms.md#sprachen), wenn sie eine hat. Eine eigene Komponente liest und wechselt die Sprache über `IWidgetLanguages` (`Languages`, `Culture`, `UseAsync`, `Changed`); jede `CoworkeeWidget` rendert nach einem Wechsel neu.

### Layouts von Datensätzen

`cw-record` zeigt die Felder untereinander (`layout="List"`, Standard). `layout="Grid"` legt sie in Karten, auf breitem Bildschirm zwei pro Zeile. `layout="Groups"` zeigt je Gruppe ein Aufklappfeld, `layout="Tabs"` je Gruppe einen Reiter. Die Gruppen stehen in `groups`, geschrieben `Gruppe A:Name,Price;Gruppe B:Notes`: Spalten, die der Datensatz nicht zeigt, werden ignoriert, eine Spalte in zwei Gruppen bleibt in der ersten, die übrigen Felder folgen in einer letzten Gruppe *Sonstige*. Ohne `groups` gibt es eine Gruppe *Details*; `List` und `Grid` ignorieren `groups`. Ein Name oder eine Spalte mit `:` `;` `,` oder `\` bekommt einen Backslash davor (`\:`); Gruppen gleichen Namens werden zusammengeführt, ein Name ohne Doppelpunkt ist eine Gruppe ohne Spalten. `fields` wählt und ordnet die Felder weiterhin. `hide-empty-values` lässt Felder ohne Wert (leerer Text, keine Einträge) samt Beschriftung weg.

```html
<cw-record set="Products" id="7" layout="Tabs" hide-empty-values
           groups="Basics:Name,Price;Logistics:Weight,Stock"></cw-record>
```

Im Entwicklerportal und im CMS-Dialog ist `groups` ein kleiner Builder: je Gruppe ein Name und die Spalten der Menge, mit Hinzufügen und Entfernen.

## Web-Komponenten auf CMS-Seiten

HTML-Seiten des [CMS](../modules/cms.md#web-komponenten-auf-seiten) rendern die registrierten Tags als die echten Komponenten in der App, mit der eigenen Anmeldung und Echtzeit der App: Ein Redakteur schreibt `<cw-data-table set="Products"></cw-data-table>` oder nutzt *Web-Komponente einfügen*. Der Web-Client braucht:

```csharp
builder.Services.AddCoworkeeCms(baseAddress);
builder.Services.AddCoworkeeCmsWidgets(baseAddress, WidgetCatalog.Register);   // mit einer Referenz auf MyApp.Widgets.Components
```

![Eine CMS-Seite mit einer Datentabelle und einem Datensatz der Beispiele, in der App gerendert, hell](../assets/screenshots/web-components-cms-page-light.webp){ .shot loading=lazy }

## Die Seite im Entwicklerportal

Das [Entwicklerportal](developer-portal.md) listet die Komponenten unter `/developer/web-components` (Eintrag *Web-Komponenten* der Navigationsgruppe API, sichtbar, solange die API Komponenten liefert): Karten gruppiert nach `Group`, mit Tag, Beschreibung, wer sie nutzen darf und *Einrichten*.

![Die Liste der Web-Komponenten im Entwicklerportal, gruppiert, mit ihren Zugriffs-Chips, hell](../assets/screenshots/web-components-list-light.webp){ .shot loading=lazy }

Die Detailseite (`/developer/web-components/{tag}`) bearbeitet die Attribute in einem Formular, zeigt die Komponente live in einem abgeschotteten Frame mit Schaltern für Theme, Sprache, einen veröffentlichbaren Schlüssel des Nutzers und *Feindliches CSS* (ein aggressives Stylesheet, das die Isolation beweist), schreibt das HTML-Snippet nur mit den geänderten Attributen, protokolliert die Ereignisse, die die Komponente sendet, und listet die CSS-Hooks. Seitenschlüssel `web-components` und `web-component`.

Set und Spalten von `cw-data-table` und `cw-record` (jeder Parameter mit einem [`WidgetFormat`](#eine-komponente-registrieren)) werden ausgewählt: das Set aus denen, die der Nutzer lesen darf, die Spalten aus den Eigenschaften dieses Sets, wie `$select` sie annimmt, ohne die vor dem Nutzer verborgenen; ein Wert, der nicht mehr angeboten wird, bleibt gewählt, ein anderes Set leert die Spalten. `filter` und `order-by` bleiben Text. Die `languages` von `cw-language-switch` werden ebenso aus den Sprachen der App ausgewählt.

Die Vorschau läuft in einem von zwei Modi:

| Modus | |
|---|---|
| *Als ich* (Standard, wenn angemeldet) | die Komponente läuft mit der Anmeldung des Nutzers und zeigt, was er sehen darf. Das Backend der App liefert dieselbe Frame-Seite auf der eigenen Herkunft der App aus (`GET /bff/widgets/frame`, weitergeleitet an `/widgets/frame?bff=1` ohne die Sitzung; nur in einem Frame der eigenen Seiten der App: ohne `Sec-Fetch-Dest: iframe` und `Sec-Fetch-Site: same-origin` antwortet sie 400, eine andere Seite kann sie also weder direkt noch als Popup öffnen; Browser senden diese Header nur an https und localhost), und die Komponente ruft die API über die Weiterleitungen des Backends mit dem Sitzungs-Cookie und dem `X-CSRF`-Header auf, wie die App selbst: Kein Token erreicht ein Skript, die Regeln des Backends (CSRF-Prüfung, Abmelden nach einem 401, Impersonation) gelten unverändert, und die Popup-Anmeldung des Loaders ist aus. Die Laufzeitdateien kommen weiter von der Adresse der Web-Komponenten. Der Nutzer ist der des Backends (`/bff/user`) |
| *Fremde Seite* | wie eine fremde Seite sie sieht: der Frame auf der Adresse der Web-Komponenten, ohne Sitzung, mit dem gewählten veröffentlichbaren Schlüssel oder ohne |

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
| `Api`, `Anonymous`, `Culture`, `Theme` | der HTTP-Client der Komponente, kein Schlüssel (Standard) oder ein veröffentlichbarer, Sprache und Theme der Seite; vor dem ersten `Render` setzen. Ohne `Api` antwortet jeder Aufruf 404 |
| `Emitted` | die gesendeten Ereignisse mit Name, Gruppe und Detail |
| `PublishAsync(e, group)` | ein Ereignis der Gruppe an die Komponenten, die zuhören |
| `LoginRequests`, `CompleteLogin`, `RefuseLogin`, `LogoutRequests` | die Anmeldung ohne Popup |
| `PushAsync(topic)`, `RealtimeSubscriptions` | Echtzeitnachrichten an angemeldete Komponenten |
| `Languages`, `CultureSwitches` | die eingeschalteten Sprachen (Standard Englisch und Deutsch) und die Sprachwechsel der Komponenten in Reihenfolge; jeder rendert sie neu |

Mit `await using` freigeben. Die eigenen End-to-End-Tests der Bibliothek führen den Loader in Chromium auf einer fremden Herkunft mit feindlichem Stylesheet aus.

## Endpunkte

| Endpunkt | |
|---|---|
| `GET /widgets/cw.js`, `GET /widgets/manifest.json` | der Loader und die Komponenten mit ihren Attributen, Ereignissen und CSS-Teilen (jede Herkunft) |
| `GET /widgets/_framework/…`, `GET /_content/…` | die Dateien der Widgets-App; jede Antwort trägt `Access-Control-Allow-Origin: *`, auch auf eine Anfrage ohne `Origin`, weil der Browser seine zwischengespeicherte Kopie einer Datei mit Fingerabdruck jeder Seite derselben Site gibt; der Rahmen *Als ich* fragt mit `?cw-cors=1`, einem eigenen Cache-Eintrag, damit Kopien ohne den Header (bis 0.1.54) ihn nie erreichen |
| `GET /widgets/frame?tag=&attrs=&key=&theme=&culture=&hostile=1&events=&bff=1` | die Vorschauseite einer Komponente; nur die eigenen Seiten der App dürfen sie einbetten; `bff=1` (vom Backend unter `/bff/widgets/frame` ausgeliefert) ruft die API über das Backend der App mit dessen Cookie auf, ohne Schlüssel oder Token |
| `GET /widgets/login?origin=&key=&silent=&culture=` | die Popup-Anmeldung |
| `GET /api/v1/widgets?columns=true` | Basisadresse, Manifest und die OData-Sets, die der Aufrufer lesen darf, mit ihren Entitätstypen (`WidgetsInfoDto`; ein anonymer Aufrufer bekommt nur Sets ohne Berechtigung); mit `columns=true` auch die Eigenschaften jedes Sets, die `$select` vom Aufrufer annimmt (`Columns`) |
| `GET /api/v1/widgets/boot?culture=&theme=` | Theme, Texte und die eingeschalteten Sprachen (`WidgetBootDto`), anonym; ein Sprachwechsel liest ihn erneut |
| `GET /api/v1/widgets/captcha` | Anbieter und öffentlicher Site-Key des Captchas (beim Proof of Work sein Rätsel in `proofOfWork`), oder nichts |
| `GET /api/v1/widgets/origins/check?origin=` | darf sich die Website anmelden |
| `GET`, `PUT /api/v1/widgets/consents?origin=` | die eigene Zustimmung des angemeldeten Nutzers für eine Website |

Abschnitt `Coworkee:Widgets`: `PublicUrl` (die öffentliche Adresse der API; ohne sie kommen die Adressen in `GET /api/v1/widgets`, in den Snippets und die Weiterleitung der Anmeldung aus der Anfrage (hinter vertrauenswürdigen Proxys ihr weitergeleitetes Schema und ihr Host, ohne Port), und wo es keine gibt, wie beim MCP-Server und in Jobs, sind sie relativ: `/widgets/cw.js`, das nur auf den eigenen Seiten der App funktioniert), `BasePath` (`/widgets`), `AppOrigins` (die Herkünfte der Web-App, sie zählen als eigene der App), `ClientId` (`widgets`), `AppName` (im Anmelde-Popup), `Anonymous:PermitLimit` (60) und `Anonymous:OriginPermitLimit` (600). `app.WithWidgets(api)` schreibt sie; es registriert die Weiterleitung `/widgets/login` unabhängig von `BasePath` und setzt `AppOrigins:0`, eigene Herkünfte also ab Index 1 eintragen.

## Siehe auch

- [IP- und Domain-Beschränkungen](../security/ip-and-domain-restrictions.md)
- [API-Schlüssel](../security/api-keys.md#veroffentlichbare-schlussel)
- [Ratenlimits](../security/rate-limiting.md)
- [CMS-Seiten](../modules/cms.md#web-komponenten-auf-seiten)
- [Entwicklerportal](developer-portal.md)
