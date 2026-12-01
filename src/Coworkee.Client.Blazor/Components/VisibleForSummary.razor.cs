using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Components;

/// <summary>Shows an entry's <see cref="VisibleFor"/>: the permissions and groups (by name where known) as caption lines, or with <see cref="Badge"/> a lock while it limits anything.</summary>
public partial class VisibleForSummary
{
    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter] public VisibleFor Rule { get; set; } = new();

    /// <summary>Prefix of the test ids: <c>{TestId}-access-summary</c>, <c>{TestId}-access-groups</c>, <c>{TestId}-access-badge</c>.</summary>
    [Parameter] public string TestId { get; set; } = "nav";

    [Parameter] public bool Badge { get; set; }

    /// <summary>Names of the groups by id (those the administrator can read); groups without a name are counted.</summary>
    [Parameter] public IReadOnlyDictionary<Guid, string>? GroupNames { get; set; }

    // "Visible for groups: A, B, C +2"; without any known name the count
    private string GroupsText
    {
        get
        {
            var groups = Rule.Groups ?? [];
            var names = groups.Select(id => GroupNames?.GetValueOrDefault(id)).OfType<string>().Take(3).ToList();
            if (names.Count == 0)
            {
                return $"{L["Visible for"]}: {(groups.Count == 1 ? L["1 group"] : L["{0} groups", groups.Count])}";
            }

            var more = groups.Count - names.Count;
            return L["Visible for groups: {0}", string.Join(", ", names) + (more > 0 ? $" +{more}" : null)];
        }
    }
}
