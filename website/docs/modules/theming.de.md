# Themes

Themes sind Daten: Paletten für hellen und dunklen Modus, Typografie, Eckenradius, Breite der Navigation und Höhe der App-Leiste, Schatten, Logo, eigenes CSS und die Optionen der App. Einundzwanzig Themes sind eingebaut (siehe [Eingebaute Themes](#eingebaute-themes)); sie unterscheiden sich in Schrift, Radius, Breite und Verhalten der Navigation, nicht nur in den Farben.

![Theme-Auswahl in den Benutzereinstellungen](../assets/screenshots/themes.png){ .shot }

`Coworkee.Theming` (`CoworkeeThemingModule`, hängt vom Einstellungsmodul ab) speichert die Themes in `cw.Themes` und legt die eingebauten an; jede App aus der Vorlage hat es. Die Client-Seite (`ThemeService`, der Editor, die Theme-Auswahl) kommt mit `AddCoworkeeClient`.

## Themes verwalten

- *Administration > Benutzeroberfläche > Themes* (`/cw/admin/themes`, Berechtigung `Themes.Manage`) zeigt je Theme eine Kachel: helle und dunkle Farben, Name, Veröffentlichungsstatus, *Bearbeiten*, *Als Standard festlegen* und *Löschen* (nur eigene Themes, nach Rückfrage). *Bearbeiten* und *Neues Theme* öffnen einen `MudExThemeEdit` für die Theme-Klasse der App (`CoworkeeTheme`, solange die App keine [eigene](#die-eigene-theme-klasse-der-app) hat) mit Live-Vorschau; der Schalter *Für Benutzer wählbar* auf jeder Kachel, auch bei eingebauten Themes, legt sofort fest, ob Benutzer das Theme wählen können; ein neues Theme startet von einem der vorhandenen. Speichern eines eingebauten Themes ändert es für den Mandanten an Ort und Stelle (Name und Id bleiben, damit Standard und Benutzerwahl erhalten bleiben); die Kachel zeigt dann *geändert* und einen Knopf, der es auf das mitgelieferte Aussehen zurücksetzt. Eingebaute Themes lassen sich nicht löschen.
- Alle Benutzer können die eingebauten und die *veröffentlichten* Themes wählen; der Standard des Mandanten gilt, bis ein Benutzer in den Kontoeinstellungen oder über die Palette in der App-Leiste ein anderes Theme (und hellen, dunklen oder System-Modus) wählt.
- `CoworkeeTheme` erbt von `MudTheme` und ergänzt: `ShowLogoInNav`, `ShowLogoInAppBar` (das Logo behält seine Proportionen in der Höhe seines Platzes), `ShowAppNameInAppBar` und `ShowAppNameInNav` (der Name der App neben dem Logo in der App-Leiste und im Kopf einer Navigation neben der App-Leiste), `ShowNavFilter`, `CanPinNav`, `CanChangeNavExpandMode`, `NavSingleExpand` (bis der Benutzer wählt), `NavMiniMode` (die angeheftete, schmale Navigation: `Links`, jeder Link als Symbol, oder `GroupsOnClick`/`GroupsOnHover`, die erste Ebene mit den Links einer Gruppe in einem Menü daneben), `NavMiniDividers` (Linien zwischen den Gruppen im Modus `Links`), `NavBesideAppBar` (die Navigation läuft in voller Höhe neben der App-Leiste, mit Namen der App und Menüknopf im Kopf, wie bei LeptonX), `Dense`, `StripedTables`, `SignInDesign` (der Schlüssel des [Anmeldedesigns](../security/sign-in-pages.md#designs-je-theme), das das Theme zeigt, im Editor eine Auswahl der benannten Designs; leer ist das Standarddesign), `IsPublished`, `Logo`, `CustomCss`. Alle sind Felder im Editor. `CustomCss` ist ein Stylesheet für die ganze App (nach dem Theme gerendert) und wird mit dem CssRulesEditor bearbeitet: im Modus *Regeln* als Liste von Regeln (je ein Selektor und ein Style-Editor, mit Verschieben und Löschen) und *Regel hinzufügen*; im Modus *Roh* als ganzes Stylesheet in einem Monaco-Code-Editor (auch im Vollbild). At-Regeln, Kommentare und verschachteltes CSS bleiben in der Regelliste Rohblöcke. Der Modus wird pro Browser gemerkt; Speichern aus der Regelliste normalisiert das CSS (eine Deklaration pro Zeile), ein leeres Stylesheet wird als nichts gespeichert. Den CssRulesEditor kann man auch allein verwenden (Value, ValueChanged, Label, HelperText, ReadOnly).
- `CoworkeeLayout` bringt jeder App ein paar Regeln für MudBlazor-Komponenten mit: Tab-Badges (`MudTabPanel.BadgeData`) stehen inline hinter dem Tab-Text, so erscheinen Zahlen mit mehr als einer Stelle ganz, statt in den nächsten Tab zu laufen. Überschreiben lassen sie sich in `CustomCss` oder im Stylesheet der App (`.mud-tab .mud-tab-badge .mud-badge-wrapper`, `.mud-tab .mud-tab-badge .mud-badge`).
- `Dense` (standardmäßig an) macht die ganze Oberfläche kompakt: Tabellen, Listen, Menüs, Baumansichten, Hinweise, Ausklappbereiche und Checkboxen werden `Dense` dargestellt, Eingabefelder und Auswahllisten mit `Margin.Dense`, Chips mit `Size.Small`. Formulare (`MudExObjectEdit`) und das Navigationsmenü behalten ihre normale Größe. Themes, die mit der früheren Option `DenseTables` gespeichert wurden, behalten ihren Wert.
- Die Komponenten der Bibliothek erben von `CoworkeeComponentBase`, das die `Density` des Themes als Cascading Value erhält (`Density.Dense`, `Density.Margin`, `Density.Size`). Eigene Komponenten können das genauso nutzen: `@inherits CoworkeeComponentBase` oder `[CascadingParameter] Density Density { get; set; } = Density.Default;`. Eine eigene `IObjectMetaConfiguration<T>` eines Modells ersetzt die kompakte Formular-Konfiguration für dieses Modell.
- `Logo` ist SVG-Markup oder eine Bild-Data-URL (PNG, JPEG, WebP oder SVG, höchstens 512 KB; SVG mit Skripten, Event-Handlern oder eingebetteten Dokumenten wird abgelehnt). Der Editor zeigt es mit `ThemeLogoEdit`: Vorschau, *Logo wählen* (Upload, die konfigurierten Cloud-Laufwerke oder *Aus Dateien wählen* mit den Dateien der App) und *App-Logo verwenden*. Rasterbilder über 512 px werden vorher im Browser verkleinert. Das Logo erscheint in der App-Leiste, der Navigation, im Setup, im Über-Dialog und auf den Kontoseiten und ist, solange es gesetzt ist, das Favicon.
- Ohne Logo im Theme erscheint das Logo der App: `options.AppLogo = "logo.svg"` in `AddCoworkeeClient` (`Coworkee:Auth:LogoUrl` für die Kontoseiten).
- Auf dem Server macht `ThemeLogo.TryRead(theme.Logo, out var bytes, out var contentType)` (`Coworkee.Contracts.Theming`) aus beiden Formen Bytes und Content-Type, etwa um das Logo in eine Datei zu schreiben.
- Das Setup bietet das Theme als eigenen Schritt an.
- Die Kontoseiten des Auth-Servers übernehmen Farben, Schrift und Logo des zuletzt im Browser verwendeten Themes, sonst des Standard-Themes. Layout, Medien und Texte werden auf der Seite *Administration > Identität > Anmeldung* festgelegt (die Themes-Seite verlinkt dorthin): ein Standarddesign und benannte Designs, die ein Theme mit `SignInDesign` wählen kann, siehe [Anmeldeseiten und Designs](../security/sign-in-pages.md#designs-je-theme).
- Die Felder des Theme-Editors kommen aus MudEx-Metadaten für Objektformulare. `CoworkeeThemeEditMeta<TTheme>` der Bibliothek konfiguriert die Felder `Logo` und `CustomCss`.
- `ThemeService` im Client wendet ein Theme zur Laufzeit an (`Apply`, `Preview`, `SetMode`).

### Die eigene Theme-Klasse der App

Eine App hält ihre eigenen Einstellungen fürs Aussehen in einer von `CoworkeeTheme` abgeleiteten Klasse und registriert sie samt Editor-Konfiguration nach `AddCoworkeeClient`. Neue Apps bekommen beides aus dem Template: `Theming/MyAppTheme.cs` (leer) und `ObjectEdit/MyAppThemeEditMeta.cs` im Client-Projekt.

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

- Jedes Theme ist dann ein `MyAppTheme`: `ThemeService.Theme` (auch das eingebaute Standard-Theme, bevor ein Theme geladen ist), Kacheln und Editor der Themes-Seite, neue Themes. Gelesen wird es mit `(MyAppTheme)ThemeService.Theme`.
- Die Eigenschaften der Klasse sind Felder im Theme-Editor, auch im einfachen Modus, und werden in den Optionen des Themes neben `Dense` und den anderen gespeichert; ein Theme, das vor einer Eigenschaft gespeichert wurde, bekommt den Standardwert der Klasse. Unterstützte Typen: `string`, `string[]`, `bool`, `int`, `double`, Enums, `MudColor`, ihre Nullable-Formen und Klassen daraus.
- `AddCoworkeeTheme<MyAppTheme>()` nimmt nur die Editor-Konfiguration der Bibliothek.
- Ohne `AddCoworkeeTheme` bleibt alles `CoworkeeTheme`. Um nur die Felder der Bibliothek anders darzustellen, leite von `CoworkeeThemeEditMeta` ab und registriere die Klasse nach `AddCoworkeeClient` als `IObjectMetaConfiguration<CoworkeeTheme>` (sie ersetzt die der Bibliothek).

## Eingebaute Themes

Jedes hat eine helle und eine dunkle Palette. Die Namen deuten nur an, was sie inspiriert hat, und keins bringt ein Logo mit; GitHub ist nach der Seite benannt, der es folgt. Sie unterscheiden sich auch darin, wo das Logo sitzt: im Menü, im Header, in beiden oder nirgends (`ShowLogoInNav`, `ShowLogoInAppBar`); LinkHub bringt eigenes CSS für seine Pillen-Schaltflächen mit. Die neueren (ab Octo) erfüllen den Kontrast nach WCAG AA für Text, Schaltflächen, App-Leiste und Navigation (`ThemeSeedTests`).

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

![Die acht neueren eingebauten Themes im hellen Modus](../assets/screenshots/themes-builtin-light.webp){ .shot }

![Die acht neueren eingebauten Themes im dunklen Modus](../assets/screenshots/themes-builtin-dark.webp){ .shot }

Für eine neue App wählst du eins mit `coworkee new --theme Octo` (oder `theme` in der Spec), in Coworkee Studio auf der Seite Branding oder später als Standard des Mandanten unter *Administration > Benutzeroberfläche > Themes*.

## Ladebildschirm

Während die WebAssembly-App lädt, zeigt der Web-Host einen Ladebildschirm in den Farben und mit dem Logo des Standard-Themes des Mandanten (vor der Anmeldung das der Installation). Die `App.razor` der Vorlage setzt ihn an den Anfang des Body:

```razor
<Coworkee.Bff.CoworkeeLoadingScreen Logo="coworkee-icon.svg" />
```

- Der Server rendert ihn (statisch, aus `GET /api/v1/themes/loading-screen`, das jeder aufrufen darf; pro Mandant 30 Sekunden zwischengespeichert, höchstens 2 Sekunden Wartezeit, neutrale Farben, wenn die API nicht antwortet), daher hat schon das erste Bild die richtigen Farben. Das Layout merkt sich Farbmodus, angewendetes Theme und Sprache des Benutzers im Cookie `coworkee-loading` (`mode`, `theme`, `culture`): Hell oder dunkel folgt ihm, sonst der Systemeinstellung. Angemeldete Besucher erhalten das Theme, das sie gewählt haben (`?themeId=`, von der API geprüft: nur ein eingebautes oder veröffentlichtes Theme des eigenen Mandanten, für alle dort dieselbe Antwort; alles andere und jeder anonyme Besucher erhält das Standard-Theme). Die Texte kommen in der Sprache des Cookies, sonst des Browsers (`Accept-Language`), abgebildet auf eine der aktiven Sprachen der App (`/api/v1/localization/languages`: aus `de-AT` wird `de`, eine nicht aktive Sprache wird Englisch), aus `/api/v1/localization/texts/{culture}`. Logo und Skript sind eigene, zwischenspeicherbare Anfragen (`/bff/loading-screen/logo?v={theme}-{revision}`, `/bff/loading-screen/script.js?v={hash}`; kein Inline-Skript und kein Event-Handler, daher genügt eine Content-Security-Policy mit `script-src 'self'`), und die Seite geht mit `Cache-Control: no-cache, no-store` hinaus, weil sie Theme und Sprache des Besuchers enthält.
- Der Ring um das Logo zeigt den echten Download-Fortschritt von Blazor (`--blazor-load-percentage`); solange es keinen gibt (Laufzeit aus dem Cache, Start), dreht er sich. `CoworkeeLayout` und `SetupLayout` blenden ihn aus, sobald das Theme angewendet ist (sie beanspruchen den Bildschirm mit einem verborgenen Element `[data-coworkee-loading-claim]`). Ohne diesen Anspruch, etwa bei einer App mit eigenem Layout oder einer Seite ohne `CoworkeeLayout`, verschwindet der Bildschirm, sobald die App ihren ersten Inhalt gerendert hat; ein eigenes Layout, das zuerst ein Theme anwendet, rendert das Element selbst und ruft `window.coworkeeLoadingScreen.hide()` auf (30 Sekunden nach dem Download verschwindet ein beanspruchter Bildschirm von selbst).
- Schlägt der Start fehl (Blazor zeigt seine Fehleranzeige nach einem Download- oder Startfehler, einer unbehandelten Ausnahme oder einem Circuit-Fehler; ein Framework-Skript lädt nicht; ein Fehler oder abgelehntes Promise des Frameworks bleibt unbehandelt), wird der Bildschirm sofort zu einer Meldung im selben Design: *Die App konnte nicht starten.*, ein Hinweis, *Neu laden* und *Details* mit dem Fehler (dem letzten Konsolenfehler). Blazors eigenes `#blazor-error-ui` bleibt verborgen, solange die Meldung steht; der Code einer App kann `window.coworkeeLoadingScreen.fail(detail)` selbst aufrufen.
- Hintergrund: die Einstellung *Ladebildschirm* auf der Karte *Anmeldeseite* (*Administration > Identität > Anmeldung*): *Animierter Hintergrund* (Standard, sanft bewegte Formen in den Farben des Themes), *Bild oder Video der Anmeldeseite* (das Medium des Designs, das die Anmeldeseite für das Theme zeigt: das vom Theme genannte, sonst das aktive Design, sonst das Standarddesign; hat es keins, das des Standarddesigns; unter einem Schleier in den Farben des Themes; ohne Medium oder wenn es nicht lädt, erscheint die Animation) oder *Schlichter Hintergrund*. Sie wird mit dem Anmeldedesign gespeichert (`Coworkee:Auth:Design:LoadingScreen`, `Animated`, `SignInMedia`, `Plain`); Aspire setzt sie mit `options.SignIn.LoadingScreen`.
- Mit `prefers-reduced-motion` bewegt sich nichts: keine Formen, kein Pulsieren, ein stehendes Videobild.
- `Logo` erscheint, wenn das Theme keines hat.

## Standard-Theme und Themes der App

`ThemingOptions` bestimmt das Standard-Theme der Installation und ergänzt Themes der App. Ein App-Theme ist ein eingebautes Theme mit anderen Farben; es wird wie die eingebauten angelegt und gepflegt (im Setup angeboten, je Mandant änderbar wie sie). Ein geändertes `Primary` oder `Secondary` bekommt eine lesbare Kontrastfarbe für Text, sofern die Palette keine nennt. `Options`, `Layout`, `Typography` und `CustomCss` eines `AppTheme` ersetzen einzelne Werte des Basis-Themes, z. B. `Options = new Dictionary<string, object> { ["NavBesideAppBar"] = true, ["NavMiniMode"] = "GroupsOnHover" }`.

```csharp title="MyApp.Infrastructure/MyAppInfrastructureModule.cs"
context.Services.Configure<ThemingOptions>(themes =>
{
    themes.DefaultTheme = "Shop";
    themes.Themes.Add(new AppTheme("Shop", "Ocean", new Dictionary<string, string> { ["Primary"] = "#0a7d5a", ["Secondary"] = "#ff8f00" }));
});
```

Ein unbekannter Name in `DefaultTheme` lässt Ocean als Standard. Ein App-Theme mit dem Namen eines eingebauten oder eines anderen App-Themes, oder auf Basis eines unbekannten Themes, hält den Host beim Start mit einer Meldung an. Der Standard gilt, bis ein Mandant ein eigenes Theme wählt (Setup oder *Als Standard festlegen*). `coworkee new --theme Forest --primary-color "#0a7d5a"` schreibt das für dich.

## Einstellungen, Berechtigung und Endpunkte

| Einstellung | Bereiche | |
|---|---|---|
| `Theme.Mode` (*Farbmodus*) | System, Mandant, Benutzer | `system` (Standard), `light` oder `dark` |
| `Theme.Id` (*Theme*) | Benutzer | das Theme, das der Benutzer gewählt hat; leer folgt dem Standard des Mandanten |
| `Theme.Gravatar` (*Gravatar-Bilder*) | System, Mandant, Benutzer | `true` (Standard): Personen ohne hochgeladenes Bild zeigen ihren Gravatar; der Browser sendet dafür einen Hash ihrer E-Mail-Adresse an gravatar.com (siehe [Personen](../ui/client.md#personen)). `false`: Initialen, keine Anfrage an gravatar.com |

Die Berechtigung `Themes.Manage` (Gruppe *Themes*) deckt die Admin-Seite und jede Änderung ab. Themes sind `[Realtime]`-Entities: Die Theme-Listen von Inhabern von `Themes.Manage` folgen Änderungen sofort, und jede offene Seite des Mandanten übernimmt ein geändertes Theme oder einen neuen Standard sofort (über die Themen der Einstellungen). Jedes gespeicherte Theme behält seine Versionen.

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

Mit `Coworkee:Keycloak:ThemeDirectory` (dem Themes-Ordner von Keycloak) und `ThemeName` hält die API ein Keycloak-Login-Theme im Design der App: die Farben des Standard-Themes des System-Mandanten für hellen und dunklen Modus, sein Logo (ein Rasterbild als Datei neben dem Stylesheet, SVG darin eingebettet; ohne Logo `LogoUrl`), `AppName` über dem Formular sowie Layout und Medien des Anmeldedesigns, das das Standard-Theme nennt (sonst des Standarddesigns; Keycloak kann das Theme des Browsers nicht kennen). Relative Pfade (`/media/welcome.mp4`) werden gegen `BaseUrl` aufgelöst. Die API schreibt das Theme beim Start und eine Sekunde nachdem eine Theme-Änderung gespeichert oder das Anmelde-Design gespeichert wurde; jede Datei entsteht neben der alten und wird dann darüber verschoben, Keycloak liest also nie eine halbe Datei. Der Aspire-AppHost füllt diese Einstellungen und mountet den Ordner (siehe [Aspire-AppHost](../hosting/aspire.md#anmeldeseite-im-design-der-app)).

Die Karte *Keycloak-Anmeldeseite* unter *Administration > Benutzeroberfläche > Themes* zeigt, wann das Theme zuletzt geschrieben wurde (oder warum es scheiterte), und schreibt es mit *Nach Keycloak übernehmen* sofort; sie erscheint nur, wenn die API einen Theme-Ordner hat, und nur für den System-Mandanten (andere Mandanten bekommen `Configured: false` und beim Übernehmen 403). Schreibfehler stehen im Log der API; die Karte meldet nur, dass das Schreiben fehlschlug. Die Endpunkte sind `GET /api/v1/themes/keycloak` und `POST /api/v1/themes/keycloak/apply` (`Themes.Manage`). Der Schreiber selbst ist `KeycloakLoginTheme.Write` in `Coworkee.Contracts.Theming`.

In Produktion cacht Keycloak Themes. Teile ein Volume zwischen API und Keycloak (`ThemeDirectory` der API, `/opt/keycloak/themes` bei Keycloak), setze das Login-Theme des Realms einmal auf den `ThemeName` und starte Keycloak nach einer Änderung des Designs neu, oder starte es mit `--spi-theme--cache-themes=false --spi-theme--cache-templates=false`, wenn ein paar Millisekunden pro Seite in Ordnung sind. Ohne `ThemeDirectory` wird nichts geschrieben.

## Ältere Apps aktualisieren

- Apps, die vor dem Ladebildschirm erstellt wurden, ergänzen `<Coworkee.Bff.CoworkeeLoadingScreen Logo="..." />` als erste Zeile von `<body>` in `MyApp.Web/App.razor`.
- Apps, die vor der eigenen Theme-Klasse erstellt wurden, können eine ergänzen: `Theming/MyAppTheme.cs` und `ObjectEdit/MyAppThemeEditMeta.cs` aus einer neuen App (oder wie oben geschrieben) nach `MyApp.Web.Client` übernehmen und nach `AddCoworkeeClient` in dessen `Program.cs` `builder.Services.AddCoworkeeTheme<MyAppTheme, MyAppThemeEditMeta>();` aufrufen.
- Die Spalte `LogoSvg` der Theme-Tabelle heißt jetzt `Logo`: Eine bestehende App braucht eine Migration (EF Core benennt die Spalte um, wenn du die erzeugte Migration auf `RenameColumn` änderst).
