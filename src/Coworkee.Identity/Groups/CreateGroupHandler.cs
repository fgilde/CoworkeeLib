using Coworkee.Application.Events;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Results;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Realtime;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Identity.Groups;

internal sealed class CreateGroupHandler(CoworkeeDbContext db, Users.AdminReach reach, IServiceProvider services) : IHandler<CreateGroup, Result<Guid>>
{
    public async Task<Result<Guid>> HandleAsync(CreateGroup command, CancellationToken cancellationToken)
    {
        if (await reach.CheckParentAsync(command.Group.ParentId, cancellationToken, creating: true) is { } refused)
        {
            return refused;
        }

        // read before the add: the children of the parent are those without the new group
        var parentId = command.Group.ParentId;
        var selections = parentId is { } parent ? await db.Set<GroupSelection>().Where(s => s.GroupId == parent).ToListAsync(cancellationToken) : [];
        var result = await AddAsync(db, command.Group, cancellationToken);
        if (result.IsSuccess && selections.Count > 0)
        {
            await JoinSelectionsAsync(parentId!.Value, result.Value, selections.Select(s => s.UserId).ToList(), cancellationToken);
        }

        return result;
    }

    /// <summary>Users whose selection holds the parent and each of its other children keep a fully selected subtree: the new group joins their selection.</summary>
    private async Task JoinSelectionsAsync(Guid parentId, Guid groupId, List<Guid> holders, CancellationToken cancellationToken)
    {
        var children = await db.Set<UserGroup>().Where(g => g.ParentId == parentId && g.Id != groupId).Select(g => g.Id).ToListAsync(cancellationToken);
        var stored = await db.Set<GroupSelection>().Where(s => holders.Contains(s.UserId) && children.Contains(s.GroupId)).Select(s => new { s.UserId, s.GroupId }).ToListAsync(cancellationToken);
        var held = stored.Select(s => (s.UserId, s.GroupId)).ToHashSet();
        var joining = holders.Where(u => children.All(c => held.Contains((u, c)))).ToList();
        if (joining.Count == 0)
        {
            return;
        }

        db.AddRange(joining.Select(u => new GroupSelection { UserId = u, GroupId = groupId, Exact = true }));
        if (services.GetService<RealtimeEvents>() is { } realtime)
        {
            // the event carries the user's whole new selection (as after SelectGroups); it leaves after the commit of the pipeline's save
            var all = await db.Set<GroupSelection>().Where(s => joining.Contains(s.UserId)).Select(s => new { s.UserId, s.GroupId }).ToListAsync(cancellationToken);
            foreach (var user in joining)
            {
                var groupIds = all.Where(s => s.UserId == user).Select(s => s.GroupId).Append(groupId).ToList();
                await realtime.PublishAsync(EventTarget.Users(user), GroupSelectionEvents.Changed, new { groupIds }, cancellationToken);
            }
        }
    }

    /// <summary>Adds a group under its parent with the next free code; shared with the group import.</summary>
    internal static async Task<Result<Guid>> AddAsync(CoworkeeDbContext db, GroupRequest request, CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        var groups = db.Set<UserGroup>();
        var parentId = request.ParentId;
        string? parentCode = null;
        if (parentId is not null)
        {
            // the tenant filter hides parents of other tenants; a parent without a code has not been through the migrations host yet
            parentCode = await groups.Where(g => g.Id == parentId).Select(g => g.Code).SingleOrDefaultAsync(cancellationToken);
            if (parentCode is null)
            {
                return GroupErrors.ParentNotFound;
            }

            if (GroupCodes.Depth(parentCode) >= GroupCodes.MaxDepth)
            {
                return GroupErrors.TooDeep;
            }
        }

        if (await groups.AnyAsync(g => g.ParentId == parentId && g.Name == name, cancellationToken))
        {
            return GroupErrors.NameTaken;
        }

        var group = new UserGroup
        {
            Name = name,
            Description = request.Description,
            ParentId = parentId,
            Code = await GroupCodes.NextAsync(groups, parentCode, parentId, cancellationToken),
        };
        db.Add(group);
        return group.Id;
    }
}
