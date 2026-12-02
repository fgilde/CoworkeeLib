using System.ComponentModel;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Auditing;
using Coworkee.Contracts.RateLimiting;
using Coworkee.Core.Results;

namespace Coworkee.Settings.RateLimits;

[RequiresPermission(RateLimitPermissions.Manage)]
[Description("Lists the rate limit rules: the built-in ones (library or configuration values, or as changed), the own ones, and changes of built-in rules the configuration no longer has (Orphaned, not applied).")]
public sealed record GetRateLimitRules : IQuery<Result<IReadOnlyList<RateLimitRuleDto>>>;

[RequiresPermission(RateLimitPermissions.Manage)]
[Description("Adds a rate limit rule for all routes, a policy or a route, optionally for roles or groups (the most generous rule a caller gets wins).")]
public sealed record CreateRateLimitRule(RateLimitRuleRequest Rule) : ICommand<Result<RateLimitRuleDto>>;

[RequiresPermission(RateLimitPermissions.Manage)]
[Description("Changes an own rate limit rule.")]
public sealed record UpdateRateLimitRule(Guid Id, RateLimitRuleRequest Rule) : ICommand<Result<RateLimitRuleDto>>;

[RequiresPermission(RateLimitPermissions.Manage)]
[Description("Deletes an own rate limit rule, or the stored change of a built-in rule the configuration no longer has (source Orphaned).")]
public sealed record DeleteRateLimitRule(Guid Id) : ICommand<Result>;

[RequiresPermission(RateLimitPermissions.Manage)]
[Description("Changes the values (limit, window, algorithm, partition, enabled, note) of a built-in rate limit rule; its target stays and it has no audience.")]
public sealed record UpdateBuiltInRateLimit(string Name, RateLimitRuleRequest Rule) : ICommand<Result<RateLimitRuleDto>>;

[RequiresPermission(RateLimitPermissions.Manage)]
[Description("Resets a built-in rate limit rule to the library or configuration values; all built-in rules when no name is given.")]
public sealed record ResetBuiltInRateLimit(string? Name) : ICommand<Result>;

[RequiresPermission(RateLimitPermissions.Manage)]
[Description("Lists every route of the API host (method, pattern, module, policy) with the rate limit rules that apply to it and the limits a caller without audience gets.")]
public sealed record GetRateLimitRoutes : IQuery<Result<IReadOnlyList<RateLimitRouteDto>>>;

[RequiresPermission(RateLimitPermissions.Manage)]
[Description("Whether rate limiting is on (Coworkee:RateLimiting:Enabled); when it is off, the rules are kept but no request is limited.")]
public sealed record GetRateLimitingStatus : IQuery<Result<RateLimitingStatusDto>>;

[RequiresPermission(AuditPermissions.Requests)]
[Description("Read-only for the request log: every route of the API host with the limits a caller without audience gets on it (no rules, no notes); system tenant only, since the limits hold for the whole installation.")]
public sealed record GetEffectiveRateLimits : IQuery<Result<IReadOnlyList<RateLimitRouteDto>>>;

/// <param name="UserId">Null for an anonymous caller.</param>
/// <param name="TenantId">The user's tenant; the caller's when null.</param>
[RequiresPermission(RateLimitPermissions.Manage)]
[Description("Which rate limits a user (or an anonymous caller) gets on a route: per limit the rule that wins.")]
public sealed record PreviewRateLimits(Guid? UserId, Guid? TenantId, string Route, string? Method) : IQuery<Result<IReadOnlyList<RateLimitRuleDto>>>;
