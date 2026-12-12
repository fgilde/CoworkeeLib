using Coworkee.Cli.Spec;
using Coworkee.Ide.Components;

namespace Coworkee.Ide.Pages;

/// <summary><c>coworkee module add</c> with the properties of the first entity from the grid.</summary>
public partial class ModuleNew
{
    private readonly List<PropertySpec> _properties = [new() { Name = "Name", Required = true, MaxLength = 200 }];
    private readonly Dictionary<string, string> _newEnums = [];
    private IReadOnlyList<KnownEntity> _entities = [];
    private IReadOnlyList<string> _enums = [];
    private IReadOnlyList<string> _existing = [];
    private string? _module;
    private string? _entity;
    private string? _plural;
    private string? _added;
    private bool _clientEntity;
    private bool _mapperly;
    private bool _codeGen;

    /// <summary>The entity's name: as typed, else the module without a trailing s (Orders → Order), else module + Item (as the CLI does).</summary>
    private string EntityName => _entity is { Length: > 0 } entity ? entity.Trim() : DefaultEntity(_module?.Trim() ?? string.Empty);

    private string? ModuleError => _module?.Trim() switch
    {
        null or "" => null,
        var name when !Names.IsIdentifier(name) => "Letters, digits and _ only, not starting with a digit.",
        var name when _existing.Contains(name, StringComparer.OrdinalIgnoreCase) => "The app has a module of that name.",
        _ => null,
    };

    private string? EntityError => _entity is { Length: > 0 } entity && !Names.IsIdentifier(entity.Trim()) ? "Letters, digits and _ only, not starting with a digit." : null;

    private bool Valid => _module is { Length: > 0 } && ModuleError is null && EntityError is null && PropertyGrid.Errors(_properties, _enums, _newEnums).Count == 0;

    private IReadOnlyList<string> Command =>
    [
        "module", "add", _module?.Trim() ?? "<Module>", "--entity", EntityName.Length > 0 ? EntityName : "<Entity>",
        .. _plural is { Length: > 0 } plural ? new[] { "--plural", plural.Trim() } : [],
        .. _properties.SelectMany(p => new[] { "--property", PropertySyntax.Format(p) }),
        .. PropertyGrid.EnumArguments(_properties, _enums, _newEnums),
        .. EntityOptions.Arguments(_clientEntity, _mapperly, _codeGen),
    ];

    public static string DefaultEntity(string module) => module.Length == 0 ? string.Empty : module.Length > 1 && module.EndsWith('s') ? module[..^1] : module + "Item";

    protected override void OnInitialized()
    {
        base.OnInitialized();
        _entities = Backend.Entities();
        _enums = Backend.Enums();
        _existing = [.. _entities.Select(e => e.Module).Distinct()];
    }

    private async Task AddAsync()
    {
        if (!Valid || Busy)
        {
            return;
        }

        var (module, entity) = (_module!.Trim(), EntityName);
        if (await RunAsync(L.Format("Add module {0}", module), Backend.Cli([.. Command]), new OperationOptions(TrackChanges: true, OpenAfter: $"src/{Backend.AppName}.{module}/Domain/{entity}.cs")) == 0)
        {
            _added = module;
            _entities = Backend.Entities();
            _existing = [.. _entities.Select(e => e.Module).Distinct()];
        }
    }

    private static string Quote(string argument) => argument.Contains(' ', StringComparison.Ordinal) ? $"\"{argument}\"" : argument;
}
