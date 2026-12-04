using System.ComponentModel;
using FluentValidation;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Chat;
using Coworkee.Core.Results;

namespace Coworkee.Chat;

[RequiresPermission(ChatPermissions.Use)]
[Description("Lists the groups whose chat the signed-in user may open (his groups, with sub-groups when memberships include them), by name; Search keeps the names containing every word.")]
public sealed record GetChatGroupsQuery(string? Search = null, int Skip = 0, int Take = 50) : IQuery<Result<IReadOnlyList<ChatGroupDto>>>;

internal sealed class GetChatGroupsValidator : AbstractValidator<GetChatGroupsQuery>
{
    public GetChatGroupsValidator()
    {
        RuleFor(q => q.Search).MaximumLength(ChatLimits.SearchLength);
        RuleFor(q => q.Skip).GreaterThanOrEqualTo(0);
        RuleFor(q => q.Take).InclusiveBetween(1, ChatLimits.MaxPageSize);
    }
}
