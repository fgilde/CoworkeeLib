using System.CommandLine;
using Coworkee.Cli.Generation;
using Coworkee.Cli.Spec;

namespace Coworkee.Cli.Commands;

internal static class NewCommand
{
    private const int AlreadyInstalled = 106;

    private static readonly Argument<string?> Name = Names.Optional("name", "Name of the app, used for projects and namespaces (default: the name in the spec).");
    private static readonly Option<string?> Output = new("--output", "-o") { Description = "Target folder (default: ./<name>, next to the spec with --spec)." };
    private static readonly Option<FileInfo?> SpecFile = new("--spec") { Description = "Create the app from a JSON spec (coworkee spec example); switches given here win over the spec." };
    private static readonly Option<string?> TemplateSpec = new("--template-spec") { Description = "Start from a starter spec of the gallery (coworkee specs list); switches given here win over it.", HelpName = "id" };
    private static readonly Option<bool> NoSamples = new("--no-samples") { Description = "Same as --samples false." };
    private static readonly Option<bool> NoTests = new("--no-tests") { Description = "Same as --tests false." };
    private static readonly Option<bool> Everything = new("--everything") { Description = "Every option on, like the preset Everything of Studio (not --git and --deploy-teardown); switches given here win over it." };
    private static readonly Option<string?> TemplateSource = new("--template-source") { Description = "Install the template from this .nupkg or folder instead of nuget.org." };
    private static readonly Option<string[]> Users = new("--user") { Description = UserSyntax.Description, HelpName = UserSyntax.Format, AllowMultipleArgumentsPerToken = false };

    private static readonly IReadOnlyList<(CliOption Option, Option Symbol)> Switches = [.. OptionCatalog.All.Select(o => (o, Switch(o)))];

    public static Command Create()
    {
        var command = new Command("new", "Create a Coworkee application; coworkee options describes every switch.") { Name, Output, SpecFile, TemplateSpec, NoSamples, NoTests, Everything, TemplateSource, Users };
        foreach (var (_, symbol) in Switches)
        {
            command.Options.Add(symbol);
        }

        return command.Handle(RunAsync);
    }

    public static NewSettings Read(ParseResult result)
    {
        var file = result.GetValue(SpecFile);
        var starter = result.GetValue(TemplateSpec);
        if (file is not null && starter is not null)
        {
            throw new CliException("Use --spec or --template-spec, not both.");
        }

        var spec = file is not null ? ReadSpec(file.FullName) : starter is not null ? SpecsCommand.Read(starter) : new AppSpec();
        var baseDirectory = file?.DirectoryName ?? Environment.CurrentDirectory;
        spec.Name = result.GetValue(Name) ?? spec.Name;
        if (result.GetValue(Everything))
        {
            foreach (var (id, value) in OptionCatalog.Everything)
            {
                spec.Options[id] = OptionCatalog.Find(id)!.Kind == OptionKind.Bool ? bool.Parse(value) : value;
            }
        }

        var trusted = new List<string>();
        foreach (var (option, symbol) in Switches)
        {
            if (result.GetResult(symbol) is { Implicit: false })
            {
                spec.Options[option.Id] = option.Kind switch
                {
                    OptionKind.Bool => result.GetValue((Option<bool?>)symbol) ?? true,
                    OptionKind.File => Typed(result.GetValue((Option<string?>)symbol), trusted),
                    _ => result.GetValue((Option<string?>)symbol),
                };
            }
        }

        if (result.GetValue(NoSamples))
        {
            spec.Options["samples"] = false;
        }

        if (result.GetValue(NoTests))
        {
            spec.Options["tests"] = false;
        }

        spec.Users.AddRange((result.GetValue(Users) ?? []).Select(UserSyntax.Parse));

        var errors = SpecValidator.Validate(spec, baseDirectory, trusted);
        if (errors.Count > 0)
        {
            throw new CliException(string.Join(Environment.NewLine, errors));
        }

        var output = result.GetValue(Output) ?? Path.Combine(baseDirectory, spec.Output ?? spec.Name);
        return new NewSettings(spec, baseDirectory, Path.GetFullPath(output), result.GetValue(TemplateSource), trusted);
    }

    // a file typed on the command line is meant as the person wrote it, relative to the current folder and anywhere on the disk
    private static string? Typed(string? file, List<string> trusted)
    {
        if (file is null || SpecValidator.IsWebAddress(file))
        {
            return file;
        }

        var full = Path.GetFullPath(file);
        trusted.Add(full);
        return full;
    }

    public static AppSpec ReadSpec(string path)
    {
        try
        {
            return SpecJson.Read(File.ReadAllText(path));
        }
        catch (Exception exception) when (exception is IOException or System.Text.Json.JsonException)
        {
            throw new CliException($"Cannot read the spec {path}: {exception.Message}");
        }
    }

    public static string[] InstallArgs(NewSettings settings, string version) => settings.TemplateSource is { } source
        ? ["dotnet", "new", "install", Path.GetFullPath(source), "--force"]
        : ["dotnet", "new", "install", $"Coworkee.Templates@{version}"];

