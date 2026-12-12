using Coworkee.Cli.Spec;
using Coworkee.Ide.Components;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Ide.Pages;

/// <summary>The entity designer: <c>coworkee entity add</c> with the grid's properties into a module (preselected by <c>?module=</c>, the IDE's context menu).</summary>
public partial class EntityNew
{
    private readonly List<PropertySpec> _properties = [new() { Name = "Name", Required = true, MaxLength = 200 }];
    private readonly Dictionary<string, string> _newEnums = [];
    private IReadOnlyList<KnownEntity> _entities = [];
    private IReadOnlyList<string> _enums = [];
    private IReadOnlyList<string> _modules = [];
    private string? _name;
    private string? _plural;
    private string? _added;
    private bool _clientEntity;
    private bool _mapperly;
    private bool _codeGen;

    [SupplyParameterFromQuery(Name = "module")]
    public string? Module { get; set; }

    private string? NameError => _name?.Trim() switch
    {
        null or "" => null,
        var name when !Names.IsIdentifier(name) => "Letters, digits and _ only, not starting with a digit.",
        var name when _entities.Any(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) => "The app has an entity of that name.",
        _ => null,
    };

    private bool Valid => Module is { Length: > 0 } && _name is { Length: > 0 } && NameError is null && PropertyGrid.Errors(_properties, _enums, _newEnums).Count == 0;

    private IReadOnlyList<string> Command =>
    [
        "entity", "add", Module ?? "<Module>", _name?.Trim() is { Length: > 0 } name ? name : "<Entity>",
        .. _plural is { Length: > 0 } plural ? new[] { "--plural", plural.Trim() } : [],
        .. _properties.SelectMany(p => new[] { "--property", PropertySyntax.Format(p) }),
        .. PropertyGrid.EnumArguments(_properties, _enums, _newEnums),
        .. EntityOptions.Arguments(_clientEntity, _mapperly, _codeGen),
    ];

    protected override void OnInitialized()
    {
        base.OnInitialized();
        _entities = Backend.Entities();
        _enums = Backend.Enums();
        _modules = [.. _entities.Select(e => e.Module).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];
    }

    protected override void OnParametersSet()
    {
        // a module of the query that the app does not have: none preselected
        Module = _modules.FirstOrDefault(m => m.Equals(Module, StringComparison.OrdinalIgnoreCase)) ?? (_modules.Count == 1 ? _modules[0] : null);
    }

    private async Task AddAsync()
    {
        if (!Valid || Busy)
        {
            return;
        }

        var name = _name!.Trim();
        if (await RunAsync(L.Format("Add entity {0}", name), Backend.Cli([.. Command]), new OperationOptions(TrackChanges: true, OpenAfter: $"src/{Backend.AppName}.{Module}/Domain/{name}.cs")) == 0)
        {
            _added = name;
            _entities = Backend.Entities();
        }
    }
}
