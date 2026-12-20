using System.Reflection;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.DynamicEntities.Runtime;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.DynamicEntities.Components;

/// <summary>
/// The records of a set in the library's data table, over the row type of its schema: columns, permissions, import, history and documents as the
/// schema says. It follows the records (<c>type:&lt;Key&gt;</c>) and the schema: a published change shows without a reload of the page.
/// </summary>
public partial class DynamicTable
{
    private static readonly MethodInfo Typed = typeof(DynamicTable).GetMethod(nameof(Parameters), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private DynamicSet? _set;
    private Dictionary<string, object?> _parameters = [];
    private bool _loaded;
    private (string Set, Guid? Owner, string? Filter, int? Version) _shown;
    private IReadOnlyList<Guid> _selected = [];

    [Inject] private DynamicEntitiesClient Client { get; set; } = null!;

    [Inject] private DynamicEditDialog Dialog { get; set; } = null!;

    [Inject] private DynamicRaise Raise { get; set; } = null!;

    [Inject] private PermissionStore Permissions { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private Coworkee.Client.Blazor.Navigation.CoworkeePages Links { get; set; } = null!;

    /// <summary>The entity set or the key of the schema.</summary>
    [Parameter, EditorRequired] public string Set { get; set; } = string.Empty;

    /// <summary>Only the records that belong to this record; a new one belongs to it.</summary>
    [Parameter] public Guid? OwnerId { get; set; }

    /// <summary>The reference property the table is shown for ("belongs to", or a plain reference): two tables of one set on a page keep their own state.</summary>
    [Parameter] public string? OwnerProperty { get; set; }

    /// <summary>Only the records of this OData filter, e.g. those that refer to a record (<c>CustomerId eq &lt;id&gt;</c>).</summary>
    [Parameter] public string? Filter { get; set; }

    /// <summary>The version a new record gets: the one its owner pins. Null: the current one.</summary>
    [Parameter] public int? NewVersion { get; set; }

    protected override void OnInitialized()
    {
        Client.Store.Changed += Follow;
        L.Changed += Follow;
    }

    protected override async Task OnParametersSetAsync()
    {
        if (_shown != (Set, OwnerId, Filter, NewVersion))
        {
            _shown = (Set, OwnerId, Filter, NewVersion);
            await LoadAsync();
        }
    }

    public void Dispose()
    {
        Client.Store.Changed -= Follow;
        L.Changed -= Follow;
    }

    // the schema or the language changed: the same table with other columns, or another one when the rows have another type
    private void Follow() => _ = InvokeAsync(async () =>
    {
        await LoadAsync();
        StateHasChanged();
    });

    private async Task LoadAsync()
    {
        var set = await Client.SetAsync(Set);
        if (set is not null)
        {
            var all = await Client.Store.AllAsync();
            var export = await Permissions.HasAsync(set.Schema.Permissions.Export);
            var edit = await Permissions.HasAsync(set.Schema.Permissions.Edit);
            _parameters = (Dictionary<string, object?>)Typed.MakeGenericMethod(set.RowType).Invoke(this, [set, all, export, edit])!;
        }

        (_set, _loaded) = (set, true);
    }

    private Dictionary<string, object?> Parameters<TRow>(DynamicSet set, IReadOnlyList<DynamicSchemaDescriptionDto> all, bool export, bool edit)
        where TRow : DynamicRow
    {
        var schema = set.Schema;
        string[] schemas = [.. all.Select(s => s.Key)];
        var title = DynamicTexts.Title(schema, L);
        return new()
        {
            [nameof(CoworkeeDataTable<TRow>.EntitySet)] = schema.EntitySet,
            [nameof(CoworkeeDataTable<TRow>.Columns)] = edit ? WithRaise<TRow>(DynamicColumns.Build(set.RowType, schema, L, schemas), schema) : DynamicColumns.Build(set.RowType, schema, L, schemas),
            [nameof(CoworkeeDataTable<TRow>.Expand)] = DynamicColumns.Expand(set.RowType, schema, schemas),
            [nameof(CoworkeeDataTable<TRow>.Filter)] = OwnerId is { } owner ? $"{nameof(DynamicRow.OwnerId)} eq {owner}" : Filter,
            [nameof(CoworkeeDataTable<TRow>.RealtimeTopic)] = RealtimeTopics.Type(schema.Key),
            [nameof(CoworkeeDataTable<TRow>.StateKey)] = (OwnerProperty is null ? schema.EntitySet : $"{schema.EntitySet}-{OwnerProperty}").ToLowerInvariant(),
            [nameof(CoworkeeDataTable<TRow>.CreatePermission)] = schema.Permissions.Create,
            [nameof(CoworkeeDataTable<TRow>.EditPermission)] = schema.Permissions.Edit,
            [nameof(CoworkeeDataTable<TRow>.DeletePermission)] = schema.Permissions.Delete,
            [nameof(CoworkeeDataTable<TRow>.Importable)] = true,
            [nameof(CoworkeeDataTable<TRow>.ImportPermission)] = schema.Permissions.Import,
            [nameof(CoworkeeDataTable<TRow>.Exportable)] = export,
            [nameof(CoworkeeDataTable<TRow>.ExportFileName)] = schema.EntitySet.ToLowerInvariant(),
            [nameof(CoworkeeDataTable<TRow>.History)] = schema.History,
            [nameof(CoworkeeDataTable<TRow>.Documents)] = schema.Documents,
            [nameof(CoworkeeDataTable<TRow>.RowHref)] = (Func<TRow, string?>)(row => Pages.DynamicDetail.Path(schema.EntitySet, row.Id) is var path && Links.Href(path) is { } href ? href : path),
            [nameof(CoworkeeDataTable<TRow>.DescribeItem)] = (Func<TRow, string>)(row => row.Display is { Length: > 0 } display ? display : title),
            [nameof(CoworkeeDataTable<TRow>.OnCreate)] = EventCallback.Factory.Create(this, () => Dialog.ShowAsync(set, null, OwnerId, NewVersion)),
            [nameof(CoworkeeDataTable<TRow>.OnEdit)] = EventCallback.Factory.Create<TRow>(this, row => Dialog.ShowAsync(set, row)),
            [nameof(CoworkeeDataTable<TRow>.MultiSelection)] = true,
            // no receiver: the table renders itself (and its toolbar with the mapping menu) after a selection
            [nameof(CoworkeeDataTable<TRow>.SelectedItemsChanged)] = new EventCallback<HashSet<TRow>>(null, (Action<HashSet<TRow>>)(rows => _selected = [.. rows.Select(r => r.Id)])),
            [nameof(CoworkeeDataTable<TRow>.OnDelete)] = (Func<IReadOnlyCollection<TRow>, Task>)(rows => DeleteAsync(schema.EntitySet, rows)),
            [nameof(CoworkeeDataTable<TRow>.ToolBarContent)] = (RenderFragment)(builder =>
            {
                if (DocumentImportDialog.Offered(schema))
                {
                    builder.OpenComponent<DocumentImportButton>(0);
                    builder.AddComponentParameter(1, nameof(DocumentImportButton.Schema), schema);
                    builder.AddComponentParameter(2, nameof(DocumentImportButton.OwnerId), OwnerId);
                    builder.CloseComponent();
                }

                // the selected records; "view as" without a selection shows what the user sees of the set (not only of an owner)
                if (OwnerId is null || _selected.Count > 0)
                {
                    builder.OpenComponent<MappingMenu>(3);
                    builder.AddComponentParameter(4, nameof(MappingMenu.Set), schema.EntitySet);
                    builder.AddComponentParameter(5, nameof(MappingMenu.Class), "mb-2");
                    builder.AddComponentParameter(6, nameof(MappingMenu.Ids), _selected);
                    builder.AddComponentParameter(7, nameof(MappingMenu.OnList), true);
                    builder.CloseComponent();
                }
            }),
        };
    }

    // a last column without a title: a record that is behind the current version of its schema can be raised from its row. Not one that belongs
    // to another record: it is raised with that one
    private RenderFragment WithRaise<TRow>(RenderFragment columns, DynamicSchemaDescriptionDto schema)
        where TRow : DynamicRow => builder =>
    {
        builder.AddContent(0, columns);
        builder.OpenComponent<TemplateColumn<TRow>>(1);
        builder.AddComponentParameter(2, nameof(TemplateColumn<TRow>.Sortable), false);
        builder.AddComponentParameter(3, nameof(TemplateColumn<TRow>.Filterable), false);
        builder.AddComponentParameter(4, nameof(TemplateColumn<TRow>.CellTemplate), (RenderFragment<CellContext<TRow>>)(context => cell =>
        {
            if (context.Item is { OwnerId: null, SchemaVersion: > 0 } row && row.SchemaVersion < schema.CurrentVersion)
            {
                cell.OpenComponent<MudIconButton>(0);
                cell.AddComponentParameter(1, nameof(MudIconButton.Icon), Icons.Material.Outlined.Upgrade);
                cell.AddComponentParameter(2, nameof(MudIconButton.Size), Size.Small);
                cell.AddComponentParameter(3, nameof(MudIconButton.OnClick),
                    EventCallback.Factory.Create<Microsoft.AspNetCore.Components.Web.MouseEventArgs>(this, () => Raise.RunAsync(schema.EntitySet, row.Id)));
                cell.AddComponentParameter(4, nameof(MudIconButton.UserAttributes),
                    new Dictionary<string, object?> { ["title"] = L["Raise version"], ["aria-label"] = L["Raise version"], ["data-testid"] = "raise-version" });
                cell.CloseComponent();
            }
        }));
        builder.CloseComponent();
    };

    private async Task DeleteAsync(string set, IEnumerable<DynamicRow> rows)
    {
        try
        {
            foreach (var row in rows)
            {
                await Client.Api.DeleteRecordAsync(set, row.Id);
            }
        }
        catch (ApiException exception)
        {
            // the table loads again either way: what was deleted before is gone
            Snackbar.Add(L[exception.Message], Severity.Error);
        }
    }
}
