using Coworkee.Application.Messaging;
using Coworkee.Core.Results;

namespace Coworkee.Identity.Groups;

/// <summary>The ids of all groups below a group (not the group itself) that the caller can access; the tree routes' permissions.</summary>
public sealed record GetGroupSubtreeIds(Guid Id) : IQuery<Result<IReadOnlyList<Guid>>>;
