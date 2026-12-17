# IDE extensions

The Coworkee extensions for **Visual Studio** and **Rider** bring the [command line](cli.md) and [Coworkee Studio](studio.md) into the IDE. Open a Coworkee solution and the IDE shows its Coworkee version, says when a newer one is out and opens a **Coworkee** tool window next to your code: update, modules, entities, migrations, texts, options, permissions, database and run, in the colours and font of the IDE. Other solutions are left alone: no window, no command, no process.

![The Coworkee tool window: overview of an app](../assets/screenshots/ide-overview-dark.webp)

## Install

| Where | |
|---|---|
| Visual Studio 2022 (17.14 or newer) and 2026 (Community, Professional, Enterprise) | [Visual Studio Marketplace](https://marketplace.visualstudio.com/items?itemName=fgilde.Coworkee), or **Extensions → Manage Extensions** and search for *Coworkee* |
| Rider 2024.3 and newer | [JetBrains Marketplace](https://plugins.jetbrains.com/plugin/de.coworkee.ide), or **Settings → Plugins → Marketplace** and search for *Coworkee* |
| Both, from the release | download [Coworkee for Visual Studio (`.vsix`)](https://github.com/fgilde/CoworkeeLib/releases?ide=vsix) or [Coworkee for Rider (`.zip`)](https://github.com/fgilde/CoworkeeLib/releases?ide=zip), version IDE_VERSION ([release notes](https://github.com/fgilde/CoworkeeLib/releases?ide=release)); open the `.vsix` to install it, in Rider **Settings → Plugins → ⚙ → Install Plugin from Disk** |
| Both, from Coworkee Studio | **Extensions** in the title bar, see [below](#from-coworkee-studio) |

The extension recognises a Coworkee solution by `.coworkee/app.json` or by `<CoworkeeVersion>` or `Coworkee.*` packages in `Directory.Packages.props`, so apps made before the extensions existed are recognised too.

### From Coworkee Studio

The **Extensions** button in the title bar of the Studio lists every Visual Studio install (through `vswhere`) and every Rider version on this machine, each with the installed extension version and the newest one from the GitHub releases. **Install**, **Update** and **Remove** work per IDE. The IDE has to be closed for that: the card says so and continues once it is. A freshly installed extension loads with the next start of the IDE.

![Coworkee Studio: the extensions per IDE](../assets/screenshots/studio-extensions-light.webp)

## The CLI behind it

The extensions are thin shells: every page is served by the Coworkee CLI on your machine (`coworkee ide`), so the IDEs show the same pages and they change with the CLI, not with the extension.

- **CLI 0.1.57 or newer** is needed. When it is missing or older, the IDE shows a notification with **Install** or **Update**; that runs `dotnet tool install -g coworkee.cli` (or `update`) and shows its output in the *Coworkee* output.
- Without a .NET SDK the notification links to the download instead.
- The CLI is taken from the environment variable `COWORKEE_CLI` (a path to `coworkee.exe`, for local builds), else from `PATH`, else from `~/.dotnet/tools`.

### `coworkee ide`

The shells start it; you need it only to see the pages in a browser or to build a shell for another editor.

```bash
coworkee ide --solution C:\dev\Shop --theme dark --lang en
```

| Option | |
|---|---|
| `--solution <folder>` | The Coworkee solution (default: the current folder) |
| `--parent <pid>` | Process id of the IDE; the host ends when it exits |
| `--theme dark\|light` | Colour mode (default `dark`) |
| `--accent`, `--background`, `--foreground` `#rrggbb` | Colours of the IDE |
| `--font <family>`, `--font-size <points>` | Font of the IDE (the size with a dot, `9.5`) |
| `--lang <code>` | `en`, `de`, `fr`, `es`, `it`, `nl`, `pl` or `pt` (default: the system's) |

The host listens on `127.0.0.1` on a free port and prints one JSON line, `{"url":"http://127.0.0.1:<port>/?token=<random>"}`. The token becomes a cookie; a request without it gets 403, so other local processes cannot drive the pages. It ends when the parent process exits or stdin closes. Logs go to stderr; stdout and stdin carry only the protocol, one JSON object per line:

| Direction | Line | |
|---|---|---|
| IDE → host | `{"theme":"dark","accent":"#7160e8","background":"#1f1f1f","foreground":"#e6e6e6","font":"Segoe UI","fontSize":9}` | The IDE changed its theme; the pages recolour |
| IDE → host | `{"navigate":"/entities/new?module=Sales"}` | Open a page (context menus); only paths of the app |
| host → IDE | `{"open":"C:\\dev\\Shop\\src\\Shop.Sales\\Domain\\Invoice.cs","line":12}` | Open a generated file in the editor |
| host → IDE | `{"notify":"Migration AddInvoices added","level":"info"}` | A notification (`info`, `warning`, `error`) |
| host → IDE | `{"reloadSolution":true,"files":[...]}` | Projects or the solution changed on disk |
| host → IDE | `{"version":"0.1.56","latest":"0.1.57"}` | The app's Coworkee version and the newest, for the status bar |

## The pages

The bar on the left switches between the pages. In a narrow tool window (below 600 pixels, the usual width when docked at the side) a menu on top takes its place: it shows the current page and lists the same pages, also with the keyboard (Enter opens it, the arrow keys choose). Resizing switches between the two and keeps the page you are on; long operations (update, migrations, database, run) stream their output into a log panel at the bottom and keep their buttons disabled while they run. A failure shows the CLI's message, never an empty pane.

### Overview

App name and folder, its Coworkee version and whether a newer one is out, the modules with their entity counts, the migrations, the options that differ from the defaults and a button for `coworkee doctor`.

### Assistant

![The Assistant page of the tool window: the answer with the tool calls it made](../assets/screenshots/ide-assistant-light.webp)

In a narrow tool window the page shrinks to the chat under the page menu:

![The Assistant page in a narrow tool window](../assets/screenshots/ide-assistant-narrow-dark.webp){ width=360 }

A chat with an AI coding tool installed on this computer (Claude Code, OpenAI Codex CLI or Gemini CLI), in the solution's folder and connected to `coworkee mcp`; it runs on your own account and quota of that tool. The answer streams in with its tool calls; **Cancel** stops the run, **New conversation** starts over, and the conversation stays while you open other pages. **May change the app** (files and Coworkee commands) is off by default. Projects the run added or changed are reloaded in the IDE. See [Assistant](assistant.md).

### Update

Runs `coworkee update --dry-run` first and shows what the update would change: the version, breaking changes, the upgrade rules it applies and the manual steps with their files. **Update** runs it for real. See [`coworkee update`](cli.md#other-commands).

### Modules and entities

**Add module** takes the module, its first entity and the properties in a grid (name, type including references and enums, required, length, unique, money) and shows the command it runs underneath. **Add entity** does the same for another entity of a module. Opening an existing entity lists its properties: add, change and remove them, or remove the entity; the page shows the dry run first and writes only after you confirm. These are the verbs of [Changing generated entities](cli.md#changing-generated-entities); code that no longer has the generated shape is listed, not changed. Afterwards the main generated file opens in the editor.

![Add module](../assets/screenshots/ide-modules-new-light.webp)

![Add entity](../assets/screenshots/ide-entities-new-light.webp)

![Changing an entity](../assets/screenshots/ide-entities-edit-dark.webp)

### Migrations

The migrations of the app, applied or pending when the app runs, a hint when the model has changes without a migration, and a field to add one (`coworkee migrations add`).

![Migrations](../assets/screenshots/ide-migrations-light.webp)

### Texts

All keys of `Localization/<culture>.json` as a grid, one column per language. Missing translations are highlighted, **Missing only** filters them, a cell saves when you leave it. Languages are added from here, and the library texts of a language are copied with `texts export` (see [Localization](../modules/localization.md#changing-library-texts)).

![Texts](../assets/screenshots/ide-texts-dark.webp)

### Options

The [options](cli.md#options) of the app as switches and fields with their descriptions; a change runs `coworkee add` or `coworkee remove` with a dry run first. When the app's `.coworkee/app.json` is out of date (options wired by hand), the page shows what the app's packages say and names those options in a note; `coworkee add` stores the corrected state.

![Options](../assets/screenshots/ide-options-dark.webp)

### Permissions

The app's permission constants with group, display name, parent and the demo roles that have them, read from the definitions and `DemoSeed.cs`. Filter by text or role.

![Permissions](../assets/screenshots/ide-permissions-light.webp)

### Database, run and docs

**Database** seeds, backs up, restores and resets the local database (restore and reset ask first). **Run** starts and stops `coworkee run` and links the app, the API, the auth server and the Aspire dashboard. **Docs** searches this website; results open in the browser.

![Database](../assets/screenshots/ide-database-light.webp)

![Run](../assets/screenshots/ide-run-light.webp)

## Visual Studio

![Visual Studio: the Coworkee tool window next to Solution Explorer, with its Coworkee context menu](../assets/screenshots/ide-visualstudio-dark.webp)

- The window: **View → Other Windows → Coworkee**. Its caption shows the app's Coworkee version.
- An info bar says when the CLI is missing or old and when the app can be updated (**Show the update** opens the Update page).
- Solution Explorer: the context menu of the solution, a project, a folder or a file has a **Coworkee** submenu with *Add module…*, *Add entity here…* (the module of the clicked project or folder is preselected), *Texts* and *Migrations*.
- Typing stays in the page; Visual Studio's shortcuts (build, debug, `Ctrl+Q`, ...) still work while it has the focus.
- When the CLI changed the solution file (a new module), Visual Studio asks to reload the solution as usual; changed projects are reloaded.
- The pages run in WebView2 with a profile under `%LOCALAPPDATA%\Coworkee\VisualStudio\WebView2`.

![Visual Studio: changing a generated entity in the Coworkee tool window](../assets/screenshots/ide-visualstudio-entity-dark.webp)

## Rider

![Rider: the Coworkee tool window next to the editor, the Coworkee version in the status bar](../assets/screenshots/ide-rider-light.webp)

- The window: the **Coworkee** tool window on the right. The status bar shows `Coworkee 0.1.56`, and `· 0.1.57 available` when there is a newer version; a click opens the window.
- Notifications for the CLI and the update; the context menu of the solution and of projects in the Explorer has the same **Coworkee** submenu as in Visual Studio.
- Generated files open in the editor; Rider picks up the changed files and projects.
- The pages run in the embedded browser (JCEF).

![Rider: the texts of every language in the Coworkee tool window](../assets/screenshots/ide-rider-texts-light.webp)

## Troubleshooting

| What you see | What to do |
|---|---|
| No Coworkee window or menu | The solution is not recognised: it needs `.coworkee/app.json` or `Coworkee.*` packages in `Directory.Packages.props`. |
| "The Coworkee CLI is not installed" | **Install** in the notification, or `dotnet tool install -g coworkee.cli`. An IDE started before the install still finds it in `~/.dotnet/tools`. |
| "The .NET SDK was not found" | Install the [.NET SDK](https://dotnet.microsoft.com/download), then restart the IDE. |
| Rider: "The embedded browser (JCEF) is not available" | Happens with remote development and some Linux setups. **Open in browser** shows the same pages in your browser. |
| Visual Studio: "The WebView2 runtime is missing" | Install the [WebView2 runtime](https://go.microsoft.com/fwlink/p/?LinkId=2124703), or use **Open in browser**. |
| "Coworkee stopped" | The host process ended; the pane shows its last messages and **Restart** starts it again. |
| A local build of the CLI | Point `COWORKEE_CLI` at its `coworkee.exe` before starting the IDE. |
