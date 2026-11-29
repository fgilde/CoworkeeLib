using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Coworkee.Client.Blazor.Components.Groups;

/// <summary>
/// "Include sub-groups": whether checking a group in a <see cref="GroupTree"/> checks its sub-groups as well. On by default; the choice is kept per user and browser in local storage
/// and shared by every place that shows the switch (the group picker, the report sharing dialog).
/// </summary>
public partial class IncludeSubgroupsSwitch
{
    public const string StorageKey = "cw.groupScope.includeSubgroups";

    [Inject] private IJSRuntime JS { get; set; } = null!;

    [Inject] private IServiceProvider Services { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public bool Value { get; set; } = true;

    [Parameter] public EventCallback<bool> ValueChanged { get; set; }

    /// <summary>Attributes such as <c>data-testid</c> for the switch.</summary>
    [Parameter(CaptureUnmatchedValues = true)] public Dictionary<string, object>? Attributes { get; set; }

    private string _key = StorageKey;

    protected override async Task OnInitializedAsync()
    {
        // storage failures (blocked, private mode) leave the default
        try
        {
            if (Services.GetService<AuthenticationStateProvider>() is { } authentication
                && ClientUser.From((await authentication.GetAuthenticationStateAsync()).User).TryGetUserId(out var userId))
            {
                _key = $"{StorageKey}.{userId}";
            }

            if (await JS.InvokeAsync<string?>("localStorage.getItem", _key) is { } stored && bool.TryParse(stored, out var on) && on != Value)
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
            await JS.InvokeVoidAsync("localStorage.setItem", _key, on ? "true" : "false");
        }
        catch (Exception exception) when (exception is JSException or InvalidOperationException)
        {
        }
    }
}
