using System.Text.RegularExpressions;
using Coworkee.Cli.Spec;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Coworkee.Cli.Generation;

/// <summary>
/// Removes a generated entity or module with its wiring: the files the generator wrote, the lines it added to the module class, the web client,
/// the solution, the database module, the demo roles and .coworkee/app.json. Code that still uses it is listed, not changed.
/// </summary>
internal static class FeatureRemover
{
    public static EditPlan Entity(Solution solution, ExistingEntity entity)
    {
        var plan = new EditPlan(solution);
        var files = entity.Files;
        foreach (var other in ExistingModel.Entities(solution).Where(e => !(e.Module == entity.Module && e.Name == entity.Name)))
        {
            if (Uses(solution, new EntityFiles(solution.Name, other.Module, other.Name, other.Plural).Domain, entity))
            {
                throw new CliException($"{other.Module}.{other.Name} references {entity.Name}; remove or change that property first (coworkee entity property remove {other.Module} {other.Name} <name>).");
            }
        }

        DeleteFiles(plan, solution, files);
        RemoveServices(plan, solution, entity.Module, files);
        RemoveRegistration(plan, solution, files);
        RemovePermissions(plan, solution, $"{entity.Module}.{files.Plural}.");
        RemoveFromState(plan, spec => spec.Modules.Where(m => m.Name == entity.Module).Sum(m => m.Entities.RemoveAll(e => e.Name == entity.Name)) > 0);
        Leftovers(plan, solution, [$@"\b{files.Name}Dto\b", $@"\b{entity.Module}Permissions\.{files.Plural}\b", $@"\bI{files.Plural}Api\b"], entity.Name);
        return plan;
    }

    public static EditPlan Module(Solution solution, string module)
    {
        var app = solution.Name;
        var root = $"src/{app}.{module}";
        // the file system may ignore case, the wiring lookups below do not: "sales" for Sales would delete folders and leave the wiring
        var folders = Directory.Exists(solution.Src) ? Directory.GetDirectories(solution.Src).Select(d => Path.GetFileName(d)).ToList() : [];
        if (!folders.Contains($"{app}.{module}", StringComparer.Ordinal))
        {
            var similar = folders.FirstOrDefault(f => string.Equals(f, $"{app}.{module}", StringComparison.OrdinalIgnoreCase));
            throw new CliException(similar is null ? $"{root}: there is no module {module}." : $"{root}: there is no module {module}; module names are case-sensitive, did you mean {similar[(app.Length + 1)..]}?");
        }

        var moduleClass = Path.Combine(solution.Root, root, ServerFiles.ModuleClass(app, module) + ".cs");
        var text = File.Exists(moduleClass) ? AppEdits.Normalize(File.ReadAllText(moduleClass)) : string.Empty;
        if (!text.Contains("[DependsOn(typeof(CoworkeeODataModule))]", StringComparison.Ordinal) || !text.Contains(AppEdits.ConfigureApplication, StringComparison.Ordinal))
        {
            throw new CliException($"{root}/{ServerFiles.ModuleClass(app, module)}.cs: {module} was not created with coworkee module add; remove it by hand.");
        }

        var project = $"{app}.{module}.csproj";
        foreach (var other in Code(solution, "*.csproj")
            .Where(p => Path.GetFileName(p) != project && !p.EndsWith(".Infrastructure.csproj", StringComparison.Ordinal) && File.ReadAllText(p).Contains(project, StringComparison.OrdinalIgnoreCase)))
        {
            throw new CliException($"{Path.GetRelativePath(solution.Root, other).Replace('\\', '/')} references {module}; remove that reference first.");
        }

        var plan = new EditPlan(solution);
        var entities = ExistingModel.Entities(solution).Where(e => e.Module == module).Select(e => new EntityFiles(app, module, e.Name, e.Plural)).ToList();
        plan.DeleteFolder(root);
        plan.DeleteFolder($"src/{app}.Contracts/{module}");
        foreach (var files in entities)
        {
            foreach (var client in new[] { files.ApiInterface, files.Api, files.Navigation })
            {
                plan.Delete(client);
            }

            RemoveRegistration(plan, solution, files);
        }

        plan.DeleteFolder($"src/{app}.Web.Client/Pages/{module}");
        var path = $"src/{app}.{module}/{project}";
        RemoveLine(plan, solution.SlnxPath, "project", $"<Project Path=\"{path}\" />");
        RemoveLine(plan, solution.Project("Infrastructure"), "project reference", $"<ProjectReference Include=\"..\\{app}.{module}\\{project}\" />");
        var database = Path.Combine(Path.GetDirectoryName(solution.Project("Infrastructure"))!, $"{app}DatabaseModule.cs");
        var registered = $"typeof({app}.{module}.{ServerFiles.ModuleClass(app, module)})";
        plan.Add(plan.Text(database) is not { } modules ? SiteEdit.NotChanged(database, "module registration", SourceSites.Missing)
            : Regex.Matches(modules, Regex.Escape(registered)).Count is var count && count != 1 ? SiteEdit.NotChanged(database, "module registration", count == 0 ? SourceSites.NotFound : SourceSites.Times(count))
            : SiteEdit.Changed(database, "module registration", Regex.Replace(modules, $@"{Regex.Escape(registered)}, |, {Regex.Escape(registered)}|{Regex.Escape(registered)}", string.Empty)));
        RemovePermissions(plan, solution, $"{module}.");
        RemoveFromState(plan, spec => spec.Modules.RemoveAll(m => m.Name == module) > 0);
        Leftovers(plan, solution, [$@"\b{module}Permissions\b", $@"\b{app}\.{module}\b", $@"\b{app}\.Contracts\.{module}\b", .. entities.SelectMany(e => new[] { $@"\b{e.Name}Dto\b", $@"\bI{e.Plural}Api\b" })], null);
        return plan;
    }

