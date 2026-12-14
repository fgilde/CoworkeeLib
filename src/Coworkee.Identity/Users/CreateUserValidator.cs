using System.Text.Json.Nodes;
using Coworkee.Contracts.Identity;
using Coworkee.Identity.Users.Fields;
using FluentValidation;

namespace Coworkee.Identity.Users;

internal sealed class CreateUserValidator : AbstractValidator<CreateUser>
{
    public CreateUserValidator(UserFieldValidation fields)
    {
        RuleFor(c => c.User.Email).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(c => c.User.Password).NotEmpty().When(c => c.User.Password is not null);
        RuleFor(c => c.User.FirstName).MaximumLength(100);
        RuleFor(c => c.User.LastName).MaximumLength(100);
        RuleFor(c => c.User.Properties).CustomAsync(async (properties, context, ct) => UserFieldValidation.Report(context,
            await fields.CheckAsync(UserFieldValidation.WithoutBuiltIns(properties), [], UserFieldEditor.Admin, ct))).When(c => c.User.Properties is not null);
    }
}
