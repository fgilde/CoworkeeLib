using FluentValidation;

namespace Coworkee.Identity.Users;

internal sealed class ImportUserValidator : AbstractValidator<ImportUser>
{
    public ImportUserValidator()
    {
        RuleFor(c => c.Row.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(c => c.Row.UserName).MaximumLength(256);
        RuleFor(c => c.Row.FirstName).MaximumLength(100);
        RuleFor(c => c.Row.LastName).MaximumLength(100);
        RuleFor(c => c.Row.PhoneNumber).MaximumLength(50);
        RuleFor(c => c.Row.Street).MaximumLength(200);
        RuleFor(c => c.Row.ZipCode).MaximumLength(20);
        RuleFor(c => c.Row.City).MaximumLength(100);
        RuleFor(c => c.Row.Country).MaximumLength(100);
    }
}
