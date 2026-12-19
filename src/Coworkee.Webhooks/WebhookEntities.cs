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

    // built from the sets of one registry version; sets are added, replaced and removed while the app runs (ODataRuntime.ApplyAsync)
    private volatile Resolved? _resolved;

    /// <summary>Sets watched with AddRealtimeWatch: their changes come from the watch, not from the app's saves.</summary>
    public IReadOnlySet<Type> Watched => Current.Watched;

    public IReadOnlySet<Type> Types => Current.Types;

    /// <summary>The system links by their row type whose two sets both send events.</summary>
    public IReadOnlyDictionary<Type, WebhookLink> Links => Current.Links;

    /// <summary>
    /// The set a saved row counts as: the set of its type, or the set its type had before a replace when a set of that name is still there (a save
    /// that began on the type before). Null when the type never had a set or the set is gone.
    /// </summary>
    public ODataEntityRegistration? SetOf(Type type) => registry.Find(type) is { } known ? registry.Find(known.EntitySet) : null;

    /// <summary>The three lists of one registry version: read it once where more than one of them decides.</summary>
    public Resolved Current
    {
        get
        {
            // the version first, then the sets: a change in between is found at the next read
            var version = registry.Version;
            if (_resolved is not { } resolved || resolved.Version != version)
            {
                var watched = realtime.Where(r => r.Watched && IsEventSource(r.EntityType)).Select(r => r.EntityType).ToHashSet();
                var types = Resolve(watched);
                _resolved = resolved = new Resolved(version, watched, types,
                    AllLinks.Where(l => options.Value.SystemEntities && types.Contains(l.Entity) && types.Contains(l.Linked)).ToDictionary(l => l.Type));
            }

            return resolved;
        }
    }

    private HashSet<Type> Resolve(HashSet<Type> watched)
    {
        var code = options.Value;
        var types = new HashSet<Type>(code.Entities);
        if (code.AllEntities)
        {
            types.UnionWith(registry.Entities.Select(e => e.EntityType).Where(t => !IsLibrary(t) && IsEventSource(t)));
            types.UnionWith(watched);
        }

        // a host without one of the sets (no features module, no Tenants set) simply has no events of it
        if (code.SystemEntities)
        {
            types.UnionWith(SystemTypes.Where(IsEventSource));
        }

        types.ExceptWith(code.Excluded);
        return types;
    }

    // the library's own sets (users, files, audit entries): every library assembly carries this metadata (src/Directory.Build.props).
    // A type emitted at runtime (a schema) lives in an assembly without it, and is a set of the app.
    internal static bool IsLibrary(Type type) => type.Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Any(a => a.Key == "Coworkee.Library");

    // an OData set with a Guid id: events name the row by it and read it through the set. The type a set had before it was replaced or removed is none.
    private bool IsEventSource(Type type) => registry.FindSet(type) is { Webhooks: true } && type.GetProperty("Id")?.PropertyType == typeof(Guid);

    internal sealed record Resolved(long Version, IReadOnlySet<Type> Watched, IReadOnlySet<Type> Types, IReadOnlyDictionary<Type, WebhookLink> Links);
}
