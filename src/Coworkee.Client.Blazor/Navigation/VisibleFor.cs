using Coworkee.Client.Blazor.Components.Groups;
using Coworkee.Client.Blazor.Security;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>
/// Who sees an entry: with <see cref="Permissions"/> those who have any or all (<see cref="Match"/>) of them, with <see cref="Groups"/> members of one of
/// the groups or their sub-groups; both given, both must pass. It only narrows what an entry already needs and never grants anything.
/// </summary>
public sealed record VisibleFor(IReadOnlyList<string>? Permissions = null, PermissionMatch Match = PermissionMatch.Any, IReadOnlyList<Guid>? Groups = null)
{
    public bool IsEmpty => Permissions is not { Count: > 0 } && Groups is not { Count: > 0 };

    public static async Task<bool> PassesAsync(VisibleFor? rule, PermissionStore permissions, GroupLineage lineage)
    {
        if (rule is null || rule.IsEmpty)
        {
            return true;
        }

        if (rule.Permissions is { Count: > 0 } needed && !await permissions.HasAsync(needed, rule.Match))
        {
            return false;
        }

        if (rule.Groups is { Count: > 0 } groups)
        {
            await lineage.GetAsync();
            return lineage.Contains(groups);
        }

        return true;
    }
}
