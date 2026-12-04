using FluentValidation;

namespace Coworkee.Chat;

internal sealed class GetChatContactsValidator : AbstractValidator<GetChatContactsQuery>
{
    public GetChatContactsValidator()
    {
        RuleFor(q => q.Search).MaximumLength(ChatLimits.SearchLength);
        RuleFor(q => q.Skip).GreaterThanOrEqualTo(0);
        RuleFor(q => q.Take).InclusiveBetween(1, ChatLimits.MaxPageSize);
    }
}
