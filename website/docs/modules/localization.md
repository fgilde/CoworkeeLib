# Localization

`Coworkee.Localization` stores languages and translations in the database. The texts of every module ship as embedded JSON.

```csharp
[DependsOn(typeof(CoworkeeLocalizationModule))]
public sealed class MyAppDatabaseModule : CoworkeeModule;

// loaded by the api and the auth server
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

`CoworkeeTextsModule` is the part that hosts without the localization API need. It provides the texts of every `ILocalizationResourceContributor` for server-side texts (`ITextTranslator`) and the languages the app offers (`IOfferedLanguages`, those enabled on the Languages page). `CoworkeeLocalizationModule` depends on it.

Register the app's texts in a module that both hosts load; the template does so in its infrastructure module. The auth server then shows the labels of the app's [user fields](../security/user-fields.md) in the visitor's language, and its [language switch](../security/sign-in-pages.md#language-switch) offers the app's languages.

The keys are the English texts. A module embeds `Localization/{culture}.json`:

```json title="Localization/de.json"
{
  "Brands": "Marken",
  "Delete {0}? This cannot be undone.": "{0} löschen? Das lässt sich nicht rückgängig machen."
}
```

```xml
<EmbeddedResource Include="Localization\*.json" />
```

## Initial languages

The library ships 23 languages (`ar`, `bg`, `cs`, `da`, `de`, `el`, `en`, `es`, `fr`, `hr`, `id`, `it`, `ja`, `km`, `ko`, `nl`, `pl`, `pt`, `ru`, `sv`, `tr`, `uk`, `zh`); the English texts are the keys. Without configuration, an installation offers English and German, with English as the default. Administrators enable the other shipped languages on the *Languages* page.

To start with other languages, set `LocalizationOptions` (section `Coworkee:Localization`). Setup stores exactly these languages; after that, administrators change them on the *Languages* page.

```json title="appsettings.json"
{
  "Coworkee": {
    "Localization": { "Languages": [ "en", "de" ], "DefaultLanguage": "de" }
  }
}
```

Any culture works, not only the shipped ones: languages without shipped texts are [machine translated](#machine-translation). The host does not start if a culture is unknown or if the default is not one of the languages. `coworkee new --languages en,de,fr --default-language de` writes the same values into a new app.

## Shipped languages

The library ships its texts in 23 languages: the pages and components of the modules (`Coworkee.Localization/Localization/{code}.json`), the account pages of the auth server (`Coworkee.AuthServer/Texts/{code}.json`) and the mails (`Coworkee.Mailing/Templates/*.{code}.*.scriban`). English is the key of every text and needs no file.

| Code | Language | Code | Language | Code | Language |
|---|---|---|---|---|---|
| `ar` | Arabic | `hr` | Croatian | `pt` | Portuguese (Brazil) |
| `bg` | Bulgarian | `id` | Indonesian | `ru` | Russian |
| `cs` | Czech | `it` | Italian | `sv` | Swedish |
| `da` | Danish | `ja` | Japanese | `tr` | Turkish |
| `de` | German | `km` | Khmer | `uk` | Ukrainian |
| `el` | Greek | `ko` | Korean | `zh` | Chinese (Simplified) |
| `en` | English | `nl` | Dutch | | |
| `es` | Spanish | `pl` | Polish | | |
| `fr` | French | | | | |

The Chinese texts are Simplified and used for `zh`, `zh-CN`, `zh-Hans` and `zh-SG`. Traditional Chinese (`zh-Hant`, `zh-TW`, `zh-HK`, `zh-MO`) is machine translated like any language without shipped texts.

Only English and German are switched on by default. An app offers the languages of `LocalizationOptions`, and administrators switch on more on the *Languages* page (see [Initial languages](#initial-languages)). A shipped language that stays switched off only takes up the space of its embedded file.

## Changing library texts

Three layers decide which text a user sees. The last one wins:

1. The shipped text of the library.
2. The same key in a `Localization/{culture}.json` of the app. The app's resources are defined after those of the modules, so its text replaces the library's. A key the library does not know is added.
3. An edit on *Translations* (`/cw/admin/translations`). It works at runtime without a deployment and overrides both.

`coworkee texts export` copies library texts into the app's JSON, so you do not have to look up the keys:

```bash
coworkee texts export --lang fr
coworkee texts export --lang de --keys "Filter*" --out src/Shop.Contracts/Localization/de.json
coworkee texts export --lang en --keys "/^Delete/"
```

| Switch | |
|---|---|
| `--lang <code>` | One of the shipped languages above. `en` writes every key as its own text, the starting point for rewording English. An unknown code lists the shipped ones |
| `--keys <pattern>` | Only keys that match: a glob with `*` and `?` (case sensitive, the whole key), or a regular expression between slashes |
| `--out <file>` | Target file; default `src/<App>.Contracts/Localization/<code>.json` of the solution you are in |

The export merges: texts that are already in the file stay as they are, in their order, and missing keys are appended. Run it again after an update to get the new texts without losing your wording. The file is written as UTF-8 with real characters (no `\u` escapes) and the `\r\n` line breaks of the other texts. Keep only the texts you change and delete the rest: a copied key keeps its wording and no longer follows library updates.

The account pages and mails read their own embedded texts and templates, not the app's JSON. The export therefore only covers the texts of the app's own pages and components.

## In a new app

`coworkee new --languages en,de,fr` puts `Localization/de.json` and `Localization/fr.json` into `src/<App>.Contracts`. They hold the translations of the app's own texts (navigation, sample pages); languages you did not choose get no file. Without the switch, the app gets English and German. The library texts of all 23 languages come with the packages either way.

To add a language later, enable it on the *Languages* page. You only need a file `src/<App>.Contracts/Localization/<code>.json` if you want to translate or reword texts yourself. `coworkee texts export --lang <code>` creates it, and the project's `Localization\*.json` pattern embeds it.

## In the client

`CoworkeeLocalizer` translates in pages and components. If a key is missing, the key itself is shown and reported to the server, where it appears under *Translations*.

```razor
@inject CoworkeeLocalizer L
<MudButton>@L["Save"]</MudButton>
<MudText>@L["Delete {0}? This cannot be undone.", brand.Name]</MudText>
```

`L.Stored(text)` is for text that users or a seed stored, such as a report name or a widget title. It translates the text if the app has a translation; otherwise it shows the text unchanged and does not report it as missing. `L.Server(text, arguments)` fills in a localizable text from the server (a notification).

Messages of failed API calls go through the localizer as well. Every API client of the library and of the app (the default `HttpClient` handlers) translates the problem's title and its validation messages before `ApiException` sees them. Snackbars and edit dialogs therefore show `ApiException.Title` in the user's language, or in English when the app has no translation.

A message with variable parts is translated from its template: `Error.Conflict(code, "Code finds this role by its name ({0}); it cannot be deleted.", usedBy)` sends `template` and `arguments` next to the English `title`. Add the template to the texts like any other key.

Users pick their language in the app bar. It is stored as the user setting `Localization.Culture` (*Default language*). This is also a system and a tenant setting, which new users and the digest mails fall back to. The client uses the first of these that is set:

1. the language picked on this device (kept in the browser)
2. the setting
3. the browser's language
4. the default language

Changes show live in every open app:

- edited translations
- a language that was switched off (its users move to the default and see a note)
- a new default language, for everyone who did not pick one
- a language the user saved on another device or in the settings (it replaces the choice of this device)

MudBlazor's own texts (pager, filters, dialogs) are translated as well. Set the culture before the first render:

```csharp title="Program.cs"
var host = builder.Build();
await host.Services.InitializeCoworkeeClientAsync();
await host.RunAsync();
```

### Formats of your own

The culture follows the language. To format with the user's own patterns (a date format the user picked, a 24-hour clock), set `CustomizeCulture`. After every language switch it gets a writable copy of the language's culture and returns the culture to use. Call `ApplyCulture()` when the values it reads have changed. The layout then renders again, so every `ToString("d")`, every column with `Format="d"` and every date picker uses the new format at once.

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
        // a saved setting reloads the client settings live
        themes.Changed += localizer.ApplyCulture;
        localizer.ApplyCulture();
    }
}
```

## Administration

- *Languages* (*Administration > Localization > Languages*, `/cw/admin/languages`): every culture, grouped by language, with a switch. Switching one on translates its missing texts with the [translation service](#machine-translation) of the settings; a button translates what is still missing later. The star marks the default language, which cannot be switched off.

![Languages](../assets/screenshots/languages.png){ .shot }

- *Translations* (*Administration > Localization > Translations*, `/cw/admin/translations`): every key with the module text and the edited text per language. Edits take precedence over the module texts.

Both need `Localization.Manage`.

| Endpoint | |
|---|---|
| `GET /api/v1/localization/languages`, `GET .../texts/{culture}` | the switched on languages and the texts of one (anonymous) |
| `POST /api/v1/localization/missing` | keys the client did not find (signed in) |
| `GET .../languages/all`, `POST .../languages`, `PUT .../languages/{id}`, `POST .../languages/delete`, `PUT .../languages/{culture}/enabled` | manage languages (`Localization.Manage`) |
| `GET .../translations/{culture}`, `PUT .../translations`, `POST .../translations/{culture}/translate` | list and edit translations, machine translate what is missing (`Localization.Manage`) |

Every change reaches all clients at once (`global:localization` realtime topic). They reload their texts, and users whose language was switched off move to the default language with a short notice.

## Machine translation

Texts that a language lacks are machine translated:

- when an administrator switches the language on
- with the button on the *Languages* page
- after every start, for the languages that are switched on (a language from `LocalizationOptions` without shipped texts, or the new texts of an update)

Translations are stored like edits, so you can see and correct them on the *Translations* page; the shipped texts stay the source of truth. Placeholders like `{0}` are kept out of the translation, and a translation that lost one is dropped. If a service fails (a used up quota, a server that is down), the run ends and keeps what it has translated so far. The rest follows on the next start or with the button.

An update may ship a text that clients had reported as missing, for example a default text of a MudBlazor.Extensions component. The next start then drops the stored machine translations of this text in the languages that now ship it, so the shipped text shows. Translations an administrator edited on the *Translations* page stay.

| Service | Cost | Account | Where the texts go | Good to know |
|---|---|---|---|---|
| `libreTranslate` | free, open source (AGPL) | none | your own server or container | about 600 MB image plus about 100 MB per language; good quality for the big languages; default of new apps |
| `myMemory` | free | none, optional contact email | public service of Translated | 5,000 characters a day per address, 50,000 with an email; one text of up to 500 bytes per request. The library texts of one language are about 20,000 characters, so a whole language takes days: fine for a few new texts |
| `deepL` | free plan 500,000 characters a month | key | DeepL | keys ending in `:fx` use `api-free.deepl.com`; best quality for European languages |
| `azure` | free tier 2 million characters a month | key and region | Microsoft | over 100 languages |
| `google` | about 500,000 characters a month free | key | Google | Cloud Translation Basic (v2) |
| `ai` | per token of the model | the [AI assistant](ai.md) configured | the model's provider | natural wording; uses the provider, model and key of the AI settings, also with the assistant switched off |
| `none` | | | | missing texts show in English |

Unofficial endpoints, such as the free Google address that browser extensions and some headphone apps call (`translate.googleapis.com` with `client=gtx`), are left out on purpose. They have no terms of use for third parties, block or rate-limit without notice and can change any day.

### Settings

The settings group *Translation* (global only, `Localization.*`):

| Setting | Meaning |
|---|---|
| `Localization.TranslationProvider` | One of the services above; default `azure`, which does nothing until a key is set |
| `Localization.TranslatorKey` | Key of DeepL, Azure or Google, the optional API key of a LibreTranslate server; a secret, masked in the form |
| `Localization.TranslatorRegion` | Region of the Azure translator resource |
| `Localization.TranslationEndpoint` | Address of the LibreTranslate server; for the others an optional replacement of the public address (a proxy) |
| `Localization.TranslationEmail` | Contact for MyMemory, raises the quota to 50,000 characters a day |
| `Localization.TranslationSource` | The language translations start from, default `en` |
| `Localization.AutoTranslate` | Translate when a language is switched on and after the start (default `true`); when off, only the button translates |

Texts are keyed by their English wording, so English is the natural source. With `TranslationSource` set to `de`, a text is translated from its German wording if there is one (shipped or edited) and from English otherwise. A language is never translated from itself, so `de-CH` is translated from English.

Some keys are not English texts, for example imported texts keyed `{Resource}::{key}`. These are translated from their English text (an `en` resource or an edited English translation) instead of the key. If there is none, the key is translated as before.

### In the app host

`UseLibreTranslate` adds a LibreTranslate container:

- It loads only the models of the given languages and the source language (`LT_LOAD_ONLY`, English is always there).
- It keeps the models in the volume `coworkee-libretranslate-models`, which all apps on the machine share (`{app}-libretranslate-models` in a deployment). The first start downloads them; later starts find them in the volume.
- The services with the localization module wait until the container answers `/health`.
- The settings `TranslationProvider` and `TranslationEndpoint` are seeded.

```csharp title="AppHost.cs"
builder.AddCoworkeeApp("myapp", options => options.UseLibreTranslate(["en", "de", "fr", "es", "it"]));
```

If you later switch on a language that is not in the list, its model is not loaded: add the language to the list and restart the app host. To seed another service, call `UseTranslation` and pass its key as a parameter:

```csharp title="AppHost.cs"
var key = builder.AddParameter("translation-key", secret: true);
builder.AddCoworkeeApp("myapp", options => options.UseTranslation("deepL", key));
```

Apps of `coworkee new` read `Parameters:translation-key`, `translation-region` and `translation-email` from the user secrets of the app host:

```bash
dotnet user-secrets --project src/MyApp.AppHost set Parameters:translation-key "<key>"
```

Outside the app host, set the settings on the *Settings* page or as defaults in the configuration (`Coworkee:Settings:Defaults:Localization.TranslationProvider`). In production, run LibreTranslate like any other container (`libretranslate/libretranslate`) and set `TranslationEndpoint` to its address.

### CLI and Studio

`coworkee new --languages en,de,fr,es --translation-provider libreTranslate` offers any of the common languages from the start; those without shipped texts are translated at the first start. `--translation-source de` translates from German. Studio has a *Languages* step with a searchable list of languages and the choice of default and source language. It shows the services side by side, with what each one costs and needs.
