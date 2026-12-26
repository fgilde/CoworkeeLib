# Komponenten ersetzen

Du kannst jede Komponente der Shell durch eine eigene ersetzen: Registriere den Ersatz, und er erscheint überall, wo sonst das Original gerendert würde. Du brauchst dafür weder einen Fork noch ein kopiertes Layout.

```csharp
builder.Services.ReplaceComponent<CoworkeeUserMenu, MyUserMenu>();
```

```razor title="MyUserMenu.razor"
<MudMenu Icon="@Icons.Material.Outlined.AccountCircle" Color="Color.Inherit">
    <MudMenuItem Href="/profile">Profile</MudMenuItem>
    <MudMenuItem Href="/help">Help</MudMenuItem>
    <MudMenuItem Href="/bff/logout">Sign out</MudMenuItem>
</MudMenu>
```

Der Ersatz bekommt die Parameter, die das Original bekäme, und muss sie deshalb deklarieren (`[Parameter]`-Eigenschaften mit denselben Namen). Willst du das Original behalten und nur wenig ändern, leitest du davon ab. Ersetzungen, die im Kreis führen, werden beim Start abgelehnt.

## Teile des Layouts

Das Layout ist in Teile zerlegt, du musst also nicht das Ganze ersetzen:

| Komponente | Teil |
|---|---|
| `CoworkeeLayout` | der gesamte Seitenrahmen |
| `CoworkeeAppShell` | Start und Provider ohne den Rahmen, siehe [Ein eigenes Layout](#ein-eigenes-layout) |
| `CoworkeeAppBar` | obere Leiste |
| `CoworkeeBrand` | Logo und Titel in der oberen Leiste |
| `CoworkeeNavMenu` | Inhalt der Navigationsleiste |
| `CoworkeeNavLink` | ein einzelner Menüeintrag |
| `CoworkeeUserMenu` | Benutzermenü |
| `NotificationBell` | Benachrichtigungen |
| `ThemeMenu` | Schnellwahl für Themes mit Farbmustern und Farbmodus |
| `LanguageMenu` | Sprachwahl mit Flaggen |
| `AboutDialog` | Info-Dialog |

Seiten funktionieren genauso: Ersetze `Profile` durch eine eigene Profilseite, und jeder Link zum Profil öffnet deine.

## Ein eigenes Layout

Soll eine App gar nicht wie die Admin-App aussehen, etwa ein Kundenportal neben der internen App, reicht es nicht, einzelne Teile zu ersetzen. Schreib dann ein eigenes Layout und leg `CoworkeeAppShell` darum. `CoworkeeLayout` selbst ist nur der Admin-Rahmen in dieser Shell. Abgesehen von diesem Rahmen erledigt die Shell alles, was `CoworkeeLayout` tut:

- Setup-Prüfung und Weiterleitung zur Anmeldung (`AllowAnonymous`)
- Benutzereinstellungen, Theme, Sprache und Head-Skript
- die MudBlazor-Provider (Theme, Dialoge, Popover, Snackbars)
- den Sitzungswächter (Übernahme beendet, anderswo abgemeldet)
- Live-Einstellungen
- das Ausblenden des Ladebildschirms

```razor title="AppLayout.razor"
@inherits LayoutComponentBase
<CoworkeeAppShell Theme="PortalTheme.Value" DarkMode="false">
    <div class="portal">
        <PortalSidebar />
        <main>@Body</main>
    </div>
</CoworkeeAppShell>
```

| Parameter | |
|---|---|
| `ChildContent` | dein Layout; es bekommt die Shell als `context` (`context.Dark`, `context.ToggleDarkAsync()`) |
| `Theme` | ein festes `MudTheme` statt des Coworkee-Themes des Mandanten (Administration, Themes); dessen eigenes CSS und Logo (Favicon) gelten dann nicht |
| `DarkMode` | `true`/`false` legt den Farbmodus fest, mit `null` (Standard) gilt die Wahl des Benutzers oder das System |

Mehrere Layouts, zum Beispiel ein Haupt- und ein Admin-Layout, teilen sich eine Shell, wenn sie dasselbe äußere Layout angeben (`@layout AppLayout`). Theme, Provider und der gestartete Zustand bleiben dann beim Wechsel erhalten. Kombiniere das mit `Pages.Only()` (unten), damit in so einer App keine Seite der Bibliothek erreichbar ist.

## Info-Dialog

Der Info-Dialog fährt von rechts herein und zeigt die Abschnitte aus `options.About.Sections` der Reihe nach: `AboutHeader` (Logo oder Monogramm, Titel, Version), `AboutCredits` (die Bibliotheken mit Logo und laufender Version), `AboutLinks` (die `AboutLinks` der App) und `AboutFooter` (Runtime und gilde.org-Zeichen). Abschnitte sind normale Komponenten, du kannst sie also entfernen, einfügen oder austauschen. Auch die Credits sind eine Liste.

```csharp
builder.Services.AddCoworkeeClient(baseAddress, options =>
{
    options.About.Sections.Remove(typeof(AboutCredits));
    options.About.Sections.Insert(1, typeof(LicenseSection));
    options.About.Credits.Add(new AboutCredit("MyLib", "https://example.org", Icons.Material.Outlined.Extension, AboutVersion.Of(typeof(MyLib).Assembly)));
});
```

Für einen ganz anderen Dialog ersetzt du ihn: `builder.Services.ReplaceComponent<AboutDialog, MyAbout>();`. `MyAbout` ist ein normaler `MudDialog`.

## Seiten der Bibliothek

Die Admin-Seiten der Bibliothek liegen unter einem eigenen Präfix: `/cw/admin/users`, `/cw/admin/settings` und so weiter. `/admin` bleibt frei für deine eigenen Admin-Seiten, und ein Update der Bibliothek kann dir keine Adresse wegnehmen, die deine App schon nutzt. Die übrigen Seiten (`/files`, `/chat`, `/people/{id}`, `/profile`, `/settings`, `/notifications`, `/assistant`, `/workflows/approvals`, `/search`, `/data/export-schedules`, `/reports`, mit CMS-Seiten `/pages/{slug}`) behalten ihre kurzen Adressen.

```csharp
builder.Services.AddCoworkeeClient(baseAddress, options =>
{
    options.PagePrefix = "/cw";                        // Standard; "" behält die alten /admin/...-Adressen
    options.Pages.Replace<MyUsers>("users")              // deine Komponente unter der Adresse der Bibliothek, mit denselben Parametern
        .Replace("user", "/team/{Id}")                // Links und alte Adressen führen zu deiner eigenen Seite
        .Disable("backups");                            // Menüeintrag und Adresse sind weg
});
```

Eine getrennte App, aus der die Administration nicht erreichbar sein darf (ein Kunden-Frontend), behält nur die Seiten, die sie angibt, und schaltet alle anderen ab. `Only()` ohne Schlüssel behält keine:

```csharp
options.Pages.Only("profile");   // nur die Profilseite der Bibliothek; /cw/admin/... und der Rest finden nichts, ihre Links und Menüeinträge verschwinden
options.Pages.Only();            // gar keine Seite der Bibliothek
```

Lässt du die Assembly der Bibliothek aus den `AdditionalAssemblies` des Routers (und aus `AddAdditionalAssemblies` des Hosts) heraus, fällt auch die Catch-all-Route weg. Dann führt selbst die Adresse einer behaltenen Seite ins Leere, und der Router zeigt sein `NotFound`.

Alte Adressen funktionieren weiter: `/admin/users/…` in einem Lesezeichen, einer Mail oder einer Push-Benachrichtigung leitet auf die aktuelle Adresse um. Menü, Befehlspalette und die Links zwischen den Seiten nutzen alle dieselbe Registrierung (`CoworkeePages.Href(path)`). Eine Seite, die du ersetzt oder abschaltest, ist deshalb überall ersetzt oder verschwunden. Links vom Server (Benachrichtigungen, Mails) nutzen die alte Adresse, und der Client löst sie auf.

So funktioniert es: Eine Catch-all-Seite der Bibliothek (`CoworkeePageHost`, Route `/{*Path}`) zeigt die Seiten der Bibliothek an. Seiten deiner App haben immer Vorrang, deine eigene Seite `/admin/ai` gerät also nie mit der Bibliothek in Konflikt. Bei einer unbekannten Adresse erscheint die `NotFoundPage` des Routers, wenn du eine gesetzt hast, sonst ein kurzes „Nicht gefunden.“ im Layout.

Eine Bibliotheksseite darf ihre Route mit einem Catch-all-Parameter beenden (`{*Slug}`, der Rest der Adresse mit seinen Schrägstrichen, z. B. `pages/{*Slug}` des CMS). Solche Routen werden nach allen anderen geprüft, deshalb wird `pages/new` einer anderen Seite nie zum Slug `new`.

Schlüssel: `users`, `user`, `user-fields`, `groups`, `roles`, `role`, `custom-permissions`, `clients`, `scopes`, `api-keys`, `sessions`, `settings`, `sign-in`, `ai-settings`, `ai-tool-calls`, `audit`, `security-log`, `request-log`, `backups`, `data-transfer`, `export-schedules`, `editions`, `languages`, `translations`, `mail-settings`, `mail-templates`, `mail-template`, `mail-campaigns`, `mail-log`, `send-notification`, `retention`, `rate-limits`, `services`, `system-status`, `environment`, `tenants`, `themes`, `header`, `navigation`, `dialog-options`, `webhooks`, `alerts`, `approvals`, `elsa-workflows`, `assistant`, `chat`, `chat-app` (der [Chat für sich](../modules/chat.md#der-chat-als-eigene-app) unter `/chat/app`), `person`, `files`, `notifications`, `profile`, `search`, `user-settings`, `developer` (das [Entwicklerportal](../web/developer-portal.md) unter `/developer` und `/api-docs`; abgeschaltet verschwinden auch die Einträge *Übersicht*, *Referenz* und *SDKs* der Navigationsgruppe *API*), `web-components` (die Web-Komponenten des Portals unter `/developer/web-components`, mit der Einstellung *Herkunft der Web-Komponenten* für alle, die Einstellungen verwalten; ihr Eintrag in der Gruppe *API* erscheint, solange die API Web-Komponenten ausliefert), `web-component` (eine Web-Komponente unter `/developer/web-components/{tag}`: Attribute, Live-Vorschau, HTML, Ereignisse), `view` (eine Seite des Servers oder eine andere Website eines Navigationseintrags in einem Rahmen im Layout, `/view?entry=<key>`, siehe [Wie ein Eintrag öffnet](client.md#wie-ein-eintrag-offnet)), mit Reporting dazu `reports`, `report`, `report-new`, `report-subscriptions`, `report-data`, mit Client-Entities `local-copies`, mit dynamischen Entitäten `dynamic-list`, `dynamic-record`, `dynamic-schemas`, `dynamic-schema`, `dynamic-value-lists`, `dynamic-mappings`, mit externen APIs `external-apis`, mit CMS-Seiten `cms-page`, `cms-pages`, `cms-page-new`, `cms-page-edit`, mit Dokumentvorlagen `pdf-templates`, `pdf-template`. Mit einem unbekannten Schlüssel startet die App nicht.

### Ein eigenes Personenprofil

Der Eintrag *Profil* in jedem Avatar-Menü und die `@`-Erwähnungen im Chat führen zur Personenseite (`/people/{id}`, Schlüssel `person`). Hat deine App ein eigenes Personenprofil, etwa eine HR-App mit Mitarbeiterakten, leitest du sie dorthin:

```csharp
options.Pages.Replace("person", "/hr/people/{Id}");   // Links gehen auf deine Seite; {Id} ist die Benutzer-Id
```

Deine Seite bekommt die Benutzer-Id und sucht dazu ihren eigenen Datensatz. Soll deine Seite selbst unter `/people/{id}` liegen, gib ihr diese Route (`@page "/people/{Id:guid}"`): Seiten der App haben Vorrang vor denen der Bibliothek, und die Links bleiben, wie sie sind. `options.Pages.Replace<MyPerson>("person")` rendert stattdessen deine Komponente unter der Adresse der Bibliothek.

## Ersetzen oder beitragen

Verwende die Erweiterungspunkte, wo sie passen: `INavigationContributor` für Menüeinträge, `IAppBarContributor` für die obere Leiste, `NavigationMenuOptions` zum Ausblenden und Sortieren. Ersetze eine Komponente, wenn du anderes Markup oder Verhalten brauchst.
