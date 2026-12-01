using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Groups;
using Coworkee.Contracts;
using Coworkee.Client.Blazor.Security;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>
/// Who sees an entry: with <see cref="Permissions"/> those who have any or all (<see cref="Match"/>) of them, with <see cref="Groups"/> members of one of
/// the groups or their sub-groups; both given, both must pass. It only narrows what an entry already needs and never grants anything.
/// </summary>
public sealed record VisibleFor(IReadOnlyList<string>? Permissions = null, PermissionMatch Match = PermissionMatch.Any, IReadOnlyList<Guid>? Groups = null)
{
    public bool IsEmpty => Permissions is not { Count: > 0 } && Groups is not { Count: > 0 };

    /// <summary>The rule as saved: empty lists are none.</summary>
    public VisibleFor Compact() => this with { Permissions = Permissions is { Count: > 0 } ? Permissions : null, Groups = Groups is { Count: > 0 } ? Groups : null };

    /// <summary>Keeps <paramref name="chosen"/> as the rule of <paramref name="id"/>; a rule that limits nothing is no rule.</summary>
    public static void Apply(IDictionary<string, VisibleFor> rules, string id, VisibleFor chosen)
    {
        if (chosen.IsEmpty)
        {
            rules.Remove(id);
        }
        else
        {
            rules[id] = chosen.Compact();
        }
    }

    /// <summary>Drops groups deleted since they were chosen; a rule left with nothing is no rule. When the groups cannot be read, the rules stay as chosen.</summary>
    public static async Task DropUnknownGroupsAsync(ICoworkeeApi api, IDictionary<string, VisibleFor> rules)
    {
        if (!rules.Values.Any(a => a.Groups is { Count: > 0 }))
        {
            return;
        }

        var known = new HashSet<Guid>();
        try
        {
            for (var page = 1; ; page++)
            {
                var result = await api.GetGroupsAsync(new PageRequest(page, 200));
                known.UnionWith(result.Items.Select(g => g.Id));
                if (result.Items.Count == 0 || page * 200 >= result.TotalCount)
                {
                    break;
                }
            }
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            return;
        }

        foreach (var (id, rule) in rules.ToList())
        {
            if (rule.Groups is { Count: > 0 } groups)
            {
                Apply(rules, id, rule with { Groups = groups.Where(known.Contains).ToList() });
            }
        }
    }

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
