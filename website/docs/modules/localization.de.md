# Lokalisierung

`Coworkee.Localization` speichert Sprachen und Übersetzungen in der Datenbank. Die Texte jedes Moduls werden als eingebettetes JSON mitgeliefert.

```csharp
[DependsOn(typeof(CoworkeeLocalizationModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;

// von der API und dem Auth-Server geladen
[DependsOn(typeof(CoworkeeTextsModule))]
public sealed class MyAppInfrastructureModule : CoworkeeModule
{
    public override void ConfigureServices(ModuleServiceContext context) =>
        context.Services.AddSingleton<ILocalizationResourceContributor, MyAppTexts>();
}

internal sealed class MyAppTexts : ILocalizationResourceContributor
{
    public void Define(LocalizationResourceContext context) => context.AddEmbeddedJson(typeof(MyAppTexts).Assembly);
}
```

`CoworkeeTextsModule` ist der Teil, den Hosts ohne die Lokalisierungs-API brauchen. Er stellt die Texte jedes `ILocalizationResourceContributor` für serverseitige Texte (`ITextTranslator`) bereit und die Sprachen, die die App anbietet (`IOfferedLanguages`, also die auf der Seite Sprachen aktivierten). `CoworkeeLocalizationModule` hängt davon ab.

Registriere die Texte der App in einem Modul, das beide Hosts laden; das Template macht das in seinem Infrastrukturmodul. Der Auth-Server zeigt dann die Beschriftungen der [Benutzerfelder](../security/user-fields.md) der App in der Sprache des Besuchers, und seine [Sprachauswahl](../security/sign-in-pages.md#sprachauswahl) bietet die Sprachen der App an.

Die Schlüssel sind die englischen Texte. Ein Modul bettet `Localization/{culture}.json` ein:

```json title="Localization/de.json"
{
  "Brands": "Marken",
  "Delete {0}? This cannot be undone.": "{0} löschen? Das lässt sich nicht rückgängig machen."
}
```

```xml
<EmbeddedResource Include="Localization\*.json" />
```

## Anfangssprachen

Die Bibliothek bringt 23 Sprachen mit (`ar`, `bg`, `cs`, `da`, `de`, `el`, `en`, `es`, `fr`, `hr`, `id`, `it`, `ja`, `km`, `ko`, `nl`, `pl`, `pt`, `ru`, `sv`, `tr`, `uk`, `zh`); die englischen Texte sind die Schlüssel. Ohne Konfiguration bietet eine Installation Englisch und Deutsch an, mit Englisch als Standard. Die übrigen mitgelieferten Sprachen schalten Administratoren auf der Seite *Sprachen* ein.

Wenn du mit anderen Sprachen starten willst, setze `LocalizationOptions` (Abschnitt `Coworkee:Localization`). Das Setup speichert genau diese Sprachen; danach ändern Administratoren sie auf der Seite *Sprachen*.

```json title="appsettings.json"
{
  "Coworkee": {
    "Localization": { "Languages": [ "en", "de" ], "DefaultLanguage": "de" }
  }
}
```

Du kannst jede Kultur angeben, nicht nur die mitgelieferten: Sprachen ohne mitgelieferte Texte werden [maschinell übersetzt](#maschinelle-ubersetzung). Der Host startet nicht, wenn eine Kultur unbekannt ist oder die Standardsprache nicht zu den Sprachen gehört. `coworkee new --languages en,de,fr --default-language de` schreibt dieselben Werte in eine neue App.

## Mitgelieferte Sprachen

Die Bibliothek liefert ihre Texte in 23 Sprachen mit: die Seiten und Komponenten der Module (`Coworkee.Localization/Localization/{code}.json`), die Kontoseiten des Auth-Servers (`Coworkee.AuthServer/Texts/{code}.json`) und die Mails (`Coworkee.Mailing/Templates/*.{code}.*.scriban`). Englisch ist der Schlüssel jedes Textes und braucht keine Datei.

| Code | Sprache | Code | Sprache | Code | Sprache |
|---|---|---|---|---|---|
| `ar` | Arabisch | `hr` | Kroatisch | `pt` | Portugiesisch (Brasilien) |
| `bg` | Bulgarisch | `id` | Indonesisch | `ru` | Russisch |
| `cs` | Tschechisch | `it` | Italienisch | `sv` | Schwedisch |
| `da` | Dänisch | `ja` | Japanisch | `tr` | Türkisch |
| `de` | Deutsch | `km` | Khmer | `uk` | Ukrainisch |
| `el` | Griechisch | `ko` | Koreanisch | `zh` | Chinesisch (vereinfacht) |
| `en` | Englisch | `nl` | Niederländisch | | |
| `es` | Spanisch | `pl` | Polnisch | | |
| `fr` | Französisch | | | | |

Die chinesischen Texte sind vereinfachtes Chinesisch und gelten für `zh`, `zh-CN`, `zh-Hans` und `zh-SG`. Traditionelles Chinesisch (`zh-Hant`, `zh-TW`, `zh-HK`, `zh-MO`) wird wie jede Sprache ohne mitgelieferte Texte maschinell übersetzt.

Standardmäßig sind nur Englisch und Deutsch eingeschaltet. Eine App bietet die Sprachen aus `LocalizationOptions` an, weitere schalten Administratoren auf der Seite *Sprachen* ein (siehe [Anfangssprachen](#anfangssprachen)). Eine mitgelieferte Sprache, die ausgeschaltet bleibt, belegt nur den Platz ihrer eingebetteten Datei.

## Bibliothekstexte ändern

Drei Ebenen bestimmen, welchen Text ein Benutzer sieht. Die letzte hat Vorrang:

1. Der mitgelieferte Text der Bibliothek.
2. Derselbe Schlüssel in einer `Localization/{culture}.json` der App. Die Ressourcen der App werden nach denen der Module definiert, ihr Text ersetzt also den der Bibliothek. Ein Schlüssel, den die Bibliothek nicht kennt, kommt dazu.
3. Eine Änderung unter *Übersetzungen* (`/cw/admin/translations`). Sie wirkt zur Laufzeit ohne Deployment und hat Vorrang vor beiden.

`coworkee texts export` kopiert Bibliothekstexte in die JSON der App, damit du die Schlüssel nicht suchen musst:

```bash
coworkee texts export --lang fr
coworkee texts export --lang de --keys "Filter*" --out src/Shop.Contracts/Localization/de.json
coworkee texts export --lang en --keys "/^Delete/"
```

| Schalter | |
|---|---|
| `--lang <code>` | Eine der oben genannten Sprachen. `en` schreibt jeden Schlüssel als eigenen Text; das ist der Ausgangspunkt, um englische Texte umzuformulieren. Bei einem unbekannten Code werden die mitgelieferten aufgelistet |
| `--keys <muster>` | Nur passende Schlüssel: ein Glob mit `*` und `?` (Groß-/Kleinschreibung zählt, der ganze Schlüssel) oder ein regulärer Ausdruck zwischen Schrägstrichen |
| `--out <datei>` | Zieldatei; Standard `src/<App>.Contracts/Localization/<code>.json` der Solution, in der du bist |

Der Export führt zusammen: Texte, die schon in der Datei stehen, bleiben unverändert und in ihrer Reihenfolge, fehlende Schlüssel werden angehängt. Führe ihn nach einem Update erneut aus, um die neuen Texte zu holen, ohne deine Formulierungen zu verlieren. Die Datei wird als UTF-8 mit echten Zeichen (ohne `\u`-Escapes) und den `\r\n`-Zeilenumbrüchen der übrigen Texte geschrieben. Behalte in der Datei nur, was du änderst, und lösche den Rest: Ein kopierter Schlüssel behält seinen Wortlaut und folgt Updates der Bibliothek nicht mehr.

Die Kontoseiten und Mails lesen ihre eigenen eingebetteten Texte und Vorlagen, nicht die JSON der App. Der Export umfasst deshalb nur die Texte der eigenen Seiten und Komponenten der App.

## In einer neuen App

`coworkee new --languages en,de,fr` legt `Localization/de.json` und `Localization/fr.json` in `src/<App>.Contracts` an. Sie enthalten die Übersetzungen der eigenen Texte der App (Navigation, Beispielseiten); für Sprachen, die du nicht gewählt hast, entsteht keine Datei. Ohne den Schalter bekommt die App Englisch und Deutsch. Die Bibliothekstexte aller 23 Sprachen kommen in jedem Fall mit den Paketen.

Um später eine Sprache zu ergänzen, schalte sie auf der Seite *Sprachen* ein. Eine Datei `src/<App>.Contracts/Localization/<code>.json` brauchst du nur, wenn du Texte selbst übersetzen oder umformulieren willst. `coworkee texts export --lang <code>` legt sie an, und das Muster `Localization\*.json` des Projekts bettet sie ein.

## Im Client

`CoworkeeLocalizer` übersetzt in Seiten und Komponenten. Fehlt ein Schlüssel, wird der Schlüssel selbst angezeigt und an den Server gemeldet, wo er unter *Übersetzungen* erscheint.

```razor
@inject CoworkeeLocalizer L
<MudButton>@L["Save"]</MudButton>
<MudText>@L["Delete {0}? This cannot be undone.", brand.Name]</MudText>
```

`L.Stored(text)` ist für Text gedacht, den Benutzer oder ein Seed gespeichert haben, etwa einen Berichtsnamen oder einen Widget-Titel. Hat die App eine Übersetzung dafür, wird sie angezeigt; sonst erscheint der Text unverändert und wird nicht als fehlend gemeldet. `L.Server(text, arguments)` füllt einen lokalisierbaren Text des Servers (eine Benachrichtigung).

Auch die Meldungen fehlgeschlagener API-Aufrufe laufen durch den Localizer. Jeder API-Client der Bibliothek und der App (die Standard-Handler der `HttpClient`) übersetzt den Titel des Problems und seine Validierungsmeldungen, bevor `ApiException` sie sieht. Snackbars und Bearbeitungsdialoge zeigen `ApiException.Title` deshalb in der Sprache des Benutzers, oder auf Englisch, wenn die App keine Übersetzung hat.

Eine Meldung mit variablen Teilen wird über ihre Vorlage übersetzt: `Error.Conflict(code, "Code finds this role by its name ({0}); it cannot be deleted.", usedBy)` schickt `template` und `arguments` neben dem englischen `title`. Nimm die Vorlage wie jeden anderen Schlüssel in die Texte auf.

Benutzer wählen ihre Sprache in der App-Leiste. Sie wird als Benutzereinstellung `Localization.Culture` gespeichert (*Standardsprache*). Diese Einstellung gibt es auch für das System und den Mandanten; sie gilt dann für neue Benutzer und die Zusammenfassungsmails. Der Client verwendet die erste dieser Sprachen, die gesetzt ist:

1. die auf diesem Gerät gewählte Sprache (im Browser gespeichert)
2. die Einstellung
3. die Sprache des Browsers
4. die Standardsprache

Änderungen erscheinen sofort in jeder offenen App:

- geänderte Übersetzungen
- eine ausgeschaltete Sprache (ihre Benutzer wechseln mit einem Hinweis zur Standardsprache)
- eine neue Standardsprache, für alle, die keine eigene gewählt haben
- eine Sprache, die der Benutzer auf einem anderen Gerät oder in den Einstellungen gespeichert hat (sie ersetzt die Wahl dieses Geräts)

Auch die Texte von MudBlazor (Pager, Filter, Dialoge) werden übersetzt. Setze die Kultur vor dem ersten Rendern:

```csharp title="Program.cs"
var host = builder.Build();
await host.Services.InitializeCoworkeeClientAsync();
await host.RunAsync();
```

### Eigene Formate

Die Kultur folgt der Sprache. Um mit eigenen Mustern des Benutzers zu formatieren (ein gewähltes Datumsformat, eine 24-Stunden-Uhr), setze `CustomizeCulture`. Es bekommt nach jedem Sprachwechsel eine beschreibbare Kopie der Kultur dieser Sprache und gibt die Kultur zurück, die gelten soll. Rufe `ApplyCulture()` auf, wenn sich die Werte geändert haben, die es liest. Das Layout rendert dann neu, und jedes `ToString("d")`, jede Spalte mit `Format="d"` und jede Datumsauswahl verwendet sofort das neue Format.

```csharp
public sealed class UserFormats(CoworkeeLocalizer localizer, ThemeService themes)
{
    public void Start()
    {
        localizer.CustomizeCulture = culture =>
        {
            if (themes.ClientSettings.GetValueOrDefault("App.DateFormat") is { Length: > 0 } pattern)
            {
                culture.DateTimeFormat.ShortDatePattern = pattern;
            }

            culture.DateTimeFormat.ShortTimePattern = "HH:mm";
            return culture;
        };
        // eine gespeicherte Einstellung lädt die Client-Einstellungen live neu
        themes.Changed += localizer.ApplyCulture;
        localizer.ApplyCulture();
    }
}
```

## Verwaltung

- *Sprachen* (*Administration > Lokalisierung > Sprachen*, `/cw/admin/languages`): alle Kulturen, nach Sprache gruppiert, mit einem Schalter. Beim Einschalten werden fehlende Texte mit dem [Übersetzungsdienst](#maschinelle-ubersetzung) der Einstellungen übersetzt; was dann noch fehlt, übersetzt später eine Schaltfläche. Der Stern markiert die Standardsprache, die sich nicht ausschalten lässt.

![Sprachen](../assets/screenshots/languages.png){ .shot }

- *Übersetzungen* (*Administration > Lokalisierung > Übersetzungen*, `/cw/admin/translations`): jeder Schlüssel mit Modultext und bearbeitetem Text je Sprache. Bearbeitete Texte haben Vorrang vor den Modultexten.

Beides braucht `Localization.Manage`.

| Endpunkt | |
|---|---|
| `GET /api/v1/localization/languages`, `GET .../texts/{culture}` | die eingeschalteten Sprachen und die Texte einer davon (anonym) |
| `POST /api/v1/localization/missing` | Schlüssel, die der Client nicht gefunden hat (angemeldet) |
| `GET .../languages/all`, `POST .../languages`, `PUT .../languages/{id}`, `POST .../languages/delete`, `PUT .../languages/{culture}/enabled` | Sprachen verwalten (`Localization.Manage`) |
| `GET .../translations/{culture}`, `PUT .../translations`, `POST .../translations/{culture}/translate` | Übersetzungen auflisten und bearbeiten, Fehlendes maschinell übersetzen (`Localization.Manage`) |

Jede Änderung erreicht alle Clients sofort (Realtime-Topic `global:localization`). Sie laden ihre Texte neu, und Benutzer, deren Sprache ausgeschaltet wurde, wechseln mit einem kurzen Hinweis zur Standardsprache.

## Maschinelle Übersetzung

Texte, die in einer Sprache fehlen, werden maschinell übersetzt:

- wenn ein Administrator die Sprache einschaltet
- über die Schaltfläche auf der Seite *Sprachen*
- nach jedem Start für die eingeschalteten Sprachen (eine Sprache aus `LocalizationOptions` ohne mitgelieferte Texte oder die neuen Texte eines Updates)

Übersetzungen werden wie Bearbeitungen gespeichert, du kannst sie also auf der Seite *Übersetzungen* sehen und korrigieren; die mitgelieferten Texte bleiben maßgeblich. Platzhalter wie `{0}` bleiben von der Übersetzung ausgenommen, und eine Übersetzung, in der einer fehlt, wird verworfen. Fällt ein Dienst aus (Kontingent aufgebraucht, Server nicht erreichbar), endet der Lauf und behält, was er bis dahin übersetzt hat. Der Rest folgt beim nächsten Start oder über die Schaltfläche.

Ein Update kann einen Text mitliefern, den Clients als fehlend gemeldet hatten, etwa einen Standardtext einer Komponente von MudBlazor.Extensions. Der nächste Start verwirft dann die gespeicherten maschinellen Übersetzungen dieses Textes in den Sprachen, die ihn jetzt mitliefern, sodass der mitgelieferte Text erscheint. Übersetzungen, die ein Administrator auf der Seite *Übersetzungen* bearbeitet hat, bleiben.

| Dienst | Kosten | Konto | Wohin die Texte gehen | Gut zu wissen |
|---|---|---|---|---|
| `libreTranslate` | kostenlos, Open Source (AGPL) | keines | eigener Server oder Container | Image von etwa 600 MB plus etwa 100 MB je Sprache; gute Qualität für die großen Sprachen; Standard neuer Apps |
| `myMemory` | kostenlos | keines, optional Kontakt-E-Mail | öffentlicher Dienst von Translated | 5.000 Zeichen am Tag je Adresse, 50.000 mit E-Mail; ein Text von bis zu 500 Byte je Anfrage. Die Bibliothekstexte einer Sprache haben etwa 20.000 Zeichen, eine ganze Sprache dauert also Tage: gut für einzelne neue Texte |
| `deepL` | kostenloser Tarif 500.000 Zeichen im Monat | Schlüssel | DeepL | Schlüssel mit der Endung `:fx` nutzen `api-free.deepl.com`; beste Qualität für europäische Sprachen |
| `azure` | kostenlose Stufe 2 Millionen Zeichen im Monat | Schlüssel und Region | Microsoft | über 100 Sprachen |
| `google` | etwa 500.000 Zeichen im Monat kostenlos | Schlüssel | Google | Cloud Translation Basic (v2) |
| `ai` | je Token des Modells | der [KI-Assistent](ai.md) eingerichtet | der Anbieter des Modells | natürlicher Wortlaut; nutzt Anbieter, Modell und Schlüssel der KI-Einstellungen, auch bei ausgeschaltetem Assistenten |
| `none` | | | | fehlende Texte erscheinen auf Englisch |

Inoffizielle Endpunkte wie die kostenlose Google-Adresse, die Browser-Erweiterungen und manche Kopfhörer-Apps aufrufen (`translate.googleapis.com` mit `client=gtx`), sind bewusst nicht dabei. Für sie gibt es keine Nutzungsbedingungen für Dritte, sie sperren oder drosseln ohne Ankündigung und können sich jederzeit ändern.

### Einstellungen

Die Einstellungsgruppe *Übersetzung* (nur global, `Localization.*`):

| Einstellung | Bedeutung |
|---|---|
| `Localization.TranslationProvider` | Einer der Dienste oben; Standard `azure`, der ohne Schlüssel nichts tut |
| `Localization.TranslatorKey` | Schlüssel von DeepL, Azure oder Google, der optionale API-Schlüssel eines LibreTranslate-Servers; ein Geheimnis, im Formular maskiert |
| `Localization.TranslatorRegion` | Region der Azure-Übersetzer-Ressource |
| `Localization.TranslationEndpoint` | Adresse des LibreTranslate-Servers; für die anderen ein optionaler Ersatz der öffentlichen Adresse (ein Proxy) |
| `Localization.TranslationEmail` | Kontakt für MyMemory, hebt das Kontingent auf 50.000 Zeichen am Tag |
| `Localization.TranslationSource` | Die Sprache, von der aus übersetzt wird, Standard `en` |
| `Localization.AutoTranslate` | Beim Einschalten einer Sprache und nach dem Start übersetzen (Standard `true`); ausgeschaltet übersetzt nur die Schaltfläche |

Der Schlüssel eines Textes ist sein englischer Wortlaut, Englisch ist also die natürliche Ausgangssprache. Steht `TranslationSource` auf `de`, wird ein Text aus seinem deutschen Wortlaut übersetzt, wenn es einen gibt (mitgeliefert oder bearbeitet), sonst aus dem englischen. Eine Sprache wird nie aus sich selbst übersetzt, `de-CH` also aus dem Englischen.

Manche Schlüssel sind keine englischen Texte, etwa importierte Texte mit Schlüsseln der Form `{Resource}::{key}`. Sie werden aus ihrem englischen Text übersetzt (einer `en`-Ressource oder einer bearbeiteten englischen Übersetzung) statt aus dem Schlüssel. Gibt es keinen, wird wie bisher der Schlüssel übersetzt.

### Im AppHost

`UseLibreTranslate` fügt einen LibreTranslate-Container hinzu:

- Er lädt nur die Modelle der angegebenen Sprachen und der Ausgangssprache (`LT_LOAD_ONLY`, Englisch ist immer dabei).
- Er speichert die Modelle im Volume `coworkee-libretranslate-models`, das alle Apps auf dem Rechner gemeinsam nutzen (`{app}-libretranslate-models` in einem Deployment). Der erste Start lädt sie herunter; spätere Starts finden sie im Volume.
- Die Dienste mit dem Lokalisierungsmodul warten, bis der Container auf `/health` antwortet.
- Die Einstellungen `TranslationProvider` und `TranslationEndpoint` werden als Seed-Daten angelegt.

```csharp title="AppHost.cs"
builder.AddCoworkeeApp("myapp", options => options.UseLibreTranslate(["en", "de", "fr", "es", "it"]));
```

Schaltest du später eine Sprache ein, die nicht in der Liste steht, wird ihr Modell nicht geladen: Ergänze sie in der Liste und starte den AppHost neu. Einen anderen Dienst legst du mit `UseTranslation` fest, seinen Schlüssel übergibst du als Parameter:

```csharp title="AppHost.cs"
var key = builder.AddParameter("translation-key", secret: true);
builder.AddCoworkeeApp("myapp", options => options.UseTranslation("deepL", key));
```

Apps von `coworkee new` lesen `Parameters:translation-key`, `translation-region` und `translation-email` aus den User Secrets des AppHosts:

```bash
dotnet user-secrets --project src/MyApp.AppHost set Parameters:translation-key "<key>"
```

Außerhalb des AppHosts setzt du die Einstellungen auf der Seite *Einstellungen* oder als Standardwerte in der Konfiguration (`Coworkee:Settings:Defaults:Localization.TranslationProvider`). In Produktion betreibst du LibreTranslate wie jeden anderen Container (`libretranslate/libretranslate`) und trägst seine Adresse als `TranslationEndpoint` ein.

### CLI und Studio

`coworkee new --languages en,de,fr,es --translation-provider libreTranslate` bietet jede der gängigen Sprachen von Anfang an; die ohne mitgelieferte Texte werden beim ersten Start übersetzt. `--translation-source de` übersetzt aus dem Deutschen. Studio hat einen Schritt *Sprachen* mit einer durchsuchbaren Sprachliste und der Wahl von Standard- und Ausgangssprache. Die Dienste stehen dort nebeneinander, mit dem, was jeder kostet und braucht.
