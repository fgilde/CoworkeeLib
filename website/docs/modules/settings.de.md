# Einstellungen und App-Konfiguration

Coworkee kennt zwei Arten von Konfiguration, die Administratoren zur Laufzeit ändern.

| | Einstellungen | App-Konfiguration |
|---|---|---|
| Für | einzelne Werte pro Installation, Mandant oder Benutzer (SMTP-Host, Theme, Registrierung an/aus) | eine typisierte Options-Klasse der App (Grenzen, Schalter, Integrationen) |
| Definiert durch | `ISettingDefinitionContributor` | eine C#-Klasse, optional aus JSON erzeugt |
| Gespeichert in | Einstellungstabelle, Geheimnisse verschlüsselt | `cw.ConfigurationEntries`, gelesen über `IConfiguration` |
| Gelesen mit | `ISettingProvider` | `IOptionsMonitor<T>` |
| Admin-Seite | Einstellungen, Reiter System und Mandant | Einstellungen, ein Reiter pro Klasse (nur System-Mandant) |

## Einstellungen

```csharp
internal sealed class SupportSettingDefinitions : ISettingDefinitionContributor
{
    public void Define(SettingDefinitionContext context) =>
        context.Group("Support", "Support")
            .Add("Support.Email", "Support address", SettingType.String, [SettingScope.Global, SettingScope.Tenant], visibleToClient: true)
            .Add("Support.MaxTickets", "Open tickets per user", SettingType.Int, [SettingScope.Global], defaultValue: "5")
            .Add("Support.ApiKey", "Ticket system API key", SettingType.Secret, [SettingScope.Global]);
}

context.Services.AddSingleton<ISettingDefinitionContributor, SupportSettingDefinitions>();
```

Die Typen sind `String`, `Text`, `Bool`, `Int`, `Secret`, `Choice`, `MultiChoice` und `Language`, die Bereiche `Global`, `Tenant` und `User`. Der spezifischste Wert hat Vorrang. Einstellungen mit `visibleToClient: true` werden an den Client geschickt. Geheimnisse werden mit ASP.NET Core Data Protection verschlüsselt und nie geschickt. Ein Name darf in der ganzen App nur einmal definiert sein: Fügen zwei Contributors denselben Namen hinzu, startet die App nicht. Mehrere Contributors dürfen dieselbe Gruppe ergänzen; der erste legt ihren Anzeigenamen fest.

```csharp
var allowed = await settings.GetAsync<bool>(AccountSettings.AllowRegistration, ct);
```

Standardwerte können auch aus der Konfiguration kommen, unter `Coworkee:Settings:Defaults:<Name>`. Der AppHost setzt zum Beispiel `Coworkee:Settings:Defaults:Mail.Smtp.Host` und `Mail.Smtp.Port` für Mailpit.

Eine gespeicherte Einstellung erreicht jede offene Seite sofort. Globale Einstellungen werden auf dem Realtime-Topic `global:settings` (`SettingTopics.Global`) veröffentlicht, Einstellungen des Mandanten auf `tenant:settings` und Benutzereinstellungen auf dem Topic des Benutzers. Die Ereignisse nennen die Einstellung, nie ihren Wert.

Der Blazor-Client (`SettingsLiveUpdates` in `CoworkeeLayout`) lädt dann seine Client-Einstellungen neu. Alles, was auf `ThemeService.Changed` hört, aktualisiert sich ohne Neuladen der Seite: die Schaltfläche des KI-Assistenten, der Seitenmodus von Tabellen, das Theme. Auch eigene Komponenten können `ThemeService.Changed` nutzen oder die Topics mit `<RealtimeSubscription>` abonnieren.

Auf dem Server speichert `ISettingProvider` die Werte je Prozess eine Minute lang zwischen. Beim Speichern einer Einstellung wird der Zwischenspeicher dieses Prozesses sofort geleert, mit Redis auch der der anderen Prozesse (Auth-Server, weitere Instanzen). Ohne Redis sehen sie einen gespeicherten Wert innerhalb dieser Minute.

