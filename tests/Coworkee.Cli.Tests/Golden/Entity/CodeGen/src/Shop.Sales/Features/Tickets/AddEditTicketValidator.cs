using FluentValidation;

namespace Shop.Sales.Features.Tickets;

internal sealed class AddEditTicketValidator : AbstractValidator<AddEditTicketCommand>
{
    public AddEditTicketValidator()
    {
        RuleFor(c => c.Request.Title).NotEmpty().MaximumLength(200);
    }
}
