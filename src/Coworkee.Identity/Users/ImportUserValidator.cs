using System.Text.Json.Nodes;
using Coworkee.Contracts.Identity;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Identity.Users.Fields;
using Coworkee.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Identity.Users;

internal sealed class ImportUserValidator : AbstractValidator<ImportUser>
{
    public ImportUserValidator(UserFieldValidation fields, CoworkeeDbContext db, ICurrentUser currentUser)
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
        RuleFor(c => c.Row.Properties).CustomAsync(async (properties, context, ct) =>
        {
            var stored = context.InstanceToValidate.Id is { } id
                ? await db.Set<User>().Where(u => u.Id == id && u.TenantId == currentUser.TenantId).Select(u => u.Properties).FirstOrDefaultAsync(ct)
                : null;
            UserFieldValidation.Report(context,
                await fields.CheckAsync(UserFieldValidation.WithoutBuiltIns(properties), UserFieldValues.Parse(stored), UserFieldEditor.Import, ct));
        }).When(c => c.Row.Properties is not null);
    }
}
