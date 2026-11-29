using Coworkee.Client.Blazor.Localization;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Coworkee.Client.Blazor.Components.Groups;

/// <summary>
/// "Include sub-groups": whether checking a group in a <see cref="GroupTree"/> checks its sub-groups as well. On by default; the choice is kept per browser in local storage
/// and shared by every place that shows the switch (the group picker, the report sharing dialog).
/// </summary>
public partial class IncludeSubgroupsSwitch
{
    public const string StorageKey = "cw.groupScope.includeSubgroups";

    [Inject] private IJSRuntime JS { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public bool Value { get; set; } = true;

    [Parameter] public EventCallback<bool> ValueChanged { get; set; }

    /// <summary>Attributes such as <c>data-testid</c> for the switch.</summary>
    [Parameter(CaptureUnmatchedValues = true)] public Dictionary<string, object>? Attributes { get; set; }

    protected override async Task OnInitializedAsync()
    {
        // storage failures (blocked, private mode) leave the default
        try
        {
            if (await JS.InvokeAsync<string?>("localStorage.getItem", StorageKey) is { } stored && bool.TryParse(stored, out var on) && on != Value)
            {
                await ValueChanged.InvokeAsync(on);
            }
        }
        catch (Exception exception) when (exception is JSException or InvalidOperationException)
        {
        }
    }

    private async Task ChangedAsync(bool on)
    {
        await ValueChanged.InvokeAsync(on);
        try
        {
            await JS.InvokeVoidAsync("localStorage.setItem", StorageKey, on ? "true" : "false");
        }
        catch (Exception exception) when (exception is JSException or InvalidOperationException)
        {
        }
    }
}
