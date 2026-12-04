using Coworkee.Contracts.Alerts;
using Coworkee.Contracts.Query;
using Coworkee.Core.Security;
using Coworkee.Identity.Domain;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.OData.DataFilters;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.Alerts;

/// <summary>
/// A rule is read as the person who saves it (its owner): a set he may read, a filter that fits it, own properties of the right kind for the condition,
/// no field he may not read, and a link inside the app.
/// </summary>
internal sealed class AlertRuleRequestValidator : AbstractValidator<AlertRuleRequest>
{
    public AlertRuleRequestValidator(AlertEntities entities, IServiceProvider services)
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(AlertLimits.Name);
        RuleFor(r => r.Description).MaximumLength(AlertLimits.Text);
        RuleFor(r => r.Condition).IsInEnum();
        RuleFor(r => r.Severity).IsInEnum();
        RuleFor(r => r.IntervalMinutes).InclusiveBetween(1, 10080);
        RuleFor(r => r.Period).Must(p => p is null || p >= TimeSpan.Zero).WithMessage("The period cannot be negative.");
        RuleFor(r => r.Period).Must(p => p > TimeSpan.Zero).When(r => r.Condition == AlertCondition.Stale).WithMessage("Say how old the date may get.");
        RuleFor(r => r.Amount).Must(a => a is null || a >= 0).WithMessage("The amount cannot be negative.");
        RuleFor(r => r.Filter).MaximumLength(AlertLimits.Filter);
        RuleFor(r => r.NotificationType).MaximumLength(100);
        RuleFor(r => r.Signal).MaximumLength(AlertLimits.Field);
        RuleFor(r => r.Link).MaximumLength(AlertLimits.Text).Must(IsAppPath).WithMessage("The link must be an address inside the app, starting with /.");
        RuleFor(r => r.RecipientUserIds).Must(l => l is null || l.Count <= 500).WithMessage("At most 500 users.");
        RuleFor(r => r.RecipientRoles).Must(l => l is null || l.Count <= 100).WithMessage("At most 100 roles.");
        RuleForEach(r => r.RecipientRoles).NotEmpty().MaximumLength(256);
        RuleFor(r => r.RecipientGroupIds).Must(l => l is null || l.Count <= 100).WithMessage("At most 100 groups.");