Der Abschnitt **Cloud-Dateiauswahl** im Reiter System enthält die IDs von Google Drive, OneDrive und Dropbox. Sie gelten für jedes Upload-Feld, siehe [Dateien](files.md#cloud-dateiauswahl).

### Eigene Einstellungen auf der Admin-Seite

Die Reiter **System** (Bereich `Global`) und **Mandant** (Bereich `Tenant`) sowie **Meine Einstellungen** des Benutzers (Bereich `User`) enthalten keinen Formularcode für einzelne Einstellungen. Sie laden die Definitionen und zeigen sie mit `MudExObjectEditForm`. Eine Einstellung deines Moduls erscheint dort deshalb, sobald ihr Contributor registriert ist:

```csharp title="Server-Modul"
internal sealed class BillingSettingDefinitions : ISettingDefinitionContributor
{
    public void Define(SettingDefinitionContext context) =>
        context.Group("Billing", "Billing")
            .Add("Billing.Currency", "Currency", SettingType.Choice, [SettingScope.Tenant], "EUR", choices: ["EUR", "USD", "CHF"],
                description: "The currency of new invoices.")
            .Add("Billing.ApiKey", "API key", SettingType.Secret, [SettingScope.Global]);
}

context.Services.AddSingleton<ISettingDefinitionContributor, BillingSettingDefinitions>();
```

| Definition | Formular |
|---|---|
| Gruppe | ein Abschnitt mit dem Anzeigenamen der Gruppe |
| Anzeigename, `description` | Beschriftung und Hilfetext (über die Übersetzungen, `de.json` kann sie also übersetzen) |
| `String` / `Int` | Text- oder Zahlenfeld; der Standardwert ist der Platzhalter, ein leeres Feld fällt auf den Standard zurück |
| `Text` | ein Textfeld mit vier Zeilen |
| `Bool` | ein Kontrollkästchen mit dem gespeicherten Wert oder dem Standard |
| `Choice` | eine Auswahl der `choices`; jeder Wert erscheint übersetzt, wenn die Übersetzungen einen Eintrag dafür haben, sonst unverändert |
| `MultiChoice` | eine Auswahl der `choices` mit mehreren Werten, kommagetrennt gespeichert (`Reading,Writing`); ist nichts gewählt, wird ein leerer Wert gespeichert; anders als ein fehlender Wert fällt er nicht auf den Standard zurück. Lies ihn mit `SettingDefinition.SplitChoices(value)` |
| `Language` | eine Auswahl der Sprachen der App; leer heißt erben, angezeigt als *Konfigurierter Standard* im Reiter System und *Geerbt* in Mandant und Meine Einstellungen (dort beschriftet mit *Language*) |
| `Secret` | ein Passwortfeld, das leer bleibt; der Hilfetext sagt, ob ein Wert gespeichert ist, und nur ein eingetippter Wert wird gesendet |
| `enabledWhen` | das Feld ist deaktiviert, solange der Wert der anderen Einstellung nicht zu den Werten der Bedingung gehört |
| `fixedValue` | der Host legt den Wert in seiner Konfiguration fest (z. B. `ModeOverride` für `Auth.LoginMode`): Das Feld ist deaktiviert, der Hilfetext nennt den festen Wert; der gespeicherte Wert gilt, sobald der Host ihn nicht mehr festlegt |
| Gruppe mit `page` | erscheint nicht in den Einstellungsreitern; siehe unten |
| Bereiche | eine Einstellung erscheint im Reiter jedes ihrer Bereiche |

Beim Speichern werden nur geänderte Werte gesendet. Der Server prüft sie (`Expected a whole number.` usw.), und die Meldung erscheint in der Snackbar. Benutzer sehen die Reiter, wenn sie die Berechtigung `Settings.Manage` haben; **System** erscheint nur im System-Mandanten.

Das Formular bearbeitet eine zur Laufzeit erzeugte Klasse mit einer Eigenschaft je Einstellung (`Mail.Smtp.Host` wird `Mail_Smtp_Host`), es verhält sich also wie jedes andere Objektformular. Felder haben keine Schaltfläche zum Zurücksetzen: Leere ein Text- oder Zahlenfeld, um zum Standard zurückzukehren.

### Abhängige Einstellungen

`enabledWhen` bindet ein Feld an eine andere Einstellung: Es ist deaktiviert, solange deren Wert nicht unter den genannten Werten ist. `SettingCondition.IsTrue` deckt den häufigen Fall eines Schalters ab:

```csharp
context.Group("FilePickers", "Cloud file pickers")
    .Add("FilePickers.GoogleDrive.Enabled", "Google Drive", SettingType.Bool, [SettingScope.Global])
    .Add("FilePickers.GoogleDrive.ClientId", "Google Drive client id", SettingType.String, [SettingScope.Global],
        enabledWhen: SettingCondition.IsTrue("FilePickers.GoogleDrive.Enabled"));

// mehrere Werte: die Übersetzungsfelder hängen vom Anbieter ab
enabledWhen: new SettingCondition(LocalizationSettings.TranslationProvider, [TranslationProviders.DeepL, TranslationProviders.Azure])
```

Das erleichtert nur die Bedienung des Formulars; der Server erzwingt es nicht. Bezieht sich die Bedingung auf eine Einstellung, die nicht im Formular steht (etwa aus einem anderen Bereich), bleibt das Feld aktiv.

### Einstellungen mit eigener Berechtigung

`Settings.Manage` öffnet die Einstellungsreiter. Soll eine Einstellung mehr verlangen, nenne in ihrer Definition eine Berechtigung (`SettingDefinition.Permission`):

```csharp
context.Group("Support", "Support")
    .Add("Support.Banner", "Banner text", SettingType.Text, [SettingScope.Global, SettingScope.Tenant], permission: SupportPermissions.Banner);
```

Um die Einstellung zu ändern, braucht ein Benutzer dann diese Berechtigung zusätzlich zu dem, was der Bereich verlangt. Das gilt überall: in den Einstellungsreitern, bei `PUT /api/v1/settings/global`, `PUT /api/v1/settings/tenant` und `PUT /api/v1/settings/user`. Ohne sie wird das ganze Speichern mit `403` abgelehnt (`settings.permission`, *Changing 'Support.Banner' needs the permission ...*).

Die Definitionen (`GET /api/v1/settings/definitions`, `/definitions/user`) lassen die Einstellung für Benutzer weg, denen die Berechtigung fehlt; das Formular zeigt also kein Feld, das sie nicht speichern könnten. Das Lesen der Werte ist nicht eingeschränkt. Das Head-Skript unten ist so gebaut.

### Gruppen auf eigener Seite

`context.Group(name, displayName, page: "/admin/ai-settings")` legt fest, dass eine Gruppe auf einer eigenen Admin-Seite gepflegt wird. Die Einstellungsreiter lassen sie weg; **Meine Einstellungen** des Benutzers zeigen weiter jede Gruppe ohne `page`. Die Bibliothek nutzt das für:

- KI: Die Einstellungen, auch der MCP-Schalter, stehen auf `/cw/admin/ai-settings`.
- Mail: Anbieter, Zugangsdaten und der Schalter für den eigenen Server eines Mandanten stehen auf `/cw/admin/mail-settings`, siehe [Mailversand](mailing.md#die-seite-mail-einstellungen).
- Aufbewahrung: Die Tage stehen auf `/cw/admin/retention`, siehe [Aufbewahrung](retention.md).

### Ein Thema auf eigener Seite

Du kannst auch eine Seite bauen, die ein Thema aus Einstellungen und App-Konfiguration bündelt. Sie nutzt dieselben Formulare mit einem Filter; Definition, Speicherung, Validierung und Live-Aktualisierung sind also dieselben wie auf der Einstellungsseite. So arbeitet die Seite *Anmeldung* (siehe [Anmeldeseiten](../security/sign-in-pages.md#auf-der-seite-anmeldung)):

```razor
<SettingsForm Scope="SettingScope.Global" Groups="@(new HashSet<string> { "Security", "Account" })" />
<AppConfigurationEditor T="CoworkeeAppSettings" Registration="appSettings" Only="@(["Registration"])" />
```

`Groups` zeigt nur die Einstellungsgruppen, die du nennst (auch Gruppen mit `page`); in den Einstellungsreitern bleiben sie ebenfalls. `Only` zeigt nur die Eigenschaftspfade eines Abschnitts, die du nennst (`"Registration"`, `"Texts.Title"`); die übrigen Eigenschaften behalten ihre Werte und werden unverändert gespeichert.

Beide aktualisieren sich live. Eine gespeicherte Einstellung lädt ein `SettingsForm` ihres Bereichs neu, außer es hat ungespeicherte Änderungen. Ein gespeicherter Konfigurationswert lädt den `AppConfigurationEditor` seines Abschnitts neu (Realtime-Topic `type:ConfigurationEntry`, nur für `Settings.Manage`, mit dem Schlüssel als Id und nie mit dem Wert). Das Speichern eines Abschnitts lässt einen darin registrierten Abschnitt unberührt (die App-Einstellungen `Coworkee` behalten `Coworkee:Auth:Design`).

### Spracheinstellungen

`SettingType.Language` passt für Einstellungen, die eine Kultur enthalten. `Localization.Culture` (**Standardsprache**) ist die Sprache, in der die App startet: Ein Mandant überschreibt den Systemwert, ein Benutzer überschreibt beide. Ein leerer Wert erbt.

![Einstellungsseite](../assets/screenshots/settings.png){ .shot }

### Head-Skript

Tag-Manager und Analyse-Snippets müssen im Kopf jeder Seite stehen. Dafür gibt es das Head-Skript als Einstellung. Es ist aus, bis die App es in einem Server-Modul einschaltet:

```csharp
context.Services.AddCoworkeeHeadScript();                         // ein Skript für die Installation, gesetzt aus dem System-Mandanten
context.Services.AddCoworkeeHeadScript(perOrganisation: true);    // jeder Mandant darf ein eigenes für seine Benutzer setzen
```

| | |
|---|---|
| Einstellungen | `HeadScript.Enabled` (*Head-Skript an*) und `HeadScript.Value` (*Head-Skript*, HTML mit `<script>`-Tags) in der Gruppe *Head-Skript*, Bereiche `Global` (und `Tenant` mit `perOrganisation`); einen Standardwert trägst du unter `Coworkee:Settings:Defaults:HeadScript.Value` ein |
| Berechtigung | `Settings.HeadScript` (*Head-Skript ändern*). Jede Änderung braucht sie, auch über die Einstellungsreiter und `PUT /api/v1/settings/{scope}`, wo zusätzlich `Settings.Manage` nötig ist |
| Lesen | `GET /api/v1/settings/head-script` antwortet `{ enabled, value }` ohne Anmeldung (das Skript der Installation), angemeldet mit dem Skript des Mandanten des Benutzers, sonst dem der Installation. Angemeldete Clients bekommen beide Werte mit den Client-Einstellungen |
| Ändern | `PUT /api/v1/settings/head-script` mit `{ enabled, value }`: aus dem System-Mandanten das Skript der Installation, aus jedem anderen Mandanten sein eigenes (mit `perOrganisation`, sonst `403`); höchstens 50.000 Zeichen. Der KI-Assistent und MCP können es nicht aufrufen |
| Blazor-App | das Layout fügt das Skript ein, sobald die App gestartet ist: Inline-JavaScript läuft im globalen Bereich, `<script src>` lädt als Tag, `<noscript>` und `<iframe>` kommen ans Ende des Body. Ein geändertes Skript gilt nach dem Neuladen |

Die Content-Security-Policy der Web-App erlaubt keine Inline-Skripte. Das Layout führt Inline-JavaScript deshalb mit `eval` aus, das die Policy für Blazor ohnehin erlaubt. Ersetzt du die Policy durch eine ohne `'unsafe-eval'`, läuft kein Inline-Head-Skript.

Ein Skript von einem anderen Host (`https://www.googletagmanager.com` für den Google Tag Manager) braucht diesen Host in `script-src`. Was das Skript sendet oder zeigt, braucht `connect-src`, `img-src` oder `frame-src`. Das stellst du in `Coworkee:Bff:SecurityHeaders:Sources` ein, siehe [Sicherheits-Header der Web-App](../security/authentication.md#sicherheits-header-der-web-app).

!!! warning "Eine Skript-Einstellung ist gespeichertes Cross-Site-Scripting, mit Absicht"
    Das Skript läuft im Browser jedes Benutzers mit dessen Sitzung: Es kann die Seiten lesen und die API als dieser Benutzer aufrufen. Vergib `Settings.HeadScript` an wenige (die Systemrolle *Admin* hat jede Berechtigung, mit `perOrganisation` auch in jedem Mandanten). Jede Änderung steht im Audit-Log (`SettingValue`, mit Angabe, wer sie gemacht hat; der Wert selbst ist wie jeder Einstellungswert maskiert). Das Skript eines Mandanten erreicht nur seine eigenen Benutzer, nie die eines anderen Mandanten oder des System-Mandanten; wer sich als jemand anderes anmeldet, bekommt das Skript des Mandanten dieses Benutzers, bis die Seite neu geladen wird.

### Endpunkte und Berechtigungen

| Route | Wer |
|---|---|
| `GET /api/v1/settings/definitions` | `Settings.Manage`: die Gruppen und Definitionen der Reiter |
| `GET`/`PUT /api/v1/settings/global` | `Settings.Manage`, nur aus dem System-Mandanten |
| `GET`/`PUT /api/v1/settings/tenant` | `Settings.Manage`: die Werte des Mandanten des Benutzers |
| `GET /api/v1/settings/definitions/user`, `GET`/`PUT /api/v1/settings/user` | jeder angemeldete Benutzer: Definitionen und Werte des Bereichs `User` (*Meine Einstellungen*) |
| `GET /api/v1/settings/client` | jeder angemeldete Benutzer: die Werte der Einstellungen mit `visibleToClient: true`, wie sie für ihn gelten |
| `GET`/`PUT /api/v1/settings/head-script` | siehe [Head-Skript](#head-skript) |

Lesende Aufrufe listen jede Definition des Bereichs mit `hasValue` auf; Geheimnisse werden nie zurückgegeben. Schreibende Aufrufe prüfen den Typ (`Expected true or false.`, `Expected a whole number.`, `Expected one of: ...`) und die eigene Berechtigung einer Definition und werden im Audit-Log festgehalten.

## Client-Werte

Mancher Zustand eines Clients braucht keine Definition: die Layouts einer Liste, die Vorlagen eines Formulars, die Voreinstellungen eines Filters. **Client-Werte** speichern solchen freien Text unter einem Schlüssel, für den Benutzer (`ClientValueScope.User`) oder für alle Benutzer des Mandanten (`ClientValueScope.Global`). Beim Lesen hat der eigene Wert des Benutzers Vorrang vor dem globalen; `isUserValue` sagt dir, welcher galt. Der Wert wird unverändert gespeichert, meist als JSON.

```razor
@inject IClientValues Values   @* Coworkee.Client.Blazor.Data *@

@code {
    private OrderLayout? _layout;

    protected override async Task OnInitializedAsync()
    {
        _layout = await Values.GetAsync<OrderLayout>("layout.orders");   // JSON, oder null
        Values.Changed += OnChanged;                                     // ein anderer Tab, ein anderes Gerät, ein neuer globaler Wert
    }

    private Task SaveAsync() => Values.SetAsync("layout.orders", _layout);                  // der eigene des Benutzers, als JSON
    private Task ResetAsync() => Values.DeleteAsync("layout.orders");                      // der globale Wert gilt wieder
    private Task ShareAsync() => Values.SetAsync("layout.orders", _layout, ClientValueScope.Global);

    private void OnChanged(ClientValueDto value)
    {
        if (value.Key == "layout.orders")
        {
            _layout = value.Value is { } json ? JsonSerializer.Deserialize<OrderLayout>(json, CoworkeeJson.Web) : null;
            InvokeAsync(StateHasChanged);
        }
    }
}
```

`IClientValues` lädt alle Werte des Benutzers einmal (eine Anfrage für alle Komponenten) und hält sie aktuell. Eine Änderung der eigenen Werte kommt über das Realtime-Topic des Benutzers, ein globaler Wert über `tenant:client-values` (`SettingTopics.ClientValues`).

- `Changed` wird einmal je geändertem Schlüssel ausgelöst, mit dem Wert, der jetzt gilt (`Value` ist null, wenn es keinen mehr gibt). Eine Komponente, die das Ereignis abonniert, muss sich in `Dispose` wieder abmelden.
- `GetAllAsync()` listet die Werte nach Schlüssel sortiert auf, `FindAsync(key)` liefert einen wie gespeichert.
- `SetAsync(key, string)` speichert Text unverändert, `SetAsync<T>` und `GetAsync<T>` schreiben und lesen JSON (`CoworkeeJson.Web`).

| Route | Wer |
|---|---|
| `GET /api/v1/client-values` | jeder angemeldete Benutzer: seine Werte und die globalen des Mandanten, zusammengeführt (`key`, `value`, `isUserValue`), nach Schlüssel sortiert |
| `GET /api/v1/client-values/keys` | die Schlüssel derselben Liste |
| `GET /api/v1/client-values/value?key=` | ein Wert; `value: null`, wenn es keinen gibt |
| `PUT /api/v1/client-values` | `{ key, value, scope }`: `User` (Standard) für den eigenen Wert des Aufrufers; `Global` braucht `Settings.ClientValues.ManageGlobal` |
| `DELETE /api/v1/client-values?key=&scope=` | den eigenen Wert des Aufrufers (Standard), oder mit `scope=Global` und der Berechtigung den globalen; gibt es nichts zu löschen, ist das kein Fehler |

Ein Schlüssel hat bis zu 256 druckbare Zeichen. Zeilenumbrüche und andere Steuerzeichen sind nicht erlaubt; Leerzeichen, `/` und `&` schon, deshalb stehen Schlüssel in der Query. Die Grenzen legst du in `Coworkee:ClientValues` fest: `MaxValueBytes` (Standard 65536, UTF-8) und `MaxKeysPerUser` (Standard 1000 eigene Schlüssel je Benutzer und Mandant; vorhandene Schlüssel lassen sich weiter ändern). Eine Anfrage, die eine Regel verletzt, bekommt 400.

Die Zeilen liegen in `cw.ClientValues` (die nächste Migration der App legt die Tabelle an), gehören dem Mandanten und werden auditiert. Die eigenen Werte eines Benutzers gehören zu seinen [personenbezogenen Daten](../security/privacy.de.md) (Abschnitt `clientValues`) und werden mit ihm gelöscht. Kein anderer Benutzer, auch kein Administrator, kann sie über die API lesen.

```json
{ "Coworkee": { "ClientValues": { "MaxValueBytes": 1048576, "MaxKeysPerUser": 2000 } } }
```

Brauchst du einen eigenen Endpunkt, etwa unter einer anderen Route, nutze die Requests `GetClientValues`, `GetClientValueKeys`, `GetClientValue`, `SetClientValue` und `DeleteClientValue` (Namespace `Coworkee.Settings`). Der KI-Assistent bietet sie nicht an.

## Typisierte App-Einstellungen

Die App beschreibt ihre Einstellungen als Klassen. Deren Werte kommen aus appsettings und der Umgebung. Was Administratoren ändern, wird in `cw.ConfigurationEntries` gespeichert und überschreibt diese Werte für jeden Dienst der App.

Die Einstellungsseite zeigt jede Klasse mit `MudExObjectEditForm`, so wie es die klassische Einstellungsseite getan hat. Dienste lesen `IOptionsMonitor<T>` und sehen Änderungen nach höchstens 15 Sekunden (`reloadInterval` von `AddCoworkeeDatabaseConfiguration`). Werte, die nur beim Start gelesen werden, gelten nach einem Neustart.

Jeder Dienst, der die Änderungen sehen soll, nimmt die Datenbank-Schicht in seine Konfiguration auf:

```csharp title="Program.cs von API, Auth-Server und Workern"
builder.Configuration.AddCoworkeeDatabaseConfiguration("myapp"); // Name des Connection-Strings der App-Datenbank
```

### Eingebaute App-Einstellungen

Ohne weiteren Code zeigt die Seite **App-Einstellungen**: `CoworkeeAppSettings`, gebunden an den Abschnitt `Coworkee`, mit Selbstregistrierung (`Registration`), Benachrichtigungs-Zusammenfassungen (`Notifications`) und Hintergrundjobs (`Jobs`).

Werte, die üblicherweise der AppHost setzt (`Jobs:ConnectionStringName`, `Jobs:RunServer`, `Jobs:DashboardPath`, `Notifications:PublicAppUrl`), sind geschützt: Du musst das Feld erst mit seiner Schloss-Schaltfläche entsperren, und eine Änderung gilt nach einem Neustart. Listen, an die der Configuration Binder nur anhängen könnte (`Jobs:Queues`, `Jobs:RetryDelaysInSeconds`), sind ausgeblendet.

### App-Einstellungen erweitern

Leite von `CoworkeeAppSettings` ab und registriere den Typ auf beiden Seiten. Die Regeln der eingebauten Abschnitte bleiben; eigene kommen hinzu:

```csharp title="Contracts"
public sealed class MyAppSettings : CoworkeeAppSettings
{
    public BillingSettings Billing { get; set; } = new();
}

public sealed class BillingSettings
{
    public string Currency { get; set; } = "EUR";
    public string? ApiKey { get; set; }
    public string? WebhookUrl { get; set; }
    public string? WebhookSecret { get; set; }
}
```

```csharp title="Server-Modul"
context.Services.AddCoworkeeSettings<MyAppSettings>(context.Configuration, rules => rules
    .Lock(s => s.Billing.Currency)          // deaktiviert sichtbar, nie geändert
    .Protect(s => s.Billing.WebhookUrl)     // nach dem Entsperren des Feldes änderbar
    .Hide(s => s.Billing.WebhookSecret));   // verlässt den Server nie
```

```csharp title="Blazor-Client"
builder.Services.AddCoworkeeSettings<MyAppSettings>(meta =>
{
    meta.Property(s => s.Billing.ApiKey).WithGroup("Billing");
    meta.Property(s => s.Billing.Currency).WithGroup("Billing");
});
```

Dienste lesen `IOptionsMonitor<MyAppSettings>`; die neuen Eigenschaften liegen unter `Coworkee:Billing`.

### App-Einstellungen ersetzen

Jede andere Klasse ersetzt die eingebaute vollständig, meist mit eigenem Abschnitt:

```csharp
context.Services.AddCoworkeeSettings<ShopSettings>(context.Configuration, section: "Shop", title: "Shop");   // Server
builder.Services.AddCoworkeeSettings<ShopSettings>(section: "Shop", title: "Shop");                         // Client
```

### Regeln

| | |
|---|---|
| `Lock(s => s.A.B)` | der Wert erscheint deaktiviert mit Schloss-Symbol („In der Konfiguration festgelegt“); der Server behält den aktuellen Wert, egal was er empfängt. Für Werte, die nur der Host setzt. Ein gesperrtes Objekt sperrt alle seine Eigenschaften |
| `Protect(s => s.A.B)` | der Wert ist änderbar, aber riskant: Das Feld bleibt deaktiviert, bis du auf seine Schloss-Schaltfläche klickst, und ist nach dem Speichern oder Neuladen wieder geschützt. Nur das Formular schützt ihn; der Server speichert, was er empfängt |
| `Hide(s => s.A.B)` | der Wert wird weder an den Browser geschickt noch geändert |
| Geheimnisse | Eigenschaften, die wie Passwort, Secret, API-Key, Token oder Connection-String heißen, werden maskiert zurückgegeben; wird die Maske zurückgeschickt, bleibt der gespeicherte Wert erhalten |
| Meta | das `meta` des Clients gruppiert, beschriftet, sortiert oder rendert Eigenschaften wie in jedem `MudExObjectEditForm`; Sperren und Ausblendungen des Servers gelten zusätzlich. Das Formular zeigt jeden Abschnitt unter seiner Überschrift in zwei Spalten (Listen über die volle Breite); `WrapInMudItem(i => i.md = 12)` verbreitert ein einzelnes Feld. Berechnete Eigenschaften (ohne Setter) entfallen, Felder haben kein eigenes Zurücksetzen; ein Listeneintrag in seinem Dialog (etwa ein Registrierungsdokument) folgt denselben Regeln |
| Gültigkeit | typisierte Einstellungen gelten für die ganze Installation und werden nur im System-Mandanten bearbeitet; Werte pro Mandant und Benutzer sind Einstellungen (oben) |

**Standardwerte wiederherstellen** verwirft die in der App geänderten Werte; appsettings und Umgebung gelten wieder.

Die Seite nutzt diese Endpunkte: `GET /api/v1/configuration` (die Abschnitte), `GET`/`PUT /api/v1/configuration/{section}` und `DELETE /api/v1/configuration/{section}` (Standardwerte wiederherstellen). Alle brauchen `Settings.Manage` aus dem System-Mandanten.

### Editoren für Dateitypen, Größen, Zeitpläne und Übersetzungen

Vier Attribute aus `Coworkee.Contracts.Configuration` wählen für eine Eigenschaft einen passenderen Editor, auf der Einstellungsseite und in jedem anderen Objektformular der App:

| Attribut | Eigenschaft | Editor |
|---|---|---|
| `[ContentTypes]` | `List<string>` oder `string[]` mit MIME-Typen | Chips mit lesbaren Namen und Symbolen sowie eine Suche über alle MIME-Typen, die `MimeType` von Nextended kennt, nach Name, Dateiendung (`.epub`) oder MIME-Typ, jeder Treffer mit Symbol und Art (Bilder, Dokumente, Videos, Audio, Archive, Text, Schriftarten, 3D-Modelle, Sonstige). Platzhalter (`image/*`, `video/*`, `audio/*`, `text/*`) und gängige Typen stehen vorn; das Menü daneben fügt ganze Gruppen hinzu (alle Bilder, Office-Dokumente, ...). Sie zeigt höchstens 50 Treffer, damit der Editor schnell bleibt. Leer erlaubt jeden Typ |
| `[FileSize]` | `long?` oder `long` in Bytes | eine Zahl in KB, MB oder GB; leer heißt keine Begrenzung |
| `[Cron]` | `string` mit einem Cron-Ausdruck | Vorlagen (alle paar Minuten, stündlich, täglich, wöchentlich, monatlich) und der Ausdruck selbst, in Worten beschrieben (UTC); ein ungültiger Ausdruck wird nicht übernommen |
| `[Translations]` | `Dictionary<string, string>` von Kultur zu Text | eine Zeile pro Sprache mit Name und Code; du wählst aus den Sprachen der App, tippst andere Kulturcodes wie `fr-CA` ein und entfernst Zeilen über ihre Schaltfläche |

```csharp title="Contracts"
public sealed class ImportSettings
{
    [Cron]
    public string Schedule { get; set; } = "0 2 * * *";

    [ContentTypes]
    public List<string> AcceptedFiles { get; set; } = ["text/csv"];

    [FileSize]
    public long? MaxFileSize { get; set; } = 10 * 1024 * 1024;

    [Translations]
    public Dictionary<string, string> Titles { get; set; } = [];
}
```

Die eingebauten Einstellungen nutzen sie für die Registrierungsdokumente (`Registration:Documents`, mit Namen und Beschreibungen pro Sprache) und die Uhrzeit der Zusammenfassung (`Notifications:DigestCron`). Ein `RenderWith` im `meta` des Clients hat weiterhin Vorrang vor dem Attribut.

### Beschriftungen, Hilfetexte und Gruppen aus `[Display]`

`[Display]` aus `System.ComponentModel.DataAnnotations` beschreibt eine Eigenschaft dort, wo sie deklariert ist, ohne Client-Code: `Name` ist die Beschriftung, `Description` der Hilfetext unter dem Feld und `GroupName` der Abschnitt, in dem sie steht. Diese Texte werden wie jeder Text des Formulars übersetzt; der deutsche Text gehört also in `de.json`.

```csharp
public sealed class BillingSettings
{
    [Display(Name = "Currency", GroupName = "Invoices", Description = "The currency of new invoices.")]
    public string Currency { get; set; } = "EUR";
}
```

Ein Registrierungsdokument ist ein Beispiel dafür. Sein Dialog hat die Abschnitte *Für den Benutzer sichtbar* (Name und Hinweis, gültig in jeder Sprache), *Übersetzungen (optional)* (Name und Hinweis für einzelne Sprachen, jede Zeile beschriftet mit *Übersetzung für Deutsch* usw.) und *Hochladen* (Pflicht, erlaubte Dateitypen, größte Datei).

### Weitere Abschnitte

Wenn du weitere Klassen registrierst, erscheinen sie als Reiter neben den App-Einstellungen:

```csharp title="Server"
builder.Configuration
    .AddCoworkeeAppConfigurationDefaults(PortalConfiguration.Defaults(), PortalConfiguration.Section)
    .AddCoworkeeDatabaseConfiguration("myapp");

context.Services.AddCoworkeeAppConfiguration<PortalConfiguration>(context.Configuration, PortalConfiguration.Section, PortalConfiguration.Title,
    rules => rules.Lock(c => c.Storage));
```

```csharp title="Blazor-Client"
builder.Services.AddCoworkeeAppConfiguration<PortalConfiguration>(PortalConfiguration.Section, PortalConfiguration.Title);
```

`AddCoworkeeAppConfigurationDefaults(stream, section)` legt ein JSON-Dokument des Abschnitts als unterste Schicht an: appsettings, Umgebung und die in der App geänderten Werte überschreiben es. Erzeuge die Klasse mit `Nextended.CodeGen` aus derselben `appconfig.json`, damit JSON-Standardwerte und Klasse immer zusammenpassen:

```json title="CodeGen.config.json"
{ "JsonConfigs": [ { "SourceFile": "Configuration/appconfig.json", "RootClassName": "PortalConfiguration", "Namespace": "MyApp.Contracts.Configuration" } ] }
```

Die alte Adresse `/admin/configuration` führt zur Einstellungsseite.

## Dienste

`CoworkeeServicesOptions` (Abschnitt `Coworkee:Services`) benennt die Dienste der App: API, Auth-Server und Web-App, das Aspire-Dashboard, das Hangfire-Dashboard, Mailpit, pgAdmin und jede weitere Ressource mit Web-Endpunkt. In der Entwicklung füllt der [AppHost](../hosting/aspire.md) sie aus. In einem Deployment trägst du die öffentlichen Adressen in appsettings ein:

```json
{ "Coworkee": { "Services": {
    "myapp-api": { "Url": "https://api.example.com", "HealthPath": "/health" },
    "grafana": { "Url": "https://grafana.example.com", "Title": "Grafana" } } } }
```

```csharp
public sealed class Links(IOptionsMonitor<CoworkeeServicesOptions> services)
{
    public string? Mailpit => services.CurrentValue.GetValueOrDefault("mail")?.Url;
}
```

**Administration > System > Dienste** zeigt sie als Kacheln mit Symbol, Adresse und aktuellem Zustand, gruppiert nach Quelle (**App** für `Coworkee:Services`, **AspireUI** für die Apps eines AspireUI). Ein Klick öffnet den Dienst in einem neuen Tab; Dienste mit mehreren Adressen listen alle als Links auf. Das Aspire-Dashboard (`dashboard`) hat keine Kachel: Es steht oben als hervorgehobene Karte, solange es antwortet ([Das Aspire-Dashboard auf der Seite Dienste](../hosting/aspire.md#das-aspire-dashboard-auf-der-seite-dienste)). War eine Quelle nicht erreichbar, steht dort ein Hinweis, und die anderen Quellen erscheinen trotzdem.

Der Browser fragt die API (`GET /api/v1/services`, Einstellungs-Berechtigung, System-Mandant, Antwort `{ services, unavailableSources }`), die jeden Dienst alle zehn Sekunden prüft. Mit `HealthPath` gilt ein Dienst bei einem Erfolgsstatus als laufend, ohne `HealthPath` bei jeder Antwort unter 500.

Die Kacheln zeigen `Title`, sonst den Namen. Der AppHost gibt die Titel seiner Tools mit (*Redis Commander*, *RedisInsight*, *RabbitMQ*, *Prometheus*, *Grafana*, ...). Bei einem Tool hinter einem Anmelde-Proxy gehört die Kachel zum Proxy; die eigene Adresse des Tools wird nie aufgelistet.

![Dienste mit den Tools des AppHosts](../assets/screenshots/services-tools-light.webp)

Auch Health Checks der API mit dem Tag `CoworkeeServicesOptions.HealthCheckTag` (`coworkee-service`) bekommen eine Kachel, ohne Adresse. Sie zeigt ihren Zustand (*Läuft*, *Eingeschränkt* in der Warnfarbe, *Gestört*) und darunter die Meldung des Checks. Der Virenscanner fügt so `antivirus` hinzu ([Virenscan](storage.md#auf-der-seite-dienste)). Um einen eigenen Check aufzunehmen, gib ihm den Tag:

```csharp
context.Services.AddHealthChecks().AddCheck<PaymentGatewayCheck>("payments", tags: [CoworkeeServicesOptions.HealthCheckTag]);
```

### Dienstverzeichnis

`IServiceDirectory` verbindet die konfigurierten Dienste (`Coworkee:Services`) mit denen weiterer Quellen, sodass Backend-Code einen Dienst über den Namen findet, ohne zu wissen, wo er eingetragen ist. Es liegt im Namespace `Coworkee.Settings` und wird vom Settings-Modul registriert: Jeder Host, der das Modul einbindet, kann es injizieren. Wie die anderen Settings-Dienste ist es *scoped*, ein Singleton oder ein Hosted Service legt also zuerst einen Scope an. Es prüft den Benutzer nicht, weil es für Backend-Code gedacht ist.

```csharp
using Coworkee.Contracts.Settings;
using Coworkee.Settings;

public sealed class BillingClient(IServiceDirectory directory, IHttpClientFactory clients)
{
    public async Task<string?> StatusAsync(CancellationToken cancellationToken)
    {
        if (await directory.ResolveAsync("billing", cancellationToken) is not { } billing)
        {
            return null;   // unbekannter Name, oder die Quelle, die ihn kennt, ist nicht erreichbar
        }

        var address = billing.Urls?.FirstOrDefault(u => u.StartsWith("https:", StringComparison.OrdinalIgnoreCase)) ?? billing.Url;
        if (address.Length == 0)
        {
            return null;   // aufgelistet, aber ohne Adresse
        }

        using var client = clients.CreateClient();
        client.BaseAddress = new Uri(address);
        return await client.GetStringAsync("status", cancellationToken);
    }
}
```

In einem Singleton oder Hosted Service legst du den Scope selbst an:

```csharp
public sealed class BillingPoller(IServiceScopeFactory scopes) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var scope = scopes.CreateScope();
        var directory = scope.ServiceProvider.GetRequiredService<IServiceDirectory>();
        var billing = await directory.ResolveAsync("billing", stoppingToken);
        // ...
    }
}
```

- `ResolveAsync(name)` findet einen Dienst über den Namen, ohne Beachtung der Groß-/Kleinschreibung. Die konfigurierten Dienste kommen zuerst, ein konfigurierter Dienst hat also Vorrang vor einer gleichnamigen AspireUI-App. Der Aufruf ist schnell: Der Zustand eines konfigurierten Dienstes wird nicht geprüft und bleibt `Unknown`.
- `ResolveAsync("aspireui:billing")` fragt nur die Quelle vor dem Doppelpunkt (`app` für `Coworkee:Services`, `aspireui` oder den Namen deiner eigenen Quelle). Nutze das, wenn zwei Quellen denselben Namen kennen und du eine bestimmte brauchst. Ein Präfix, das kein Quellenname ist, gehört zum Namen.
- `GetAllAsync()` listet jeden Dienst jeder Quelle auf, ausgefallene Quellen stehen in `UnavailableSources`. Diese Liste zeigen die Admin-Seite und `GET /api/v1/services`.

**Wann `ResolveAsync` `null` liefert:** Keine Quelle kennt den Namen, oder die einzige Quelle, die ihn kennt, ist nicht erreichbar (sie ist ausgefallen oder hat nicht innerhalb von drei Sekunden geantwortet). Der Aufrufer kann beide Fälle nicht unterscheiden; `GetAllAsync` kann es über `UnavailableSources`. Behandle `null` immer: Ein Dienst kann jederzeit fehlen.

**`Url` oder `Urls`:** `Url` ist die erste Adresse, `Urls` enthält alle Adressen, wenn eine Quelle mehrere kennt. Konfigurierte Dienste haben genau eine `Url` und keine `Urls`. Bei einer AspireUI-App stehen alle Endpunkte in `Urls`, http-Endpunkte können vorn stehen, und eine App ohne Endpunkte hat eine *leere* `Url`. Wähle aus `Urls`, wenn du https brauchst (siehe Beispiel), und prüfe auf ein leeres Ergebnis.

**`IServiceDirectory`, `IOptionsMonitor<CoworkeeServicesOptions>` oder Aspire Service Discovery?**

| Bedarf | Verwenden |
|---|---|
| Die Adresse eines Dienstes, den du selbst konfigurierst (ein Link, eine Weiterleitung), synchron, ohne I/O | `IOptionsMonitor<CoworkeeServicesOptions>` |
| Ein Dienst, der aus einer AspireUI-App oder deiner eigenen Quelle stammen kann, oder eine Liste aller Dienste | `IServiceDirectory` |
| Aufrufe zwischen den Ressourcen eines AppHosts (API zum Auth-Server, Worker zur API) | Aspire Service Discovery: `WithReference` im AppHost und `https+http://name` als Basisadresse des `HttpClient` |

Nutze das Verzeichnis, um Dienste zu finden und anzuzeigen, und Discovery, um Ressourcen aufzurufen, die der AppHost verbindet.

Eine Quelle, die fehlschlägt oder länger als drei Sekunden braucht, wird ausgelassen und als nicht erreichbar gemeldet; die anderen sind nicht betroffen. Hat die Quelle einen Fehler schon geloggt, loggt ihn das Verzeichnis nicht noch einmal.

**AspireUI** listet die Apps und Stacks auf, die du selbst mit einem AspireUI hostest (`Source` = `aspireui`, alle Adressen in `Urls`). Im AppHost genügt `WithRetrieveApi()`, um es zu verbinden:

```csharp
builder.AddAspireUI().WithRetrieveApi();   // oder WithRetrieveApi(key) mit einem Parameter
```

Ohne Aspire oder für eine veröffentlichte App trägst du Adresse und Schlüssel der Retrieve-API selbst ein:

```json
{ "Coworkee": { "AspireUI": { "Url": "https://aspireui.example.com", "ApiKey": "..." } } }
```

Ohne `Url` bleibt die Quelle inaktiv. Die Liste wird 15 Sekunden zwischengespeichert; der Schlüssel geht nur als `X-Api-Key` an das AspireUI und wird weder geloggt noch von der API zurückgegeben. Benutzerinformationen in der Adresse werden vor dem Loggen und Zwischenspeichern entfernt.

**Eigene Quelle:** Implementiere `IServiceSource` und registriere sie neben den eingebauten. Diese liest eine JSON-Liste `[{ "name": "...", "url": "..." }]` aus einer Registry:

```csharp
using System.Net.Http.Json;
using Coworkee.Contracts.Settings;
using Coworkee.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

public sealed class RegistryServiceSource(IHttpClientFactory clients) : IServiceSource
{
    public string Name => "registry";

    public async Task<IReadOnlyList<ServiceDto>> GetAsync(CancellationToken cancellationToken)
    {
        var entries = await clients.CreateClient().GetFromJsonAsync<List<RegistryEntry>>("https://registry.example.com/services.json", cancellationToken) ?? [];
        return [.. entries.Select(e => new ServiceDto(e.Name, e.Name, e.Url, ServiceHealth.Unknown, Name))];
    }

    private sealed record RegistryEntry(string Name, string Url);
}

// in ConfigureServices
services.TryAddEnumerable(ServiceDescriptor.Singleton<IServiceSource, RegistryServiceSource>());
```

Ist die Quelle nicht erreichbar, wirf eine Exception; das Verzeichnis meldet sie dann als nicht erreichbar. Überschreibe `FindAsync`, wenn die Suche nach einem einzelnen Dienst günstiger ist, als alle aufzulisten. Das Verzeichnis setzt `Source` jedes Eintrags auf den `Name` seiner Quelle.
