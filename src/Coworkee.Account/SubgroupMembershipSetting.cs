using Coworkee.Contracts.DataFilters;
using Coworkee.Contracts.Realtime;
using Coworkee.Contracts.Settings;
using Coworkee.Domain;
using Coworkee.Identity.Groups;
using Coworkee.Settings;

namespace Coworkee.Account;

/// <summary>The setting behind <see cref="ISubgroupMembershipSwitch"/>; on by default, an app changes the default with <c>Coworkee:Settings:Defaults:Groups.MembershipIncludesSubgroups</c>.</summary>
internal sealed class SubgroupMembershipSetting(ISettingProvider settings) : ISubgroupMembershipSwitch
{
    public const string Name = "Groups.MembershipIncludesSubgroups";

    public Task<bool> IsEnabledAsync(CancellationToken cancellationToken) => settings.GetAsync<bool>(Name, cancellationToken);
}

/// <summary>
/// Defines the setting. Switching it changes the groups everyone works in: clients reload their groups (the permission topic, which the group scope
/// follows) and open tables, reports and client copies follow the data-filters signal; server caches are keyed by the groups themselves.
/// </summary>
internal sealed class SubgroupMembershipSettingDefinitions : ISettingDefinitionContributor, IRealtimeTopicMapper
{
    public void Define(SettingDefinitionContext context) =>
        context.Group("Groups", "Groups")
            .Add(SubgroupMembershipSetting.Name, "A membership includes the sub-groups", SettingType.Bool, [SettingScope.Global, SettingScope.Tenant], "true",
                description: "On, members of a group also work in all its sub-groups: their data, the group picker and reports. Off, they work only in the groups they are members of; administering the sub-groups stays as it is.");

    public IEnumerable<string> TopicsFor(object entity) => entity switch
    {
        SettingValue { Name: SubgroupMembershipSetting.Name, Scope: SettingScope.Global } => [RealtimeTopics.GlobalPermissions],
        SettingValue { Name: SubgroupMembershipSetting.Name, Scope: SettingScope.Tenant } => [RealtimeTopics.TenantPermissions],
        _ => [],
    };

    public IEnumerable<string> SignalsFor(object entity) => entity switch
    {
        SettingValue { Name: SubgroupMembershipSetting.Name, Scope: SettingScope.Global } => [DataFilterTopics.Changed],
        SettingValue { Name: SubgroupMembershipSetting.Name, Scope: SettingScope.Tenant } => [DataFilterTopics.TenantChanged],
        _ => [],
    };
}
