using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Workflows;
using Coworkee.Contracts.Workflows;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>The Elsa workflow definitions: switch them on and off, see their instances, open them in the designer; updates live when anyone switches one.</summary>
public partial class ElsaWorkflows
{
    private static readonly string SwitchTopic = Contracts.Realtime.RealtimeTopics.Type("WorkflowSwitch");

    private ElsaWorkflowListDto? _list;
    private string? _filter;
    private bool _busy;

    [Inject] private IElsaWorkflowsApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    private IReadOnlyList<ElsaWorkflowDto> Workflows => _list?.Workflows ?? [];

    private IEnumerable<ElsaWorkflowDto> Visible => string.IsNullOrWhiteSpace(_filter)
        ? Workflows
        : Workflows.Where(w => new[] { w.Name, w.DefinitionId, w.Description }.Any(text => text?.Contains(_filter.Trim(), StringComparison.CurrentCultureIgnoreCase) == true));

    private string? InstancesUrl => _list?.StudioUrl is { } studio ? $"{studio}/workflows/instances" : null;

    protected override Task OnInitializedAsync() => LoadAsync();

    private Task LoadAsync() => RunAsync(async () => _list = await Api.GetAsync());

    private async Task SwitchAsync(ElsaWorkflowDto workflow, bool enabled)
    {
        if (!enabled && !await Dialogs.ConfirmAsync(L["Switch off"],
                L["Switch off {0}? It starts no new instances until it is switched on again; running instances finish.", workflow.Name], L["Switch off"], L["Cancel"],
                Icons.Material.Outlined.PauseCircleOutline))
        {
            return;
        }

        await RunAsync(async () =>
        {
            var switched = await Api.SwitchAsync(workflow.DefinitionId, enabled);
            _list = _list! with { Workflows = [.. Workflows.Select(w => w.DefinitionId == switched.DefinitionId ? switched : w)] };
        }, enabled ? L["{0} is switched on", workflow.Name] : L["{0} is switched off", workflow.Name]);
    }

    private async Task RunAsync(Func<Task> action, string? success = null)
    {
        _busy = true;
        try
        {
            await Snackbar.RunAsync(action, success);
        }
        finally
        {
            _busy = false;
        }
    }
}