    /// <summary>dotnet new coworkee with every template option that differs from its default; files become the names they get in the app.</summary>
    public static string[] TemplateArgs(NewSettings settings)
    {
        var values = SpecOptions.Resolve(settings.Spec);
        var args = new List<string> { "dotnet", "new", "coworkee", "-n", settings.Spec.Name, "-o", settings.Output };
        foreach (var option in OptionCatalog.All.Where(o => o.TemplateSymbol))
        {
            if (values[option.Id] is { } value && value != option.Default && OptionCatalog.IsActive(option, values))
            {
                args.AddRange([$"--{option.Id}", Assets.TemplateValue(option.Id, value)]);
            }
        }

        return [.. args];
    }

    /// <summary>After dotnet new: files, the modules of the spec, restore, the migration they need and git.</summary>
    public static async Task<int> CompleteAsync(NewSettings settings, CancellationToken cancellationToken)
    {
        var values = SpecOptions.Resolve(settings.Spec);
        var solution = Solution.Find(settings.Output);
        Assets.Copy(settings, values);
        SignInDesignWriter.Write(solution, values);
        DemoUsersWriter.Write(solution, settings.Spec);
        Apps.AppState.Write(settings.Output, settings.Spec);
        if (DeployWorkflowSettings.From(values) is { IsOn: true } deploy)
        {
            Progress("Writing the GitHub deploy workflow");
            await GitHubDeployWorkflow.WriteAsync(solution, deploy, force: true, cancellationToken);
        }

        var index = new SpecIndex(settings.Spec);
        IReadOnlyList<EnumSpec> enums = settings.Spec.Enums;
        foreach (var module in settings.Spec.Modules)
        {
            Progress($"Generating module {module.Name}");
            var entities = module.Entities.Select(e => new EntityModel(solution.Name, module.Name, e, SpecOptions.Mapping(values, e), index)).ToList();
            await FeatureWriter.AddModuleAsync(solution, module.Name, entities, enums, cancellationToken);
            EntityModel.WriteHints(entities);
            enums = [];
        }

        if (LocalFeed.Of(settings.TemplateSource) is { } feed)
        {
            LocalFeed.Add(settings.Output, feed);
        }

        Progress("Restoring packages");
        var exit = await Shell.RunAsync(["dotnet", "restore"], settings.Output, cancellationToken);
        if (exit != 0)
        {
            return exit;
        }

        if (MigrationName(solution, settings.Spec) is { } migration)
        {
            Progress($"Adding the migration {migration}");
            if (await Shell.RunAsync(MigrationsCommand.AddArgs(solution, migration), settings.Output, cancellationToken) != 0)
            {
                Console.WriteLine($"warn  The migration could not be added. Install dotnet-ef (coworkee doctor), then run coworkee migrations add {migration} in {settings.Output}.");
            }
        }

        if (values["git"] == "true")
        {
            Progress("Initializing git");
            await Shell.RunAsync(["git", "init", "--quiet"], settings.Output, cancellationToken);
        }

        return 0;
    }

    /// <summary>Initial when the template left out its migration (other modules than the shipped one), Add... for generated modules, else none.</summary>
    public static string? MigrationName(Solution solution, AppSpec spec) =>
        !Directory.Exists(Path.Combine(Path.GetDirectoryName(solution.Project("Infrastructure"))!, "Migrations")) ? "Initial"
        : spec.Modules.Count > 0 ? "Add" + string.Concat(spec.Modules.Select(m => m.Name))
        : null;

    public static void Progress(string step) => Console.WriteLine($"==> {step}");

    private static Option Switch(CliOption option)
    {
        var description = (option.Default is null ? option.Description : $"{option.Description} (default: {option.Default})") + (option.DependsOn is { } need ? $" Only used with {need}." : string.Empty);
        if (option.Kind == OptionKind.Bool)
        {
            return new Option<bool?>(option.Flag) { Description = description };
        }

        var text = new Option<string?>(option.Flag) { Description = description, HelpName = option.Kind switch { OptionKind.Color => "#rrggbb", OptionKind.File => "file", OptionKind.Multi => string.Join(",", option.Choices!.Select(c => c.Value)), _ => null } };
        if (option is { Kind: OptionKind.Choice, Choices: { } choices })
        {
            text.AcceptOnlyFromAmong([.. choices.Select(c => c.Value)]);
        }

        return text;
    }

    private static async Task<int> RunAsync(ParseResult result, CancellationToken cancellationToken)
    {
        var settings = Read(result);
        foreach (var warning in SpecValidator.Warnings(settings.Spec))
        {
            Console.WriteLine($"warn  {warning}");
        }

        Progress("Installing the template");
        var installed = await Shell.RunAsync(InstallArgs(settings, CliApp.Version), cancellationToken: cancellationToken);
        if (installed != 0 && installed != AlreadyInstalled)
        {
            return installed;
        }

        Progress("Creating the solution");
        var exit = await Shell.RunAsync(TemplateArgs(settings), cancellationToken: cancellationToken);
        if (exit == 0)
        {
            exit = await CompleteAsync(settings, cancellationToken);
        }

        if (exit != 0)
        {
            return exit;
        }

        Console.WriteLine();
        if (SignInInfo.Read(settings.Output) is { } signIn)
        {
            foreach (var line in SignInBox.Lines(signIn))
            {
                Console.WriteLine(line);
            }

            Console.WriteLine();
        }

        Console.WriteLine("Next steps:");
        Console.WriteLine($"  cd {settings.Output}");
        Console.WriteLine("  coworkee run");
        return 0;
    }
}
