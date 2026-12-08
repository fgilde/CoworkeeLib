using System.Reflection;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Coworkee.Webhooks;

/// <summary>
/// A link row between two sets (a group member, a role given to a user) whose insert and delete become events of <paramref name="Entity"/>:
/// "groups.member_added" with the group and the user as the endpoint's owner reads them.
/// </summary>
internal sealed record WebhookLink(Type Type, Type Entity, string EntityKey, string EntityName, Type Linked, string LinkedKey, string LinkedName, string Added, string Removed);

/// <summary>
/// The entity types whose changes become webhook events: those named with Entity&lt;T&gt;, with AddAllEntities every set of the app and every watched set,
/// with SystemEntities users, groups, roles and tenants, less the excluded ones.
/// </summary>
internal sealed class WebhookEntities(IOptions<WebhookOptions> options, ODataEntityRegistry registry, IEnumerable<RealtimeEntityRegistration> realtime)
{
    /// <summary>The library's own sets that send events with <see cref="WebhookOptions.SystemEntities"/>.</summary>
    public static readonly IReadOnlySet<Type> SystemTypes = new HashSet<Type> { typeof(User), typeof(UserGroup), typeof(Role), typeof(Tenant) };

    /// <summary>The readable names of the system events, the keys of their texts.</summary>
    public static readonly IReadOnlyDictionary<string, string> SystemTexts = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["users.created"] = "User created", ["users.updated"] = "User updated", ["users.deleted"] = "User deleted",
        ["users.role_added"] = "Role given to user", ["users.role_removed"] = "Role taken from user",
        ["groups.created"] = "Group created", ["groups.updated"] = "Group updated", ["groups.deleted"] = "Group deleted",
        ["groups.member_added"] = "Member added to group", ["groups.member_removed"] = "Member removed from group",
        ["groups.role_added"] = "Role given to group", ["groups.role_removed"] = "Role taken from group",
        ["roles.created"] = "Role created", ["roles.updated"] = "Role updated", ["roles.deleted"] = "Role deleted",
        ["tenants.created"] = "Tenant created", ["tenants.updated"] = "Tenant updated", ["tenants.deleted"] = "Tenant deleted",
    };

    private static readonly WebhookLink[] AllLinks =
    [
        new(typeof(UserGroupMember), typeof(UserGroup), nameof(UserGroupMember.GroupId), "group", typeof(User), nameof(UserGroupMember.UserId), "user", "member_added", "member_removed"),
        new(typeof(IdentityUserRole<Guid>), typeof(User), nameof(IdentityUserRole<Guid>.UserId), "user", typeof(Role), nameof(IdentityUserRole<Guid>.RoleId), "role", "role_added", "role_removed"),
        new(typeof(UserGroupRole), typeof(UserGroup), nameof(UserGroupRole.GroupId), "group", typeof(Role), nameof(UserGroupRole.RoleId), "role", "role_added", "role_removed"),
    ];

    private IReadOnlySet<Type>? _watched;
    private IReadOnlySet<Type>? _types;
    private IReadOnlyDictionary<Type, WebhookLink>? _links;

    /// <summary>Sets watched with AddRealtimeWatch: their changes come from the watch, not from the app's saves.</summary>
    public IReadOnlySet<Type> Watched => _watched ??= realtime.Where(r => r.Watched && IsEventSource(r.EntityType)).Select(r => r.EntityType).ToHashSet();

    public IReadOnlySet<Type> Types => _types ??= Resolve();

    /// <summary>The system links by their row type whose two sets both send events.</summary>
    public IReadOnlyDictionary<Type, WebhookLink> Links => _links ??=
        AllLinks.Where(l => options.Value.SystemEntities && Types.Contains(l.Entity) && Types.Contains(l.Linked)).ToDictionary(l => l.Type);

    private HashSet<Type> Resolve()
    {
        var code = options.Value;
        var types = new HashSet<Type>(code.Entities);
        if (code.AllEntities)
        {
            types.UnionWith(registry.Entities.Select(e => e.EntityType).Where(t => !IsLibrary(t) && IsEventSource(t)));
            types.UnionWith(Watched);
        }

        // a host without one of the sets (no features module, no Tenants set) simply has no events of it
        if (code.SystemEntities)
        {
            types.UnionWith(SystemTypes.Where(IsEventSource));
        }

        types.ExceptWith(code.Excluded);
        return types;
    }

    // the library's own sets (users, files, audit entries): every library assembly carries this metadata (src/Directory.Build.props)
    private static bool IsLibrary(Type type) => type.Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Any(a => a.Key == "Coworkee.Library");

    // an OData set with a Guid id: events name the row by it and read it through the set
    private bool IsEventSource(Type type) => registry.Find(type) is not null && type.GetProperty("Id")?.PropertyType == typeof(Guid);
}
