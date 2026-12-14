using System.Text.Json.Nodes;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Users.Fields;
using Coworkee.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Identity.Users;

internal sealed class UpdateMyProfileValidator : AbstractValidator<UpdateMyProfile>
{
    public UpdateMyProfileValidator(UserFieldValidation fields, CoworkeeDbContext db, ICurrentUser currentUser)
    {
        RuleFor(c => c.Profile.FirstName).MaximumLength(100);
        RuleFor(c => c.Profile.LastName).MaximumLength(100);
        RuleFor(c => c.Profile.PhoneNumber).MaximumLength(50);
        RuleFor(c => c.Profile.Address!.Street).MaximumLength(200).When(c => c.Profile.Address is not null);
        RuleFor(c => c.Profile.Address!.ZipCode).MaximumLength(20).When(c => c.Profile.Address is not null);
        RuleFor(c => c.Profile.Address!.City).MaximumLength(100).When(c => c.Profile.Address is not null);
        RuleFor(c => c.Profile.Address!.Country).MaximumLength(100).When(c => c.Profile.Address is not null);

        // the built-ins go through the rules too: a read-only one keeps its value, a required one stays filled
        RuleFor(c => c.Profile).CustomAsync(async (profile, context, ct) =>
        {
            if (await db.Set<User>().AsNoTracking().FirstOrDefaultAsync(u => u.Id == currentUser.UserId && u.TenantId == currentUser.TenantId, ct) is not { } user)
            {
                return;
            }

            var incoming = UserFieldValidation.WithBuiltIns(UserFieldValidation.BuiltIns(profile.FirstName, profile.LastName, profile.PhoneNumber, profile.Address),
                profile.Properties);
            var stored = UserFieldValidation.WithBuiltIns(UserFieldValidation.BuiltIns(user), UserFieldValues.Parse(user.Properties));
            UserFieldValidation.Report(context, await fields.CheckAsync(incoming, stored, UserFieldEditor.Self, ct), "Profile");
        });
    }
}
