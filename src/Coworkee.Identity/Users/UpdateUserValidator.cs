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
        RuleFor(c => c.User.FirstName).MaximumLength(100);
        RuleFor(c => c.User.LastName).MaximumLength(100);
        RuleFor(c => c.User.UserName).NotEmpty().MaximumLength(256).When(c => c.User.UserName is not null);
        RuleFor(c => c.User.PhoneNumber).MaximumLength(50);
        RuleFor(c => c.User.Address!.Street).MaximumLength(200).When(c => c.User.Address is not null);
        RuleFor(c => c.User.Address!.ZipCode).MaximumLength(20).When(c => c.User.Address is not null);
        RuleFor(c => c.User.Address!.City).MaximumLength(100).When(c => c.User.Address is not null);
        RuleFor(c => c.User.Address!.Country).MaximumLength(100).When(c => c.User.Address is not null);
        RuleFor(c => c.User.Properties).CustomAsync(async (properties, context, ct) =>
        {
            var stored = await db.Set<User>().Where(u => u.Id == context.InstanceToValidate.Id && u.TenantId == currentUser.TenantId)
                .Select(u => u.Properties).FirstOrDefaultAsync(ct);
            UserFieldValidation.Report(context,
                await fields.CheckAsync(UserFieldValidation.WithoutBuiltIns(properties), UserFieldValues.Parse(stored), UserFieldEditor.Admin, ct));
        }).When(c => c.User.Properties is not null);
    }
}
