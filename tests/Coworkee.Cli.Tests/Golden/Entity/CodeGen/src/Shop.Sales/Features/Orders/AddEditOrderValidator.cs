using FluentValidation;

namespace Shop.Sales.Features.Orders;

internal sealed class AddEditOrderValidator : AbstractValidator<AddEditOrderCommand>
{
    public AddEditOrderValidator()
    {
        RuleFor(c => c.Request.Number).NotEmpty().MaximumLength(50);
        RuleFor(c => c.Request.CustomerId).NotEmpty();
        RuleFor(c => c.Request.Status).IsInEnum();
        RuleFor(c => c.Request.Contact).NotEmpty().MaximumLength(256).EmailAddress();
        RuleFor(c => c.Request.Mail).MaximumLength(256).EmailAddress().When(c => !string.IsNullOrEmpty(c.Request.Mail));
        RuleFor(c => c.Request.Site).MaximumLength(2000).Must(BeAWebAddress).WithMessage("Enter an http or https address.");
        RuleFor(c => c.Request.Code).MaximumLength(10);
    }

    private static bool BeAWebAddress(string? value) =>
        string.IsNullOrEmpty(value) || (Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps));
}
