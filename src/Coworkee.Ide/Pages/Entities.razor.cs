using Coworkee.Cli.Spec;
using MudBlazor;

namespace Coworkee.Ide.Pages;

/// <summary>The entities per module: edit (designer), remove (dry run, confirm), add and import.</summary>
public partial class Entities
{
    private IReadOnlyList<IGrouping<string, KnownEntity>> _modules = [];
    private (string Text, string Migration)? _done;

    protected override void OnInitialized()
    {
        base.OnInitialized();
        Load();
    }

    public static string EditHref(KnownEntity entity) => $"entities/edit?module={entity.Module}&entity={entity.Name}";

    private void Load() => _modules = [.. Backend.Entities().GroupBy(e => e.Module).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)];

    private async Task RemoveAsync(string module, string entity)
    {
        _done = null;
        if (await RemoveEntityAsync(module, entity))
        {
            _done = (L.Format("Entity {0} removed.", entity), $"Remove{entity}");
            Load();
        }
    }

    private async Task ImportAsync(string? module)
    {
        _done = null;
        var dialog = await Dialogs.ShowAsync<Components.EntityImport>(L["Import entities"], new DialogParameters<Components.EntityImport> { { d => d.Module, module } },
            new DialogOptions { MaxWidth = MaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true });
        if (await dialog.Result is not { Canceled: false, Data: IReadOnlyList<string> arguments })
        {
            return;
        }

        if (await DryRunAsync(L["Import preview"], Backend.Cli([.. arguments, "--dry-run"])) is not { } plan
            || !await ConfirmAsync(L["Import these entities?"], L["The import writes these entities into the module."], plan, L["Import"]))
        {
            return;
        }

        if (await RunAsync(L["Import"], Backend.Cli([.. arguments]), new OperationOptions(TrackChanges: true)) == 0)
        {
            _done = (L["The entities are imported."], "Import");
            Load();
        }
    }
}
