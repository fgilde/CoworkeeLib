using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Components;

/// <summary>The <i>Add report</i> menu of the header and navigation pages: the targets of the <see cref="INavigationTargetProvider"/>s, those already added disabled.</summary>
public partial class NavTargetMenu
{
    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public IReadOnlyList<(INavigationTargetProvider Provider, IReadOnlyList<NavigationTarget> Targets)> Pickable { get; set; } = [];

    /// <summary>Whether the page already has the <c>kind:id</c> entry.</summary>
    [Parameter] public Func<string, bool> Taken { get; set; } = _ => false;

    [Parameter] public EventCallback<(INavigationTargetProvider Provider, NavigationTarget Target)> Picked { get; set; }

    /// <summary>Prefix of the test ids: <c>{TestId}-add-report</c>, <c>{TestId}-pick-kind:id</c>.</summary>
    [Parameter] public string TestId { get; set; } = "nav";
}
