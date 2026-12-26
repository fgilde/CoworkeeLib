# Anmeldeseiten und Designs

Die Kontoseiten des Auth-Servers folgen dem Theme der App. Das sind die Seiten für Anmeldung, Registrierung, Bestätigung in zwei Schritten, vergessenes und neues Passwort, Zustimmung und Abmeldung, der App-Launcher und die Sicherheitsseiten des Kontos.

Sie verwenden das Theme, das der Browser zuletzt verwendet hat, sonst das Standard-Theme des System-Mandanten. Von dort kommen die Farben für hellen und dunklen Modus, die Schrift, der Eckenradius, das Logo und das Anmeldedesign, das es nennt (siehe [Designs je Theme](#designs-je-theme)). Der App-Name kommt aus der Konfiguration. Auch die Einstellung des Farbmodus gilt (`Theme.Mode`: System, hell oder dunkel, die des Benutzers oder der Installation).

## Layouts

Die Bibliothek bringt sieben Layouts mit, jedes mit eigenem Aussehen:

| Layout | Aussehen |
|---|---|
| `Card` | eine zentrierte Karte. *Oberfläche* `Glass` macht sie zu Milchglas (durchscheinend, unscharf, feiner Rand und Schatten; ohne Hintergrund über einem sanften Verlauf aus Primär- und Tertiärfarbe des Themes; Browser ohne `backdrop-filter` zeigen die normale Fläche). *Animation* `Aurora` lässt dahinter weiche Farbfelder wandern, in den Farben der Seitenfüllung (sonst in Primär-, Sekundär- und Tertiärfarbe des Themes). |
| `Split` | ganze Seite: Bild, Video oder Füllung auf einer Seite, das Formular auf der anderen |
| `Slide` (Standard) | eine Karte mit farbigem Panel neben dem Formular. Auf der Anmeldeseite lädt das Panel zur Registrierung ein (wenn sie erlaubt ist); auf der Registrierungsseite wechselt es auf die andere Seite und führt zurück zur Anmeldung. Browser mit dokumentübergreifenden View Transitions animieren den Wechsel. |
| `Spotlight` | der Seitenhintergrund füllt den ganzen Bildschirm, der App-Name steht groß darauf, und das Formular schwebt in einem Panel voller Höhe am linken oder rechten Rand (24 px Abstand, abgerundet, deckend oder Glas), das hereingleitet. Auf Smartphones wird das Panel zum Bottom Sheet unter dem offenen Hintergrund. |
| `Poster` | zwei Spalten ohne Karte: Die Posterseite zeigt den App-Namen in riesigen Buchstaben, Titel und Untertitel der Anmeldeseite aus dem Standarddesign als Claim und auf Wunsch ein Bild oder Video; die Formularseite ist schlicht, mit Linien-Eingabefeldern und runden Schaltflächen. |
| `Stack` | die Formularkarte vor zwei geneigten Karten (die zweite versetzt), die die Panel-Füllung oder das Bild zeigen; zwischen Anmeldung und Registrierung dreht sich der Stapel (View Transition) und die Karten neigen sich zur anderen Seite. *Neigung* setzt den Winkel, 0 bis 12 Grad (Standard 6). |
| `Minimal` | keine Karte, kein Rand: ein großes Logo (*Logogröße* klein, mittel oder groß) und das Formular direkt auf dem Seitenhintergrund; über einem Bild oder Video bekommt das Formular einen sanften Milchglas-Hintergrund, damit es lesbar bleibt. |

Alle sieben funktionieren im hellen und dunklen Modus, mit Registrierung, Passkeys, Anmeldeanbietern und den Texten und auch ohne App-Namen. Auf Smartphones füllen `Card` und `Slide` den Bildschirm wie eine App. Eine Karte über einem Hintergrund, mit Glas oder mit Aurora schwebt weiter mit kleinem Rand, damit der Hintergrund sichtbar bleibt.

Die Seiten funktionieren ohne Skript. Ein kleines Skript ergänzt, was ein Browser allein nicht kann:

- eine Schaltfläche, die das Passwort zeigt
- einen Hinweis bei aktiver Feststelltaste
- ein Badge *Zuletzt verwendet* an der zuletzt gewählten Anmeldeart (nur wenn es Anmeldeanbieter gibt)
- nur ein Absenden je Formular

Passkeys brauchen ein zweites kleines Skript, `passkey.js`; ohne es bleibt ihre Schaltfläche verborgen (siehe [Passkeys](passkeys.md)).

Verlangt das System reduzierte Bewegung, entfallen alle Animationen (die Einblend-Animationen, die wandernden Farbfelder, die sich bewegenden Verläufe und das Drehen des Stapels), und Videos stehen still.

### Optionen je Layout

Jedes Layout zeigt nur die Optionen, die dafür sinnvoll sind. Sie sind in der Admin-Karte, im Studio und in dieser Tabelle gleich (`SignInLayoutOptions.For(layout)` in `Coworkee.Contracts.Theming`):

| Layout | Hintergrund 1 | Hintergrund 2 | Seite | Oberfläche | Animation | Abdunkeln | Neigung | Logogröße |
|---|---|---|---|---|---|---|---|---|
| `Card` | Seitenhintergrund | - | - | ja | ja | ja | - | - |
| `Split` | Formularseite | Medienseite | Seite des Bildes | - | - | - | - | - |
| `Slide` | Seitenhintergrund | Panel | Seite des Panels | - | - | ja | - | - |
| `Spotlight` | Seitenhintergrund | - | Seite des Panels | ja | ja | ja | - | - |
| `Poster` | Formularseite | Poster | Seite des Posters | - | - | - | - | - |
| `Stack` | Seitenhintergrund | Karten dahinter | - | - | ja | ja | ja | - |
| `Minimal` | Seitenhintergrund | - | - | - | ja | ja | - | ja |
| eigenes Layout | Seitenhintergrund | Panel | Seite des Bildes | ja | ja | ja | - | - |

Was ein Layout nicht zeigt, ignorieren die Seiten. Ein für ein anderes Layout gespeicherter Wert schadet also nicht.

### Hintergründe: Dateien, Farben und Verläufe

Ein Hintergrund kann eines von vier Dingen sein:

- der Hintergrund des Themes (nichts ist gesetzt)
- ein Bild oder Video (Hintergrund 1: `BackgroundUrl`, Hintergrund 2: `MediaUrl`)
- eine Farbe oder ein Verlauf (`PageFill`, `PanelFill`); sie gelten, wenn die Datei desselben Hintergrunds leer ist

Eine Füllung ist entweder `Color` oder `Gradient`:

```json
"PageFill": { "Color": "#0f2027" },
"PanelFill": {
  "Gradient": {
    "Kind": "Linear",
    "Angle": 135,
    "Animated": true,
    "Stops": [
      { "Color": "primary", "Position": 0 },
      { "Color": "#ffc371", "Position": 100 }
    ]
  }
}
```

- `Kind`: `Linear`, `Radial` oder `Conic`; `Angle` 0 bis 359 Grad (Richtung eines linearen Verlaufs, Beginn eines konischen); `Animated` verschiebt den Verlauf langsam.
- Ein Verlauf hat bis zu 8 Farbpunkte mit `Position` 0 bis 100.
- Farben: `#rgb`, `#rrggbb`, `#rrggbbaa`, `rgb()`, `rgba()`, `hsl()` oder `hsla()` nur mit Zahlen, oder eine Theme-Farbe `primary`, `secondary`, `tertiary`, `background` oder `surface`, die dem Theme folgt (hell, dunkel, ein anderes Theme).

Füllungen landen in den Styles der Seite. Auth-Server, Vorschau und Keycloak-Theme bauen sie deshalb nur aus geprüften Teilen neu zusammen (`SignInFills`): Jede andere Farbe fällt weg, Zahlen werden begrenzt, überzählige Farbpunkte ignoriert, und ein Verlauf mit nur einem gültigen Punkt wird zu dieser Farbe. Text direkt auf einer Füllung (das minimale Formular, die Formularseite des Posters, der Schriftzug von Spotlight, Panels) wird je nach Helligkeit der Füllfarben hell oder dunkel.

Auf der Seite *Anmeldung* wählst du für jeden Hintergrund zwischen *Vom Theme*, *Bild oder Video*, *Farbe* und *Verlauf*.

Die Verlaufssteuerung zeigt eine große Live-Vorschau und die Farbpunkte als Griffe auf einer Leiste. Ein Klick auf die Leiste fügt einen Punkt mit der Farbe an dieser Stelle hinzu. Einen Griff kannst du ziehen oder mit den Pfeiltasten bewegen (mit Umschalt in Zehnerschritten), und *Entf* löscht ihn (zwei bleiben immer). Der gewählte Punkt hat ein Farbfeld, die Theme-Farben und seine Position. Außerdem kannst du Art, Winkel (mit einem Drehregler) und *Animiert* einstellen oder mit einer von einigen Vorlagen beginnen.

**Frühere Layouts Glass und Aurora.** Sie sind jetzt Optionen von `Card`. Ein gespeichertes Design mit `Layout` `Glass` gilt als `Card` mit `Surface` `Glass` (sein Bild oder Video wird zum Seitenhintergrund, wenn es keinen hat), `Aurora` als `Card` mit `Animation` `Aurora`. Auth-Server, Vorschau, Keycloak-Theme und Admin-Karte lesen es so, und beim Speichern der Seite wird die neue Form abgelegt. Die Konstanten `SignInLayouts.Glass` und `SignInLayouts.Aurora` gibt es noch, sie sind aber als veraltet markiert. Hat der Auth-Host eine eigene View `Pages/_DesignGlass.cshtml` oder `_DesignAurora.cshtml`, hat sie weiterhin Vorrang.

**Seitenhintergrund.** `Design:BackgroundUrl` (oder `PageFill`) legt ein Bild, ein Video oder eine Füllung hinter die ganze Seite, unabhängig von Hintergrund 2. Der Hintergrund füllt die Seite und bleibt beim Scrollen stehen. Mit `Design:BackgroundDim` kannst du ihn abdunkeln, wo das Layout es anbietet. `Card`, `Slide`, `Stack` und `Spotlight` zeigen ihn um ihr Formular herum; `Split` und `Poster` zeigen ihn hinter der Formularseite (`Split` legt das Formular dann auf eine eigene Karte, damit es lesbar bleibt). Auf Smartphones füllen `Card` und `Slide` ohne Hintergrund den Bildschirm. Auch deine eigenen Layouts bekommen den Hintergrund, denn `_Layout.cshtml` rendert ihn. Ist der Wert nicht gesetzt, sehen die Seiten aus wie bisher.

## Konfiguration

Das Design gilt für die ganze Installation, außer ein Theme nennt eines der benannten Designs (siehe [Designs je Theme](#designs-je-theme)). Den Ausgangspunkt legst du in der Konfiguration fest:

```json
"Coworkee": {
  "Auth": {
    "Design": {
      "Layout": "Split",
      "MediaUrl": "/media/welcome.mp4",
      "MediaSide": "Right",
      "BackgroundUrl": "/media/sky.jpg",
      "BackgroundDim": 30,
      "ShowAppName": true,
      "Texts": {
        "Title": "Welcome",
        "Titles": { "de": "Willkommen" },
        "Notice": "Wartung am Sonntag von 20 bis 22 Uhr."
      }
    },
    "AllowDesignChanges": true
  }
}
```

| Option | Bedeutung |
|---|---|
| `Design:Layout` | `Card`, `Split`, `Slide`, `Spotlight`, `Poster`, `Stack`, `Minimal` oder der Name eines eigenen Layouts; bei unbekannten Namen gilt `Slide`, die früheren `Glass` und `Aurora` gelten als `Card` (siehe oben) |
| `Design:MediaUrl` | ein Bild, bei `.mp4`, `.webm`, `.ogg`, `.ogv` und `.mov` ein Video; ein Pfad auf dem Auth-Server oder eine `http(s)`-Adresse, deren Origin in `img-src` und `media-src` der Content-Security-Policy aufgenommen wird |
| `Design:MediaSide` | `Left` oder `Right`: die Bildseite von `Split` und die Posterseite von `Poster` (Standard links), die Panelseite von `Slide` und `Spotlight` (Standard rechts); bei `Slide` liegt das Panel auf der Registrierungsseite auf der anderen Seite |
| `Design:BackgroundUrl` | ein Bild oder Video hinter der ganzen Seite in jedem Layout, mit denselben Regeln wie `MediaUrl` (Pfad oder `http(s)`-Adresse, deren Origin in die Policy aufgenommen wird); leer behält den Hintergrund des Themes |
| `Design:BackgroundDim` | dunkelt Hintergrund 1 ab, `0` bis `90` Prozent (Standard `0`), in den Layouts, die es anbieten |
| `Design:PageFill`, `Design:PanelFill` | Hintergrund 1 und 2 als Farbe oder Verlauf, gelten, wenn `BackgroundUrl` bzw. `MediaUrl` leer ist; siehe [Hintergründe](#hintergrunde-dateien-farben-und-verlaufe) |
| `Design:Surface` | `Solid` (Standard) oder `Glass` für `Card` und `Spotlight` |
| `Design:Animation` | `None` (Standard) oder `Aurora`: wandernde Farbfelder hinter dem Formular |
| `Design:Tilt` | Neigung der Karten hinter dem Formular bei `Stack`, `0` bis `12` Grad (Standard `6`) |
| `Design:LogoSize` | `Small`, `Medium` (Standard) oder `Large` bei `Minimal` |
| `Design:ProviderButtons`, `Design:ProviderButtonColors` | was die Schaltflächen der [Anmeldeanbieter](sign-in-providers.md#schaltflachen) zeigen (`IconAndText`, `IconOnly`, `Text`) und wie sie gefärbt sind (`Neutral`, `Brand`); leer behält die bisherigen Schaltflächen mit Text |
| `Design:LoadingScreen` | Hintergrund des [Ladebildschirms](../modules/theming.md#ladebildschirm) der App: `Animated`, `SignInMedia` (das Bild oder Video oben) oder `Plain` |
| `Design:ShowAppName` | `true` (Standard) zeigt den App-Namen neben dem Logo und auf der Medienfläche von `Split` und `Slide`; `false` zeigt nur das Logo |
| `Design:Texts:Title`, `Subtitle`, `Notice` | eigene Überschrift, eine Zeile darunter und ein Hinweis über dem Formular der Anmeldeseite, für jede Sprache; leer behält die eingebaute Überschrift *Anmelden* und zeigt weder Zeile noch Hinweis |
| `Design:Texts:Titles`, `Subtitles`, `Notices` | dasselbe je Sprache (`"de"`, `"de-AT"`): die Sprache des Besuchers (`de-AT`, dann `de`) hat Vorrang vor dem Text für jede Sprache |
| `Design:BackgroundVideoUrl`, `FieldStyle`, `Font`, `FontUrl`, `Corners`, `LogoUrl`, `CardLogoUrl`, `CardLogoDarkUrl`, `LogoPlacement`, `Accent`, `LanguageSwitch`, `ProviderPlacement` | die Bausteine des Aussehens, siehe [Bausteine des Aussehens](#bausteine-des-aussehens); leer behält das bisherige Aussehen |
| `Design:Designs` | weitere, benannte Designs, die Themes wählen können, jedes mit `Key`, `Name` und den Werten des Aussehens `Layout`, `MediaUrl`, `MediaSide`, `BackgroundUrl`, `BackgroundDim`, `PageFill`, `PanelFill`, `Surface`, `Animation`, `Tilt`, `LogoSize`, `ProviderButtons`, `ProviderButtonColors`, `CardWidth` und den Bausteinen; siehe [Designs je Theme](#designs-je-theme) |
| `Design:ActiveDesign` | der `Key` des benannten Designs, das bei jedem Theme erscheint, das selbst keins nennt; ist er leer oder gibt es den Schlüssel nicht mehr, erscheint das Standarddesign; siehe [Das aktive Design](#das-aktive-design) |
| `AllowDesignChanges` | `true` (Standard) lässt Administratoren das Design auf der Seite *Anmeldung* ändern; `false` behält die Konfiguration. Setz es für den Dienst, der die API hostet: Dort wird die Änderung gespeichert. |

Der Aspire-AppHost setzt dieselben Werte mit `options.SignIn` und liefert als Pfad angegebene Medien aus der Web-App aus, siehe [Aspire-AppHost](../hosting/aspire.md).

## Bausteine des Aussehens

Neben dem Layout und den Hintergründen hat ein Design diese Bausteine. Jeder ist standardmäßig leer. Ein leerer Baustein behält das Aussehen, das die Seiten vorher hatten; ein gespeichertes Design ohne die Bausteine sieht also aus wie bisher.

| Baustein | Werte | Leer | Keycloak-Anmeldeseite |
|---|---|---|---|
| `BackgroundVideoUrl` | ein Video (`.mp4`, `.webm`, `.ogg`): ein Pfad oder eine `http(s)`-Adresse; es läuft stumm und in Schleife über Hintergrund 1, dessen Bild als Startbild dient (Poster); Besucher, die weniger Bewegung wünschen (`prefers-reduced-motion`), sehen nur das Bild, und ihr Browser lädt das Video nicht | kein Video | ja |
| `FieldStyle` | `Stacked` (Beschriftung über dem Feld), `Floating` (klein, oben im Feld), `Inline` (eine Spalte links vom Feld, gefüllte Felder ohne Rahmen; auf kleinen Bildschirmen einspaltig) | über dem Feld | nein |
| `Font` | `Inter`, `Montserrat`, `Roboto`, `Open Sans`, `Lato`, `Poppins`, `Source Sans 3`, `Nunito`; die Dateien kommen mit den Seiten, siehe [Schriften](#schriften) | die Schrift des Themes | ja |
| `FontUrl` | eine eigene Schriftdatei (`.woff2`, `.woff`, `.ttf`, `.otf`), Pfad oder `https`-Adresse; sie hat Vorrang vor `Font` | keine | nein, Keycloak behält `Font` |
| `Corners` | `Round` (Radius des Themes), `Soft` (4 Pixel), `Square` (keiner), für Karten, Felder und Schaltflächen | Radius des Themes | ja |
| `LogoUrl` | das eigene Logo des Designs statt dem des Themes, nur auf den Kontoseiten | Logo des Themes | ja |
| `CardLogoUrl` | ein zweites Logo oder ein Schriftzug im Formular, über dem Titel | keins | ja |
| `CardLogoDarkUrl` | das Karten-Logo im Dunkelmodus, falls das normale dort zu dunkel ist (Admin: *Karten-Logo für den Dunkelmodus*, angeboten, sobald es ein Karten-Logo gibt) | das Karten-Logo in beiden Modi | ja |
| `LogoPlacement` | `Card` (über dem Formular) oder `PageTopLeft` (oben links auf der Seite, außerhalb des Formulars) | über dem Formular | nein |
| `Accent` | eine Farbe `#rrggbb` für Schaltflächen und Links im hellen und dunklen Modus statt der Primärfarbe des Themes; der Text darauf wird weiß oder schwarz, je nachdem, was den höheren Kontrast hat. Links und Text in der Akzentfarbe bekommen im Dunkelmodus einen helleren Wert, wenn der Akzent dort zu dunkel ist (mit Weiß gemischt, bis er 4,5:1 gegen eine dunkle Karte erreicht, `SignInAccent.ReadableOnDark`); Schaltflächen sind weiterhin mit dem Akzent gefüllt | Farben des Themes | ja |
| `LanguageSwitch` | `Hidden`, `Globe` (ein Globus, der die Liste öffnet) oder `List` (eine Reihe von Links), siehe [Sprachauswahl](#sprachauswahl) | keine Auswahl | nein |
| `ProviderPlacement` | `Above` oder `Below` dem Passwortformular; darunter steht zuerst die Zeile *Oder anmelden mit* | über dem Passwortformular | nein |
| `CardWidth` | Breite der Karte mit dem Formular in Pixeln, `360` bis `760` (begrenzt), z. B. `520` für Beschriftungen neben den Feldern; die Seite bekommt sie als CSS-Variable `--card-width`, die die mitgelieferten Layouts für die Karte, den Stapel, das Spotlight-Panel und die Formularspalte verwenden. Schmale Bildschirme und die breiten Seiten (760 Pixel) bleiben, wie sie sind; in einer eigenen Vorlage kannst du die Variable verwenden, wo du willst | Breite des Layouts (420 Pixel; Stack 440, Spotlight 480, Minimal 380) | nein |

Der Auth-Server prüft jeden Baustein wie ein gespeichertes Design, bevor er ihn rendert. Ein unbekannter Wert fällt weg. Eine Adresse muss ein Pfad oder eine `http(s)`-Adresse sein (ein fremder Origin wird in die Content-Security-Policy aufgenommen), eine Schriftdatei ein Pfad oder eine `https`-Adresse, und ein Akzent muss `#rrggbb` sein.

![Karten-Logo für den Dunkelmodus im Abschnitt Logo des Editors](../assets/screenshots/sign-in-card-logo-dark.webp){ .shot loading=lazy }
![Dunkelmodus mit dem Akzent #002c61: die Links bleiben lesbar, das Karten-Logo wechselt zu seiner Datei für den Dunkelmodus](../assets/screenshots/sign-in-dark-accent.webp){ .shot loading=lazy }

Nicht jedes Layout und nicht jede [Vorlage](#vorlagen) zeigt jeden Baustein. Der Editor auf der Admin-Seite zeigt nur, was das gewählte Layout nutzt (`SignInBlockSets.For(layout, templates)`, eine Menge von `SignInBlocks`). Alle mitgelieferten Layouts haben diese Bausteine: Seitenhintergrund, Video, beide Logos, Schrift, Ecken, Feldstil, Akzent, Sprachauswahl und die Schaltflächen der Anbieter. Panel, Oberfläche, Animation, Abdunklung, Neigung und Logogröße hängen vom Layout ab, siehe [Optionen je Layout](#optionen-je-layout).

![Beschriftungen neben den Feldern (Inline) im Layout Slide, Schrift Source Sans 3](../assets/screenshots/sign-in-block-inline-fields.webp){ .shot loading=lazy }

![Eine 520 Pixel breite Karte (CardWidth) mit Beschriftungen neben den Feldern, Layout Card, Schrift Poppins](../assets/screenshots/sign-in-card-width-page.webp){ .shot loading=lazy }

![Die Breite der Karte im Abschnitt Karte des Editors](../assets/screenshots/sign-in-card-width.webp){ .shot loading=lazy }
![Beschriftungen in den Feldern (Floating) im Layout Stack, dunkel](../assets/screenshots/sign-in-block-floating-fields.webp){ .shot loading=lazy }
![Ein Hintergrundvideo mit dem Logo oben links auf der Seite](../assets/screenshots/sign-in-block-video-top-left-logo.webp){ .shot loading=lazy }

### Schriften

Die acht Schriften kommen mit der Bibliothek (Paket `Coworkee.Theming`, unter der SIL Open Font License; die Lizenzen liegen im Paket unter `Fonts/LICENSES`). Der Auth-Server liefert sie selbst unter `/auth-assets/fonts/{file}` aus, es geht also keine Anfrage an einen Schriftendienst. Das Keycloak-Theme bekommt die Dateien der gewählten Schrift in seine eigenen Ressourcen.

Für eine eigene Schrift kann `FontUrl` auf zwei Orte zeigen:

- **Ein Pfad** wird vom Auth-Server geladen. Das funktioniert daher nur für einen Pfad, den der Auth-Host ausliefert: einen eigenen Endpunkt oder eine Datei seines `wwwroot`, das er nur mit registrierten [Vorlagen](#vorlagen) ausliefert.
- **Eine Adresse auf einer anderen Website** (ein öffentlicher Dateilink, eine Datei der Web-App) ruft der Auth-Server selbst ab und liefert die Schrift unter `/auth-assets/fonts/own/{file}` aus. Der Grund: Browser laden eine Schrift von einem anderen Origin nur, wenn deren Website es erlaubt (CORS), und das tun öffentliche Dateilinks und die Dateien der Web-App nicht. Die Policy braucht so kein `font-src`.

Für das Abrufen einer Schrift gelten diese Regeln:

- Der Auth-Server ruft nur die `FontUrl` eines konfigurierten Designs ab (des Standarddesigns und der benannten), über `https`, höchstens 10 MB und nur eine woff2-, woff-, TrueType- oder OpenType-Datei (an ihren ersten Bytes erkannt).
- Er ruft jede Datei nur einmal gleichzeitig ab; Anfragen, die währenddessen kommen, warten auf diesen Abruf. Nach 15 Sekunden gibt er auf, eine geladene Datei behält er eine Stunde.
- Kann er eine Datei nicht laden, wird die Systemschrift verwendet, mit einer Warnung im Log, und er versucht es nach einer Minute erneut.
- Der Abruf ist eine Anfrage des Auth-Hosts an die Website der Schrift, ein abgeschottetes Netz muss sie also durchlassen.

Die Vorschau eines ungespeicherten Designs lädt eine neue Adresse direkt (deren Origin wird dann für die Vorschau in `font-src` aufgenommen). Dort erscheint die Schrift nur, wenn ihre Website es erlaubt, nach dem Speichern in jedem Fall.

![Die Schriftauswahl des Editors mit den acht Schriften](../assets/screenshots/sign-in-block-fonts.webp){ .shot loading=lazy }

### Sprachauswahl

`LanguageSwitch` bietet die aktivierten Sprachen der App an (Seite [Sprachen](../modules/localization.md)), jede mit ihrem Namen in der eigenen Sprache. Dafür muss der Auth-Host `CoworkeeTextsModule` laden (das Infrastrukturmodul des Templates tut es, siehe [Lokalisierung](../modules/localization.md)); sonst bietet die Auswahl die Sprachen an, für die der Auth-Server Texte hat. Die Liste wird eine Minute zwischengespeichert.

Wer eine Sprache wählt, ruft `GET /Account/Language?culture={culture}&returnUrl={path}` auf. Das setzt das Kultur-Cookie und führt zur Seite zurück. Es akzeptiert nur angebotene Sprachen und kehrt nur zu lokalen Pfaden zurück. Vorlagen zeigen die Auswahl über das Partial `_Brand`.

Die Auswahl ist ein einfacher Link ohne Skript. Sie lädt die Seite neu, ein angefangenes Formular ist in der neuen Sprache also wieder leer. In der Vorschau der Admin-Seite tun ihre Links nichts (sie würden die Sprache des Admins selbst setzen).

![Der Sprach-Globus geöffnet: nur die Sprachen der App](../assets/screenshots/sign-in-language-globe.webp){ .shot loading=lazy }

## Das aktive Design

`ActiveDesign` nennt das Design, das bei jedem Theme erscheint, das kein eigenes nennt. Auf der Seite *Anmeldung* legst du es mit *Aktiv setzen* im Menü eines Designs fest; die Galerie kennzeichnet es mit *Aktiv*. Löschst du das aktive Design, wird die Wahl aufgehoben, und wieder erscheint das Standarddesign. Ohne `ActiveDesign` ändert sich nichts: Themes ohne Design zeigen wie bisher das Standarddesign.

`SignInDesign.For(key)` liefert das Aussehen des Designs `key`, sonst des aktiven Designs, mit den Texten, dem App-Namen und dem Ladebildschirm des Standarddesigns. Solange `ActiveDesign` leer ist, liefert es dasselbe wie bisher.

## Designs je Theme

Die Werte oben sind das **Standarddesign**. `Design:Designs` ergänzt benannte Designs, und ein Theme nennt das, das es verwendet: im Theme-Editor (*Anmeldedesign*, Standard *Standarddesign*) oder in den Optionen des Themes als `SignInDesign` mit dem Schlüssel des Designs.

Ein benanntes Design hat sein eigenes Aussehen (Layout, beide Hintergründe, Seite, die Optionen des Layouts und den Stil der Anbieter-Schaltflächen). Texte, *App-Namen anzeigen* und Ladebildschirm kommen immer vom Standarddesign, ein Hinweis erreicht also alle, egal welches Theme sie nutzen.

```json
"Coworkee": {
  "Auth": {
    "Design": {
      "Layout": "Slide",
      "Designs": [
        { "Key": "frost", "Name": "Frost", "Layout": "Card", "Surface": "Glass", "BackgroundUrl": "/media/sea.mp4" },
        { "Key": "night", "Name": "Nacht", "Layout": "Spotlight", "PageFill": { "Gradient": { "Kind": "Radial", "Stops": [ { "Color": "#845ec2", "Position": 0 }, { "Color": "#1b1035", "Position": 80 } ] } } }
      ]
    }
  }
}
```

```csharp
// ein Theme der App, das das Design "night" zeigt
builder.Services.Configure<ThemingOptions>(o => o.Themes.Add(new AppTheme("Night", "Ocean", new Dictionary<string, string> { ["Primary"] = "#5e35b1" })
{
    Options = new Dictionary<string, object> { [SignInDesign.ThemeOption] = "night" },
}));
```

Eine Anmeldeseite zeigt das erste dieser Designs, das es gibt:

1. das Design, das vom zuletzt in diesem Browser verwendeten Theme genannt wird. Die Web-App merkt sich das angewendete Theme in ihrem Cookie `coworkee-loading` und nennt es in der Autorisierungsanfrage (`coworkee_theme`). Der Auth-Server hält es in seinem eigenen Cookie `coworkee-theme` (HttpOnly, SameSite Lax, ein Jahr) für jede Kontoseite dieses Browsers. Nur ein mitgeliefertes oder veröffentlichtes Theme des System-Mandanten zählt; bei jeder anderen Id oder ohne Id gilt die nächste Regel. Auch Farben, Schrift und Logo dieses Themes werden dann verwendet.
2. das Design, das vom Standard-Theme des System-Mandanten genannt wird
3. das [aktive Design](#das-aktive-design)
4. das Standarddesign; es erscheint auch, wenn ein Theme ein Design nennt, das es nicht mehr gibt, und kein Design aktiv ist

Die Keycloak-Anmeldeseite kann das Theme des Browsers nicht kennen: Sie zeigt das Design, das das Standard-Theme nennt, sonst das aktive Design. Eine bestehende Konfiguration ohne `Designs` sieht genau aus wie bisher, du musst also nichts ändern.

![Die Anmeldeseite von Keycloak mit Schrift, Ecken, Akzent und Karten-Logo des Designs](../assets/screenshots/keycloak-theme-blocks.webp){ .shot loading=lazy }

## Texte

Die Texte ändern nur die Anmeldeseite (`/Account/Login`); die anderen Kontoseiten behalten ihre Überschriften. Sie sind reiner Text: Die Seite kodiert sie, Markup erscheint also so, wie es eingegeben wurde, und kann nichts einschleusen. Ein Zeilenumbruch im Hinweis bleibt erhalten. Die Sprache ist die, die der Auth-Server für die Anfrage wählt (die Sprache des Browsers oder `?ui-culture=de`).

Auch das Keycloak-Login-Theme bekommt die Texte: Sein Skript setzt sie als Text auf die Anmeldeseite von Keycloak, in deren Sprache. Ist der App-Name abgeschaltet, lässt das Theme den Kopftext von Keycloak leer. Ein gespeichertes Design ohne die neuen Werte sieht aus wie bisher.

## Auf der Seite Anmeldung

*Administration > Identität > Anmeldung* (`/cw/admin/sign-in`, Seitenschlüssel `sign-in`) fasst die ganze Anmelde- und Registrierungskonfiguration in Reitern zusammen, mit einer Karte je Thema. Sie ist nur eine weitere Ansicht derselben Quellen: Nichts wird anders gespeichert, und unter *Einstellungen* kannst du weiterhin jeden Wert sehen und ändern:

| Reiter | Bedienelemente | Quelle |
|---|---|---|
| *Methoden* | das Passwort und jeder Anmeldeanbieter mit je einem Schalter, ihre Reihenfolge, *Anmeldeanbieter hinzufügen*, *Bearbeiten*, *Testen* und *Löschen*; *Direkt zum einzigen Anmeldeanbieter*; der Schalter *Passkeys*; ein Hinweis, dass der Stil der Anbieter-Schaltflächen zum Design gehört, mit *Unter Darstellung ändern* (öffnet das aktive Design bei seinem Abschnitt *Schaltflächen der Anmeldeanbieter*; siehe [Anmeldeanbieter](sign-in-providers.md#auf-der-admin-seite)) | Einstellungen `Auth.SignInMethods`, `Auth.SkipToSingleProvider`, `Account.Passkeys.Enabled`; die Anbieter über die API der Anmeldeanbieter |
| *Registrierung* | Schalter für Selbstregistrierung, Aktivierung, E-Mail-Bestätigung und Adresse; die Karte *Namenseingabe* (*Vor- und Nachname* oder *Vollständiger Name*); die Karte *Benutzerfelder* mit *Benutzerfelder bearbeiten*, das die Seite [Benutzerfelder](user-fields.md#die-admin-seite) öffnet; erlaubte E-Mails als Chips; die Dokumente als Liste (Name, Hinweis, Pflicht, erlaubte Dateitypen, größte Datei, Übersetzungen) | die Einstellungen `Account.AllowRegistration`, `Account.RegistrationRequiresActivation`, `Account.RegistrationRequiresEmailConfirmation` und der Teil `Registration` der App-Einstellungen (darunter `NameEntry`) |
| *Sicherheit* | Passwortregeln (Länge und Anzahl verschiedener Zeichen, Ablauf in Tagen, Verlauf als Anzahl von Passwörtern, vier Schalter), Sperre (Versuche, Minuten), Sitzungen (Sitzungen je Benutzer, Verhalten beim Limit), *Weitere Einstellungen* | die Einstellungsgruppen *Anmeldesicherheit* und *Konten* |
| *Captcha* | das Captcha der Anmeldung, der Registrierung und der Formulare anonymer Web-Komponenten (*Keine* oder je ein Anbieter), *Formulare durchlassen, solange das Captcha nicht prüfbar ist*, die Anbieter-Konfigurationen mit Dialog und Test (nur Systemadministratoren), siehe [Captcha](captcha.md) | die Einstellungen `Captcha.SignIn`, `Captcha.Registration`, `Captcha.Widgets`, `Captcha.FailOpen`; die Anbieter über die Captcha-API |
| *Darstellung* | die Galerie *Anmeldedesigns*, darunter der Editor des gewählten Designs mit der Live-Vorschau daneben, beide unten beschrieben | der App-Konfigurationsabschnitt `Coworkee:Auth:Design` |
| *Texte* | *App-Namen anzeigen*; Titel, Untertitel und Hinweis für alle Sprachen und, nach Wahl einer Sprache, für diese Sprache (der Text für alle Sprachen erscheint als Platzhalter); daneben die Live-Vorschau des aktiven Designs | `ShowAppName` und `Texts` desselben Abschnitts |

Eine Speicherleiste speichert alle Reiter. Sie sitzt in der Reiterleiste, die immer sichtbar bleibt, und zeigt *Ungespeicherte Änderungen*, solange etwas vom geladenen Stand abweicht. *Verwerfen* stellt den geladenen Stand wieder her. *Speichern* sendet nur, was sich geändert hat, in derselben Form wie die allgemeinen Seiten:

- die geänderten Einstellungen in einem Aufruf
- die App-Einstellungen mit ersetztem Teil `Registration` und allen übrigen Teilen, so wie sie geladen wurden
- das Design als Ganzes

Schlägt ein Teil fehl, meldet er seinen Fehler und behält seine Änderungen; die anderen werden gespeichert.

Die Seite ordnet die Einstellungen an, die sie kennt. Jede andere Einstellung der beiden Gruppen (eine eigene der App, *Handeln in einer Rolle*) erscheint unter *Weitere Einstellungen* mit einem Bedienelement für ihren Typ (Schalter, Zahl, Auswahl, Text). Das ist die Komponente `SettingField`, die du auch auf Seiten deiner App verwenden kannst. Eine Einstellung, die die App nicht definiert, erscheint nicht.

- Legt der Betreiber den Modus mit `Coworkee:Auth:External:ModeOverride` fest, nennt *Methoden* den festgelegten Modus in einem Hinweis und sperrt die Schalter (setz die Variable auch für die API, die die Einstellungen ausliefert).
- Gesperrte Teile der App-Einstellungen erscheinen schreibgeschützt (*In der Konfiguration festgelegt*), ausgeblendete gar nicht.
- Die Dokumente brauchen einen Dokumentenspeicher (das Files-Modul oder einen eigenen der App). Definiert die App keine Dateiberechtigung, ist die Liste schreibgeschützt und zeigt einen Hinweis.

Die Seite braucht `Settings.Manage`, und das Menü zeigt sie dem System-Mandanten. Andere Mandanten sehen nur den Reiter *Sicherheit* mit ihren eigenen Sitzungseinstellungen und keine App-Konfiguration. Änderungen anderer erscheinen sofort: Eine gespeicherte Einstellung oder ein gespeicherter Konfigurationswert lädt seinen Teil der Seite neu, außer dieser Teil hat ungespeicherte Änderungen. *Administration > Themes* verlinkt auf die Seite.

*Vorschau* in der Leiste über den Reitern funktioniert auf jedem Reiter. Sie öffnet die Anmeldeseite mit dem aktiven Design, wie es gerade ist, gespeichert oder nicht.

Die Galerie *Anmeldedesigns* zeigt das Standarddesign und die benannten als Kacheln. Eine Kachel enthält die Vorschau des Layouts in den Farben des aktuellen Themes (eine [Vorlage](#vorlagen) zeigt ihr eigenes Bild), den Namen, die Chips *Aktiv* und *Vorlage* und die Themes, die das Design zeigen.

Das Menü einer Kachel bietet *Bearbeiten*, *Vorschau*, *Duplizieren*, *Umbenennen* (ein Dialog; der Schlüssel, den Themes speichern, bleibt), *Aktiv setzen* und *Löschen*. *Löschen* fragt vorher nach und nennt die Themes, die das Design verwenden; löschst du das aktive Design, wird die Wahl aufgehoben. *Design hinzufügen* beginnt ein benanntes Design (eine Glaskarte). Der Pfeil daneben bietet *Mit einer Vorlage beginnen*: *Leere Karte* oder eine der registrierten Vorlagen.

Theme-Änderungen anderer erscheinen sofort auf der Seite. Wie jede andere Änderung auf der Seite werden auch deine Änderungen an den Designs erst über die Speicherleiste gespeichert.

![Die Galerie: das Standarddesign, Harbor (aktiv), Dusk und ein Design aus der Vorlage Lighthouse](../assets/screenshots/sign-in-designs-gallery.webp){ .shot loading=lazy }
![Die Galerie im Dunkelmodus](../assets/screenshots/sign-in-designs-gallery-dark.webp){ .shot loading=lazy }
![Design hinzufügen: mit einer leeren Karte oder einer Vorlage beginnen](../assets/screenshots/sign-in-template-picker.webp){ .shot loading=lazy }

Im Editor darunter bearbeitest du das gewählte Design in Abschnitten, die sich öffnen und schließen lassen (auch mehrere zugleich):

- *Layout*: eine Vorschau je mitgeliefertem Layout und je Vorlage, dann die Seite
- *Hintergrund*: Hintergrund 1 mit *Vom Theme*, *Bild oder Video*, *Farbe* und *Verlauf*, das Hintergrundvideo, Abdunklung und Aurora
- *Panel*: Hintergrund 2, Neigung
- *Logo*: eigenes Logo, Position, Logo im Formular und seine Fassung für den Dunkelmodus, Logogröße
- *Karte*: Oberfläche, Ecken, Breite
- *Text und Felder*: die Schrift (*Schrift des Themes*, eine der acht Schriften mit ihrem Namen oder *Eigene Datei…*; die Vorschau zeigt sie in ihrem Schriftbild) und die Feldbeschriftungen
- *Akzentfarbe*
- *Schaltflächen der Anmeldeanbieter*: Inhalt, Farben und Position
- *Sprache*: keine, *Globus mit Menü* oder *Reihe von Links*
- *Ladebildschirm*, nur beim Standarddesign (siehe [Ladebildschirm](../modules/theming.md#ladebildschirm))

Du siehst nur, was das gewählte Layout oder die Vorlage zeigt ([Bausteine des Aussehens](#bausteine-des-aussehens)). Eine Wahl, die das bisherige Aussehen behält (die erste jeder Reihe), speichert nichts.

Mit den Datei-Schaltflächen in den Adressfeldern wählst du aus den Dateien der App, gefiltert nach Art (Bilder, Videos, Schriften). Eine private Datei wird vorher (nach Rückfrage) öffentlich gemacht. Das Feld bekommt ihre absolute öffentliche Adresse, die Auth-Server, Keycloak und Ladebildschirm ohne Anmeldung laden können.

Die Speicherleiste legt die Werte als App-Konfigurationsabschnitt `Coworkee:Auth:Design` ab (Tabelle `cw.ConfigurationEntries`, siehe [App-Konfiguration](../modules/settings.md)). *Standardwerte wiederherstellen* verwirft sie nach Rückfrage, dann gilt wieder die Konfiguration.

![Der Editor mit geöffnetem Abschnitt Text und Felder und der Live-Vorschau daneben](../assets/screenshots/sign-in-design-editor.webp){ .shot loading=lazy }
![Der Editor des Designs Dusk im Dunkelmodus](../assets/screenshots/sign-in-design-editor-dark.webp){ .shot loading=lazy }

Die Live-Vorschau zeigt die echten Kontoseiten des Auth-Servers in einem Frame, mit dem Design, wie es gerade ist. Ab 1280 Pixel Breite steht sie neben dem Editor, auf kleineren Bildschirmen darunter, wo du sie mit *Vorschau zeigen* öffnest. Wählen kannst du:

- die Seite: *Anmelden*, *Registrieren* (gekennzeichnet, wenn die Selbstregistrierung aus ist; die Seite erscheint trotzdem), *Passwort vergessen* oder *Nur Anmeldeanbieter*
- die Größe: *Desktop* oder *Telefon* (390 × 780 Pixel)
- den Farbmodus: *Wie eingestellt*, *Hell* oder *Dunkel*

*Groß öffnen* zeigt dieselbe Seite in einem Vollbild-Dialog. Eine Änderung erreicht den Frame nach einer Pause von 400 Millisekunden, er lädt beim Tippen also nicht bei jeder Taste neu. Ein benanntes Design erscheint mit den Texten des Standarddesigns.

Der Frame lädt `/bff/sign-in-preview?design={json}&page={register|forgot|external}&mode={light|dark}` und wird von dort an `/Account/Preview` des Auth-Servers weitergeleitet (`/Account/Preview/Register`, `/Account/Preview/ForgotPassword`). Diese Adresse rendert die Seite mit dem übergebenen Design nach denselben Prüfungen wie bei einem gespeicherten. Die Vorschau der Registrierung zeigt den ersten Schritt auch bei geschlossener Registrierung, und das Absenden eines Vorschauformulars ergibt ein 404.

Die Adresse antwortet nur auf ein `GET`, das der Browser als Laden eines Frames kennzeichnet (`Sec-Fetch-Dest: iframe`), und nur die Origins registrierter Clients dürfen sie einbetten (`frame-ancestors`). Ein Link oder eine andere Seite kann deshalb kein untergeschobenes Design unter der Adresse des Auth-Servers zeigen. Der Frame läuft ohne Formulare (`sandbox`), dort meldet sich niemand an, und die Sitzung des Administrators bleibt unberührt. Für die Vorschau erlaubt die Policy der Web-App den Origin des Auth-Servers in `frame-src`.

Läuft die Anmeldung über Keycloak, zeigt die Vorschau trotzdem die Seite des Coworkee-Auth-Servers, die es in Keycloak nicht gibt. In diesem Fall übernimmt die Keycloak-Karte das Design.

![Die Live-Vorschau auf Telefon gestellt](../assets/screenshots/sign-in-design-editor-phone.webp){ .shot loading=lazy }

Die Karte sehen Administratoren des System-Mandanten, die Einstellungen verwalten dürfen (`Settings.Manage`), denn der Abschnitt gilt für alle Mandanten. Für alle anderen und solange `AllowDesignChanges` aus ist, bleibt sie verborgen.

**Wie schnell der Auth-Server folgt.** Der Auth-Server liest das Design bei jeder Anfrage aus seiner Konfiguration. Eine Änderung sieht er, sobald seine Datenbank-Konfigurationsquelle neu lädt: `AddCoworkeeDatabaseConfiguration` prüft standardmäßig alle 15 Sekunden (der Auth-Host des Templates fügt sie hinzu). Ein Host im selben Prozess wie die API sieht die Änderung sofort. Farben, Schrift, Logo und der Designschlüssel der Themes, die die Seiten zeigen dürfen, werden eine Minute zwischengespeichert.

Die Karte steuerst du mit den Client-Optionen:

```csharp
builder.Services.AddCoworkeeClient(baseAddress, options =>
{
    options.AllowSignInDesign = false;        // blendet die Karte aus
    options.SignInLayouts.Add("Ribbon");      // bietet ein eigenes Layout an
});
```

Dein eigenes Layout bekommt eine allgemeine Vorschau mit seinem Namen. Wurde ein Theme noch mit dem früheren Wert je Theme gespeichert (`SignIn` in den Theme-Optionen), wird dieser Wert ignoriert; gib dem Theme stattdessen ein benanntes Design.

## Eigene Designs

Die Layouts sind Razor-Layouts neben den Seiten der Bibliothek: `Pages/_DesignCard.cshtml`, `Pages/_DesignSplit.cshtml`, `Pages/_DesignSlide.cshtml`, `Pages/_DesignSpotlight.cshtml`, `Pages/_DesignPoster.cshtml`, `Pages/_DesignStack.cshtml` und `Pages/_DesignMinimal.cshtml`, alle innerhalb von `Pages/_Layout.cshtml`, das Kopf, Theme-Variablen, Stylesheet und Skript rendert. Wie bei jeder Razor-Klassenbibliothek hat eine View des Auth-Hosts unter demselben Pfad Vorrang:

- **Eigenes Layout**: Leg `Pages/_DesignRibbon.cshtml` im Auth-Host an und setz `Design:Layout` auf `Ribbon` (oder wähl es auf der Seite *Anmeldung*).
- **Ein mitgeliefertes ersetzen**: Leg `Pages/_DesignCard.cshtml` im Auth-Host an.
- **Eigene Registrierungsschritte**: `Pages/Account/_RegisterAccount.cshtml` und `_RegisterProfile.cshtml` im Auth-Host ersetzen die Schritte; sie rendern die [Benutzerfelder](user-fields.md) ihres Schritts mit dem Partial `_UserFields` (`await Html.RenderPartialAsync("_UserFields", new UserFieldsView(Model, Model.FieldsOn(RegistrationSteps.Profile), true))`), das die eingebauten Felder mit dem bisherigen Markup schreibt und danach die Felder der App.
- **Alles ersetzen**: Leg `Pages/_Layout.cshtml` an; dann bist du auch für Stylesheet und Skript zuständig. Für die View Transitions zwischen den Kontoseiten übernimm zwei Dinge aus dem `_Layout.cshtml` der Bibliothek:
    - das Inline-Opt-in `<style>@@view-transition { navigation: auto; }</style>` im `<head>` (in `auth.css` kam es für Chromium zu spät, das die Transition dann mit einem Fehler übersprang)
    - `data-account="@Url.Content("~/Account/")"` an `<body>` (`auth.js` überspringt die Transition in jede andere Seite des Servers, etwa die form_post-Antwort, die die Anmeldung an die App weiterreicht)

```cshtml
@* Pages/_DesignRibbon.cshtml im Auth-Host *@
@addTagHelper *, Microsoft.AspNetCore.Mvc.TagHelpers
@inject Coworkee.AuthServer.AuthBrandingProvider Branding
@{
  Layout = "_Layout";
  ViewData["Design"] = "Ribbon";
  var brand = await Branding.GetAsync(Context.RequestAborted);
}
<div class="ribbon">
  <main class="panel">
    <partial name="_Brand" model="brand" />
    @RenderBody()
  </main>
</div>
<style>
  body.layout-ribbon { display: grid; place-items: center; background: radial-gradient(circle at top, var(--signal), var(--paper) 60%); }
  .ribbon .panel { padding: 40px; background: var(--surface); border-radius: calc(var(--radius) * 3); }
</style>
```

`AuthBranding` enthält App-Namen, Logo, das CSS des Themes und das aufgelöste `Design`; das Partial `_Media` rendert dessen Bild oder Video. Das Page Model ist `ViewContext.ViewData.Model` (`LoginModel`, `RegisterModel`, ...), so kann ein Layout die Seiten unterscheiden.

Schreibst du eine eigene `Pages/Account/Login.cshtml`, render die Schaltflächen der Anmeldeanbieter wie die Seite der Bibliothek mit dem Partial `_Providers` in ihrem Formular: `<partial name="_Providers" model="Coworkee.AuthServer.ProviderButtonsModel.For(Model.OfferedProviders, design, (text, name) => T(text, name))" />`. Dabei ist `design` `(await BrandingProvider.GetAsync(HttpContext.RequestAborted)).Design`. Wie die Seite der Bibliothek braucht deine `@using static Coworkee.AuthServer.AuthTexts` (für `T`; die `Pages/_ViewImports.cshtml` der Bibliothek bringt es mit) und `@inject Coworkee.AuthServer.AuthBrandingProvider BrandingProvider`. Die Schaltflächen richten sich nach `ProviderButtons` und `ProviderButtonColors`.

Das Stylesheet definiert diese Variablen, die das Theme füllt: `--paper`, `--surface`, `--ink`, `--ink-2`, `--rule`, `--signal`, `--on-signal`, `--accent`, `--tertiary`, `--error`, `--success`, `--radius` und `--font`. `_Layout.cshtml` ergänzt die Füllungen als `--page-fill` und `--panel-fill` an `<body>` (mit den Klassen `has-background`, `page-dark`/`page-light`, `panel-dark`/`panel-light`), und `AuthBranding.Options` sagt dir, was das Layout zeigt. Die Content-Security-Policy erlaubt Inline-Styles, Skripte aber nur vom Auth-Server selbst.

## Vorlagen

Eine Vorlage ist ein eigenes Layout, das die Admin-Seite wie ein mitgeliefertes anbietet, mit Namen, Bild und den Bausteinen, die es unterstützt. Du registrierst sie in einem Modul, das sowohl der Auth-Server als auch die API lädt (dem Infrastrukturmodul einer App aus dem Template):

```csharp
// MyApp.Infrastructure/MyAppInfrastructureModule.cs
services.AddSignInTemplate(
    name: "Harbor",                                   // das Layout des Designs, die View Pages/_DesignHarbor.cshtml
    displayName: "Harbor",
    description: "Das Formular auf einem Segel über dem Hafenfoto.",
    thumbnail: "/harbor/thumbnail.png",               // ein Pfad auf dem Auth-Server oder eine https-Adresse
    baseLayout: SignInLayouts.Card,                   // was Keycloak und die Admin-Kacheln zeigen; eine fehlende View zeigt das Standardlayout
    supports: SignInBlockSets.WithBrand);             // der Standard; oder z. B. SignInBlocks.Font | SignInBlocks.CardLogo
```

Die View liegt im Auth-Host unter `Pages/_DesignHarbor.cshtml`. Leg ihre Styles und Bilder in das `wwwroot` des Auth-Hosts. Der Auth-Server liefert diesen Ordner nur aus (`UseStaticFiles`), solange mindestens eine Vorlage registriert ist; eine App ohne Vorlagen liefert keine statischen Dateien aus.

Die View rendert im gemeinsamen Rahmen `_Layout` (Seitenhintergrund, Video, Aurora, Schriften, Ecken, Akzent, Feldstil, Anbieter-Schaltflächen). Setz das Partial `_Brand` dorthin, wo das Logo hingehört; es rendert Logo, Logo im Formular und Sprachauswahl so, wie das Design sie festlegt:

```cshtml
@* Pages/_DesignHarbor.cshtml im Auth-Host *@
@addTagHelper *, Microsoft.AspNetCore.Mvc.TagHelpers
@inject Coworkee.AuthServer.AuthBrandingProvider BrandingProvider
@{
  Layout = "_Layout";
  ViewData["Design"] = "Harbor";
  var brand = await BrandingProvider.GetAsync(Context.RequestAborted);
}
<link rel="stylesheet" href="/harbor/harbor.css" />
<div class="harbor">
  <main class="harbor-sail panel">
    <partial name="_Brand" model="brand" />
    @RenderBody()
  </main>
  <p class="harbor-caption">@brand.AppName</p>
</div>
```

```css
/* wwwroot/harbor/harbor.css */
body.layout-harbor { display: grid; place-items: center; min-height: 100vh; }
.harbor { display: grid; gap: 16px; justify-items: center; }
.harbor-sail { width: min(420px, 92vw); padding: 36px 32px; background: var(--surface); border-radius: calc(var(--radius) * 3) calc(var(--radius) * 3) calc(var(--radius) * 3) 0; }
.harbor-caption { color: var(--ink-2); font: 600 0.85rem/1 var(--font); letter-spacing: 0.2em; text-transform: uppercase; }
```

Das passiert mit einer registrierten Vorlage:

- Die Admin-Seite führt die Vorlage mit ihrem Bild, dem Chip *Vorlage* und ihrer Beschreibung auf. Der Editor zeigt nur die Bausteine in `supports` (Standard `SignInBlockSets.WithBrand`: die gemeinsamen plus Logo im Formular und Sprachauswahl), und auch die Seiten zeigen nur diese. Hat ein Design noch einen Wert für einen anderen Baustein, verwenden ihn weder die Seite noch das Keycloak-Theme.
- `GET /api/v1/themes/sign-in-templates` liefert die Vorlagen (`SignInTemplateDto`: `Name`, `DisplayName`, `Description`, `ThumbnailUrl`, `BaseLayout`, `Supports` als Liste von Bausteinnamen wie `["Font","CardLogo"]`); es braucht `Settings.Manage` und ergänzt einen Bildpfad mit der öffentlichen Adresse des Auth-Servers zu einer absoluten Adresse.
- Mit einer fehlerhaften Registrierung startet die App nicht. Fehlerhaft ist ein Name, der nicht aus Buchstaben und Ziffern mit einem Buchstaben vorn besteht (höchstens 41), der Name eines mitgelieferten oder früheren Layouts, ein doppelter Name, ein unbekanntes Basislayout oder ein Bild, das weder Pfad noch `https`-Adresse ist.
- Hat eine registrierte Vorlage keine View, steht beim Start des Auth-Servers eine Warnung im Log, und ihre Seiten nutzen das Standardlayout.
- Nennt ein Design eine Vorlage, die die App nicht mehr registriert, erscheint das Standardlayout. Die Admin-Seite markiert seine Kachel mit *Vorlage fehlt* und sagt es im Abschnitt *Layout* des Editors.
- Die Keycloak-Anmeldeseite kennt keine Vorlagen: Sie bekommt das `BaseLayout` der Vorlage mit den Bausteinen des Designs, die die Vorlage unterstützt.
