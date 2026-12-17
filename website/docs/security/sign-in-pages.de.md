# Anmeldeseiten und Designs

Die Kontoseiten des Auth-Servers (Anmeldung, Registrierung, Bestätigung in zwei Schritten, vergessenes und neues Passwort, Zustimmung, Abmeldung, der App-Starter und die Sicherheitsseiten des Kontos) folgen dem Theme der App: Das zuletzt im Browser verwendete Theme, sonst das Standard-Theme des System-Mandanten, liefert die Farben für hellen und dunklen Modus, die Schrift, den Eckenradius, das Logo und das Anmeldedesign, das es nennt (siehe [Designs je Theme](#designs-je-theme)); die Konfiguration liefert den App-Namen. Die Einstellung des Farbmodus (`Theme.Mode`: System, hell oder dunkel, die des Benutzers oder der Installation) gilt ebenfalls.

## Layouts

Sieben Layouts kommen mit der Bibliothek, jedes mit eigenem Aussehen:

| Layout | Aussehen |
|---|---|
| `Card` | eine zentrierte Karte. *Oberfläche* `Glass` macht sie zu Milchglas (durchscheinend, unscharf, feiner Rand und Schatten; ohne Hintergrund über einem sanften Verlauf aus Primär- und Tertiärfarbe des Themes; Browser ohne `backdrop-filter` zeigen die normale Fläche). *Animation* `Aurora` lässt weiche Farbfelder in den Farben der Seitenfüllung (sonst Primär-, Sekundär- und Tertiärfarbe des Themes) dahinter wandern. |
| `Split` | ganze Seite: Bild, Video oder Füllung auf einer Seite, das Formular auf der anderen |
| `Slide` (Standard) | eine Karte mit farbigem Feld neben dem Formular. Auf der Anmeldeseite lädt das Feld zur Registrierung ein (wenn sie erlaubt ist); auf der Registrierungsseite wechselt es auf die andere Seite und führt zurück zur Anmeldung. Browser mit dokumentübergreifenden View Transitions animieren den Wechsel. |
| `Spotlight` | der Seitenhintergrund füllt den ganzen Bildschirm, der App-Name steht groß darauf, und das Formular schwebt in einem Panel voller Höhe am linken oder rechten Rand (24 px Abstand, abgerundet, deckend oder Glas), das hereingleitet. Auf Telefonen wird das Panel zum Bottom Sheet unter dem offenen Hintergrund. |
| `Poster` | zwei Spalten ohne Karte: Die Posterseite trägt den App-Namen in riesigen Buchstaben, Titel und Untertitel der Anmeldeseite aus dem Standarddesign als Claim und auf Wunsch ein Bild oder Video; die Formularseite bleibt ruhig mit Linien-Eingabefeldern und runden Knöpfen. |
| `Stack` | die Formularkarte vor zwei geneigten Karten (die zweite versetzt), die die Panel-Füllung oder das Bild zeigen; zwischen Anmeldung und Registrierung dreht sich der Stapel (View Transition) und die Karten neigen sich zur anderen Seite. *Neigung* setzt den Winkel, 0 bis 12 Grad (Standard 6). |
| `Minimal` | keine Karte, kein Rand: ein großes Logo (*Logogröße* klein, mittel oder groß) und das Formular direkt auf dem Seitenhintergrund; über einem Bild oder Video bekommt das Formular einen sanften Milchglas-Untergrund, damit es lesbar bleibt. |

Alle sieben funktionieren im hellen und dunklen Modus, mit Registrierung, Passkeys, Anmeldeanbietern, den Texten und ohne App-Namen. Auf Telefonen füllen `Card` und `Slide` den Bildschirm wie eine App; eine Karte über einem Hintergrund, mit Glas oder Aurora schwebt weiter mit kleinem Rand, denn der Hintergrund ist der Sinn der Sache. Alle Einblend-Animationen, die wandernden Felder, die verlaufenden Füllungen und das Drehen entfallen, wenn das System reduzierte Bewegung verlangt.

Die Seiten funktionieren ohne Skript. Ein kleines Skript ergänzt, was ein Browser allein nicht kann: einen Knopf, der das Passwort zeigt, einen Hinweis bei aktiver Feststelltaste, ein Abzeichen *Zuletzt verwendet* an der zuletzt gewählten Anmeldeart (nur wenn es Anmeldeanbieter gibt) und ein einziges Absenden je Formular. Passkeys brauchen ein zweites kleines Skript, `passkey.js`; ohne es bleibt ihr Button verborgen (siehe [Passkeys](passkeys.md)). Animationen entfallen und Videos stehen still, wenn das System reduzierte Bewegung verlangt.

### Optionen je Layout

Jedes Layout zeigt nur die Optionen, die für es Sinn ergeben, gleich in der Admin-Karte, im Studio und hier (`SignInLayoutOptions.For(layout)` in `Coworkee.Contracts.Theming`):

| Layout | Hintergrund 1 | Hintergrund 2 | Seite | Oberfläche | Animation | Abdunkeln | Neigung | Logogröße |
|---|---|---|---|---|---|---|---|---|
| `Card` | Seitenhintergrund | - | - | ja | ja | ja | - | - |
| `Split` | Formularseite | Medienseite | Seite des Bildes | - | - | - | - | - |
| `Slide` | Seitenhintergrund | Panel | Seite des Panels | - | - | ja | - | - |
| `Spotlight` | Seitenhintergrund | - | Seite des Panels | ja | ja | ja | - | - |
| `Poster` | Formularseite | Poster | Seite des Plakats | - | - | - | - | - |
| `Stack` | Seitenhintergrund | Karten dahinter | - | - | ja | ja | ja | - |
| `Minimal` | Seitenhintergrund | - | - | - | ja | ja | - | ja |
| eigenes Layout | Seitenhintergrund | Panel | Seite des Bildes | ja | ja | ja | - | - |

Die Seiten lassen weg, was ein Layout nicht zeigt; ein für ein anderes Layout gespeicherter Wert schadet also nicht.

### Hintergründe: Dateien, Farben und Verläufe

Jeder Hintergrund ist eines von vier Dingen: der des Themes (nichts gesetzt), ein Bild oder Video (Hintergrund 1: `BackgroundUrl`, Hintergrund 2: `MediaUrl`), eine Farbe oder ein Verlauf (`PageFill`, `PanelFill`, gelten, wenn die Datei desselben Hintergrunds leer ist). Eine Füllung ist entweder `Color` oder `Gradient`:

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
- Bis zu 8 Farbpunkte mit `Position` 0 bis 100.
- Farben: `#rgb`, `#rrggbb`, `#rrggbbaa`, `rgb()`, `rgba()`, `hsl()` oder `hsla()` nur mit Zahlen, oder eine Theme-Farbe `primary`, `secondary`, `tertiary`, `background` oder `surface`, die dem Theme folgt (hell, dunkel, ein anderes Theme).

Füllungen landen in den Styles der Seite, deshalb bauen Auth-Server, Vorschau und Keycloak-Theme sie nur aus geprüften Teilen neu zusammen (`SignInFills`): Jede andere Farbe fällt weg, Zahlen werden begrenzt, überzählige Farbpunkte ignoriert, ein Verlauf mit nur einem gültigen Punkt wird zu dieser Farbe. Text direkt auf einer Füllung (das minimale Formular, die Formularseite des Posters, der Schriftzug von Spotlight, Panels) wird hell oder dunkel je nach Helligkeit der Füllfarben.

Auf der Seite *Anmeldung* hat jeder Hintergrund eine segmentierte Auswahl *Vom Theme*, *Bild oder Video*, *Farbe* und *Verlauf*. Die Verlaufssteuerung zeigt eine große Live-Vorschau und die Farbpunkte als Griffe auf einer Leiste: Ein Klick auf die Leiste fügt einen Punkt mit der Farbe an dieser Stelle hinzu, ein Griff lässt sich ziehen (oder mit den Pfeiltasten bewegen, Umschalt für Zehnerschritte), *Entf* löscht ihn (zwei bleiben); der gewählte Punkt hat ein Farbfeld, die Theme-Farben und seine Position; Art, Winkel (mit Drehanzeige), *Animiert* und einige Vorlagen ergänzen sie.

**Frühere Layouts Glass und Aurora.** Sie sind jetzt Optionen von `Card`: Ein gespeichertes Design mit `Layout` `Glass` gilt als `Card` mit `Surface` `Glass` (sein Bild oder Video wird zum Seitenhintergrund, wenn es keinen hat), `Aurora` als `Card` mit `Animation` `Aurora`; Auth-Server, Vorschau, Keycloak-Theme und Admin-Karte lesen es so, und Speichern der Seite legt die neue Form ab. Die Konstanten `SignInLayouts.Glass` und `SignInLayouts.Aurora` bleiben, als veraltet markiert. Eine eigene Ansicht `Pages/_DesignGlass.cshtml` oder `_DesignAurora.cshtml` des Auth-Hosts gewinnt weiterhin.

**Seitenhintergrund.** Unabhängig von Hintergrund 2 legt `Design:BackgroundUrl` (oder `PageFill`) ein Bild, Video oder eine Füllung hinter die ganze Seite (füllend, fest beim Scrollen), auf Wunsch abgedunkelt mit `Design:BackgroundDim`, wo das Layout es anbietet. `Card`, `Slide`, `Stack` und `Spotlight` zeigen ihn um ihr Formular herum; `Split` und `Poster` zeigen ihn hinter der Formularseite (`Split` legt das Formular dann auf eine eigene Karte, damit es lesbar bleibt). Auf Telefonen füllen `Card` und `Slide` ohne Hintergrund den Bildschirm. Eigene Layouts bekommen ihn ebenfalls, denn `_Layout.cshtml` rendert ihn. Ohne den Wert sehen die Seiten aus wie bisher.

## Konfiguration

Das Design gilt für die ganze Installation, außer ein Theme nennt eines der benannten Designs (siehe [Designs je Theme](#designs-je-theme)). Die Konfiguration legt den Ausgangspunkt fest:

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
| `Design:Layout` | `Card`, `Split`, `Slide`, `Spotlight`, `Poster`, `Stack`, `Minimal` oder der Name eines eigenen Layouts; unbekannte Namen fallen auf `Slide` zurück, die früheren `Glass` und `Aurora` gelten als `Card` (siehe oben) |
| `Design:MediaUrl` | ein Bild, bei `.mp4`, `.webm`, `.ogg`, `.ogv` und `.mov` ein Video; ein Pfad auf dem Auth-Server oder eine `http(s)`-Adresse, deren Origin in `img-src` und `media-src` der Content Security Policy aufgenommen wird |
| `Design:MediaSide` | `Left` oder `Right`: die Bildseite von `Split` und die Posterseite von `Poster` (Standard links), die Panelseite von `Slide` und `Spotlight` (Standard rechts); bei `Slide` liegt das Feld auf der Registrierungsseite auf der anderen Seite |
| `Design:BackgroundUrl` | ein Bild oder Video hinter der ganzen Seite in jedem Layout, mit denselben Regeln wie `MediaUrl` (Pfad oder `http(s)`-Adresse, deren Origin in die Policy kommt); leer behält den Hintergrund des Themes |
| `Design:BackgroundDim` | dunkelt Hintergrund 1 ab, `0` bis `90` Prozent (Standard `0`), in den Layouts, die es anbieten |
| `Design:PageFill`, `Design:PanelFill` | Hintergrund 1 und 2 als Farbe oder Verlauf, gelten, wenn `BackgroundUrl` bzw. `MediaUrl` leer ist; siehe [Hintergründe](#hintergrunde-dateien-farben-und-verlaufe) |
| `Design:Surface` | `Solid` (Standard) oder `Glass` für `Card` und `Spotlight` |
| `Design:Animation` | `None` (Standard) oder `Aurora`: wandernde Farbfelder hinter dem Formular |
| `Design:Tilt` | Neigung der Karten hinter dem Formular bei `Stack`, `0` bis `12` Grad (Standard `6`) |
| `Design:LogoSize` | `Small`, `Medium` (Standard) oder `Large` bei `Minimal` |
| `Design:ProviderButtons`, `Design:ProviderButtonColors` | was die Buttons der [Anmeldeanbieter](sign-in-providers.md#buttons) zeigen (`IconAndText`, `IconOnly`, `Text`) und wie sie gefärbt sind (`Neutral`, `Brand`); leer behält die Text-Buttons von vorher |
| `Design:LoadingScreen` | Hintergrund des [Ladebildschirms](../modules/theming.md#ladebildschirm) der App: `Animated`, `SignInMedia` (das Bild oder Video oben) oder `Plain` |
| `Design:ShowAppName` | `true` (Standard) zeigt den App-Namen neben dem Logo und auf der Medienfläche von `Split` und `Slide`; `false` lässt das Logo allein stehen |
| `Design:Texts:Title`, `Subtitle`, `Notice` | eigene Überschrift, eine Zeile darunter und ein Hinweis über dem Formular der Anmeldeseite, für jede Sprache; leer behält die eingebaute Überschrift *Anmelden* und zeigt weder Zeile noch Hinweis |
| `Design:Texts:Titles`, `Subtitles`, `Notices` | dasselbe je Sprache (`"de"`, `"de-AT"`): die Sprache des Besuchers (`de-AT`, dann `de`) geht dem Text für jede Sprache vor |
| `Design:BackgroundVideoUrl`, `FieldStyle`, `Font`, `FontUrl`, `Corners`, `LogoUrl`, `CardLogoUrl`, `CardLogoDarkUrl`, `LogoPlacement`, `Accent`, `LanguageSwitch`, `ProviderPlacement` | die Bausteine des Aussehens, siehe [Bausteine des Aussehens](#bausteine-des-aussehens); leer behält das bisherige Aussehen |
| `Design:Designs` | weitere, benannte Designs, die Themes wählen können: jedes mit `Key`, `Name` und den Werten des Aussehens `Layout`, `MediaUrl`, `MediaSide`, `BackgroundUrl`, `BackgroundDim`, `PageFill`, `PanelFill`, `Surface`, `Animation`, `Tilt`, `LogoSize`, `ProviderButtons`, `ProviderButtonColors`, `CardWidth` und den Bausteinen; siehe [Designs je Theme](#designs-je-theme) |
| `Design:ActiveDesign` | der `Key` des benannten Designs, das jedes Theme zeigt, das keins nennt; leer ist das Standarddesign, ein Schlüssel, den es nicht mehr gibt, ebenso; siehe [Das aktive Design](#das-aktive-design) |
| `AllowDesignChanges` | `true` (Standard) lässt Administratoren das Design auf der Seite *Anmeldung* ändern; `false` behält die Konfiguration. Setz es für den Dienst, der die API hostet: Dort wird die Änderung gespeichert. |

Der Aspire-AppHost setzt dieselben Werte mit `options.SignIn` und liefert einen Pfad zum Medium von der Web-App aus, siehe [Aspire-AppHost](../hosting/aspire.md).

## Bausteine des Aussehens

Neben Layout und Hintergründen hat ein Design diese Bausteine. Jeder ist standardmäßig leer, und leer behält das Aussehen, das die Seiten vor dem Baustein hatten; ein gespeichertes Design ohne sie sieht aus wie bisher.

| Baustein | Werte | Leer | Keycloak-Anmeldeseite |
|---|---|---|---|
| `BackgroundVideoUrl` | ein Video (`.mp4`, `.webm`, `.ogg`): ein Pfad oder eine `http(s)`-Adresse; es läuft stumm und in Schleife über Hintergrund 1, dessen Bild sein erstes Bild ist (Poster); Besucher, die weniger Bewegung wünschen (`prefers-reduced-motion`), sehen nur das Bild, und ihr Browser lädt das Video nicht | kein Video | ja |
| `FieldStyle` | `Stacked` (Beschriftung über dem Feld), `Floating` (klein oben im Feld), `Inline` (eine Spalte links vom Feld, gefüllte Felder ohne Rahmen; auf kleinen Bildschirmen einspaltig) | über dem Feld | nein |
| `Font` | `Inter`, `Montserrat`, `Roboto`, `Open Sans`, `Lato`, `Poppins`, `Source Sans 3`, `Nunito`; die Dateien kommen mit den Seiten, siehe [Schriften](#schriften) | die Schrift des Themes | ja |
| `FontUrl` | eine eigene Schriftdatei (`.woff2`, `.woff`, `.ttf`, `.otf`), Pfad oder `https`-Adresse; sie geht `Font` vor | keine | nein, Keycloak behält `Font` |
| `Corners` | `Round` (Radius des Themes), `Soft` (4 Pixel), `Square` (keiner), für Karten, Felder und Schaltflächen | Radius des Themes | ja |
| `LogoUrl` | das eigene Logo des Designs statt dem des Themes, nur auf den Kontoseiten | Logo des Themes | ja |
| `CardLogoUrl` | ein zweites Logo oder ein Schriftzug im Formular, über dem Titel | keins | ja |
| `CardLogoDarkUrl` | das Karten-Logo im Dunkelmodus, für ein Karten-Logo, das dort zu dunkel ist (Admin: *Karten-Logo für den Dunkelmodus*, angeboten, sobald es ein Karten-Logo gibt) | das Karten-Logo in beiden Modi | ja |
| `LogoPlacement` | `Card` (über dem Formular) oder `PageTopLeft` (oben links auf der Seite, außerhalb des Formulars) | über dem Formular | nein |
| `Accent` | eine Farbe `#rrggbb` für Schaltflächen und Links im hellen und dunklen Modus statt der Primärfarbe des Themes; der Text darauf wird weiß oder schwarz, je nachdem, was den höheren Kontrast hat. Links und Text in der Akzentfarbe bekommen im Dunkelmodus einen helleren Wert, wenn der Akzent dort zu dunkel ist (mit Weiß gemischt, bis er 4,5:1 gegen eine dunkle Karte erreicht, `SignInAccent.ReadableOnDark`); Schaltflächen behalten den Akzent als Fläche | Farben des Themes | ja |
| `LanguageSwitch` | `Hidden`, `Globe` (ein Globus, der die Liste öffnet) oder `List` (eine Reihe von Links), siehe [Sprachauswahl](#sprachauswahl) | keine Auswahl | nein |
| `ProviderPlacement` | `Above` oder `Below` dem Passwortformular; darunter steht zuerst die Zeile *Oder anmelden mit* | über dem Passwortformular | nein |
| `CardWidth` | Breite der Karte mit dem Formular in Pixeln, `360` bis `760` (begrenzt), z. B. `520` für Beschriftungen neben den Feldern; die Seite bekommt sie als CSS-Variable `--card-width`, die die mitgelieferten Layouts für die Karte, den Stapel, das Spotlight-Panel und die Formularspalte verwenden. Schmale Bildschirme und die breiten Seiten (760 Pixel) bleiben, wie sie sind; eine eigene Vorlage nutzt die Variable, wo sie will | Breite des Layouts (420 Pixel; Stack 440, Spotlight 480, Minimal 380) | nein |

Der Auth-Server prüft jeden Baustein wie ein gespeichertes Design, bevor er ihn rendert: Ein unbekannter Wert fällt weg, eine Adresse muss ein Pfad oder eine `http(s)`-Adresse sein (eine fremde Origin kommt in die Content Security Policy), eine Schriftdatei ein Pfad oder eine `https`-Adresse, ein Akzent muss `#rrggbb` sein.

![Karten-Logo für den Dunkelmodus im Abschnitt Logo des Editors](../assets/screenshots/sign-in-card-logo-dark.webp){ .shot loading=lazy }
![Dunkelmodus mit dem Akzent #002c61: die Links bleiben lesbar, das Karten-Logo wechselt zu seiner Datei für den Dunkelmodus](../assets/screenshots/sign-in-dark-accent.webp){ .shot loading=lazy }

Nicht jedes Layout und nicht jede [Vorlage](#vorlagen) zeigt jeden Baustein: Der Editor auf der Admin-Seite zeigt nur, was das gewählte Layout nutzt (`SignInBlockSets.For(layout, templates)`, eine Menge von `SignInBlocks`). Gemeinsam haben die mitgelieferten Layouts Seitenhintergrund, Video, beide Logos, Schrift, Ecken, Feldstil, Akzent, Sprachauswahl und die Anbieter-Schaltflächen; Panel, Oberfläche, Animation, Abdunklung, Neigung und Logogröße folgen dem Layout wie unter [Optionen je Layout](#optionen-je-layout).

![Beschriftungen neben den Feldern (Inline) im Layout Slide, Schrift Source Sans 3](../assets/screenshots/sign-in-block-inline-fields.webp){ .shot loading=lazy }

![Eine 520 Pixel breite Karte (CardWidth) mit Beschriftungen neben den Feldern, Layout Card, Schrift Poppins](../assets/screenshots/sign-in-card-width-page.webp){ .shot loading=lazy }

![Die Breite der Karte im Abschnitt Karte des Editors](../assets/screenshots/sign-in-card-width.webp){ .shot loading=lazy }
![Beschriftungen in den Feldern (Floating) im Layout Stack, dunkel](../assets/screenshots/sign-in-block-floating-fields.webp){ .shot loading=lazy }
![Ein Hintergrundvideo mit dem Logo oben links auf der Seite](../assets/screenshots/sign-in-block-video-top-left-logo.webp){ .shot loading=lazy }

### Schriften

Die acht Schriften kommen mit der Bibliothek (Paket `Coworkee.Theming`, unter der SIL Open Font License; die Lizenzen liegen im Paket unter `Fonts/LICENSES`). Der Auth-Server liefert sie selbst unter `/auth-assets/fonts/{file}` aus, es geht also keine Anfrage an einen Schriftendienst; das Keycloak-Theme bekommt die Dateien der gewählten Schrift in seine eigenen Ressourcen. Eine eigene `FontUrl`, die ein Pfad ist, lädt vom Auth-Server, funktioniert also nur für einen Pfad, den der Auth-Host ausliefert (ein eigener Endpunkt oder eine Datei seines `wwwroot`, das er nur mit registrierten [Vorlagen](#vorlagen) ausliefert). Eine auf einer anderen Site (ein öffentlicher Dateilink, eine Datei der Web-App) holt der Auth-Server selbst und liefert sie unter `/auth-assets/fonts/own/{file}` aus, denn Browser laden eine Schrift einer anderen Origin nur, wenn deren Site es erlaubt (CORS), und das tun öffentliche Dateilinks und die Dateien der Web-App nicht; die Policy braucht so kein `font-src`. Er holt nur die `FontUrl` eines konfigurierten Designs (des Standarddesigns und der benannten), über `https`, höchstens 10 MB und nur eine woff2-, woff-, TrueType- oder OpenType-Datei (an ihren ersten Bytes erkannt); er holt jede Datei nur einmal zugleich (Anfragen, die währenddessen kommen, warten auf diesen Abruf), gibt nach 15 Sekunden auf, behält die Datei eine Stunde, und eine Datei, die er nicht laden kann, lässt die Systemschrift (mit einer Warnung im Log) und wird nach einer Minute erneut versucht. Der Abruf ist eine Anfrage des Auth-Hosts an die Site der Schrift: Ein abgeschottetes Netz muss sie durchlassen. Die Vorschau eines ungespeicherten Designs lädt eine neue Adresse direkt (deren Origin kommt dann für die Vorschau in `font-src`); dort erscheint die Datei nur, wenn ihre Site es erlaubt, nach dem Speichern in jedem Fall.

![Die Schriftauswahl des Editors mit den acht Schriften](../assets/screenshots/sign-in-block-fonts.webp){ .shot loading=lazy }

### Sprachauswahl

`LanguageSwitch` bietet die aktivierten Sprachen der App an (Seite [Sprachen](../modules/localization.md)), jede in ihrer eigenen Sprache, wenn der Auth-Host `CoworkeeTextsModule` lädt (das Infrastrukturmodul des Templates tut es, siehe [Lokalisierung](../modules/localization.md)); sonst die Sprachen, für die der Auth-Server Texte hat. Die Liste wird eine Minute zwischengespeichert. Eine Auswahl ruft `GET /Account/Language?culture={culture}&returnUrl={path}` auf, das das Kultur-Cookie setzt und zur Seite zurückkehrt; es nimmt nur angebotene Sprachen an und kehrt nur zu lokalen Pfaden zurück. Vorlagen zeigen die Auswahl über das Partial `_Brand`. Die Auswahl ist ein einfacher Link ohne Skript: Sie lädt die Seite neu, ein angefangenes Formular ist in der neuen Sprache also wieder leer. In der Vorschau der Admin-Seite tun ihre Links nichts (sie würden die Sprache des Admins selbst setzen).

![Der Sprach-Globus geöffnet: nur die Sprachen der App](../assets/screenshots/sign-in-language-globe.webp){ .shot loading=lazy }

## Das aktive Design

`ActiveDesign` nennt das Design, das jedes Theme zeigt, das kein eigenes nennt. Auf der Seite *Anmeldung* ist das *Aktiv setzen* im Menü eines Designs; die Galerie kennzeichnet es mit *Aktiv*. Wird das aktive Design gelöscht, fällt die Wahl weg und wieder das Standarddesign erscheint. Ohne `ActiveDesign` ändert sich nichts: Themes ohne Design zeigen wie bisher das Standarddesign.

`SignInDesign.For(key)` liefert das Aussehen des Designs `key`, sonst des aktiven Designs, mit den Texten, dem App-Namen und dem Ladebildschirm des Standarddesigns; solange `ActiveDesign` leer ist, liefert es dasselbe wie bisher.

## Designs je Theme

Die Werte oben sind das **Standarddesign**. `Design:Designs` ergänzt benannte Designs, und ein Theme nennt das, das es möchte: im Theme-Editor (*Anmeldedesign*, Standard *Standarddesign*) oder in den Optionen des Themes als `SignInDesign` mit dem Schlüssel des Designs. Ein benanntes Design bringt sein eigenes Aussehen mit (Layout, beide Hintergründe, Seite, die Optionen des Layouts und den Stil der Anbieter-Buttons); Texte, *App-Namen anzeigen* und Ladebildschirm bleiben die des Standarddesigns, ein Hinweis erreicht also alle, egal welches Theme sie nutzen.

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

Welches Design eine Anmeldeseite zeigt:

1. das Design, das das zuletzt in diesem Browser verwendete Theme nennt: Die Web-App merkt sich das angewendete Theme in ihrem Cookie `coworkee-loading` und nennt es in der Autorisierungsanfrage (`coworkee_theme`); der Auth-Server hält es in seinem eigenen Cookie `coworkee-theme` (HttpOnly, SameSite Lax, ein Jahr) für jede Kontoseite dieses Browsers. Nur ein mitgeliefertes oder veröffentlichtes Theme des System-Mandanten zählt; jede andere Id, oder keine, fällt durch. Farben, Schrift und Logo dieses Themes gelten dann ebenfalls.
2. sonst das Design, das das Standard-Theme des System-Mandanten nennt,
3. sonst das [aktive Design](#das-aktive-design),
4. sonst das Standarddesign; auch wenn ein Theme ein Design nennt, das es nicht mehr gibt, und kein Design aktiv ist.

Die Keycloak-Anmeldeseite kann das Theme des Browsers nicht kennen: Sie zeigt das Design, das das Standard-Theme nennt, sonst das aktive Design. Eine bestehende Konfiguration ohne `Designs` sieht genau aus wie bisher; nichts muss geändert werden.

![Die Anmeldeseite von Keycloak mit Schrift, Ecken, Akzent und Karten-Logo des Designs](../assets/screenshots/keycloak-theme-blocks.webp){ .shot loading=lazy }

## Texte

Die Texte ändern nur die Anmeldeseite (`/Account/Login`); die anderen Kontoseiten behalten ihre Überschriften. Sie sind reiner Text: Die Seite kodiert sie, Markup erscheint also so, wie es eingegeben wurde, und kann nichts einschleusen; ein Zeilenumbruch im Hinweis bleibt erhalten. Die Sprache ist die, die der Auth-Server für die Anfrage wählt (die Sprache des Browsers oder `?ui-culture=de`). Das Keycloak-Login-Theme bekommt die Texte ebenfalls: Sein Skript setzt sie als Text auf die Anmeldeseite von Keycloak, in deren Sprache; ohne App-Namen lässt das Theme den Kopftext von Keycloak leer. Ein gespeichertes Design ohne die neuen Werte sieht aus wie bisher.

## Auf der Seite Anmeldung

*Administration > Identität > Anmeldung* (`/cw/admin/sign-in`, Seitenschlüssel `sign-in`) bündelt die ganze Anmelde- und Registrierungskonfiguration in Tabs, eine Karte je Thema. Sie ist nur eine weitere Ansicht auf dieselben Quellen; nichts wird anders gespeichert, und *Einstellungen* zeigt und ändert weiterhin jeden Wert:

| Tab | Bedienelemente | Quelle |
|---|---|---|
| *Methoden* | das Passwort und jeder Anmeldeanbieter mit je einem Schalter, ihre Reihenfolge, *Anmeldeanbieter hinzufügen*, *Bearbeiten*, *Testen* und *Löschen*; *Direkt zum einzigen Anmeldeanbieter*; der Schalter *Passkeys*; ein Hinweis, dass der Stil der Anbieter-Schaltflächen zum Design gehört, mit *Unter Darstellung ändern* (öffnet das aktive Design bei seinem Abschnitt *Schaltflächen der Anmeldeanbieter*; siehe [Anmeldeanbieter](sign-in-providers.md#auf-der-admin-seite)) | Einstellungen `Auth.SignInMethods`, `Auth.SkipToSingleProvider`, `Account.Passkeys.Enabled`; die Anbieter über die API der Anmeldeanbieter |
| *Registrierung* | Schalter für Selbstregistrierung, Aktivierung, E-Mail-Bestätigung und Adresse; die Karte *Namenseingabe* (*Vor- und Nachname* oder *Vollständiger Name*); die Karte *Benutzerfelder* mit *Benutzerfelder bearbeiten*, das die Seite [Benutzerfelder](user-fields.md#die-admin-seite) öffnet; erlaubte E-Mails als Chips; die Dokumente als Liste (Name, Hinweis, Pflicht, erlaubte Dateitypen, größte Datei, Übersetzungen) | die Einstellungen `Account.AllowRegistration`, `Account.RegistrationRequiresActivation`, `Account.RegistrationRequiresEmailConfirmation` und der Teil `Registration` der App-Einstellungen (darunter `NameEntry`) |
| *Sicherheit* | Passwortregeln (Länge und verschiedene Zeichen in Zeichen, Ablauf in Tagen, Verlauf in Passwörtern, vier Schalter), Sperre (Versuche, Minuten), Sitzungen (Sitzungen je Benutzer, Verhalten beim Limit), *Weitere Einstellungen* | die Einstellungsgruppen *Anmeldesicherheit* und *Konten* |
| *Captcha* | das Captcha der Anmeldung, der Registrierung und der Formulare anonymer Web-Komponenten (*Keine* oder je ein Anbieter), *Formulare durchlassen, solange das Captcha nicht prüfbar ist*, die Anbieter-Konfigurationen mit Dialog und Test (nur Systemadministratoren), siehe [Captcha](captcha.md) | die Einstellungen `Captcha.SignIn`, `Captcha.Registration`, `Captcha.Widgets`, `Captcha.FailOpen`; die Anbieter über die Captcha-API |
| *Darstellung* | die Galerie *Anmeldedesigns*, darunter der Editor des gewählten Designs mit der Live-Vorschau daneben, beide unten beschrieben | der App-Konfigurationsabschnitt `Coworkee:Auth:Design` |
| *Texte* | *App-Namen anzeigen*; Titel, Untertitel und Hinweis für alle Sprachen und, nach Wahl einer Sprache, für diese Sprache (der Text für alle Sprachen erscheint als Platzhalter); daneben die Live-Vorschau des aktiven Designs | `ShowAppName` und `Texts` desselben Abschnitts |

Eine Speicherleiste in der klebenden Tab-Leiste speichert alle Tabs: Sie zeigt *Ungespeicherte Änderungen*, solange etwas vom Geladenen abweicht, *Verwerfen* stellt es wieder her, *Speichern* sendet nur, was sich geändert hat, in derselben Form wie die allgemeinen Seiten: die geänderten Einstellungen in einem Aufruf, die App-Einstellungen mit ersetztem Teil `Registration` und allen übrigen Teilen, wie sie kamen, das Design als Ganzes. Ein fehlschlagender Teil meldet seinen Fehler und behält seine Änderungen; die anderen werden gespeichert.

Die Seite ordnet die Einstellungen an, die sie kennt; jede andere Einstellung der beiden Gruppen (eine eigene der App, *Handeln in einer Rolle*) erscheint unter *Weitere Einstellungen* mit einem Bedienelement ihres Typs (Schalter, Zahl, Auswahl, Text): der Komponente `SettingField`, die auch Seiten einer App nutzen können. Eine Einstellung, die die App nicht definiert, erscheint nicht. Legt der Betreiber den Modus mit `Coworkee:Auth:External:ModeOverride` fest, nennt *Methoden* den festgelegten Modus in einem Hinweis und sperrt die Schalter (setz die Variable auch für die API, die die Einstellungen ausliefert). Gesperrte oder ausgeblendete Teile der App-Einstellungen erscheinen schreibgeschützt (*In der Konfiguration festgelegt*) oder gar nicht. Die Dokumente brauchen einen Dokumentenspeicher (das Files-Modul oder einen eigenen der App); solange die App keine Dateiberechtigung definiert, ist die Liste schreibgeschützt mit einem Hinweis.

Die Seite braucht `Settings.Manage`; das Menü zeigt sie des System-Mandanten. Andere Mandanten sehen nur den Tab *Sicherheit* mit ihren eigenen Sitzungseinstellungen und keine App-Konfiguration. Die Seite folgt Änderungen anderer sofort: Eine gespeicherte Einstellung oder ein gespeicherter Konfigurationswert lädt seinen Teil neu, außer dieser Teil hat ungespeicherte Änderungen. *Administration > Themes* verlinkt auf die Seite.

*Vorschau* in der Leiste über den Tabs öffnet auf jedem Tab die Anmeldeseite mit dem aktiven Design, wie es gerade ist, gespeichert oder nicht.

Die Galerie *Anmeldedesigns* zeigt das Standarddesign und die benannten als Kacheln: die Vorschau des Layouts in den Farben des aktuellen Themes (eine [Vorlage](#vorlagen) zeigt ihr eigenes Bild), den Namen, die Chips *Aktiv* und *Vorlage* und die Themes, die es zeigen. Das Menü einer Kachel bietet *Bearbeiten*, *Vorschau*, *Duplizieren*, *Umbenennen* (ein Dialog; der Schlüssel, den Themes speichern, bleibt), *Aktiv setzen* und *Löschen*, das vorher nachfragt und die Themes nennt, die das Design verwenden; das Löschen des aktiven Designs hebt die Wahl auf. *Design hinzufügen* beginnt ein benanntes Design (eine Glaskarte); sein Pfeil bietet *Mit einer Vorlage beginnen*: *Leere Karte* oder eine der registrierten Vorlagen. Die Seite folgt Theme-Änderungen anderer sofort. Wie jede andere Änderung auf der Seite warten diese auf die Speicherleiste.

![Die Galerie: das Standarddesign, Harbor (aktiv), Dusk und ein Design aus der Vorlage Lighthouse](../assets/screenshots/sign-in-designs-gallery.webp){ .shot loading=lazy }
![Die Galerie im Dunkelmodus](../assets/screenshots/sign-in-designs-gallery-dark.webp){ .shot loading=lazy }
![Design hinzufügen: mit einer leeren Karte oder einer Vorlage beginnen](../assets/screenshots/sign-in-template-picker.webp){ .shot loading=lazy }

Der Editor darunter bearbeitet das gewählte Design in Abschnitten, die sich öffnen und schließen (mehrere zugleich): *Layout* (eine Vorschau je mitgeliefertem Layout und je Vorlage, dann die Seite), *Hintergrund* (Hintergrund 1 mit *Vom Theme*, *Bild oder Video*, *Farbe* und *Verlauf*, das Hintergrundvideo, Abdunklung und Aurora), *Panel* (Hintergrund 2, Neigung), *Logo* (eigenes Logo, Position, Logo im Formular und seine Fassung für den Dunkelmodus, Logogröße), *Karte* (Oberfläche, Ecken, Breite), *Text und Felder* (Schrift: *Schrift des Themes*, die acht Schriften mit ihrem Namen (die Vorschau zeigt sie in ihrer Gestalt) oder *Eigene Datei…*; Feldbeschriftungen), *Akzentfarbe*, *Schaltflächen der Anmeldeanbieter* (Inhalt, Farben und Position), *Sprache* (keine, *Globus mit Menü* oder *Reihe von Links*) und beim Standarddesign *Ladebildschirm* (siehe [Ladebildschirm](../modules/theming.md#ladebildschirm)). Es erscheint nur, was das gewählte Layout oder die Vorlage zeigt ([Bausteine des Aussehens](#bausteine-des-aussehens)); eine Wahl, die das bisherige Aussehen behält (die erste jeder Reihe), speichert nichts. Die Datei-Knöpfe in den Adressfeldern wählen aus den Dateien der App, gefiltert nach Art (Bilder, Videos, Schriften); eine private Datei wird vorher (nach Rückfrage) öffentlich gemacht, und das Feld erhält ihre absolute öffentliche Adresse, die Auth-Server, Keycloak und Ladebildschirm ohne Anmeldung laden können. Die Speicherleiste legt die Werte als App-Konfigurationsabschnitt `Coworkee:Auth:Design` ab (Tabelle `cw.ConfigurationEntries`, siehe [App-Konfiguration](../modules/settings.md)); *Standardwerte wiederherstellen* verwirft sie nach Rückfrage, dann gilt wieder die Konfiguration.

![Der Editor mit geöffnetem Abschnitt Text und Felder und der Live-Vorschau daneben](../assets/screenshots/sign-in-design-editor.webp){ .shot loading=lazy }
![Der Editor des Designs Dusk im Dunkelmodus](../assets/screenshots/sign-in-design-editor-dark.webp){ .shot loading=lazy }

Neben dem Editor (ab 1280 Pixel Breite, auf kleineren Bildschirmen darunter mit *Vorschau zeigen*) rahmt die Live-Vorschau die echten Kontoseiten des Auth-Servers mit dem Design ein, wie es gerade ist: *Anmelden*, *Registrieren* (gekennzeichnet, wenn die Selbstregistrierung aus ist; die Seite erscheint trotzdem), *Passwort vergessen* und *Nur Anmeldeanbieter*; *Desktop* oder *Telefon* (390 × 780 Pixel); *Wie eingestellt*, *Hell* oder *Dunkel*; *Groß öffnen* zeigt dieselbe Seite in einem Vollbild-Dialog. Eine Änderung erreicht den Rahmen nach einer Pause von 400 Millisekunden, Tippen lädt ihn also nicht bei jeder Taste neu. Ein benanntes Design erscheint mit den Texten des Standarddesigns. Der Rahmen lädt `/bff/sign-in-preview?design={json}&page={register|forgot|external}&mode={light|dark}`, das ihn an `/Account/Preview` des Auth-Servers weiterleitet (`/Account/Preview/Register`, `/Account/Preview/ForgotPassword`); diese Adresse rendert die Seite mit dem übergebenen Design nach denselben Prüfungen wie ein gespeichertes; die Vorschau der Registrierung zeigt den ersten Schritt auch bei geschlossener Registrierung, und das Absenden eines Vorschauformulars antwortet mit 404. Sie antwortet nur auf ein `GET`, das der Browser als Laden eines Rahmens kennzeichnet (`Sec-Fetch-Dest: iframe`), und nur die Origins registrierter Clients dürfen sie einrahmen (`frame-ancestors`); ein Link oder eine andere Seite kann so kein untergeschobenes Design unter der Adresse des Auth-Servers zeigen. Der Rahmen läuft ohne Formulare (`sandbox`), dort meldet sich niemand an, und die Sitzung des Administrators bleibt unberührt. Die Policy der Web-App erlaubt dafür die Origin des Auth-Servers in `frame-src`. Mit Keycloak als Anmeldung zeigt die Vorschau die Seite des Coworkee-Auth-Servers, die es dort nicht gibt; dort übernimmt die Keycloak-Karte das Design.

![Die Live-Vorschau auf Telefon gestellt](../assets/screenshots/sign-in-design-editor-phone.webp){ .shot loading=lazy }

Die Karte sehen Administratoren des System-Mandanten, die Einstellungen verwalten dürfen (`Settings.Manage`), denn der Abschnitt gilt für alle Mandanten. Für alle anderen und solange `AllowDesignChanges` aus ist, bleibt sie verborgen.

**Wie schnell der Auth-Server folgt.** Der Auth-Server liest das Design bei jeder Anfrage aus seiner Konfiguration. Eine Änderung sieht er, sobald seine Datenbank-Konfigurationsquelle neu lädt: `AddCoworkeeDatabaseConfiguration` prüft standardmäßig alle 15 Sekunden (der Auth-Host der Vorlage fügt sie hinzu). Ein Host im selben Prozess wie die API sieht die Änderung sofort. Farben, Schrift, Logo und der Designschlüssel der Themes, die die Seiten zeigen dürfen, werden eine Minute zwischengespeichert.

Die Client-Optionen steuern die Karte:

```csharp
builder.Services.AddCoworkeeClient(baseAddress, options =>
{
    options.AllowSignInDesign = false;        // blendet die Karte aus
    options.SignInLayouts.Add("Ribbon");      // bietet ein eigenes Layout an
});
```

Ein eigenes Layout erhält eine allgemeine Vorschau mit seinem Namen. Themes, die noch den früheren Wert je Theme tragen (`SignIn` in den Theme-Optionen), werden ignoriert; gib ihnen stattdessen ein benanntes Design.

## Eigene Designs

Die Layouts sind Razor-Layouts neben den Seiten der Bibliothek: `Pages/_DesignCard.cshtml`, `Pages/_DesignSplit.cshtml`, `Pages/_DesignSlide.cshtml`, `Pages/_DesignSpotlight.cshtml`, `Pages/_DesignPoster.cshtml`, `Pages/_DesignStack.cshtml` und `Pages/_DesignMinimal.cshtml`, alle innerhalb von `Pages/_Layout.cshtml`, das Kopf, Theme-Variablen, Stylesheet und Skript rendert. Wie bei jeder Razor-Klassenbibliothek gewinnt eine View des Auth-Hosts unter demselben Pfad:

- **Eigenes Layout**: `Pages/_DesignRibbon.cshtml` im Auth-Host anlegen und `Design:Layout` auf `Ribbon` setzen (oder auf der Seite *Anmeldung* wählen).
- **Ein mitgeliefertes ersetzen**: `Pages/_DesignCard.cshtml` im Auth-Host anlegen.
- **Eigene Registrierungsschritte**: `Pages/Account/_RegisterAccount.cshtml` und `_RegisterProfile.cshtml` im Auth-Host ersetzen die Schritte; sie rendern die [Benutzerfelder](user-fields.md) ihres Schritts mit dem Partial `_UserFields` (`await Html.RenderPartialAsync("_UserFields", new UserFieldsView(Model, Model.FieldsOn(RegistrationSteps.Profile), true))`), das die eingebauten Felder mit dem bisherigen Markup schreibt und die Felder der App danach.
- **Alles ersetzen**: `Pages/_Layout.cshtml` anlegen; dann gehören auch Stylesheet und Skript dir. Für die View Transitions zwischen den Kontoseiten zwei Dinge aus dem `_Layout.cshtml` der Bibliothek übernehmen: das Inline-Opt-in `<style>@@view-transition { navigation: auto; }</style>` im `<head>` (in `auth.css` kam es für Chromium zu spät, das die Transition dann mit einem Fehler übersprang) und `data-account="@Url.Content("~/Account/")"` an `<body>` (`auth.js` überspringt die Transition in jede andere Seite des Servers, etwa die form_post-Antwort, die die Anmeldung an die App weiterreicht).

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

`AuthBranding` enthält App-Namen, Logo, das CSS des Themes und das aufgelöste `Design`; die Partial-View `_Media` rendert dessen Bild oder Video. Ein eigenes `Pages/Account/Login.cshtml` rendert die Buttons der Anmeldeanbieter wie die Seite der Bibliothek mit der Partial-View `_Providers` in seinem Formular: `<partial name="_Providers" model="Coworkee.AuthServer.ProviderButtonsModel.For(Model.OfferedProviders, design, (text, name) => T(text, name))" />`, wobei `design` `(await BrandingProvider.GetAsync(HttpContext.RequestAborted)).Design` ist; die Seite braucht `@using static Coworkee.AuthServer.AuthTexts` (für `T`; die `Pages/_ViewImports.cshtml` der Bibliothek bringt es mit) und `@inject Coworkee.AuthServer.AuthBrandingProvider BrandingProvider`, wie die Seite der Bibliothek; sie folgt `ProviderButtons` und `ProviderButtonColors`. Das Seitenmodell ist `ViewContext.ViewData.Model` (`LoginModel`, `RegisterModel`, ...), so kann ein Layout die Seiten unterscheiden. Das Stylesheet definiert diese Variablen, die das Theme füllt: `--paper`, `--surface`, `--ink`, `--ink-2`, `--rule`, `--signal`, `--on-signal`, `--accent`, `--tertiary`, `--error`, `--success`, `--radius` und `--font`; `_Layout.cshtml` ergänzt die Füllungen als `--page-fill` und `--panel-fill` an `<body>` (mit den Klassen `has-background`, `page-dark`/`page-light`, `panel-dark`/`panel-light`), `AuthBranding.Options` sagt, was das Layout zeigt. Die Content Security Policy erlaubt Inline-Styles, Skripte aber nur vom Auth-Server selbst.

## Vorlagen

Eine Vorlage ist ein eigenes Layout der App, das die Admin-Seite wie ein mitgeliefertes anbietet, mit Namen, Bild und den Bausteinen, die es unterstützt. Registriere sie in einem Modul, das Auth-Server und API beide laden (dem Infrastruktur-Modul einer App aus der Vorlage):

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

Die View liegt im Auth-Host unter `Pages/_DesignHarbor.cshtml`; ihre Styles und Bilder gehören in das `wwwroot` des Auth-Hosts, das der Auth-Server ausliefert (`UseStaticFiles`, nur solange mindestens eine Vorlage registriert ist; eine App ohne Vorlagen liefert keine statischen Dateien aus). Die View rendert im gemeinsamen Rahmen `_Layout` (Seitenhintergrund, Video, Aurora, Schriften, Ecken, Akzent, Feldstil, Anbieter-Schaltflächen) und setzt das Partial `_Brand` dorthin, wo das Logo hingehört; `_Brand` rendert Logo, Logo im Formular und Sprachauswahl, wie das Design sie setzt:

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

Was die Registrierung bewirkt:

- Die Admin-Seite führt die Vorlage mit ihrem Bild, dem Chip *Vorlage* und ihrer Beschreibung; der Editor zeigt nur die Bausteine in `supports` (Standard `SignInBlockSets.WithBrand`: die gemeinsamen plus Logo im Formular und Sprachauswahl), und die Seiten zeigen auch nur diese: Ein Wert eines anderen Bausteins, den ein Design noch hält, bleibt aus der Seite und aus dem Keycloak-Theme heraus.
- `GET /api/v1/themes/sign-in-templates` listet die Vorlagen (`SignInTemplateDto`: `Name`, `DisplayName`, `Description`, `ThumbnailUrl`, `BaseLayout`, `Supports` als Liste von Bausteinnamen wie `["Font","CardLogo"]`); es braucht `Settings.Manage` und macht einen Pfad als Bild mit der öffentlichen Adresse des Auth-Servers absolut.
- Mit einer fehlerhaften Registrierung startet die App nicht: ein Name, der nicht aus Buchstaben und Ziffern mit einem Buchstaben vorn besteht (höchstens 41), der Name eines mitgelieferten oder früheren Layouts, ein doppelter Name, ein unbekanntes Basislayout oder ein Bild, das weder Pfad noch `https`-Adresse ist.
- Eine registrierte Vorlage ohne ihre View meldet beim Start des Auth-Servers eine Warnung; ihre Seiten nutzen dann das Standardlayout.
- Ein Design, das eine Vorlage nennt, die die App nicht mehr registriert, zeigt das Standardlayout; die Admin-Seite markiert seine Kachel mit *Vorlage fehlt* und sagt es im Abschnitt *Layout* des Editors.
- Die Keycloak-Anmeldeseite kennt keine Vorlagen: Sie bekommt das `BaseLayout` der Vorlage mit den Bausteinen des Designs, die die Vorlage unterstützt.
