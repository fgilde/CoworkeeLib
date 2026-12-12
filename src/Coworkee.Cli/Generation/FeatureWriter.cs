using Coworkee.Cli.Spec;

namespace Coworkee.Cli.Generation;

/// <summary>
/// Writes generated modules and entities into an app and wires them into the solution, the database module and the web client.
/// Every edit is computed in memory first (<see cref="EditPlan"/>); files are written only when all of them worked, so a failure leaves the app as it was.
/// </summary>
internal static class FeatureWriter
{
    private const string Mapperly = "    <PackageVersion Include=\"Riok.Mapperly\" Version=\"4.3.1\" />\n";
    private const string ClientEntitiesVersion = "    <PackageVersion Include=\"Coworkee.Client.Blazor.ClientEntities\" Version=\"$(CoworkeeVersion)\" />\n";
    private const string ClientEntitiesPackage = "    <CoworkeePackage Include=\"Coworkee.Client.Blazor.ClientEntities\" />\n";

    public static async Task AddModuleAsync(Solution solution, string module, IReadOnlyList<EntityModel> entities, IReadOnlyList<EnumSpec> enums, CancellationToken cancellationToken)
    {
        var project = $"src/{solution.Name}.{module}/{solution.Name}.{module}.csproj";
        Check(entities);
        var changes = Plan(solution, [.. EnumFiles(solution, enums), .. ServerFiles.Module(solution.Name, module, entities), .. entities.SelectMany(Files)]);
        var infrastructure = solution.Project("Infrastructure");
        var databaseModule = Path.Combine(Path.GetDirectoryName(infrastructure)!, $"{solution.Name}DatabaseModule.cs");
        await changes.EditAsync(databaseModule, text => AppEdits.RegisterModule(text, $"{solution.Name}.{module}.{ServerFiles.ModuleClass(solution.Name, module)}"), "wiring", cancellationToken);
        await changes.EditAsync(solution.SlnxPath, text => AppEdits.AddToSolution(text, project), "wiring", cancellationToken);
        await changes.EditAsync(infrastructure, text => AppEdits.AddToItems(text, $"    <ProjectReference Include=\"..\\{solution.Name}.{module}\\{solution.Name}.{module}.csproj\" />\n"), "wiring", cancellationToken);
        await WireAsync(solution, changes, entities, cancellationToken);
        await changes.WriteAsync(cancellationToken);
    }

    public static async Task AddEntityAsync(Solution solution, EntityModel entity, IReadOnlyList<EnumSpec> enums, CancellationToken cancellationToken)
    {
        var root = Path.Combine(solution.Src, $"{solution.Name}.{entity.Module}");
        var moduleClass = Path.Combine(root, ServerFiles.ModuleClass(solution.Name, entity.Module) + ".cs");
        if (!File.Exists(moduleClass))
        {
            throw new CliException($"{moduleClass} does not exist. Create the module with coworkee module add {entity.Module}.");
        }

        Check([entity]);
        var config = CodeGenFiles.ConfigPath(solution.Name, entity.Module);
        GeneratedFile[] codeGen = entity.CodeGen && !File.Exists(Path.Combine(solution.Root, config)) ? [new(config, CodeGenFiles.Config(solution.Name, entity.Module))] : [];
        var changes = Plan(solution, [.. EnumFiles(solution, enums), .. Files(entity), .. codeGen]);
        var project = Path.Combine(root, $"{solution.Name}.{entity.Module}.csproj");
        await changes.EditAsync(moduleClass, text => AppEdits.AddToModule(text, ServerFiles.Services(entity), ServerFiles.Endpoint(entity)), "wiring", cancellationToken);
        if (entity.CodeGen)
        {
            await changes.EditAsync(project, text => AppEdits.AddToItems(text, CodeGenFiles.Reference), "wiring", cancellationToken);
        }

        if (entity.Mapping == MappingStrategy.Mapperly)
        {
            await changes.EditAsync(project, text => AppEdits.AddToItems(text, ServerFiles.MapperlyReference), "wiring", cancellationToken);
        }

        if (entity.Spec.Workflow is not null)
        {
            await changes.EditAsync(project, text => AppEdits.AddToItems(text, ServerFiles.WorkflowsReference), "wiring", cancellationToken);
        }

        foreach (var module in entity.ReferencedModules)
        {
            var target = Path.Combine(solution.Src, $"{solution.Name}.{module}", $"{solution.Name}.{module}.csproj");
            if (File.Exists(target) && File.ReadAllText(target).Contains($"{solution.Name}.{entity.Module}.csproj", StringComparison.OrdinalIgnoreCase))
            {
                throw new CliException($"{module} references {entity.Module} already; {entity.Module} cannot reference {module} back.");
            }

            await changes.EditAsync(project, text => AppEdits.AddToItems(text, ServerFiles.ModuleReference(solution.Name, module)), "wiring", cancellationToken);
        }

        await WireAsync(solution, changes, [entity], cancellationToken);
        await changes.WriteAsync(cancellationToken);
    }

    public static IEnumerable<GeneratedFile> Files(EntityModel entity) => ServerFiles.Entity(entity).Concat(ClientFiles.Entity(entity));

    private static void Check(IEnumerable<EntityModel> entities)
    {
        foreach (var entity in entities.Where(e => e.CodeGen))
        {
            CodeGenFiles.Check(entity);
        }
    }

    public static IEnumerable<GeneratedFile> EnumFiles(Solution solution, IReadOnlyList<EnumSpec> enums) => enums.Select(e => ServerFiles.Enum(solution.Name, e));

    private static EditPlan Plan(Solution solution, IEnumerable<GeneratedFile> files)
    {
        var plan = new EditPlan(solution);
        foreach (var file in files)
        {
            plan.Create(file.Path, file.Content);
        }

        return plan;
    }

    private static async Task WireAsync(Solution solution, EditPlan changes, IReadOnlyList<EntityModel> entities, CancellationToken cancellationToken)
    {
        var client = solution.Project("Web.Client");
        var program = Path.Combine(Path.GetDirectoryName(client)!, "Program.cs");
        var packages = Path.Combine(solution.Root, "Directory.Packages.props");
        foreach (var entity in entities)
        {
            await changes.EditAsync(program, text => AppEdits.AddBeforeBuild(text, ClientFiles.Registration(entity)), "wiring", cancellationToken);
        }

        if (entities.Any(e => e.Mapping == MappingStrategy.Mapperly))
        {
            await changes.EditAsync(packages, text => AppEdits.AddToItems(text, Mapperly), "wiring", cancellationToken);
        }

        if (entities.Any(e => e.CodeGen))
        {
            await changes.EditAsync(packages, text => AppEdits.AddToItems(text, CodeGenFiles.Version), "wiring", cancellationToken);
        }

        if (entities.Any(e => e.Spec.ClientEntity))
        {
            await changes.EditAsync(packages, text => AppEdits.AddToItems(text, ClientEntitiesVersion), "wiring", cancellationToken);
            await changes.EditAsync(client, text => AppEdits.AddToItems(text, ClientEntitiesPackage), "wiring", cancellationToken);
            await changes.EditAsync(program, AppEdits.EnableClientEntities, "wiring", cancellationToken);
        }
    }
}
