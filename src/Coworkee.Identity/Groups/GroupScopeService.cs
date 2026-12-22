using System.Linq.Expressions;
using Coworkee.Application.Authorization;
using Coworkee.Application.Groups;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Identity.Groups;

// ponytail: memberships, access, the stored selection and the groups of an API key are read once per scope (request), no cross-request cache;
// add one with the permission cache's invalidation pattern if it shows up in profiles
internal sealed class GroupScopeService(
    CoworkeeDbContext db, ICurrentUser user, IPermissionChecker permissions, IHttpContextAccessor http, ISubgroupMembershipSwitch? subgroups = null) : IGroupScope
{
    internal const string NoReach = "The user no longer reaches the groups this API key is restricted to.";

    internal static readonly Expression<Func<UserGroup, GroupNode>> Node = g => new GroupNode(g.Id, g.ParentId, g.Code ?? "", g.Name);

    // keyed by the acting user and key: a CurrentUserScope inside the same DI scope must not reuse another user's groups or another key's restriction
    private readonly Dictionary<(Guid?, Guid?, Guid?), Access> _access = [];
    private readonly Dictionary<(Guid?, Guid?, Guid?), IReadOnlyList<Guid>> _stored = [];

    private (Guid?, Guid?, Guid?) Actor => (user.UserId, user.TenantId, user.ApiKeyId);

    private IQueryable<UserGroup> Groups => db.Set<UserGroup>().AsNoTracking();

    // interactive sign-ins only: personal API keys (MCP), service clients and jobs without a request see everything accessible
    private bool SelectionApplies => user.IsInteractive || (http.HttpContext is not null && user.ApiKeyId is null && user.ClientId is null);

    public async Task<IReadOnlyList<Guid>> MembershipsAsync(CancellationToken ct) => (await AccessAsync(ct)).Memberships;

    public async Task<IReadOnlyList<Guid>> AccessibleAsync(CancellationToken ct) => (await AccessAsync(ct)).Ids;

    public async Task<IReadOnlyList<Guid>> SelectedAsync(CancellationToken ct)
    {
        var access = await AccessAsync(ct);
        // a key restricted to groups is a fixed selection: admins whose listings an empty selection leaves wide see only its groups too
        var wanted = GroupScope.SelectionOverride ?? access.Restriction ?? (SelectionApplies && access.Ids.Count > 0 ? await StoredAsync(ct) : []);
        var selected = access.Ids.Intersect(wanted).ToList();
        // and never widens: an empty or foreign selection under it (an override, a job's saved selection) is its groups, never "no selection"
        return selected.Count == 0 && access.Restriction is { } only ? [.. only] : selected;
    }

    public async Task<IReadOnlyList<Guid>> ActiveAsync(CancellationToken ct)
    {
        var access = await AccessAsync(ct);
        IReadOnlyList<Guid> selected = GroupScope.IsUnnarrowed ? [] : await SelectedAsync(ct);
        if (selected.Count == 0)
        {
            return access.Ids;
        }

        return selected;
    }

    public async Task<IReadOnlyList<Guid>?> RestrictionAsync(CancellationToken ct) => (await AccessAsync(ct)).Restriction;

    public async Task<IReadOnlyList<GroupNode>> NodesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().ToList();
        if (wanted.Count == 0)
        {
            return [];
        }

        var nodes = await Groups.Where(g => EF.Parameter(wanted).Contains(g.Id)).Select(Node).ToListAsync(ct);
        return nodes.OrderBy(n => n.Code, StringComparer.Ordinal).ToList();
    }

    public async Task<IReadOnlyList<GroupNode>> AncestorsAsync(Guid id, CancellationToken ct)
    {
        if (await Groups.Where(g => g.Id == id).Select(g => g.Code).SingleOrDefaultAsync(ct) is not { } code)
        {
            return [];
        }

        var prefixes = GroupCodes.Prefixes(code).SkipLast(1).ToList();
        var nodes = await Groups.Where(g => EF.Parameter(prefixes).Contains(g.Code!)).Select(Node).ToListAsync(ct);
        return nodes.OrderBy(n => n.Code, StringComparer.Ordinal).ToList();
    }

    public Task<Guid?> DefaultGroupIdAsync(CancellationToken ct) => Groups.Where(g => g.IsDefault).Select(g => (Guid?)g.Id).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<Guid>> OwnersAsync(Guid groupId, CancellationToken ct) =>
        await Groups.Where(g => g.Id == groupId).SelectMany(g => g.Members).Where(m => m.IsOwner).Select(m => m.UserId).ToListAsync(ct);

    private async Task<Access> AccessAsync(CancellationToken ct)
    {
        if (_access.TryGetValue(Actor, out var cached))
        {
            return cached;
        }

        if (user.UserId is not { } me)
        {
            return _access[Actor] = new Access([], [], null);
        }

        var memberships = await Groups.Where(g => g.Members.Any(m => m.UserId == me)).Select(g => new GroupRef(g.Id, g.Code)).ToListAsync(ct);
        List<GroupRef> accessible;
        if (await permissions.IsGrantedAsync(IdentityPermissions.Groups.ScopeAll, ct))
        {
            accessible = await Groups.Select(g => new GroupRef(g.Id, g.Code)).ToListAsync(ct);
        }
        else if (subgroups is null || await subgroups.IsEnabledAsync(ct))
        {
            accessible = await WithDescendantsAsync(Groups, memberships, ct);
        }
        else
        {
            accessible = memberships;
        }

        // a key restricted to groups reaches those exactly, never more than its user; the memberships stay facts (rate limits, administration).
        // Only for the key's own user: code acting as another user inside the request (fan-out, notifications) gets that user's groups, not the key's
        List<Guid>? restriction = null;
        if (user.ApiKeyId is { } keyId
            && await db.Set<ApiKeys.ApiKey>().AsNoTracking().Where(k => k.Id == keyId && k.UserId == me).Select(k => k.GroupIds).FirstOrDefaultAsync(ct) is { Count: > 0 } only)
        {
            accessible = [.. accessible.Where(g => only.Contains(g.Id))];
            restriction = [.. accessible.Select(g => g.Id)];
            // the user reaches none of the key's groups (any more): no groups would read as "all" where an empty selection widens a list. The key handler
            // refuses such a key (401) before a request gets here; this stops work that outlives the request (a job with the key captured)
            if (restriction.Count == 0)
            {
                throw new UnauthorizedAccessException(NoReach);
            }
        }

        return _access[Actor] = new Access(memberships.Select(g => g.Id).ToList(), accessible.OrderBy(g => g.Code, StringComparer.Ordinal).ToList(), restriction);
    }

    private async Task<IReadOnlyList<Guid>> StoredAsync(CancellationToken ct)
    {
        var actor = Actor;
        if (!_stored.TryGetValue(actor, out var stored))
        {
            _stored[actor] = stored = await db.Set<GroupSelection>().AsNoTracking().Where(s => s.UserId == user.UserId).Select(s => s.GroupId).ToListAsync(ct);
        }

        return stored;
    }

    /// <summary>The groups <paramref name="ids"/> and all their descendants, whatever <see cref="ISubgroupMembershipSwitch"/> says (administration reach).</summary>
    internal static async Task<List<Guid>> SubtreeAsync(CoworkeeDbContext db, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var groups = db.Set<UserGroup>().AsNoTracking();
        var wanted = ids.ToList();
        var roots = await groups.Where(g => EF.Parameter(wanted).Contains(g.Id)).Select(g => new GroupRef(g.Id, g.Code)).ToListAsync(ct);
        return [.. (await WithDescendantsAsync(groups, roots, ct)).Select(g => g.Id)];
    }

    private static async Task<List<GroupRef>> WithDescendantsAsync(IQueryable<UserGroup> groups, List<GroupRef> roots, CancellationToken ct)
    {
        var codes = roots.Where(g => g.Code is not null).Select(g => g.Code!).ToList();
        var tops = codes.Where(c => !codes.Any(other => GroupCodes.IsDescendant(c, other))).ToList();
        var descendants = tops.Count == 0 ? [] : await groups.Where(UnderAny(tops)).Select(g => new GroupRef(g.Id, g.Code)).ToListAsync(ct);
        return roots.UnionBy(descendants, g => g.Id).ToList();
    }

    /// <summary><c>g.Code.StartsWith(code + ".")</c> for any of <paramref name="codes"/>, each code a parameter.</summary>
    // ponytail: one parameter per top-level membership; a user directly in more than ~2000 separate subtrees exceeds SQL Server's parameter limit
    private static Expression<Func<UserGroup, bool>> UnderAny(IEnumerable<string> codes)
    {
        var group = Expression.Parameter(typeof(UserGroup), "g");
        var code = Expression.Property(group, nameof(UserGroup.Code));
        var startsWith = typeof(string).GetMethod(nameof(string.StartsWith), [typeof(string)])!;
        var body = codes.Select(c => (Expression)Expression.Call(code, startsWith, Parameter(c + "."))).Aggregate(Expression.OrElse);
        return Expression.Lambda<Func<UserGroup, bool>>(body, group);
    }

    // a closure member: EF sends a parameter instead of a literal
    private static Expression Parameter(string value) => ((Expression<Func<string>>)(() => value)).Body;

    private sealed record GroupRef(Guid Id, string? Code);

    /// <param name="Restriction">The groups of a restricted API key the user still reaches (never empty); null without a restriction.</param>
    private sealed record Access(IReadOnlyList<Guid> Memberships, IReadOnlyList<GroupRef> Groups, IReadOnlyList<Guid>? Restriction)
    {
        public IReadOnlyList<Guid> Ids { get; } = Groups.Select(g => g.Id).ToList();
    }
}
