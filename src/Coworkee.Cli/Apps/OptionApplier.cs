using System.Text.RegularExpressions;
using Coworkee.Cli.Commands;
using Coworkee.Cli.Spec;

namespace Coworkee.Cli.Apps;

/// <summary>
/// Turns options of an existing app on or off: the template is generated with the app's options and with the new ones,
/// the difference is merged into the app (<see cref="TemplateMerge"/>), then restore and a migration when the model changed.
/// </summary>
internal static partial class OptionApplier
{
    public static async Task<ApplyResult> RunAsync(Solution solution, AppSpec current, AppSpec target, string migration, ApplyOptions options, CancellationToken cancellationToken)
    {
        var work = Directory.CreateTempSubdirectory("coworkee-add-").FullName;
        try
        {
            var hive = options.Hive ?? await InstallAsync(solution, Path.Combine(work, "hive"), options.TemplateSource, cancellationToken);
            var before = await GenerateAsync(current, Path.Combine(work, "before"), hive, cancellationToken);
            var after = await GenerateAsync(target, Path.Combine(work, "after"), hive, cancellationToken);
            // the template generates a new password each time: both outputs get the app's (or one of them), so it is no change to merge
            if ((AdminPassword(solution.Root) ?? AdminPassword(before)) is { } password)
            {
                UsePassword(before, password);
                UsePassword(after, password);
            }

            var migrations = $"src/{solution.Name}.Infrastructure/Migrations/";
            var plan = TemplateMerge.Plan(before, after, solution.Root, p => p.StartsWith(migrations, StringComparison.Ordinal));
            if (options.DryRun || (options.RequireClean && plan.Any(s => s.Action == MergeAction.Conflict)))
            {
                return new(plan, [], false);
            }

            var rejects = TemplateMerge.Apply(solution.Root, plan);
            foreach (var id in AddPackageVersions(solution.Root, after))
            {
                Console.WriteLine($"package  Directory.Packages.props: {id}");
            }

            AppState.Write(solution.Root, target);
            if (options.Migration)
            {
                await MigrateAsync(solution, migration, cancellationToken);
            }

            return new(plan, rejects, true);
        }
        finally
        {
            try
            {
                Directory.Delete(work, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>The Coworkee version of the app, from Directory.Packages.props.</summary>
    public static string? Version(string root) =>
        Path.Combine(root, "Directory.Packages.props") is var props && File.Exists(props) && CoworkeeVersion().Match(File.ReadAllText(props)) is { Success: true } match
            ? match.Groups[1].Value
            : null;

    /// <summary>The template of the app's version: --template-source, a Coworkee.Templates package in the app's local feed, else nuget.org.</summary>
    private static async Task<string> InstallAsync(Solution solution, string hive, string? source, CancellationToken cancellationToken)
    {
        var version = Version(solution.Root) ?? throw new CliException("Directory.Packages.props has no <CoworkeeVersion>.");
        var local = LocalFeed.Folders(solution.Root).Select(f => Path.Combine(f, $"Coworkee.Templates.{version}.nupkg")).FirstOrDefault(File.Exists);
        var package = source is not null ? Path.GetFullPath(source) : local ?? $"Coworkee.Templates@{version}";
        if (await Shell.RunAsync(["dotnet", "new", "install", package, "--debug:custom-hive", hive], cancellationToken: cancellationToken) != 0)
        {
            throw new CliException($"The template {package} could not be installed. Pass --template-source with the Coworkee.Templates package of version {version}.");
        }

        return hive;
    }

    private static async Task<string> GenerateAsync(AppSpec spec, string output, string hive, CancellationToken cancellationToken)
    {
        string[] args = [.. NewCommand.TemplateArgs(new NewSettings(spec, ".", output, null)), "--debug:custom-hive", hive];
        if (await Shell.RunAsync(args, cancellationToken: cancellationToken) != 0)
        {
            throw new CliException("dotnet new coworkee failed; see above.");
        }

        // the sign-in design beyond the app host is written after dotnet new, so it is part of the difference too
        Generation.SignInDesignWriter.Write(Solution.Find(output), SpecOptions.Resolve(spec));
        return output;
    }

    public static async Task MigrateAsync(Solution solution, string migration, CancellationToken cancellationToken)
    {
        if (await Shell.RunAsync(["dotnet", "restore"], solution.Root, cancellationToken) != 0)
        {
            Console.WriteLine("warn  dotnet restore failed; fix it, then run coworkee migrations add " + migration);
            return;
        }

        var infrastructure = solution.Project("Infrastructure");
        if (await Shell.RunAsync(["dotnet", "ef", "migrations", "has-pending-model-changes", "--project", infrastructure, "--startup-project", infrastructure], solution.Root, cancellationToken) == 0)
        {
            Console.WriteLine("The database model did not change; no migration needed.");
            return;
        }

        if (await Shell.RunAsync([.. MigrationsCommand.AddArgs(solution, migration), "--no-build"], solution.Root, cancellationToken) != 0)
        {
            Console.WriteLine($"warn  The migration could not be added. Install dotnet-ef (coworkee doctor), then run coworkee migrations add {migration}.");
        }
    }

    /// <summary>
    /// The generated administrator password of the app, from DemoUsers.cs or, where the app set its own there, LOGIN.md:
    /// both template outputs get it, so DemoUsers.cs and LOGIN.md differ in nothing else.
    /// </summary>
    internal static string? AdminPassword(string root) =>
        new[] { Directory.EnumerateFiles(Path.Combine(root, "src"), "DemoUsers.cs", SearchOption.AllDirectories).FirstOrDefault(), Path.Combine(root, "LOGIN.md") }
            .Where(File.Exists).Select(f => SeedPassword().Match(File.ReadAllText(f!))).FirstOrDefault(m => m.Success)?.Value;

    /// <summary>
    /// Adds the template's PackageVersion of every package a project references that Directory.Packages.props does not list
    /// (the props of an app rarely merge cleanly; without the version the restore fails with NU1010). Returns the packages added.
    /// </summary>
    internal static IReadOnlyList<string> AddPackageVersions(string root, string template)
    {
        var props = Path.Combine(root, "Directory.Packages.props");
        var templateProps = Path.Combine(template, "Directory.Packages.props");
        if (!File.Exists(props) || !File.Exists(templateProps))
        {
            return [];
        }

        var text = File.ReadAllText(props);
        var listed = PackageVersion().Matches(text);
        var known = listed.Select(m => m.Groups["id"].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var offered = PackageVersion().Matches(File.ReadAllText(templateProps)).DistinctBy(m => m.Groups["id"].Value, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(m => m.Groups["id"].Value, m => m.Groups["element"].Value, StringComparer.OrdinalIgnoreCase);
        var missing = Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(root, f).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(d => d is "bin" or "obj" or "node_modules"))
            .SelectMany(f => PackageReference().Matches(File.ReadAllText(f)).Select(m => m.Groups["id"].Value))
            .Where(id => !known.Contains(id) && offered.ContainsKey(id)).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        if (missing.Count == 0 || listed.Count == 0)
        {
            return [];
        }

        var last = listed[^1];
        var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = string.Concat(missing.Select(id => newline + last.Groups["indent"].Value + offered[id]));
        File.WriteAllText(props, text.Insert(last.Index + last.Length, lines));
        return missing;
    }

    private static void UsePassword(string folder, string password)
    {
        var demoUsers = Directory.EnumerateFiles(folder, "DemoUsers.cs", SearchOption.AllDirectories).FirstOrDefault();
        if (demoUsers is null || SeedPassword().Match(File.ReadAllText(demoUsers)) is not { Success: true } generated)
        {
            return;
        }

        foreach (var file in new[] { demoUsers, Path.Combine(folder, "LOGIN.md") }.Where(File.Exists))
        {
            File.WriteAllText(file, File.ReadAllText(file).Replace(generated.Value, password, StringComparison.Ordinal));
        }
    }

    [GeneratedRegex("<CoworkeeVersion>([^<]+)</CoworkeeVersion>")]
    private static partial Regex CoworkeeVersion();

    [GeneratedRegex(@"^(?<indent>[ \t]*)(?<element><PackageVersion\s+Include=""(?<id>[^""]+)""[^>]*/>)", RegexOptions.Multiline)]
    private static partial Regex PackageVersion();

    [GeneratedRegex(@"<(?:CoworkeePackage|PackageReference)\s+Include=""(?<id>[^""]+)""")]
    private static partial Regex PackageReference();

    [GeneratedRegex("Cw1![0-9a-fA-F]{32}")]
    private static partial Regex SeedPassword();
}
