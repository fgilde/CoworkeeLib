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
        // the built-ins go through the rules too: a country typed as Country takes a country code once it changes
        RuleFor(c => c.Row).CustomAsync(async (row, context, ct) =>
        {
            var user = context.InstanceToValidate.Id is { } id
                ? await db.Set<User>().AsNoTracking().FirstOrDefaultAsync(u => u.Id == id && u.TenantId == currentUser.TenantId, ct)
                : null;
            var incoming = UserFieldValidation.WithBuiltIns(
                UserFieldValidation.BuiltIns(row.FirstName, row.LastName, row.PhoneNumber, new PostalAddress(row.Street, row.ZipCode, row.City, row.Country)), row.Properties);
            var stored = user is null ? new JsonObject() : UserFieldValidation.WithBuiltIns(UserFieldValidation.BuiltIns(user), UserFieldValues.Parse(user.Properties));
            UserFieldValidation.Report(context, await fields.CheckAsync(incoming, stored, UserFieldEditor.Import, ct), "Row", flatAddress: true);
        });

        // after the rules: a value they refused keeps their message only
        RuleFor(c => c.Row.FirstName).MaximumLength(100).Configure(UserFieldValidation.UnlessReported);
        RuleFor(c => c.Row.LastName).MaximumLength(100).Configure(UserFieldValidation.UnlessReported);
        RuleFor(c => c.Row.PhoneNumber).MaximumLength(50).Configure(UserFieldValidation.UnlessReported);
        RuleFor(c => c.Row.Street).MaximumLength(200).Configure(UserFieldValidation.UnlessReported);
        RuleFor(c => c.Row.ZipCode).MaximumLength(20).Configure(UserFieldValidation.UnlessReported);
        RuleFor(c => c.Row.City).MaximumLength(100).Configure(UserFieldValidation.UnlessReported);
        RuleFor(c => c.Row.Country).MaximumLength(100).Configure(UserFieldValidation.UnlessReported);
    }
}
