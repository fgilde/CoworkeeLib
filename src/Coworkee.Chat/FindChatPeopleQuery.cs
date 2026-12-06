using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Chat;
using Coworkee.Core.Results;
using FluentValidation;

namespace Coworkee.Chat;

[RequiresPermission(ChatPermissions.Use)]
[Description("Finds people to mention: the people Chat with… finds, those whose first or last name starts with the first word of Search first, then other names "
             + "containing it, then matches by email only; at most Take. Without Search those with a direct chat come first, as in GetChatContacts.")]
public sealed record FindChatPeopleQuery(string? Search = null, int Take = 8) : IQuery<Result<IReadOnlyList<ChatContactDto>>>;

internal sealed class FindChatPeopleValidator : AbstractValidator<FindChatPeopleQuery>
{
    public FindChatPeopleValidator()
    {
        RuleFor(q => q.Search).MaximumLength(ChatLimits.SearchLength);
        RuleFor(q => q.Take).InclusiveBetween(1, ChatLimits.PageSize);
    }
}
