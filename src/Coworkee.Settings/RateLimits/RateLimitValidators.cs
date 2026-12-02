using Coworkee.AspNetCore.RateLimiting;
using Coworkee.Contracts.RateLimiting;
using Coworkee.Infrastructure.Persistence;
using FluentValidation;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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
        RuleFor(r => r.Policy).NotEmpty().WithMessage("Choose the policy.")
            .Must(p => p is null || policies.ContainsKey(p.Trim())).WithMessage("There is no such policy.")
            .When(r => r.Target == RateLimitTarget.Policy);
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
    public CreateRateLimitRuleValidator(IOptions<CoworkeeRateLimitOptions> options, CoworkeeDbContext db, StoredRateLimitRules stored, IServiceProvider services)
    {
        RuleFor(c => c.Rule).NotNull().SetValidator(new RateLimitRuleRequestValidator(options));
        RuleFor(c => c.Rule).MustAsync((rule, ct) => RateLimitBaseline.ExistsAsync(rule, null, db, stored, services, ct)).When(c => c.Rule is not null)
            .WithMessage(RateLimitBaseline.Missing);
    }
}

internal sealed class UpdateRateLimitRuleValidator : AbstractValidator<UpdateRateLimitRule>
{
    public UpdateRateLimitRuleValidator(IOptions<CoworkeeRateLimitOptions> options, CoworkeeDbContext db, StoredRateLimitRules stored, IServiceProvider services)
    {
        RuleFor(c => c.Rule).NotNull().SetValidator(new RateLimitRuleRequestValidator(options));
        RuleFor(c => c.Rule).MustAsync((command, rule, ct) => RateLimitBaseline.ExistsAsync(rule, command.Id, db, stored, services, ct)).When(c => c.Rule is not null)
            .WithMessage(RateLimitBaseline.Missing);
    }
}

/// <summary>
/// An audience rule raises the baseline of its target (most generous wins); without one it would limit nobody, so it needs a rule without audience there:
/// for all routes, for the policy, or for the route (all its methods or the rule's) or the policy of an endpoint on the route.
/// </summary>
internal static class RateLimitBaseline
{
    internal const string Missing = "An audience rule raises a limit; add a limit for everyone on this target first.";

    public static async Task<bool> ExistsAsync(
        RateLimitRuleRequest rule, Guid? self, CoworkeeDbContext db, StoredRateLimitRules stored, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (!rule.Enabled || (rule.RoleIds is not { Count: > 0 } && rule.GroupIds is not { Count: > 0 }))
        {
            return true;
        }

        var rows = await db.Set<RateLimit>().AsNoTracking().Where(r => r.Id != self).ToListAsync(cancellationToken);
        var baselines = stored.Merge(rows).Where(r => r.Enabled && !r.HasAudience).ToList();
        return rule.Target switch
        {
            RateLimitTarget.AllRoutes => baselines.Any(b => b.Target == RateLimitTarget.AllRoutes),
            RateLimitTarget.Policy => baselines.Any(b => b.Target == RateLimitTarget.Policy && Same(b.Policy, rule.Policy?.Trim())),
            _ => rule.Route is { } route && (baselines.Any(b => b.Target == RateLimitTarget.Route && Same(RateLimitRuleSet.NormalizeRoute(b.Route ?? string.Empty),
                    RateLimitRuleSet.NormalizeRoute(route)) && (b.Method is null || Same(b.Method, rule.Method?.Trim())))
                || PoliciesOf(services, route, rule.Method).Any(policy => baselines.Any(b => b.Target == RateLimitTarget.Policy && Same(b.Policy, policy)))),
        };
    }

    private static IEnumerable<string> PoliciesOf(IServiceProvider services, string route, string? method) =>
        (services.GetService<EndpointDataSource>()?.Endpoints.OfType<RouteEndpoint>() ?? [])
            .Where(e => Same(RateLimitRuleSet.NormalizeRoute(e.RoutePattern.RawText ?? string.Empty), RateLimitRuleSet.NormalizeRoute(route)))
            .Where(e => string.IsNullOrWhiteSpace(method) || e.Metadata.GetMetadata<IHttpMethodMetadata>() is not { HttpMethods.Count: > 0 } methods
                || methods.HttpMethods.Contains(method.Trim(), StringComparer.OrdinalIgnoreCase))
            .Select(e => e.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName)
            .OfType<string>();

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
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
