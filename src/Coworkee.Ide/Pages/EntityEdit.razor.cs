using System.Text.Json;
using Coworkee.Cli.Spec;
using Coworkee.Ide.Components;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Ide.Pages;

/// <summary>
/// A generated entity in the grid: new rows become <c>entity property add</c>, changed ones <c>change</c>, deleted ones <c>remove</c>;
/// all dry runs first, then one after another after confirming.
/// </summary>
public partial class EntityEdit
{
    private readonly Dictionary<string, string> _newEnums = [];
    private IReadOnlyList<PropertySpec> _original = [];
    private List<PropertySpec>? _properties;
    private IReadOnlyList<KnownEntity> _entities = [];
    private IReadOnlyList<string> _enums = [];
    private bool _saved;

    [SupplyParameterFromQuery(Name = "module")]
    public string? Module { get; set; }

    [SupplyParameterFromQuery(Name = "entity")]
    public string? Entity { get; set; }

    private bool Valid => _properties is not null && PropertyGrid.Errors(_properties, _enums, _newEnums).Count == 0;

    /// <summary>The CLI calls the grid's changes need, without <c>--dry-run</c>: changes, removals, additions.</summary>
    private IReadOnlyList<IReadOnlyList<string>> Steps => _properties is null ? [] : Diff(Module!, Entity!, _original, _properties, _enums, _newEnums);

    public static IReadOnlyList<IReadOnlyList<string>> Diff(string module, string entity, IReadOnlyList<PropertySpec> before, IReadOnlyList<PropertySpec> after,
        IReadOnlyList<string> enums, IReadOnlyDictionary<string, string> newEnums)
    {
        var old = before.ToDictionary(p => p.Name, StringComparer.Ordinal);
        // two rows of one name are an error of the grid (Save stays off), not a crash on the next keystroke
        var now = after.Where(p => p.Name.Length > 0).DistinctBy(p => p.Name, StringComparer.Ordinal).ToDictionary(p => p.Name, StringComparer.Ordinal);
        return
        [
            .. after.Where(p => old.TryGetValue(p.Name, out var was) && PropertySyntax.Format(was) != PropertySyntax.Format(p))
                .Select(p => (IReadOnlyList<string>)["entity", "property", "change", module, entity, PropertySyntax.Format(p), .. PropertyGrid.EnumArguments([p], enums, newEnums)]),
            .. before.Where(p => !now.ContainsKey(p.Name))
                .Select(p => (IReadOnlyList<string>)["entity", "property", "remove", module, entity, p.Name]),
            .. after.Where(p => p.Name.Length > 0 && !old.ContainsKey(p.Name))
                .Select(p => (IReadOnlyList<string>)["entity", "property", "add", module, entity, PropertySyntax.Format(p), .. PropertyGrid.EnumArguments([p], enums, newEnums)]),
        ];
    }

    protected override void OnInitialized()
    {
        base.OnInitialized();
        _entities = Backend.Entities();
        _enums = Backend.Enums();
    }

    protected override void OnParametersSet() => Load();

    private void Load()
    {
        _original = Module is null || Entity is null ? [] : Backend.Properties(Module, Entity) ?? [];
        _properties = Module is null || Entity is null || Backend.Properties(Module, Entity) is null ? null : [.. _original.Select(Copy)];
        _newEnums.Clear();
    }

    private async Task SaveAsync()
    {
        _saved = false;
        var steps = Steps;
        var plan = new List<string>();
        foreach (var arguments in steps)
        {
            plan.Add("> coworkee " + string.Join(' ', arguments));
            if (await DryRunAsync(L.Format("Preview of {0}", Entity!), Backend.Cli([.. arguments, "--dry-run"])) is not { } lines)
            {
                return;
            }

            plan.AddRange(lines);
        }

        if (!await ConfirmAsync(L.Format("Change {0}?", Entity!), L["These files change. What is listed as not changed is not in the generated shape: change it by hand."], plan, L["Save"]))
        {
            return;
        }

        var since = ChangedFiles.Snapshot(Backend.Root);
        foreach (var arguments in steps)
        {
            if (await RunAsync(L.Format("Change {0}", Entity!), Backend.Cli([.. arguments]), new OperationOptions(TrackChanges: true, OpenAfter: $"src/{Backend.AppName}.{Module}/Domain/{Entity}.cs", Since: since)) != 0)
            {
                Load();
                return;
            }
        }

        _saved = true;
        Load();
    }

    private async Task RemoveAsync()
    {
        if (await RemoveEntityAsync(Module!, Entity!))
        {
            Navigation.NavigateTo("entities");
        }
    }

    private static PropertySpec Copy(PropertySpec property) => JsonSerializer.Deserialize<PropertySpec>(JsonSerializer.Serialize(property))!;
}
