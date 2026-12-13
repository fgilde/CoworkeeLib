# Coworkee for Visual Studio and Rider

**[Coworkee](https://framework.coworkee.de)** is a free, open source .NET 10 application framework: identity and sign-in, permissions, multi-tenancy, a Blazor admin UI, data tables, reporting, documents, AI, realtime and an Aspire app host, as NuGet packages. This extension brings it into the IDE: open a Coworkee solution and a **Coworkee** tool window shows the app and its Coworkee version and does what the Coworkee CLI and Coworkee Studio do, right next to your code.

[Website](https://framework.coworkee.de) · [Documentation of the extension](https://framework.coworkee.de/getting-started/ide-extensions/) · [Getting started with Coworkee](https://framework.coworkee.de/getting-started/cli/) · [Source on GitHub](https://github.com/fgilde/CoworkeeLib)

![The Coworkee tool window in Visual Studio with the Coworkee menu of the Solution Explorer](images/ide-visualstudio-dark.png)

## What it does

- **Knows your app.** Recognises a Coworkee solution (`.coworkee/app.json`, or `Coworkee.*` packages in `Directory.Packages.props`), shows its Coworkee version and tells you when a newer one is out. Other solutions are left alone: no window, no command, no process.
- **Update with a preview.** Breaking changes, the upgrade rules it applies and the manual steps with their files, before anything changes.
- **Modules and entities.** Add a module or an entity with a property grid (types, references, enums, required, length, unique, money). Add, change and remove properties of a generated entity, remove an entity or a whole module, always with a dry run first. The generated file opens in the editor.
- **Migrations.** Applied and pending ones, a hint when the model has changes without a migration, add one with a click.
- **Texts.** Every key in every language, missing translations highlighted, edit in place, add a language.
- **Options, permissions, database, run.** Turn template options on and off, see every permission with its demo roles, seed, back up, restore or reset the local database, and run the app with links to it and to the Aspire dashboard. A search of the documentation is built in.
- **Feels native.** Follows the IDE's theme, accent colour and font, IDE shortcuts keep working, and a **Coworkee** menu in the Solution Explorer opens the right page: add module, add entity here, texts, migrations.

![Changing a generated entity: the changes are shown before anything is written](images/ide-visualstudio-entity-dark.png)

## Visual Studio and Rider

The same tool window, project menu and pages exist in both IDEs: search for *Coworkee* in the Visual Studio Marketplace (**Extensions → Manage Extensions**) or in Rider's plugin marketplace (**Settings → Plugins**). Rider adds a status bar widget with the app's Coworkee version.

![The Coworkee tool window in Rider](images/ide-rider-light.png)

## Requirements

- Visual Studio 2022 (17.14 or newer) or Visual Studio 2026 (Community, Professional, Enterprise); or Rider 2024.3 or newer.
- The .NET 10 SDK. The extension needs the Coworkee CLI 0.1.57 or newer and offers to install or update it for you (`dotnet tool install -g coworkee.cli`).
- New to Coworkee? `dotnet tool install -g coworkee.cli`, then `coworkee new Shop` creates an app, or `coworkee ui` starts Coworkee Studio, a desktop wizard that also installs this extension.

## Links

- Website and documentation: [framework.coworkee.de](https://framework.coworkee.de)
- This extension: [IDE extensions](https://framework.coworkee.de/getting-started/ide-extensions/)
- Changelog: [framework.coworkee.de/reference/changelog](https://framework.coworkee.de/reference/changelog/)
- Issues and source: [github.com/fgilde/CoworkeeLib](https://github.com/fgilde/CoworkeeLib)

Coworkee is MIT licensed.
