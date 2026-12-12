using System.CommandLine;
using Coworkee.Cli.Generation;
using Coworkee.Cli.Spec;

namespace Coworkee.Cli.Commands;

internal static class ModuleCommand
{
    private static readonly Argument<string> Name = Names.Simple("name", "Name of the module, for example Orders.");
    private static readonly Option<string?> Entity = new("--entity") { Description = "Name of its first entity (default: the module name without a trailing s)." };

    public static Command Create()
    {
        var add = new Command("add", "Add a feature module with an entity: table, permissions, OData set, endpoints, validation and a Blazor page.")
        {
            Name, Entity, FeatureOptions.Properties, FeatureOptions.Enums, FeatureOptions.Plural, FeatureOptions.ClientEntity, FeatureOptions.Mapping, FeatureOptions.CodeGen,
        }.Handle(AddAsync);
        var remove = new Command("remove", "Remove a module made with coworkee module add: its project, contracts and pages, its registration in the solution, "
            + "the database module and the web client, and its permissions in the demo roles. Refused while another project references it; code that still uses it is listed, not changed.")
        {
            Name, FeatureOptions.DryRun,
        }.Handle((result, cancellationToken) =>
        {
            var module = result.GetValue(Name)!;
            return EntityPropertyCommand.WriteAsync(FeatureRemover.Module(Solution.Find(Environment.CurrentDirectory), module), result.GetValue(FeatureOptions.DryRun), $"Remove{module}", cancellationToken);
        });
        return new Command("module", "Manage feature modules.") { add, remove };
    }

    // ponytail: naive singular, --entity overrides it
    public static string EntityName(string module, string? entity) =>
        entity ?? (module.Length > 1 && module.EndsWith('s') ? module[..^1] : module + "Item");

    public static ModuleSpec Read(ParseResult result)
    {
        var module = result.GetValue(Name)!;
        return new ModuleSpec { Name = module, Entities = [FeatureOptions.Entity(result, EntityName(module, result.GetValue(Entity)))] };
    }

    /// <summary>Writes the module; with <paramref name="codeGen"/> the DTOs come from Coworkee.CodeGen (build the module once afterwards: <see cref="CodeGenFiles.PrimeAsync"/>).</summary>
    public static async Task<int> AddAsync(Solution solution, ModuleSpec module, CancellationToken cancellationToken, IReadOnlyList<EnumSpec>? enums = null, bool codeGen = false)
    {
        var spec = new AppSpec { Name = solution.Name, Options = { ["samples"] = solution.HasSamples }, Modules = [module], Enums = [.. enums ?? []] };
        var index = ExistingModel.Index(solution, spec);
        FeatureOptions.Validate(spec, index);
        var entities = module.Entities.Select(e => new EntityModel(solution.Name, module.Name, e, e.Mapping ?? MappingStrategy.Manual, index, codeGen)).ToList();
        await FeatureWriter.AddModuleAsync(solution, module.Name, entities, spec.Enums, cancellationToken);
        Console.WriteLine($"Module {module.Name} added. Next: coworkee migrations add Add{module.Name}");
        EntityModel.WriteHints(entities);
        return 0;
    }

    private static async Task<int> AddAsync(ParseResult result, CancellationToken cancellationToken)
    {
        var (solution, module, codeGen) = (Solution.Find(Environment.CurrentDirectory), Read(result), result.GetValue(FeatureOptions.CodeGen));
        await AddAsync(solution, module, cancellationToken, FeatureOptions.EnumSpecs(result), codeGen);
        if (codeGen)
        {
            await CodeGenFiles.PrimeAsync(solution, module.Name, module.Entities.Select(e => e.Name), cancellationToken);
        }

        return 0;
    }
}
