using FluentValidation;

namespace Shop.Sales.Features.Lines;

internal sealed class AddEditLineValidator : AbstractValidator<AddEditLineCommand>
{
    public AddEditLineValidator()
    {
        RuleFor(c => c.Request.Product).NotEmpty().MaximumLength(100);
    }
}
