using FluentValidation;

namespace Coworkee.Webhooks;

internal sealed class UpdateWebhookValidator : AbstractValidator<UpdateWebhookCommand>
{
    public UpdateWebhookValidator(WebhookRequestValidator request) => RuleFor(c => c.Request).SetValidator(request);
}
