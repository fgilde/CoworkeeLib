using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Components;

/// <summary>Shows an entry's <see cref="VisibleFor"/>: the permissions and groups as caption lines, or with <see cref="Badge"/> a lock while it limits anything.</summary>
public partial class VisibleForSummary
{
    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public VisibleFor Rule { get; set; } = new();

    /// <summary>Prefix of the test ids: <c>{TestId}-access-summary</c>, <c>{TestId}-access-groups</c>, <c>{TestId}-access-badge</c>.</summary>
    [Parameter] public string TestId { get; set; } = "nav";

    [Parameter] public bool Badge { get; set; }
}