        RuleFor(r => r).CustomAsync(async (rule, context, ct) =>
        {
            if (string.IsNullOrWhiteSpace(rule.EntitySet) || entities.Find(rule.EntitySet) is not { } set)
            {
                context.AddFailure(nameof(AlertRuleRequest.EntitySet), $"Rules cannot watch '{rule.EntitySet}'.");
                return;
            }

            if (!await ODataEntityAccess.IsGrantedAsync(services, set.EntityType, ct))
            {
                context.AddFailure(nameof(AlertRuleRequest.EntitySet), $"You may not read {set.EntitySet}.");
                return;
            }

            if (Field(set, rule.DateField) is { } dateProblem && rule.Condition != AlertCondition.None)
            {
                context.AddFailure(nameof(AlertRuleRequest.DateField), dateProblem);
            }
            else if (rule.Condition is AlertCondition.Overdue or AlertCondition.Stale && !AlertRows.IsDate(AlertRows.Property(set.EntityType, rule.DateField)!.PropertyType))
            {
                context.AddFailure(nameof(AlertRuleRequest.DateField), $"{rule.DateField} is no date.");
            }
            else if (rule.Condition == AlertCondition.Changed && rule.Period > TimeSpan.Zero && !AlertRows.IsDate(AlertRows.Property(set.EntityType, rule.DateField)!.PropertyType))
            {
                context.AddFailure(nameof(AlertRuleRequest.Period), $"{rule.DateField} is no date: say by how much the number may change instead.");
            }
            else if (rule.Condition == AlertCondition.Changed && rule.Amount > 0 && !AlertRows.IsNumber(AlertRows.Property(set.EntityType, rule.DateField)!.PropertyType))
            {
                context.AddFailure(nameof(AlertRuleRequest.Amount), $"{rule.DateField} is no number.");
            }

            if (rule.Condition == AlertCondition.Overdue && !string.IsNullOrEmpty(rule.EmptyField))
            {
                if (Field(set, rule.EmptyField) is { } problem)
                {
                    context.AddFailure(nameof(AlertRuleRequest.EmptyField), problem);
                }
                else if (AlertRows.Property(set.EntityType, rule.EmptyField)!.PropertyType is { IsValueType: true } type && Nullable.GetUnderlyingType(type) is null)
                {
                    context.AddFailure(nameof(AlertRuleRequest.EmptyField), $"{rule.EmptyField} is never empty.");
                }
            }

            if (!string.IsNullOrEmpty(rule.LabelField) && Field(set, rule.LabelField) is { } labelProblem)
            {
                context.AddFailure(nameof(AlertRuleRequest.LabelField), labelProblem);
            }

            var filter = string.IsNullOrWhiteSpace(rule.Filter) || QueryJson.Deserialize(rule.Filter) is { IsEmpty: true } ? null : rule.Filter;
            if (filter is not null && filter.Length <= AlertLimits.Filter && EntityQueryRules.Problem(services, set, filter) is { } filterProblem)
            {
                context.AddFailure(nameof(AlertRuleRequest.Filter), filterProblem);
                return;
            }

            // nothing the owner may not read: a rule on it would tell him (and the recipients) what he cannot see
            var fields = EntityQueryRules.FieldsOf(filter ?? string.Empty).Concat(new[] { rule.DateField, rule.EmptyField, rule.LabelField }.OfType<string>());
            if (await EntityQueryRules.UnreadableAsync(services, set, fields, ct) is { } hidden)
            {
                context.AddFailure(nameof(AlertRuleRequest.Filter), $"You may not read {hidden} of {set.EntitySet}.");
            }
        });
    }

    /// <summary>
    /// An address inside the app: after trimming it starts with one slash and holds no whitespace, control character or backslash (browsers drop tabs and
    /// line breaks from addresses, so "/\t/evil.example" would become "//evil.example").
    /// </summary>
    internal static bool IsAppPath(string? link)
    {
        if (string.IsNullOrWhiteSpace(link))
        {
            return true;
        }

        var path = link.Trim();
        return path[0] == '/' && (path.Length == 1 || path[1] != '/') && !path.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c == '\\');
    }

    // an own property of the set the API shows (hidden ones are not)
    private static string? Field(ODataEntityRegistration set, string? name) =>
        string.IsNullOrEmpty(name) ? "Choose the field the condition reads."
        : AlertRows.Property(set.EntityType, name) is not { } property || set.HiddenProperties.Contains(property.Name, StringComparer.OrdinalIgnoreCase)
            ? $"{set.EntitySet} has no field {name}."
            : null;
}

