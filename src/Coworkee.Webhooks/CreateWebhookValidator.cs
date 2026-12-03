using FluentValidation;

namespace Coworkee.Webhooks;

internal sealed class CreateWebhookValidator : AbstractValidator<CreateWebhookCommand>
{
    public CreateWebhookValidator(WebhookRequestValidator request) => RuleFor(c => c.Request).SetValidator(request);
}
