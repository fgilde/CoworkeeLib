# Coworkee for Visual Studio and Rider

Coworkee inside the IDE: for a Coworkee solution, a Coworkee tool window shows the app and its Coworkee version and does what the Coworkee CLI and Studio do, next to your code: update, modules, entities, migrations, texts, options, permissions, database and run.

![The Coworkee tool window in Visual Studio](https://framework.coworkee.de/assets/screenshots/ide-visualstudio-dark.webp)

## What it does

- **Knows the app.** Recognises a Coworkee solution (`.coworkee/app.json`, or `Coworkee.*` packages in `Directory.Packages.props`), shows its Coworkee version and says when a newer one is out. Other solutions are left alone: no window, no command, no process.
- **Update** with a preview first: breaking changes, the upgrade rules it applies and the manual steps with their files.
- **Modules and entities**: add a module or an entity with a property grid (types, references, enums, required, length, unique, money); add, change and remove properties of a generated entity, remove an entity or a module, always with a dry run first. The generated file opens in the editor.
- **Migrations**: applied and pending, a hint when the model has changes, add one.
- **Texts**: every key in every language, missing translations highlighted, edit in place, add a language.
- **Options**, **permissions** with their demo roles, the local **database** (seed, backup, restore, reset), **run** the app with links to it and the Aspire dashboard, and a search of the documentation.
- **Feels native**: follows the IDE's theme, accent colour and font; IDE shortcuts keep working; a **Coworkee** context menu in the solution tree opens the right page (add module, add entity here, texts, migrations).

![Changing a generated entity in Visual Studio](https://framework.coworkee.de/assets/screenshots/ide-visualstudio-entity-dark.webp)

![The Coworkee tool window in Rider](https://framework.coworkee.de/assets/screenshots/ide-rider-light.webp)

![The texts of every language in Rider](https://framework.coworkee.de/assets/screenshots/ide-rider-texts-light.webp)

## Requirements

- Visual Studio 2022 (17.14 or newer) or 2026 (Community, Professional, Enterprise), or Rider 2024.3 or newer.
- The .NET SDK and the Coworkee CLI 0.1.57 or newer. The extension checks the CLI and installs or updates it for you (`dotnet tool install -g coworkee.cli`).

Coworkee is a free .NET application framework: identity, permissions, multi-tenancy, a Blazor admin UI, reporting, AI and an Aspire app host as NuGet packages.

Documentation: [IDE extensions](https://framework.coworkee.de/getting-started/ide-extensions/) · Source: [github.com/fgilde/CoworkeeLib](https://github.com/fgilde/CoworkeeLib)
