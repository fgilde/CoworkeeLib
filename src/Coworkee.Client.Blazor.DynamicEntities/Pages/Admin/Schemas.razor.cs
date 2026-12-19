using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Data;
using Coworkee.Client.Blazor.DynamicEntities.Api;
using Coworkee.Client.Blazor.DynamicEntities.Components.Admin;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Contracts;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions.Components.ObjectEdit;
using MudBlazor.Extensions.Components.ObjectEdit.Options;

namespace Coworkee.Client.Blazor.DynamicEntities.Pages.Admin;

/// <summary>
/// The schemas of the installation: new, import, export of the chosen ones, archive and restore; a row opens the editor. The list follows what
/// other administrators change.
/// </summary>
public partial class Schemas
{
    private static readonly IEqualityComparer<DynamicSchemaDto> ByKey = EqualityComparer<DynamicSchemaDto>.Create((a, b) => a?.Key == b?.Key, schema => schema.Key.GetHashCode(StringComparison.Ordinal));

    private IReadOnlyList<DynamicSchemaDto>? _schemas;
    private HashSet<DynamicSchemaDto> _selected = new(ByKey);

    // all, none, or (null) some of them
    private bool? All => _selected.Count == 0 ? false : _selected.Count == _schemas!.Count ? true : null;

    [Inject] private IDynamicEntitiesApi Api { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private FileDownloader Downloads { get; set; } = null!;

    [Inject] private NavigationManager Navigation { get; set; } = null!;

    [Inject] private CoworkeePages Links { get; set; } = null!;

    /// <summary>The address of the schemas, or of the editor of the schema <paramref name="key"/>: where the app serves the library's pages.</summary>
    public static string Href(CoworkeePages pages, string? key = null) =>
        ("/admin/schemas" + (key is null ? string.Empty : "/" + Uri.EscapeDataString(key))) is var path && pages.Href(path) is { } href ? href : path;

    protected override Task OnInitializedAsync() => LoadAsync();

    private string Href(DynamicSchemaDto schema) => Href(Links, schema.Key);

    // also when another administrator changed a schema (realtime)
    private async Task LoadAsync()
    {
        if (await Snackbar.RunAsync(async () => _schemas = [.. (await Api.GetSchemasAsync()).OrderBy(s => s.ArchivedAt is not null).ThenBy(s => s.Key, StringComparer.OrdinalIgnoreCase)]))
        {
            // what is chosen stays chosen while it exists
            _selected = [.. _schemas!.Where(_selected.Contains)];
            _selected = new(_selected, ByKey);
        }
        else
        {
            _schemas ??= [];
        }
    }

    private async Task AddAsync()
    {
        var form = new NewSchema();
        if (await Dialogs.ShowEditAsync(L["New schema"], form,
                async value => await Api.CreateSchemaAsync(new SchemaRequest(value.Key.Trim(), value.EntitySet.Trim(), Titles(value.Title))),
                meta =>
                {
                    meta.Property(m => m.Title).WithLabel(L["Title"]);
                    meta.Property(m => m.Key).WithLabel(L["Key"]).WithDescription(L["One record, e.g. Order: a capital letter, then letters and digits."]);
                    meta.Property(m => m.EntitySet).WithLabel(L["Entity set"]).WithDescription(L["All records, e.g. Orders: a capital letter, then letters and digits."]);
                }))
        {
            Navigation.NavigateTo(Href(Links, form.Key.Trim()));
        }
    }

    private Dictionary<string, string> Titles(string title) => string.IsNullOrWhiteSpace(title) ? [] : new(StringComparer.Ordinal)
    {
        [CoworkeeLocalizer.English] = title.Trim(), [L.Culture] = title.Trim(),
    };

    private async Task ImportAsync()
    {
        if (await SchemaImportDialog.ShowAsync(Dialogs, L))
        {
            await LoadAsync();
        }
    }

    private async Task ExportAsync(IReadOnlyCollection<DynamicSchemaDto> schemas)
    {
        DynamicSchemaExport? export = null;
        if (!await Snackbar.RunAsync(async () => export = await Api.ExportAsync([.. schemas.Select(s => s.Key)])) || export is null)
        {
            return;
        }

        foreach (var skipped in export.Skipped ?? [])
        {
            Snackbar.Add($"{skipped.Name}: {L[skipped.Message]}", Severity.Warning);
        }

        if (export.Schemas.Count > 0)
        {
            await Downloads.DownloadAsync(schemas.Count == 1 ? $"schema-{schemas.First().Key}.json" : "schemas.json", "application/json", JsonSerializer.Serialize(export, CoworkeeJson.Web));
        }
    }

    private async Task ArchiveAsync(DynamicSchemaDto schema)
    {
        if (await Dialogs.ConfirmAsync(L["Archive {0}?", DynamicTexts.Of(schema.Titles, L, schema.EntitySet)],
                L["The records stay, but nobody sees or changes them until the schema is restored."], L["Archive"], L["Cancel"], Icons.Material.Outlined.Archive)
            && await RunAsync(() => Api.ArchiveAsync(schema.Key, schema.ConcurrencyToken)))
        {
            await LoadAsync();
        }
    }

    private async Task RestoreAsync(DynamicSchemaDto schema)
    {
        if (await RunAsync(() => Api.RestoreAsync(schema.Key, schema.ConcurrencyToken)))
        {
            await LoadAsync();
        }
    }

    // a schema someone else changed is loaded again and the administrator told so: the action is theirs to repeat
    private async Task<bool> RunAsync(Func<Task> action)
    {
        try
        {
            await action();
            return true;
        }
        catch (ApiException exception)
        {
            Snackbar.Add(SchemaTexts.Describe(exception, L), SchemaTexts.IsConflict(exception) ? Severity.Warning : Severity.Error);
            if (SchemaTexts.IsConflict(exception))
            {
                await LoadAsync();
            }

            return false;
        }
    }

    /// <summary>What a new schema needs before its editor opens.</summary>
    public sealed class NewSchema
    {
        public string Title { get; set; } = string.Empty;

        public string Key { get; set; } = string.Empty;

        public string EntitySet { get; set; } = string.Empty;
    }
}
