using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.RateLimiting;
using Coworkee.Contracts.RateLimiting;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Settings.RateLimits;

internal sealed class RateLimitHandlers(
    CoworkeeDbContext db, ICurrentUser currentUser, StoredRateLimitRules stored, IRateLimitRuleSource source, IOptions<CoworkeeRateLimitOptions> options,
    IServiceProvider services)
    : IHandler<GetRateLimitRules, Result<IReadOnlyList<RateLimitRuleDto>>>,
      IHandler<CreateRateLimitRule, Result<RateLimitRuleDto>>,
      IHandler<UpdateRateLimitRule, Result<RateLimitRuleDto>>,
      IHandler<DeleteRateLimitRule, Result>,
      IHandler<UpdateBuiltInRateLimit, Result<RateLimitRuleDto>>,
      IHandler<ResetBuiltInRateLimit, Result>,
      IHandler<GetRateLimitingStatus, Result<RateLimitingStatusDto>>,
      IHandler<GetRateLimitRoutes, Result<IReadOnlyList<RateLimitRouteDto>>>,
      IHandler<GetEffectiveRateLimits, Result<IReadOnlyList<RateLimitRouteDto>>>,
      IHandler<PreviewRateLimits, Result<IReadOnlyList<RateLimitRuleDto>>>
{
    private static readonly Error SystemOnly =
        Error.Forbidden("rate_limits.system_only", "Rate limits hold for every tenant; they are managed from the system tenant.");

    private static readonly Error NotFound = Error.NotFound("rate_limits.not_found", "There is no such rate limit rule.");

    private DbSet<RateLimit> Rules => db.Set<RateLimit>();

    public async Task<Result<IReadOnlyList<RateLimitRuleDto>>> HandleAsync(GetRateLimitRules query, CancellationToken cancellationToken)
    {
        if (!await IsSystemAsync(cancellationToken))
        {
            return SystemOnly;
        }

        // before the migration: a 409 from RateLimitStoreMiddleware
        return stored.Merge(await Rules.AsNoTracking().ToListAsync(cancellationToken), orphaned: true).ToList();
    }

    public async Task<Result<RateLimitingStatusDto>> HandleAsync(GetRateLimitingStatus query, CancellationToken cancellationToken) =>
        !await IsSystemAsync(cancellationToken) ? SystemOnly : new RateLimitingStatusDto(options.Value.Enabled, services.GetService<IRateLimitCounters>()?.IsFull ?? false);

    public async Task<Result<RateLimitRuleDto>> HandleAsync(CreateRateLimitRule command, CancellationToken cancellationToken)
    {
        if (!await IsSystemAsync(cancellationToken))
        {
            return SystemOnly;
        }

        var rule = new RateLimit();
        rule.Apply(command.Rule);
        Rules.Add(rule);
        return rule.ToDto();
    }

    public async Task<Result<RateLimitRuleDto>> HandleAsync(UpdateRateLimitRule command, CancellationToken cancellationToken)
    {
        if (!await IsSystemAsync(cancellationToken))
        {
            return SystemOnly;
        }

        if (await Rules.FirstOrDefaultAsync(r => r.Id == command.Id && r.BuiltIn == null, cancellationToken) is not { } rule)
        {
            return NotFound;
        }

        rule.Apply(command.Rule);
        return rule.ToDto();
    }

    public async Task<Result> HandleAsync(DeleteRateLimitRule command, CancellationToken cancellationToken)
    {
        if (!await IsSystemAsync(cancellationToken))
        {
            return SystemOnly;
        }

        // an own rule, or the stored change of a built-in rule the configuration no longer has
        if (await Rules.FirstOrDefaultAsync(r => r.Id == command.Id, cancellationToken) is not { } rule || (rule.BuiltIn is { } name && stored.FindBuiltIn(name) is not null))
        {
            return NotFound;
        }

        Rules.Remove(rule);
        return Result.Success();
    }

    public async Task<Result<RateLimitRuleDto>> HandleAsync(UpdateBuiltInRateLimit command, CancellationToken cancellationToken)
    {
        if (!await IsSystemAsync(cancellationToken))
        {
            return SystemOnly;
        }

        if (stored.FindBuiltIn(command.Name) is not { BuiltIn: { } name } builtIn)
        {
            return NotFound;
        }

        // two first changes at once both insert: the unique index refuses the second, which RateLimitStoreMiddleware runs again as a change
        var rule = await Rules.FirstOrDefaultAsync(r => r.BuiltIn == name, cancellationToken);
        if (rule is null)
        {
            rule = new RateLimit { BuiltIn = name, Target = builtIn.Target, Policy = builtIn.Policy };
            Rules.Add(rule);
        }

        rule.Apply(command.Rule);
        return rule.ToDto();
    }

    public async Task<Result> HandleAsync(ResetBuiltInRateLimit command, CancellationToken cancellationToken)
    {
        if (!await IsSystemAsync(cancellationToken))
        {
            return SystemOnly;
        }

        var name = command.Name is null ? null : stored.FindBuiltIn(command.Name)?.BuiltIn;
        if (command.Name is not null && name is null)
        {
            return NotFound;
        }

        Rules.RemoveRange(await Rules.Where(r => r.BuiltIn != null && (name == null || r.BuiltIn == name)).ToListAsync(cancellationToken));
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<RateLimitRouteDto>>> HandleAsync(GetRateLimitRoutes query, CancellationToken cancellationToken) =>
        !await IsSystemAsync(cancellationToken) ? SystemOnly : await RoutesAsync(cancellationToken);

    public async Task<Result<IReadOnlyList<RateLimitRouteDto>>> HandleAsync(GetEffectiveRateLimits query, CancellationToken cancellationToken) =>
        !await IsSystemAsync(cancellationToken)
            ? SystemOnly
            : (await RoutesAsync(cancellationToken)).Select(r => r with { Rules = [], Effective = [.. r.Effective.Select(e => e with { Note = null })] }).ToList();

    private async Task<List<RateLimitRouteDto>> RoutesAsync(CancellationToken cancellationToken)
    {
        var rules = await source.GetAsync(cancellationToken);
        return Endpoints()
            .SelectMany(e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods is { Count: > 0 } methods ? methods.Select(m => (string?)m) : [null]).Select(method => (Endpoint: e, Method: method)))
            .Select(x =>
            {
                var limits = rules.Match(x.Endpoint, x.Method);
                return new RateLimitRouteDto(
                    x.Endpoint.RoutePattern.RawText ?? string.Empty,
                    x.Method,
                    x.Endpoint.Metadata.GetMetadata<ITagsMetadata>()?.Tags.FirstOrDefault(),
                    // ponytail: the DTO names the first policy only (the page matches and offers it as one name); a list when an endpoint's extra policies need showing
                    x.Endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName,
                    RateLimitRuleSet.NeverLimited(x.Endpoint),
                    [.. limits.SelectMany(l => l)],
                    [.. limits.Select(l => RateLimitRuleSet.MostGenerous(l, null)).OfType<RateLimitRuleDto>()]);
            })
            .OrderBy(r => r.Route, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Method, StringComparer.Ordinal)
            .ToList();
    }

    public async Task<Result<IReadOnlyList<RateLimitRuleDto>>> HandleAsync(PreviewRateLimits query, CancellationToken cancellationToken)
    {
        if (!await IsSystemAsync(cancellationToken))
        {
            return SystemOnly;
        }

        var route = RateLimitRuleSet.NormalizeRoute(query.Route);
        var endpoint = Endpoints().FirstOrDefault(e => string.Equals(RateLimitRuleSet.NormalizeRoute(e.RoutePattern.RawText ?? string.Empty), route, StringComparison.OrdinalIgnoreCase)
            && (query.Method is null || e.Metadata.GetMetadata<IHttpMethodMetadata>() is not { HttpMethods.Count: > 0 } metadata
                || metadata.HttpMethods.Contains(query.Method, StringComparer.OrdinalIgnoreCase)));
        var rules = await source.GetAsync(cancellationToken);
        var limits = endpoint is null ? rules.Match(query.Route, null, query.Method) : rules.Match(endpoint, query.Method);
        var audience = query.UserId is { } userId && limits.Any(l => l.Any(r => r.HasAudience))
            ? await RateLimitAudience.GetAsync(services, query.TenantId ?? currentUser.TenantId, userId, cancellationToken)
            : null;
        return limits.Select(l => RateLimitRuleSet.MostGenerous(l, audience)).OfType<RateLimitRuleDto>().ToList();
    }

    /// <summary>The routes of this host (the API); the auth server's pages are not among them.</summary>
    private IEnumerable<RouteEndpoint> Endpoints() => services.GetService<EndpointDataSource>()?.Endpoints.OfType<RouteEndpoint>() ?? [];

    private Task<bool> IsSystemAsync(CancellationToken cancellationToken) => currentUser.IsInSystemTenantAsync(services, cancellationToken);
}