/// <summary>
/// The recipients of a saved rule exist in the organisation, read as the raiser reads them: roles by their exact name (of the organisation or system wide),
/// active users, groups. A rule naming a role nobody has by that name would save and then tell nobody.
/// </summary>
internal sealed class AlertRecipientsValidator : AbstractValidator<AlertRuleRequest>
{
    public AlertRecipientsValidator(CoworkeeDbContext db, ICurrentUser currentUser)
    {
        RuleFor(r => r).CustomAsync(async (rule, context, ct) =>
        {
            var tenantId = currentUser.TenantId;
            var unknownRoles = new List<string>();
            foreach (var role in (rule.RecipientRoles ?? []).Where(r => !string.IsNullOrEmpty(r)).Distinct().Take(100))
            {
                // one question per name: the database compares the names as it does when the rule notifies (case-insensitive on SQL Server, exact on Postgres)
                if (!await db.Set<Role>().AnyAsync(r => r.Name == role && (r.TenantId == null || r.TenantId == tenantId), ct))
                {
                    unknownRoles.Add(role);
                }
            }

            if (unknownRoles.Count > 0)
            {
                context.AddFailure(nameof(AlertRuleRequest.RecipientRoles), $"Unknown roles: {string.Join(", ", unknownRoles)}. Roles are named exactly as on the roles page.");
            }

            var userIds = (rule.RecipientUserIds ?? []).Distinct().Take(500).ToList();
            if (userIds.Count > 0)
            {
                var active = await db.Set<User>().IgnoreQueryFilters().Where(u => u.TenantId == tenantId && u.IsActive && userIds.Contains(u.Id)).Select(u => u.Id).ToListAsync(ct);
                if (userIds.Except(active).ToList() is { Count: > 0 } unknownUsers)
                {
                    context.AddFailure(nameof(AlertRuleRequest.RecipientUserIds), $"Unknown or inactive users: {string.Join(", ", unknownUsers)}.");
                }
            }

            var groupIds = (rule.RecipientGroupIds ?? []).Distinct().Take(100).ToList();
            if (groupIds.Count > 0)
            {
                var groups = await db.Set<UserGroup>().Where(g => groupIds.Contains(g.Id)).Select(g => g.Id).ToListAsync(ct);
                if (groupIds.Except(groups).ToList() is { Count: > 0 } unknownGroups)
                {
                    context.AddFailure(nameof(AlertRuleRequest.RecipientGroupIds), $"Unknown groups: {string.Join(", ", unknownGroups)}.");
                }
            }
        });
    }
}

// the recipients are checked on save only: the preview reads rows and tells nobody
internal sealed class CreateAlertRuleValidator : AbstractValidator<CreateAlertRuleCommand>
{
    public CreateAlertRuleValidator(AlertRuleRequestValidator rule, AlertRecipientsValidator recipients) =>
        RuleFor(c => c.Rule).NotNull().SetValidator(rule).SetValidator(recipients);
}

internal sealed class UpdateAlertRuleValidator : AbstractValidator<UpdateAlertRuleCommand>
{
    public UpdateAlertRuleValidator(AlertRuleRequestValidator rule, AlertRecipientsValidator recipients)
    {
        RuleFor(c => c.Id).NotEmpty();
        RuleFor(c => c.Rule).NotNull().SetValidator(rule).SetValidator(recipients);
    }
}

/// <summary>The preview checks the set and the fields like a save, so it never reads what the user may not read.</summary>
internal sealed class PreviewAlertRuleValidator : AbstractValidator<PreviewAlertRuleQuery>
{
    public PreviewAlertRuleValidator(AlertRuleRequestValidator rule) => RuleFor(c => c.Rule).NotNull().SetValidator(rule);
}

internal sealed class DeleteAlertRuleValidator : AbstractValidator<DeleteAlertRuleCommand>
{
    public DeleteAlertRuleValidator() => RuleFor(c => c.Id).NotEmpty();
}

internal sealed class RunAlertRuleValidator : AbstractValidator<RunAlertRuleCommand>
{
    public RunAlertRuleValidator() => RuleFor(c => c.Id).NotEmpty();
}

internal sealed class GetAlertFieldsValidator : AbstractValidator<GetAlertFieldsQuery>
{
    public GetAlertFieldsValidator()
    {
        RuleFor(q => q.EntitySet).NotEmpty().MaximumLength(AlertLimits.Field);
        RuleFor(q => q.Paths).Must(p => p is null || p.Count <= 50).WithMessage("At most 50 paths.");
    }
}

internal sealed class GetAlertOccurrencesValidator : AbstractValidator<GetAlertOccurrencesQuery>
{
    public GetAlertOccurrencesValidator() => RuleFor(q => q.Take).InclusiveBetween(1, 500);
}

internal sealed class AcknowledgeAlertsValidator : AbstractValidator<AcknowledgeAlertsCommand>
{
    public AcknowledgeAlertsValidator() => RuleFor(c => c.Ids).NotEmpty().Must(ids => ids.Count <= 500).WithMessage("At most 500 alerts at once.");
}
