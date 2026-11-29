using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Reporting.Api;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Reporting;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Reporting.Components;

public partial class ReportSettingsDialog
{
    private static readonly string[] Icons =
    [
        MudBlazor.Icons.Material.Outlined.SpaceDashboard, MudBlazor.Icons.Material.Outlined.Insights, MudBlazor.Icons.Material.Outlined.QueryStats,
        MudBlazor.Icons.Material.Outlined.ShoppingCart, MudBlazor.Icons.Material.Outlined.Inventory2, MudBlazor.Icons.Material.Outlined.Groups,
        MudBlazor.Icons.Material.Outlined.Euro, MudBlazor.Icons.Material.Outlined.LocalShipping, MudBlazor.Icons.Material.Outlined.Speed,
    ];

    private static readonly (int Seconds, string Label)[] Refreshes = [(0, "Never"), (30, "Every 30 seconds"), (60, "Every minute"), (300, "Every 5 minutes"), (900, "Every 15 minutes"), (3600, "Every hour")];

    private IReadOnlyList<ReportRoleDto> _roles = [];

    private IReadOnlyList<ReportGroupDto> _groups = [];

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IReportsApi Api { get; set; } = null!;

    [Inject] private PermissionStore Permissions { get; set; } = null!;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Parameter] public ReportSettings Model { get; set; } = new();

    /// <summary>The date fields of the sets the widgets use.</summary>
    [Parameter] public IReadOnlyList<ReportFieldDto> DateFieldOptions { get; set; } = [];

    /// <summary>The fields the filter bar can offer.</summary>
    [Parameter] public IReadOnlyList<ReportFieldDto> FacetFieldOptions { get; set; } = [];

    private bool CanShare { get; set; }

    protected override async Task OnInitializedAsync()
    {
        CanShare = await Permissions.HasAsync(ReportPermissions.Share);
        if (CanShare)
        {
            try
            {
                _roles = await Api.GetRolesAsync();
                _groups = await Api.GetGroupsAsync();
                var children = _groups.ToLookup(g => g.ParentId);
                _nodes = [.. _groups.Select(g => new GroupNodeDto(g.Id, g.ParentId, g.Code, g.Name, null, children[g.Id].Count(), 0))];
            }
            catch (ApiException)
            {
            }
        }
    }

    private IReadOnlyList<GroupNodeDto> _nodes = [];
    private bool _includeSubgroups = true;

    private IReadOnlySet<Guid> Checked => Model.GroupIds.ToHashSet();

    private string GroupName(Guid id) => _groups.FirstOrDefault(g => g.Id == id)?.Name ?? id.ToString();

    private string GroupSummary => Model.GroupIds.Count switch
    {
        0 => string.Empty,
        1 => GroupName(Model.GroupIds[0]),
        var n => L["{0} groups", n],
    };

    // the server takes at most this many: a parent with a large subtree is caught here, not by a failed save
    private bool TooManyGroups => Model.Visibility == ReportVisibility.Groups && Model.GroupIds.Count > SaveReportRequest.MaxGroups;

    private void Uncheck(Guid id) => Model.GroupIds = [.. Model.GroupIds.Where(g => g != id)];

    // the choice keeps the order it was made in: fields still chosen first, new ones after them
    private static List<string> Ordered(List<string> before, IEnumerable<string>? now)
    {
        var chosen = now?.ToList() ?? [];
        return [.. before.Where(chosen.Contains), .. chosen.Where(c => !before.Contains(c))];
    }

    private static string Labels(IEnumerable<string> paths, IReadOnlyList<ReportFieldDto> options) =>
        string.Join(", ", paths.Select(p => options.FirstOrDefault(o => o.Path == p)?.Label ?? p));

    public static async Task<ReportSettings?> ShowAsync(IDialogService dialogs, string title, ReportSettings model,
        IReadOnlyList<ReportFieldDto>? dateFields = null, IReadOnlyList<ReportFieldDto>? facetFields = null)
    {
        var dialog = await dialogs.ShowSideSheetAsync<ReportSettingsDialog>(title, new DialogParameters<ReportSettingsDialog>
        {
            { d => d.Model, model },
            { d => d.DateFieldOptions, dateFields ?? [] },
            { d => d.FacetFieldOptions, facetFields ?? [] },
        });
        var result = await dialog.Result;
        return result is { Canceled: false, Data: ReportSettings settings } ? settings : null;
    }
}
