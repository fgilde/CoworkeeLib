using System.ComponentModel;
using FluentValidation;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Chat;
using Coworkee.Core.Results;

namespace Coworkee.Chat;

[RequiresPermission(ChatPermissions.Use)]
[Description("Lists the people in a chat of the signed-in user by name, a page at a time; Search keeps the people whose name or email contains every word.")]
public sealed record GetChatMembersQuery(Guid ConversationId, string? Search = null, int Skip = 0, int Take = 50) : IQuery<Result<IReadOnlyList<ChatMemberDto>>>;

internal sealed class GetChatMembersValidator : AbstractValidator<GetChatMembersQuery>
{
    public GetChatMembersValidator()
    {
        RuleFor(q => q.Search).MaximumLength(ChatLimits.SearchLength);
        RuleFor(q => q.Skip).GreaterThanOrEqualTo(0);
        RuleFor(q => q.Take).InclusiveBetween(1, ChatLimits.MaxPageSize);
    }
}
