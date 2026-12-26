# Themes

Themes werden als Daten gespeichert: Paletten für hellen und dunklen Modus, Typografie, Eckenradius, Breite der Navigation und Höhe der App-Leiste, Schatten, Logo, eigenes CSS und die Optionen der App. Einundzwanzig Themes sind eingebaut (siehe [Eingebaute Themes](#eingebaute-themes)). Neben den Farben unterscheiden sie sich in Schrift, Radius, Breite und Verhalten der Navigation.

![Theme-Auswahl in den Benutzereinstellungen](../assets/screenshots/themes.png){ .shot }

`Coworkee.Theming` (`CoworkeeThemingModule`, hängt vom Einstellungsmodul ab) speichert die Themes in `cw.Themes` und legt die eingebauten an. Jede App aus dem Template hat es. Die Client-Seite (`ThemeService`, der Editor, die Theme-Auswahl) kommt mit `AddCoworkeeClient`.

## Themes verwalten

- *Administration > Benutzeroberfläche > Themes* (`/cw/admin/themes`, Berechtigung `Themes.Manage`) zeigt je Theme eine Kachel: helle und dunkle Farben, Name, Veröffentlichungsstatus, *Bearbeiten*, *Als Standard festlegen* und *Löschen* (nur eigene Themes, nach Rückfrage).
    - *Bearbeiten* und *Neues Theme* öffnen einen `MudExThemeEdit` mit Live-Vorschau für die Theme-Klasse der App (`CoworkeeTheme`, solange die App keine [eigene](#die-eigene-theme-klasse-der-app) hat). Ein neues Theme startet von einem der vorhandenen.
    - Der Schalter *Für Benutzer wählbar* legt sofort fest, ob Benutzer das Theme wählen können. Jede Kachel hat ihn, auch die der eingebauten Themes.
    - Speicherst du ein eingebautes Theme, ändert es sich für den Mandanten. Name und Id bleiben, damit bleiben auch Standard und Benutzerwahl erhalten. Die Kachel zeigt dann *geändert* und eine Schaltfläche, die es auf das mitgelieferte Aussehen zurücksetzt. Eingebaute Themes lassen sich nicht löschen.
- Alle Benutzer können die eingebauten und die *veröffentlichten* Themes wählen. Der Standard des Mandanten gilt, bis ein Benutzer in den Kontoeinstellungen oder über die Palette in der App-Leiste ein anderes Theme (und hellen, dunklen oder System-Modus) wählt.
- `CoworkeeTheme` erbt von `MudTheme` und ergänzt die folgenden Optionen. Alle sind Felder im Editor.
    - `ShowLogoInNav`, `ShowLogoInAppBar`: wo das Logo erscheint. Es behält seine Proportionen und füllt die Höhe seines Platzes.
    - `ShowAppNameInAppBar` und `ShowAppNameInNav`: der Name der App neben dem Logo in der App-Leiste und im Kopf einer Navigation neben der App-Leiste
    - `ShowNavFilter`, `CanPinNav`, `CanChangeNavExpandMode`, `NavSingleExpand` (bis der Benutzer wählt)
    - `NavMiniMode`: die angeheftete, schmale Navigation. `Links` zeigt jeden Link als Symbol; `GroupsOnClick`/`GroupsOnHover` zeigen die erste Ebene, mit den Links einer Gruppe in einem Menü daneben.
    - `NavMiniDividers`: Linien zwischen den Gruppen im Modus `Links`
    - `NavBesideAppBar`: Die Navigation steht in voller Höhe neben der App-Leiste, mit dem Namen der App und der Menü-Schaltfläche im Kopf, wie bei LeptonX.
    - `Dense`, `StripedTables`, `IsPublished`, `Logo`
    - `SignInDesign`: der Schlüssel des [Anmeldedesigns](../security/sign-in-pages.md#designs-je-theme), das das Theme zeigt. Der Editor bietet die benannten Designs in einer Auswahl an; leer ist das Standarddesign.
    - `CustomCss`: ein Stylesheet für die ganze App, nach dem Theme gerendert
- `CustomCss` wird mit dem CssRulesEditor bearbeitet. Im Modus *Regeln* siehst du eine Liste von Regeln (je ein Selektor und ein Style-Editor, mit Schaltflächen zum Verschieben und Löschen) und *Regel hinzufügen*. Im Modus *Roh* bearbeitest du das ganze Stylesheet in einem Monaco-Code-Editor (auch im Vollbild). At-Regeln, Kommentare und verschachteltes CSS bleiben in der Regelliste Rohblöcke. Der Modus wird pro Browser gemerkt. Speichern aus der Regelliste normalisiert das CSS (eine Deklaration pro Zeile); bei einem leeren Stylesheet wird kein Wert gespeichert. Den CssRulesEditor kannst du auch allein verwenden (Value, ValueChanged, Label, HelperText, ReadOnly).
- `CoworkeeLayout` bringt jeder App ein paar Regeln für MudBlazor-Komponenten mit: Reiter-Badges (`MudTabPanel.BadgeData`) stehen inline hinter dem Reitertext, deshalb erscheinen Zahlen mit mehr als einer Stelle ganz und laufen nicht in den nächsten Reiter. Du kannst die Regeln in `CustomCss` oder im Stylesheet der App überschreiben (`.mud-tab .mud-tab-badge .mud-badge-wrapper`, `.mud-tab .mud-tab-badge .mud-badge`).
- `Dense` (standardmäßig an) macht die ganze Oberfläche kompakt: Tabellen, Listen, Menüs, Baumansichten, Hinweise, Ausklappbereiche und Checkboxen werden `Dense` dargestellt, Eingabefelder und Auswahllisten mit `Margin.Dense`, Chips mit `Size.Small`. Formulare (`MudExObjectEdit`) und das Navigationsmenü behalten ihre normale Größe. Themes, die mit der früheren Option `DenseTables` gespeichert wurden, behalten ihren Wert.
- Die Komponenten der Bibliothek erben von `CoworkeeComponentBase`, das die `Density` des Themes als Cascading Value erhält (`Density.Dense`, `Density.Margin`, `Density.Size`). Eigene Komponenten können das genauso nutzen, mit `@inherits CoworkeeComponentBase` oder `[CascadingParameter] Density Density { get; set; } = Density.Default;`. Hat ein Modell eine eigene `IObjectMetaConfiguration<T>`, ersetzt sie die kompakte Formular-Konfiguration für dieses Modell.
- `Logo` ist SVG-Markup oder eine Bild-Data-URL (PNG, JPEG, WebP oder SVG, höchstens 512 KB; SVG mit Skripten, Event-Handlern oder eingebetteten Dokumenten wird abgelehnt). Der Editor zeigt es mit `ThemeLogoEdit`: Vorschau, *Logo wählen* (Upload, die konfigurierten Cloud-Laufwerke oder *Aus Dateien wählen* mit den Dateien der App) und *App-Logo verwenden*. Rasterbilder über 512 px werden vorher im Browser verkleinert. Das Logo erscheint in der App-Leiste, der Navigation, im Setup, im Über-Dialog und auf den Kontoseiten und ist, solange es gesetzt ist, das Favicon.
- Ohne Logo im Theme erscheint das Logo der App: `options.AppLogo = "logo.svg"` in `AddCoworkeeClient` (`Coworkee:Auth:LogoUrl` für die Kontoseiten).
- Auf dem Server macht `ThemeLogo.TryRead(theme.Logo, out var bytes, out var contentType)` (`Coworkee.Contracts.Theming`) aus beiden Formen Bytes und Content-Type, etwa um das Logo in eine Datei zu schreiben.
- Das Setup bietet das Theme als eigenen Schritt an.
- Die Kontoseiten des Auth-Servers übernehmen Farben, Schrift und Logo des zuletzt im Browser verwendeten Themes, sonst des Standard-Themes. Layout, Medien und Texte legst du auf der Seite *Administration > Identität > Anmeldung* fest (die Themes-Seite verlinkt dorthin). Es gibt ein Standarddesign und benannte Designs, die ein Theme mit `SignInDesign` wählen kann, siehe [Anmeldeseiten und Designs](../security/sign-in-pages.md#designs-je-theme).
- Die Felder des Theme-Editors kommen aus MudEx-Metadaten für Objektformulare. `CoworkeeThemeEditMeta<TTheme>` der Bibliothek konfiguriert die Felder `Logo` und `CustomCss`.
- `ThemeService` im Client wendet ein Theme zur Laufzeit an (`Apply`, `Preview`, `SetMode`).

### Die eigene Theme-Klasse der App

Eine App speichert ihre eigenen Einstellungen fürs Aussehen in einer von `CoworkeeTheme` abgeleiteten Klasse. Du registrierst sie zusammen mit ihrer Editor-Konfiguration nach `AddCoworkeeClient`. Neue Apps bekommen beides aus dem Template: `Theming/MyAppTheme.cs` (leer) und `ObjectEdit/MyAppThemeEditMeta.cs` im Client-Projekt.

```csharp
builder.Services.AddCoworkeeTheme<MyAppTheme, MyAppThemeEditMeta>();

public class MyAppTheme : CoworkeeTheme
{
    public bool ShowMapLegend { get; set; } = true;
}

public class MyAppThemeEditMeta(CoworkeeLocalizer l) : CoworkeeThemeEditMeta<MyAppTheme>(l)
{
    public override async Task ConfigureAsync(ObjectEditMeta<MyAppTheme> meta)
    {
        await base.ConfigureAsync(meta); // Logo und eigenes CSS
        meta.Property(t => t.ShowMapLegend).WithLabel(L["Map legend"]);
    }
}
```

- Jedes Theme ist dann ein `MyAppTheme`: `ThemeService.Theme` (auch das eingebaute Standard-Theme, bevor ein Theme geladen ist), Kacheln und Editor der Themes-Seite und neue Themes. Du liest es mit `(MyAppTheme)ThemeService.Theme`.
- Die Eigenschaften der Klasse sind Felder im Theme-Editor, auch im einfachen Modus. Sie werden in den Optionen des Themes neben `Dense` und den anderen gespeichert. Ein Theme, das gespeichert wurde, bevor es eine Eigenschaft gab, bekommt den Standardwert der Klasse. Unterstützte Typen: `string`, `string[]`, `bool`, `int`, `double`, Enums, `MudColor`, ihre Nullable-Formen und Klassen daraus.
- `AddCoworkeeTheme<MyAppTheme>()` verwendet nur die Editor-Konfiguration der Bibliothek.
- Ohne `AddCoworkeeTheme` bleibt alles `CoworkeeTheme`. Um nur die Felder der Bibliothek anders darzustellen, leite von `CoworkeeThemeEditMeta` ab und registriere die Klasse nach `AddCoworkeeClient` als `IObjectMetaConfiguration<CoworkeeTheme>` (sie ersetzt die der Bibliothek).

## Eingebaute Themes

Jedes Theme hat eine helle und eine dunkle Palette. Die Namen deuten nur an, was sie inspiriert hat, und keins bringt ein Logo mit; GitHub ist nach der Seite benannt, an der es sich orientiert. Die Themes unterscheiden sich auch darin, wo das Logo steht: im Menü, im Header, in beiden oder nirgends (`ShowLogoInNav`, `ShowLogoInAppBar`). LinkHub bringt eigenes CSS für seine Pillen-Schaltflächen mit. Die neueren (ab Octo) erfüllen den Kontrast nach WCAG AA für Text, Schaltflächen, App-Leiste und Navigation (`ThemeSeedTests`).

| Theme | Aussehen | Überschriften / Text | Radius |
|---|---|---|---|
| Ocean (Standard) | blaue App-Leiste, Cyan als Akzent | Segoe UI | 14 px |
| Coworkee | warmes Orange auf Papier | Inter | 6 px |
| Classic | MudBlazor-Lila | Roboto | 4 px |
| Forest | Grün, Bernstein als Akzent | Georgia / Segoe UI | 4 px |
| Sunset | Pink, luftig | Trebuchet MS | 20 px |
| Midnight | Indigo, Violett als Akzent | Cascadia Code / Inter | 8 px |
| High Contrast | Schwarz-Weiß (dunkel: Gelb auf Schwarz), ohne Schatten | Arial | 0 |
| Octo | neutrale Grautöne und Blau, wie bei einer Code-Hosting-Seite | Systemschrift | 6 px |
| Code | Editor-Look: kompakt, graue Titelleiste, Blau | Segoe UI, kompakt | 2 px |
| Arctic | kühle Polarblautöne und Frost, dunkle App-Leiste | Inter | 10 px |
| Vampire | Lila und Pink auf nächtlichem Hintergrund (tagsüber Creme) | Inter | 12 px |
| Solar | warmes Creme und tiefes Petrol, Bernstein als Akzent | Georgia / Segoe UI | 4 px |
| Atom | sanfte Editor-Grautöne, Blau und Violett | Cascadia Code / Inter, kompakt | 6 px |
| Paper | schlichtes weißes Papier, flach (ohne Schatten) | Georgia / Inter | 4 px |
| Aubergine | auberginefarbene App-Leiste (im dunklen Modus auch die Navigation), grüne Akzente | Lato | 8 px |
| GitHub | dunkler Header, weiße Seiten, blaue Links, wie bei GitHub; Logo nur im Header | Systemschrift | 6 px |
| LinkHub | Link-Seiten-Look: Limette und Violett, Pillen-Schaltflächen, luftig; Logo nur über dem Menü | Lato | 24 px |
| Terminal | Grün auf Schwarz wie eine Shell, Monospace, eckig; kein Logo, flach | Cascadia Code, kompakt | 0 |
| Slate | dunkle Seitenleiste neben hellen Seiten, Indigo; Logo nur über dem Menü | Inter | 8 px |
| Ember | Bernstein auf Anthrazit, dunkler Header; Logo nur im Header | Inter / Segoe UI | 6 px |
| Mint | frisches Mint und Petrol, luftig; Logo nur im Header | Trebuchet MS / Lato | 12 px |

![Acht der neueren eingebauten Themes im hellen Modus](../assets/screenshots/themes-builtin-light.webp){ .shot }

![Acht der neueren eingebauten Themes im dunklen Modus](../assets/screenshots/themes-builtin-dark.webp){ .shot }

Für eine neue App wählst du eins mit `coworkee new --theme Octo` (oder `theme` in der Spezifikation) oder in Coworkee Studio auf der Seite Branding. Später änderst du den Standard des Mandanten unter *Administration > Benutzeroberfläche > Themes*.

## Ladebildschirm

Während die WebAssembly-App lädt, zeigt der Web-Host einen Ladebildschirm in den Farben und mit dem Logo des Standard-Themes des Mandanten (vor der Anmeldung das der Installation). Die `App.razor` des Templates setzt ihn an den Anfang des Body:

```razor
<Coworkee.Bff.CoworkeeLoadingScreen Logo="coworkee-icon.svg" />
```

- **Rendern.** Der Server rendert den Bildschirm als statisches HTML, deshalb hat schon das erste Bild die richtigen Farben. Die Daten kommen aus `GET /api/v1/themes/loading-screen`, das jeder aufrufen darf. Sie werden pro Mandant 30 Sekunden zwischengespeichert. Der Server wartet höchstens 2 Sekunden und verwendet neutrale Farben, wenn die API nicht antwortet.
- **Theme und Modus.** Das Layout merkt sich Farbmodus, angewendetes Theme und Sprache des Benutzers im Cookie `coworkee-loading` (`mode`, `theme`, `culture`). Hell oder dunkel richtet sich nach dem Cookie, sonst nach der Systemeinstellung. Angemeldete Besucher erhalten das Theme, das sie gewählt haben (`?themeId=`). Die API prüft es: Es muss ein eingebautes oder veröffentlichtes Theme des eigenen Mandanten sein, mit derselben Antwort für alle dort. In allen anderen Fällen und für jeden anonymen Besucher gilt das Standard-Theme.
- **Texte.** Sie kommen aus `/api/v1/localization/texts/{culture}`, in der Sprache des Cookies, sonst des Browsers (`Accept-Language`). Diese Sprache wird auf eine der aktiven Sprachen der App abgebildet (`/api/v1/localization/languages`: aus `de-AT` wird `de`, aus einer nicht aktiven Sprache Englisch).
- **Anfragen.** Logo und Skript sind eigene Anfragen, die der Browser zwischenspeichern kann (`/bff/loading-screen/logo?v={theme}-{revision}`, `/bff/loading-screen/script.js?v={hash}`). Es gibt kein Inline-Skript und keinen Event-Handler, daher genügt eine Content-Security-Policy mit `script-src 'self'`. Die Seite selbst wird mit `Cache-Control: no-cache, no-store` gesendet, weil sie Theme und Sprache des Besuchers enthält.
- **Fortschritt.** Der Ring um das Logo zeigt den echten Download-Fortschritt von Blazor (`--blazor-load-percentage`). Solange es keinen gibt (Laufzeit aus dem Cache, Start), dreht er sich.
- **Ausblenden.** `CoworkeeLayout` und `SetupLayout` blenden den Bildschirm aus, sobald das Theme angewendet ist. Sie beanspruchen ihn mit einem verborgenen Element `[data-coworkee-loading-claim]`. Ohne diesen Anspruch, etwa in einer App mit eigenem Layout oder auf einer Seite ohne `CoworkeeLayout`, verschwindet der Bildschirm, sobald die App ihren ersten Inhalt gerendert hat. Wendet dein eigenes Layout zuerst ein Theme an, rendere das Element selbst und rufe `window.coworkeeLoadingScreen.hide()` auf. Ein beanspruchter Bildschirm verschwindet 30 Sekunden nach dem Download von selbst.
- **Fehlgeschlagener Start.** Schlägt der Start fehl, wird der Bildschirm sofort zu einer Meldung im selben Design: *Die App konnte nicht starten.*, ein Hinweis, *Neu laden* und *Details* mit dem Fehler (dem letzten Konsolenfehler). Blazors eigenes `#blazor-error-ui` bleibt verborgen, solange die Meldung steht. Der Code deiner App kann `window.coworkeeLoadingScreen.fail(detail)` selbst aufrufen. Ein Start gilt als fehlgeschlagen, wenn:
    - Blazor nach einem Download- oder Startfehler, einer unbehandelten Exception oder einem Circuit-Fehler seine Fehleranzeige zeigt
    - ein Framework-Skript nicht lädt
    - ein Fehler oder abgelehntes Promise des Frameworks unbehandelt bleibt
- **Hintergrund.** Du wählst ihn mit der Einstellung *Ladebildschirm* auf der Karte *Anmeldeseite* (*Administration > Identität > Anmeldung*). Sie wird mit dem Anmeldedesign gespeichert (`Coworkee:Auth:Design:LoadingScreen`, `Animated`, `SignInMedia`, `Plain`); Aspire setzt sie mit `options.SignIn.LoadingScreen`.
    - *Animierter Hintergrund* (Standard): sanft bewegte Formen in den Farben des Themes
    - *Bild oder Video der Anmeldeseite*: das Medium des Designs, das die Anmeldeseite für das Theme zeigt, unter einem Schleier in den Farben des Themes. Das ist das vom Theme genannte Design, sonst das aktive, sonst das Standarddesign. Hat dieses Design kein Medium, wird das des Standarddesigns verwendet. Gibt es gar keins oder lädt es nicht, erscheint die Animation.
    - *Schlichter Hintergrund*
- Mit `prefers-reduced-motion` bewegt sich nichts: keine Formen, kein Pulsieren, ein stehendes Videobild.
- Das `Logo` der Komponente erscheint, wenn das Theme keines hat.

## Standard-Theme und Themes der App

Mit `ThemingOptions` bestimmst du das Standard-Theme der Installation und ergänzt Themes der App. Ein App-Theme ist ein eingebautes Theme mit anderen Farben. Es wird wie die eingebauten angelegt und gepflegt: Das Setup bietet es an, und jeder Mandant kann es ändern.

Änderst du `Primary` oder `Secondary`, bekommt das Theme eine lesbare Kontrastfarbe für Text, sofern die Palette keine nennt. `Options`, `Layout`, `Typography` und `CustomCss` eines `AppTheme` ersetzen einzelne Werte des Basis-Themes, z. B. `Options = new Dictionary<string, object> { ["NavBesideAppBar"] = true, ["NavMiniMode"] = "GroupsOnHover" }`.

```csharp title="MyApp.Infrastructure/MyAppInfrastructureModule.cs"
context.Services.Configure<ThemingOptions>(themes =>
{
    themes.DefaultTheme = "Shop";
    themes.Themes.Add(new AppTheme("Shop", "Ocean", new Dictionary<string, string> { ["Primary"] = "#0a7d5a", ["Secondary"] = "#ff8f00" }));
});
```

Ist `DefaultTheme` unbekannt, bleibt Ocean der Standard. Der Host bricht den Start mit einer Meldung ab, wenn ein App-Theme den Namen eines eingebauten oder eines anderen App-Themes hat oder auf einem unbekannten Theme basiert. Der Standard gilt, bis ein Mandant ein eigenes Theme wählt (Setup oder *Als Standard festlegen*). `coworkee new --theme Forest --primary-color "#0a7d5a"` schreibt das für dich.

## Einstellungen, Berechtigung und Endpunkte

| Einstellung | Bereiche | |
|---|---|---|
| `Theme.Mode` (*Farbmodus*) | System, Mandant, Benutzer | `system` (Standard), `light` oder `dark` |
| `Theme.Id` (*Theme*) | Benutzer | das Theme, das der Benutzer gewählt hat; leer folgt dem Standard des Mandanten |
| `Theme.Gravatar` (*Gravatar-Bilder*) | System, Mandant, Benutzer | `true` (Standard): Personen ohne hochgeladenes Bild zeigen ihren Gravatar; der Browser sendet dafür einen Hash ihrer E-Mail-Adresse an gravatar.com (siehe [Personen](../ui/client.md#personen)). `false`: Initialen, keine Anfrage an gravatar.com |

Die Berechtigung `Themes.Manage` (Gruppe *Themes*) deckt die Admin-Seite und jede Änderung ab. Themes sind `[Realtime]`-Entities: Benutzer mit `Themes.Manage` sehen Änderungen sofort in ihren Theme-Listen, und jede offene Seite des Mandanten übernimmt ein geändertes Theme oder einen neuen Standard sofort (über die Realtime-Topics der Einstellungen). Jedes gespeicherte Theme behält seine Versionen.

| Endpunkt | |
|---|---|
| `GET /api/v1/themes/current` | das Standard-Theme des Mandanten des Benutzers (anonym: das des System-Mandanten), auch während des Setups |
| `GET /api/v1/themes/built-in` | die eingebauten Themes und die der App (anonym, das Setup bietet sie an) |
| `GET /api/v1/themes/loading-screen?themeId=` | Farben, Logo und Texte des [Ladebildschirms](#ladebildschirm) (anonym) |
| `GET /api/v1/themes/` | die Themes, die ein angemeldeter Benutzer wählen darf (eingebaute, veröffentlichte, der Standard); mit `Themes.Manage` alle des Mandanten |
| `POST /api/v1/themes/` | ein neues Theme (`Themes.Manage`) |
| `POST /api/v1/themes/{id}/reset` | ein geändertes eingebautes Theme zurück auf das mitgelieferte Aussehen (`Themes.Manage`) |
| `PUT /api/v1/themes/{id}/published` | `true` oder `false`: ob Benutzer das Theme wählen können, auch eingebaute (`Themes.Manage`) |
| `PUT /api/v1/themes/{id}`, `DELETE /api/v1/themes/{id}` | ein eigenes Theme ändern oder löschen (`Themes.Manage`) |
| `POST /api/v1/themes/{id}/default` | zum Standard des Mandanten machen (`Themes.Manage`) |
| `GET /api/v1/themes/keycloak`, `POST /api/v1/themes/keycloak/apply` | siehe [Keycloak-Anmeldeseite](#keycloak-anmeldeseite) |

## Keycloak-Anmeldeseite

Mit `Coworkee:Keycloak:ThemeDirectory` (dem Themes-Ordner von Keycloak) und `ThemeName` pflegt die API ein Keycloak-Login-Theme im Design der App. Es verwendet:

- die Farben des Standard-Themes des System-Mandanten für hellen und dunklen Modus
- dessen Logo (ein Rasterbild als Datei neben dem Stylesheet, SVG darin eingebettet; ohne Logo `LogoUrl`)
- `AppName` über dem Formular
- Layout und Medien des Anmeldedesigns, das das Standard-Theme nennt, sonst des Standarddesigns (Keycloak kann das Theme des Browsers nicht kennen)

Relative Pfade (`/media/welcome.mp4`) werden gegen `BaseUrl` aufgelöst. Die API schreibt das Theme beim Start und eine Sekunde, nachdem eine Theme-Änderung oder das Anmeldedesign gespeichert wurde. Jede Datei entsteht neben der alten und wird dann darüber verschoben, Keycloak liest also nie eine halbe Datei. Der Aspire-AppHost füllt diese Einstellungen aus und mountet den Ordner (siehe [Aspire-AppHost](../hosting/aspire.md#anmeldeseite-im-design-der-app)).

Die Karte *Keycloak-Anmeldeseite* unter *Administration > Benutzeroberfläche > Themes* zeigt, wann das Theme zuletzt geschrieben wurde (oder warum es fehlschlug). *Nach Keycloak übernehmen* schreibt es sofort. Die Karte erscheint nur, wenn die API einen Theme-Ordner hat, und nur für den System-Mandanten (andere Mandanten bekommen `Configured: false` und beim Übernehmen 403). Schreibfehler stehen im Log der API; die Karte meldet nur, dass das Schreiben fehlschlug. Die Endpunkte sind `GET /api/v1/themes/keycloak` und `POST /api/v1/themes/keycloak/apply` (`Themes.Manage`). Im Code schreibt `KeycloakLoginTheme.Write` in `Coworkee.Contracts.Theming` das Theme.

In Produktion teilst du ein Volume zwischen API und Keycloak (`ThemeDirectory` der API, `/opt/keycloak/themes` bei Keycloak) und setzt das Login-Theme des Realms einmal auf den `ThemeName`. Keycloak speichert Themes in Produktion zwischen, starte es also nach einer Änderung des Designs neu. Oder starte es mit `--spi-theme--cache-themes=false --spi-theme--cache-templates=false`, wenn ein paar Millisekunden pro Seite in Ordnung sind. Ohne `ThemeDirectory` wird nichts geschrieben.

## Ältere Apps aktualisieren

- Wurde deine App vor dem Ladebildschirm erstellt, ergänze `<Coworkee.Bff.CoworkeeLoadingScreen Logo="..." />` als erste Zeile von `<body>` in `MyApp.Web/App.razor`.
- Wurde deine App vor der eigenen Theme-Klasse erstellt, kannst du eine ergänzen: Kopiere `Theming/MyAppTheme.cs` und `ObjectEdit/MyAppThemeEditMeta.cs` aus einer neuen App (oder schreibe sie wie oben) nach `MyApp.Web.Client` und rufe nach `AddCoworkeeClient` in dessen `Program.cs` `builder.Services.AddCoworkeeTheme<MyAppTheme, MyAppThemeEditMeta>();` auf.
- Die Spalte `LogoSvg` der Theme-Tabelle heißt jetzt `Logo`: Eine bestehende App braucht eine Migration (EF Core benennt die Spalte um, wenn du die erzeugte Migration auf `RenameColumn` änderst).
