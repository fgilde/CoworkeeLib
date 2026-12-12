using System.CommandLine;
using Coworkee.Cli.Generation;
using Coworkee.Cli.Spec;

namespace Coworkee.Cli.Commands;

internal static class EntityCommand
{
    private static readonly Argument<string> Module = Names.Simple("module", "The module that gets the entity, created with coworkee module add.");
    private static readonly Argument<string> Name = Names.Simple("name", "Name of the entity in singular, for example Invoice.");

    public static Command Create()
    {
        var add = new Command("add", "Add an entity to a generated module: table, permissions, OData set, endpoints, validation and a Blazor page.")
        {
            Module, Name, FeatureOptions.Properties, FeatureOptions.Enums, FeatureOptions.Plural, FeatureOptions.ClientEntity, FeatureOptions.Mapping, FeatureOptions.CodeGen,
        }.Handle(AddAsync);
        var remove = new Command("remove", "Remove a generated entity: its files, its registration in the module and the web client, and its permissions in the demo roles. "
            + "Refused while another entity references it; code that still uses it is listed, not changed.")
        {
            Module, Name, FeatureOptions.DryRun,
        }.Handle(async (result, cancellationToken) =>
        {
            var solution = Solution.Find(Environment.CurrentDirectory);
            var entity = ExistingEntity.Read(solution, result.GetValue(Module)!, result.GetValue(Name)!, strict: false);
            return await EntityPropertyCommand.WriteAsync(FeatureRemover.Entity(solution, entity), result.GetValue(FeatureOptions.DryRun), $"Remove{entity.Name}", cancellationToken);
        });
        return new Command("entity", "Manage entities of feature modules.") { add, remove, EntityImportCommand.Create(), EntityPropertyCommand.Create() };
    }

    /// <summary>Writes the entity; with <paramref name="codeGen"/> its DTO comes from Coworkee.CodeGen (build the module once afterwards: <see cref="CodeGenFiles.PrimeAsync"/>).</summary>
    public static async Task<int> AddAsync(Solution solution, string module, EntitySpec entity, CancellationToken cancellationToken, IReadOnlyList<EnumSpec>? enums = null, bool codeGen = false)
    {
        var spec = new AppSpec { Name = solution.Name, Options = { ["samples"] = solution.HasSamples }, Modules = [new ModuleSpec { Name = module, Entities = [entity] }], Enums = [.. enums ?? []] };
        var index = ExistingModel.Index(solution, spec);
        FeatureOptions.Validate(spec, index);
        var model = new EntityModel(solution.Name, module, entity, entity.Mapping ?? MappingStrategy.Manual, index, codeGen);
        await FeatureWriter.AddEntityAsync(solution, model, spec.Enums, cancellationToken);
        Console.WriteLine($"Entity {entity.Name} added to {module}. Next: coworkee migrations add Add{entity.Name}");
        EntityModel.WriteHints([model]);
        return 0;
    }

    private static async Task<int> AddAsync(ParseResult result, CancellationToken cancellationToken)
    {
        var solution = Solution.Find(Environment.CurrentDirectory);
        var (module, entity, codeGen) = (result.GetValue(Module)!, FeatureOptions.Entity(result, result.GetValue(Name)!), result.GetValue(FeatureOptions.CodeGen));
        await AddAsync(solution, module, entity, cancellationToken, FeatureOptions.EnumSpecs(result), codeGen);
        if (codeGen)
        {
            await CodeGenFiles.PrimeAsync(solution, module, [entity.Name], cancellationToken);
        }

        return 0;
    }
}
