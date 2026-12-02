using Coworkee.AspNetCore.RateLimiting;
using Coworkee.Contracts.RateLimiting;
using FluentValidation;
using Microsoft.Extensions.Options;

namespace Coworkee.Settings.RateLimits;

internal sealed class RateLimitRuleRequestValidator : AbstractValidator<RateLimitRuleRequest>
{
    private static readonly string[] Methods = ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS"];

    public RateLimitRuleRequestValidator(IOptions<CoworkeeRateLimitOptions> options)
    {
        var policies = options.Value.Policies;
        RuleFor(r => r.Target).IsInEnum();
        RuleFor(r => r.Algorithm).IsInEnum();
        RuleFor(r => r.Partition).IsInEnum();
        RuleFor(r => r.PermitLimit).InclusiveBetween(1, RateLimitRuleRequest.MaxPermitLimit);
        RuleFor(r => r.Window).InclusiveBetween(RateLimitRuleRequest.MinWindow, RateLimitRuleRequest.MaxWindow)
            .Must(w => w.Ticks % TimeSpan.TicksPerSecond == 0).WithMessage("The window is a whole number of seconds, from one second to one day.");
        RuleFor(r => r.Policy).NotEmpty().When(r => r.Target == RateLimitTarget.Policy).WithMessage("Choose the policy.")
            .Must(p => p is null || policies.ContainsKey(p.Trim())).WithMessage("There is no such policy.");
        RuleFor(r => r.Route).NotEmpty().When(r => r.Target == RateLimitTarget.Route).WithMessage("Enter the route.")
            .MaximumLength(RateLimitRuleRequest.RouteLength);
        RuleFor(r => r.Method).Must(m => string.IsNullOrWhiteSpace(m) || Methods.Contains(m.Trim().ToUpperInvariant())).WithMessage("Choose an HTTP method or none.");
        RuleFor(r => r.RoleIds).Must(r => r is null || r.Count <= RateLimitRuleRequest.MaxAudience).WithMessage($"At most {RateLimitRuleRequest.MaxAudience} roles.");
        RuleFor(r => r.GroupIds).Must(g => g is null || g.Count <= RateLimitRuleRequest.MaxAudience).WithMessage($"At most {RateLimitRuleRequest.MaxAudience} groups.");
        RuleFor(r => r.Note).MaximumLength(RateLimitRuleRequest.NoteLength);
    }
}

internal sealed class CreateRateLimitRuleValidator : AbstractValidator<CreateRateLimitRule>
{
    public CreateRateLimitRuleValidator(IOptions<CoworkeeRateLimitOptions> options) =>
        RuleFor(c => c.Rule).NotNull().SetValidator(new RateLimitRuleRequestValidator(options));
}

internal sealed class UpdateRateLimitRuleValidator : AbstractValidator<UpdateRateLimitRule>
{
    public UpdateRateLimitRuleValidator(IOptions<CoworkeeRateLimitOptions> options) =>
        RuleFor(c => c.Rule).NotNull().SetValidator(new RateLimitRuleRequestValidator(options));
}

internal sealed class UpdateBuiltInRateLimitValidator : AbstractValidator<UpdateBuiltInRateLimit>
{
    public UpdateBuiltInRateLimitValidator(IOptions<CoworkeeRateLimitOptions> options)
    {
        RuleFor(c => c.Name).Must(name => options.Value.BuiltInRules().Any(r => string.Equals(r.BuiltIn, name, StringComparison.OrdinalIgnoreCase)))
            .WithMessage("There is no such built-in rule.");
        // the target stays the built-in one whatever the request says; only the values are checked
        RuleFor(c => c.Rule).NotNull();
        RuleFor(c => c.Rule.PermitLimit).InclusiveBetween(1, RateLimitRuleRequest.MaxPermitLimit).When(c => c.Rule is not null);
        RuleFor(c => c.Rule.Window).InclusiveBetween(RateLimitRuleRequest.MinWindow, RateLimitRuleRequest.MaxWindow)
            .Must(w => w.Ticks % TimeSpan.TicksPerSecond == 0).WithMessage("The window is a whole number of seconds, from one second to one day.").When(c => c.Rule is not null);
        RuleFor(c => c.Rule.Algorithm).IsInEnum().When(c => c.Rule is not null);
        RuleFor(c => c.Rule.Partition).IsInEnum().When(c => c.Rule is not null);
        RuleFor(c => c.Rule.Note).MaximumLength(RateLimitRuleRequest.NoteLength).When(c => c.Rule is not null);
        RuleFor(c => c.Rule).Must(r => r.RoleIds is not { Count: > 0 } && r.GroupIds is not { Count: > 0 }).When(c => c.Rule is not null)
            .WithMessage("A built-in rule is the baseline for everyone; add an own rule for roles or groups.");
    }
}

internal sealed class PreviewRateLimitsValidator : AbstractValidator<PreviewRateLimits>
{
    public PreviewRateLimitsValidator()
    {
        RuleFor(p => p.Route).NotEmpty().MaximumLength(RateLimitRuleRequest.RouteLength);
        RuleFor(p => p.Method).MaximumLength(RateLimitRuleRequest.MethodLength);
    }
}
