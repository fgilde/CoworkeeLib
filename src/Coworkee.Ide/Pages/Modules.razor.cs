namespace Coworkee.Ide.Pages;

/// <summary>The feature modules: their entities, whether the generator made them, Add entity, Remove (dry run, confirm, then a migration).</summary>
public partial class Modules
{
    private IReadOnlyList<ModuleRow> _modules = [];
    private string? _removed;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        Load();
    }

    private void Load() => _modules =
    [
        .. Backend.Entities().GroupBy(e => e.Module).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ModuleRow(g.Key, [.. g.Select(e => e.Name).Order(StringComparer.OrdinalIgnoreCase)],
                File.Exists(Path.Combine(Backend.Root, "src", $"{Backend.AppName}.{g.Key}", $"{Backend.AppName}{g.Key}Module.cs")))),
    ];

    private async Task RemoveAsync(string module)
    {
        _removed = null;
        if (await DryRunAsync(L.Format("Remove {0}", module), Backend.Cli("module", "remove", module, "--dry-run")) is not { } plan
            || !await ConfirmAsync(L.Format("Remove module {0}?", module), L["These files are deleted or changed. Code that still uses the module is listed, not changed."], plan, L["Remove"], destructive: true))
        {
            return;
        }

        if (await RunAsync(L.Format("Remove {0}", module), Backend.Cli("module", "remove", module), new OperationOptions(TrackChanges: true)) == 0)
        {
            _removed = module;
            Load();
        }
    }

    private sealed record ModuleRow(string Name, IReadOnlyList<string> Entities, bool Generated);
}
