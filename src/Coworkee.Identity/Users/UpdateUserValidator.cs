using System.Text.Json.Nodes;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Users.Fields;
using Coworkee.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Identity.Users;

internal sealed class UpdateUserValidator : AbstractValidator<UpdateUser>
{
    public UpdateUserValidator(UserFieldValidation fields, CoworkeeDbContext db, ICurrentUser currentUser)
    {
        RuleFor(c => c.User.UserName).NotEmpty().MaximumLength(256).When(c => c.User.UserName is not null);
        // the built-ins go through the rules too: a country typed as Country takes a country code once it changes
        RuleFor(c => c.User).CustomAsync(async (request, context, ct) =>
        {
            if (await db.Set<User>().AsNoTracking().FirstOrDefaultAsync(u => u.Id == context.InstanceToValidate.Id && u.TenantId == currentUser.TenantId, ct) is not { } user)
            {
                return;
            }

            var incoming = UserFieldValidation.WithBuiltIns(UserFieldValidation.BuiltIns(request.FirstName, request.LastName, request.PhoneNumber, request.Address),
                request.Properties);
            var stored = UserFieldValidation.WithBuiltIns(UserFieldValidation.BuiltIns(user), UserFieldValues.Parse(user.Properties));
            UserFieldValidation.Report(context, await fields.CheckAsync(incoming, stored, UserFieldEditor.Admin, ct), "User");
        });

        // after the rules: a value they refused keeps their message only
        RuleFor(c => c.User.FirstName).MaximumLength(100).Configure(UserFieldValidation.UnlessReported);
        RuleFor(c => c.User.LastName).MaximumLength(100).Configure(UserFieldValidation.UnlessReported);
        RuleFor(c => c.User.PhoneNumber).MaximumLength(50).Configure(UserFieldValidation.UnlessReported);
        RuleFor(c => c.User.Address!.Street).MaximumLength(200).When(c => c.User.Address is not null).Configure(UserFieldValidation.UnlessReported);
        RuleFor(c => c.User.Address!.ZipCode).MaximumLength(20).When(c => c.User.Address is not null).Configure(UserFieldValidation.UnlessReported);
        RuleFor(c => c.User.Address!.City).MaximumLength(100).When(c => c.User.Address is not null).Configure(UserFieldValidation.UnlessReported);
        RuleFor(c => c.User.Address!.Country).MaximumLength(100).When(c => c.User.Address is not null).Configure(UserFieldValidation.UnlessReported);
    }
}
