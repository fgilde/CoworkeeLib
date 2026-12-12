using System.CommandLine;
using Coworkee.Cli.Generation;

namespace Coworkee.Cli.Commands;

/// <summary>coworkee entity property add|change|remove: one property of a generated entity, in every file the generator wrote for it.</summary>
internal static class EntityPropertyCommand
{
    private const string Strict = "Only places in the generated shape are changed; the others are listed as not changed.";

    private static readonly Argument<string> Module = Names.Simple("module", "The module of the entity.");
    private static readonly Argument<string> Entity = Names.Simple("entity", "The entity, created with coworkee module add or entity add.");
    private static readonly Argument<string> Spec = new("property") { Description = $"The property as {FeatureOptions.PropertySyntax}." };
    private static readonly Argument<string> Name = Names.Simple("name", "The name of the property.");

    public static Command Create()
    {
        var add = new Command("add", $"Add a property to a generated entity: domain, DTO, request, table mapping, handler, validator, mapping, page and search. {Strict}")
        {
            Module, Entity, Spec, FeatureOptions.Enums, FeatureOptions.DryRun,
        }.Handle((result, cancellationToken) => RunAsync(result, Property(result).Name, "Add", (solution, entity) =>
            PropertyEdits.AddAsync(solution, entity, Property(result), FeatureOptions.EnumSpecs(result), cancellationToken), cancellationToken));
        var change = new Command("change", $"Change a property of a generated entity to the given spec (found by its name, not renamed), in every file of the entity. {Strict}")
        {
            Module, Entity, Spec, FeatureOptions.Enums, FeatureOptions.DryRun,
        }.Handle((result, cancellationToken) => RunAsync(result, Property(result).Name, "Change", (solution, entity) =>
            PropertyEdits.ChangeAsync(solution, entity, Property(result), FeatureOptions.EnumSpecs(result), cancellationToken), cancellationToken));
        var remove = new Command("remove", $"Remove a property from a generated entity, in every file of the entity. {Strict}")
        {
            Module, Entity, Name, FeatureOptions.DryRun,
        }.Handle((result, cancellationToken) => RunAsync(result, result.GetValue(Name)!, "Remove", (solution, entity) =>
            Task.FromResult(PropertyEdits.Remove(solution, entity, result.GetValue(Name)!)), cancellationToken));
        return new Command("property", "Add, change or remove a property of a generated entity; --dry-run shows what would change.") { add, change, remove };
    }

    private static Coworkee.Cli.Spec.PropertySpec Property(ParseResult result) => FeatureOptions.Property(result.GetValue(Spec)!);

    // prints what the plan changes (or would, with --dry-run), writes it, and names the migration to add
    private static async Task<int> RunAsync(ParseResult result, string property, string verb, Func<Solution, ExistingEntity, Task<EditPlan>> edit, CancellationToken cancellationToken)
    {
        var solution = Solution.Find(Environment.CurrentDirectory);
        var entity = ExistingEntity.Read(solution, result.GetValue(Module)!, result.GetValue(Entity)!);
        return await WriteAsync(await edit(solution, entity), result.GetValue(FeatureOptions.DryRun), $"{verb}{entity.Name}{property}", cancellationToken);
    }

    public static async Task<int> WriteAsync(EditPlan plan, bool dryRun, string migration, CancellationToken cancellationToken)
    {
        if (!dryRun)
        {
            await plan.WriteAsync(cancellationToken);
        }

        foreach (var line in plan.Lines(dryRun))
        {
            Console.WriteLine(line);
        }

        if (!dryRun && plan.HasChanges)
        {
            Console.WriteLine($"Next: coworkee migrations add {migration}");
        }

        return 0;
    }
}