    // another entity's domain class with a navigation or a collection of the removed entity
    private static bool Uses(Solution solution, string domain, ExistingEntity entity)
    {
        var path = Path.Combine(solution.Root, domain);
        if (!File.Exists(path))
        {
            return false;
        }

        var root = SourceSites.Parse(File.ReadAllText(path));
        var sameModule = domain.StartsWith($"src/{solution.Name}.{entity.Module}/", StringComparison.Ordinal);
        if (!sameModule && !root.Usings.Any(u => u.Name?.ToString() == $"{solution.Name}.{entity.Module}.Domain"))
        {
            return false;
        }

        return root.DescendantNodes().OfType<PropertyDeclarationSyntax>().Select(p => p.Type.ToString())
            .Any(type => type == entity.Name || type == entity.Name + "?" || type == $"List<{entity.Name}>" || type == $"ICollection<{entity.Name}>");
    }

    // the entity's files; the features folder goes too when nothing else is in it, and so do the files Coworkee.CodeGen generated
    private static void DeleteFiles(EditPlan plan, Solution solution, EntityFiles files)
    {
        var features = Path.Combine(solution.Root, files.FeaturesFolder);
        var own = files.All.Select(p => Path.GetFullPath(Path.Combine(solution.Root, p))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var others = Directory.Exists(features) ? Directory.EnumerateFiles(features, "*", SearchOption.AllDirectories).Where(f => !own.Contains(Path.GetFullPath(f))).ToList() : [];
        foreach (var path in files.All.Where(p => others.Count > 0 || !p.StartsWith(files.FeaturesFolder + "/", StringComparison.Ordinal)))
        {
            plan.Delete(path);
        }

        if (others.Count == 0)
        {
            plan.DeleteFolder(files.FeaturesFolder);
        }
        else
        {
            plan.Add(SiteEdit.NotChanged(files.FeaturesFolder, "folder", $"has other files: {string.Join(", ", others.Select(Path.GetFileName))}"));
        }

        foreach (var generated in new[] { $"src/{files.App}.Contracts/{files.Module}/Generated/{files.Name}Dto.g.cs", $"src/{files.App}.{files.Module}/Generated/{files.Name}Mapper.g.cs", $"src/{files.App}.{files.Module}/Generated/MappingExtensions.g.{files.Name}.cs" })
        {
            plan.Delete(generated);
        }
    }

    // the lines ServerFiles.Services and ServerFiles.Endpoint wrote into the module class
    private static void RemoveServices(EditPlan plan, Solution solution, string module, EntityFiles files)
    {
        var path = files.ModuleClass;
        var type = ServerFiles.ModuleClass(solution.Name, module);
        (string Method, string Site, string Start, bool Expected)[] lines =
        [
            ("ConfigureServices", "model contributor", $"context.Services.AddSingleton<IModelContributor, {files.Name}ModelContributor>(", true),
            ("ConfigureServices", "permission definitions", $"context.Services.AddSingleton<IPermissionDefinitionContributor, {files.Name}PermissionDefinitions>(", true),
            ("ConfigureServices", "OData set", $"context.Services.AddODataEntity<{files.Name}>(", true),
            ("ConfigureServices", "global search", $"context.Services.AddGlobalSearch<{files.Name}>(", false),
            ("ConfigureServices", "workflow", $"Features.{files.Plural}.{files.Name}Workflow.Add{files.Name}Workflow(", false),
            ("ConfigureApplication", "endpoints", $"app.Map{files.Name}Endpoints(", true),
        ];
        foreach (var (method, site, start, expected) in lines)
        {
            plan.Add(SourceSites.Apply(path, site, plan.Text(path), text =>
            {
                var (body, reason) = SourceSites.Method(SourceSites.Parse(text), type, method);
                return body is null ? Spot.Fail(reason!) : SourceSites.Statements(text, body.Body, s => s.ToString().StartsWith(start, StringComparison.Ordinal));
            }, null, expected));
        }
    }

    // the two lines ClientFiles.Registration wrote into Program.cs of the web client
    private static void RemoveRegistration(EditPlan plan, Solution solution, EntityFiles files)
    {
        var program = Path.Combine(Path.GetDirectoryName(solution.Project("Web.Client"))!, "Program.cs");
        RemoveLine(plan, program, "api client", $"builder.Services.AddHttpClient<{files.App}.Web.Client.Api.I{files.Plural}Api, ");
        RemoveLine(plan, program, "navigation", $"builder.Services.AddSingleton<INavigationContributor, {files.App}.Web.Client.Navigation.{files.Plural}Navigation>();", emptyLineAfter: true);
    }

    // the one line that starts with the text (after its indentation), with the empty line after it when asked
    private static void RemoveLine(EditPlan plan, string path, string site, string start, bool emptyLineAfter = false) =>
        plan.Add(SourceSites.Apply(path, site, plan.Text(path), text =>
        {
            var lines = text.Split('\n');
            var found = Enumerable.Range(0, lines.Length).Where(i => lines[i].TrimStart().StartsWith(start, StringComparison.Ordinal)).ToList();
            return found.Count > 1 ? Spot.Fail(SourceSites.Times(found.Count))
                : new Lines([.. found.Select(i => (Offset(lines, i), Offset(lines, emptyLineAfter && i + 1 < lines.Length - 1 && lines[i + 1].Length == 0 ? i + 2 : i + 1)))], 0);
        }, null, expected: true));

    private static int Offset(string[] lines, int line) => lines.Take(line).Sum(l => l.Length + 1);

    // the permission names ("Orders.Coupons.View") in the role lists of DemoUsers.cs
    private static void RemovePermissions(EditPlan plan, Solution solution, string prefix)
    {
        var path = Path.Combine(solution.Src, $"{solution.Name}.Migrations", "DemoUsers.cs");
        if (plan.Text(path) is not { } text)
        {
            return;
        }

        bool Matches(ExpressionElementSyntax e) => e.Expression is LiteralExpressionSyntax literal && literal.Token.ValueText.StartsWith(prefix, StringComparison.Ordinal);
        var lists = SourceSites.Parse(text).DescendantNodes().OfType<CollectionExpressionSyntax>().Where(l => l.Elements.OfType<ExpressionElementSyntax>().Any(Matches)).ToList();
        foreach (var list in Enumerable.Reverse(lists))
        {
            var elements = list.Elements.ToList();
            var keep = elements.Where(e => !(e is ExpressionElementSyntax element && Matches(element))).Select(e => e.ToString());
            text = text[..list.OpenBracketToken.Span.End] + string.Join(", ", keep) + text[list.CloseBracketToken.SpanStart..];
        }

        if (lists.Count > 0)
        {
            plan.Add(SiteEdit.Changed(path, "role permissions", text));
        }
    }

    // .coworkee/app.json lists modules and entities when the app came from a spec
    private static void RemoveFromState(EditPlan plan, Func<AppSpec, bool> remove)
    {
        const string State = ".coworkee/app.json";
        if (plan.Text(State) is { } json && SpecJson.Read(json) is var spec && remove(spec))
        {
            plan.Add(SiteEdit.Changed(State, "modules", AppEdits.Normalize(SpecJson.Write(spec))));
        }
    }

    // src and tests: a test project that references or uses the removed code breaks the build just the same
    private static IEnumerable<string> Code(Solution solution, string pattern) =>
        new[] { solution.Src, Path.Combine(solution.Root, "tests") }.Where(Directory.Exists).SelectMany(d => Directory.EnumerateFiles(d, pattern, SearchOption.AllDirectories));

    // code the generator did not write that still names what is removed: listed for the developer, never changed
    private static void Leftovers(EditPlan plan, Solution solution, IReadOnlyList<string> patterns, string? name)
    {
        var expressions = patterns.Select(p => new Regex(p)).ToList();
        var skip = new[] { $"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", $"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}" };
        foreach (var file in Code(solution, "*.*")
            .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal)) && !skip.Any(s => f.Contains(s, StringComparison.OrdinalIgnoreCase)))
            .Order(StringComparer.Ordinal))
        {
            if (plan.Text(file) is { } text && expressions.FirstOrDefault(e => e.IsMatch(text)) is { } used)
            {
                plan.Add(SiteEdit.NotChanged(file, "reference", $"still uses {name ?? used.Match(text).Value}"));
            }
        }
    }
}
