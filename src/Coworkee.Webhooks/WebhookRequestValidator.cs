using Coworkee.Contracts.Query;
using Coworkee.Contracts.Webhooks;
using Coworkee.OData;
using Coworkee.OData.DataFilters;
using FluentValidation;

namespace Coworkee.Webhooks;

internal sealed class WebhookRequestValidator : AbstractValidator<WebhookRequest>
{
    public const int MaxFilterLength = 20_000;

    public WebhookRequestValidator(WebhookUrlGuard guard, WebhookSettings settings, WebhookEntities entities, ODataEntityRegistry registry, IServiceProvider services)
    {
        RuleFor(r => r.Url).NotEmpty().MaximumLength(WebhookLimits.Url).CustomAsync(async (url, context, ct) =>
        {
            if (!string.IsNullOrEmpty(url) && guard.Check(url, await settings.CurrentAsync(ct)) is { } problem)
            {
                context.AddFailure(problem);
            }
        });
        RuleFor(r => r.Events).NotEmpty();
        RuleForEach(r => r.Events).NotEmpty().MaximumLength(WebhookLimits.EventType);
        RuleFor(r => r.Description).MaximumLength(500);
        RuleFor(r => r.Secret).Must(s => s is null || WebhookSignature.IsValidSecret(s)).WithMessage("Use a whsec_ secret or at least 16 characters.");
        RuleFor(r => r.FilterMode).IsInEnum();

        // a filter is read as the person who saves the endpoint (its owner): a set he may read, rules that fit it, no property he may not see
        RuleForEach(r => r.Filters).CustomAsync(async (filter, context, ct) =>
        {
            var (entitySet, query) = (filter.Key, filter.Value);
            if (QueryJson.Deserialize(query ?? string.Empty) is { IsEmpty: true })
            {
                return;
            }

            if (!(await settings.CurrentAsync(ct)).Filters)
            {
                context.AddFailure("Filters", "Filters are switched off for webhooks.");
                return;
            }

            if (registry.Find(entitySet) is not { } set || !entities.Types.Contains(set.EntityType))
            {
                context.AddFailure("Filters", $"'{entitySet}' sends no webhook events.");
                return;
            }

            if (query!.Length > MaxFilterLength)
            {
                context.AddFailure("Filters", $"The filter of {set.EntitySet} is too long.");
                return;
            }

            if (!await ODataEntityAccess.IsGrantedAsync(services, set.EntityType, ct))
            {
                context.AddFailure("Filters", $"You may not read {set.EntitySet}.");
                return;
            }

            if (EntityQueryRules.Problem(services, set, query) is { } problem)
            {
                context.AddFailure("Filters", problem);
                return;
            }

            var denied = await ODataEntityAccess.DeniedPropertiesAsync(services, set.EntityType, ct);
            if (EntityQueryRules.FieldsOf(query).FirstOrDefault(field => denied.Contains(field.Split('.')[0])) is { } hidden)
            {
                context.AddFailure("Filters", $"You may not read {hidden} of {set.EntitySet}.");
            }
        });
    }
}
