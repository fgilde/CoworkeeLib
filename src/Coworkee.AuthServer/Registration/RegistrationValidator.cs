using System.Net.Mail;
using Coworkee.Contracts.Configuration;
using FluentValidation;
using static Coworkee.AuthServer.AuthTexts;

namespace Coworkee.AuthServer.Registration;

/// <summary>The rules of the account and the roles step; password strength comes from the Identity password validators, the user fields from <see cref="RegistrationFields"/>.</summary>
public sealed class RegistrationValidator : AbstractValidator<RegistrationInput>
{
    public RegistrationValidator(RegistrationOptions options, IReadOnlyCollection<Guid> selectableRoles)
    {
        RuleSet(RegistrationSteps.Account, () =>
        {
            RuleFor(i => i.Email).NotEmpty().MaximumLength(256).Must(BeAnAddress).WithMessage(_ => T("Enter a valid email address."))
                .Must(e => Wildcards.Allows(options.AllowedEmails, e)).WithMessage(_ => T("This email address cannot be registered."));
            RuleFor(i => i.Password).NotEmpty().WithMessage(_ => T("Choose a password."));
            RuleFor(i => i.ConfirmPassword).Equal(i => i.Password).WithMessage(_ => T("The passwords do not match."));
        });
        RuleSet(RegistrationSteps.Roles, () =>
            RuleFor(i => i.RoleIds).Must(ids => ids.All(selectableRoles.Contains)).WithMessage(_ => T("Choose one of the offered roles.")));
    }

    private static bool BeAnAddress(string email) => MailAddress.TryCreate(email, out var address) && address.Address == email;
}
