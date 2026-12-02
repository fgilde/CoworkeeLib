using System.Data.Common;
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

    private static readonly Error TableMissing = Error.Conflict("rate_limits.table_missing",
        "The table of the rate limit rules is missing: add a migration and apply it (coworkee migrations add RateLimits).");

    private DbSet<RateLimit> Rules => db.Set<RateLimit>();

    public async Task<Result<IReadOnlyList<RateLimitRuleDto>>> HandleAsync(GetRateLimitRules query, CancellationToken cancellationToken)
    {
        if (!await IsSystemAsync(cancellationToken))
        {
            return SystemOnly;
        }

        try
        {
            return stored.Merge(await Rules.AsNoTracking().ToListAsync(cancellationToken), orphaned: true).ToList();
        }
        catch (DbException exception) when (IsMissingTable(exception))
        {
            // after the upgrade, before the app added the migration: the built-in rules still apply (StoredRateLimitRules)
            return TableMissing;
        }
    }

    public async Task<Result<RateLimitingStatusDto>> HandleAsync(GetRateLimitingStatus query, CancellationToken cancellationToken) =>
        !await IsSystemAsync(cancellationToken) ? SystemOnly : new RateLimitingStatusDto(options.Value.Enabled);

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

        var rule = await Rules.FirstOrDefaultAsync(r => r.BuiltIn == name, cancellationToken);
        if (rule is null)
        {
            rule = new RateLimit { BuiltIn = name, Target = builtIn.Target, Policy = builtIn.Policy };
            rule.Apply(command.Rule);
            Rules.Add(rule);
            try
            {
                // saved here, not by the pipeline: two first changes of the same rule at once both insert, and the unique index refuses the second
                await db.SaveChangesAsync(cancellationToken);
                return rule.ToDto();
            }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
                rule = await Rules.FirstOrDefaultAsync(r => r.BuiltIn == name, cancellationToken);
                if (rule is null)
                {
                    throw;
                }
            }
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

    // PostgreSQL 42P01, SQL Server 208, SQLite "no such table"
    private static bool IsMissingTable(DbException exception) =>
        exception.SqlState == "42P01" || exception.Message.Contains("no such table", StringComparison.OrdinalIgnoreCase)
        || exception.Message.Contains("Invalid object name", StringComparison.OrdinalIgnoreCase);

    private Task<bool> IsSystemAsync(CancellationToken cancellationToken) => currentUser.IsInSystemTenantAsync(services, cancellationToken);
}
