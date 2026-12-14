# Coworkee.Templates

`dotnet new` template for a complete Coworkee application: Aspire app host, API, OpenIddict auth server, Blazor WebAssembly with BFF, migrations worker and Postgres, SQL Server or SQLite.

```bash
dotnet new install Coworkee.Templates
dotnet new coworkee -n Shop
cd Shop
dotnet run --project src/Shop.AppHost
```

| Option | Default | |
|---|---|---|
| `--samples` | `true` | Catalog and Documents sample modules with pages |
| `--keycloak` | `false` | Keycloak container as external sign-in |
| `--tests` | `true` | API, migration, app host and page tests |
| `--title` | name | Display title of the app |
| `--auditing`, `--notifications`, `--chat`, `--ai`, `--backup` | `true` | Modules of the default app |
| `--files`, `--features`, `--social`, `--workflows`, `--elsa`, `--extendedAttributes`, `--elasticsearch` | `false` | Optional modules (`--elsa` needs `--workflows`) |
| `--searchEngine` | `elasticsearch` | `openSearch` or `meilisearch` (with `--elasticsearch`), the container of that engine |
| `--eventBus` | `none` | `inProcess` or `rabbitMq` (with a RabbitMQ container) |
| `--clientEntities` | `false` | Browser copies of OData sets |
| `--storage` | `fileSystem` | `azureBlob` with Azurite in the app host |
| `--theme` | `Ocean` | `Coworkee`, `Classic`, `Forest`, `Midnight`, `Sunset`, `HighContrast`, `Octo`, `Code`, `Arctic`, `Vampire`, `Solar`, `Atom`, `Paper`, `Aubergine`, `GitHub`, `LinkHub`, `Terminal`, `Slate`, `Ember`, `Mint` |
| `--primaryColor`, `--secondaryColor` | | Brand colors `#rrggbb`: an app theme as default |
| `--logo` | `coworkee-icon.svg` | File name in `wwwroot` of the web client (copy the file there) |
| `--signInLayout`, `--signInMedia`, `--signInMediaSide`, `--signInBackground` | `Slide`, none, `Left`, none | Design of the sign-in pages: `Card`, `Split`, `Slide`, `Spotlight`, `Poster`, `Stack` or `Minimal`, the media of the second background and its side, the image or video behind the page (fills, surface, animation and the rest are written by `coworkee new` into `Coworkee:Auth:Design`) |
| `--loadingScreen` | `Animated` | Background of the loading screen: `Animated`, `SignInMedia` (the sign-in media, with every layout) or `Plain` |
| `--languages`, `--defaultLanguage` | all shipped, `en` | Languages offered from the start (`en,de`) and the default one |
| `--colorMode`, `--registration` | `system`, `false` | Seeded color mode and self registration |
| `--githubActions`, `--devcontainer` | `false` | CI workflow and dev container |

With other modules than the default ones the app has no migration yet: run `coworkee migrations add Initial`. The [Coworkee CLI](https://framework.coworkee.de/getting-started/cli/) does that, copies logo and media and adds generated modules with entities (`coworkee new --spec`).

In Visual Studio (*New Project*, **Coworkee application**) the dialog shows only the options that keep the shipped migration (`.template.config/ide.host.json`), and F5 starts the app host. Texts for the dialogs live in `.template.config/template.json` (from the CLI's option catalog) and `localize/`; `TemplateHostTests` in `tests/Coworkee.Cli.Tests` checks them and `COWORKEE_WRITE_TEMPLATE_TEXTS=1` rewrites the translations.

Use a simple name (letters and digits). The generated app references the Coworkee packages of the same version as this template. The seeded users and their generated passwords are in `LOGIN.md` of the solution (from `src/<Name>.Migrations/DemoUsers.cs`).

The [Coworkee CLI](https://www.nuget.org/packages/Coworkee.Cli) (`coworkee new`) wraps this template. Docs: https://framework.coworkee.de/

## Testing the template from source

`content/CoworkeeApp/Directory.Packages.props` holds the placeholder `COWORKEE_VERSION`; `dotnet pack` writes the package version in its place (`Coworkee.Templates.csproj`), so the template from nuget.org and every `.nupkg` are complete. Installed straight from this folder (`coworkee new --template-source templates/Coworkee.Templates`, `dotnet new install templates/Coworkee.Templates`) the placeholder stays and `dotnet restore` fails. Either pack first and pass the `.nupkg`, or let the new app reference this checkout's projects instead of packages:

1. in the app's `Directory.Packages.props` set `<CoworkeeVersion>` to the version of the checkout (`Directory.Build.props` of the repository);
2. in the app's `Directory.Build.props` add `<CoworkeeReferenceMode>Project</CoworkeeReferenceMode>` and `<CoworkeeRoot>C:\src\coworkee\</CoworkeeRoot>` (with the trailing backslash; `Directory.Build.targets` turns the Coworkee packages into project references and imports their build targets);
3. `dotnet restore`, then `coworkee migrations add Initial` when the app has other modules than the default ones.

Uninstall the folder afterwards (`dotnet new uninstall <full path of this folder>`), else it shadows the template from nuget.org.
