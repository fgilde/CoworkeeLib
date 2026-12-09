using System.Security.Cryptography;
using System.Text;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.Widgets;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Settings;
using FluentValidation;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Coworkee.Widgets.Server;

// Consent is the user's own client value and nobody else's: no global value counts (GetClientValue would fall back to it), so an administrator can
// never consent for others. Per user, tenant (query filter) and site; exported and erased with the user's client values. The client values API
// refuses these keys (WidgetOrigin.ConsentKeyPrefix), and the assistant gets neither request.

/// <summary>The signed-in user allowed pages of <paramref name="Origin"/> to use the widgets as him.</summary>
[NoPermissionRequired("each user decides for himself which sites act as him")]
[AiTool(Exclude = true)]
public sealed record GetWidgetConsent(string? Origin) : IQuery<Result<bool>>;

/// <summary>
/// The signed-in user allows pages of <paramref name="Origin"/> to use the widgets as him: his click on the login page. Only a first-party request
/// counts (the API's own origin, or a page of the app behind its BFF, which forwards <c>Sec-Fetch-Site</c>); a site that holds a token cannot grant a
/// consent for another site from its pages.
/// </summary>
[NoPermissionRequired("each user decides for himself which sites act as him")]
[AiTool(Exclude = true)]
public sealed record GrantWidgetConsent(string? Origin) : ICommand<Result>;

internal sealed class GetWidgetConsentValidator : AbstractValidator<GetWidgetConsent>
{
    public GetWidgetConsentValidator() => RuleFor(q => q.Origin).Must(o => WidgetOrigin.Normalize(o) is not null).WithMessage("The origin is no site address.");
}

internal sealed class GrantWidgetConsentValidator : AbstractValidator<GrantWidgetConsent>
{
    public GrantWidgetConsentValidator() => RuleFor(c => c.Origin).Must(o => WidgetOrigin.Normalize(o) is not null).WithMessage("The origin is no site address.");
}

internal sealed class WidgetConsentHandlers(
    CoworkeeDbContext db, ICurrentUser currentUser, IOptions<ClientValueOptions> options, IOptions<WidgetServerOptions> widgets, IHttpContextAccessor http)
    : IHandler<GetWidgetConsent, Result<bool>>, IHandler<GrantWidgetConsent, Result>
{
    public async Task<Result<bool>> HandleAsync(GetWidgetConsent query, CancellationToken cancellationToken)
    {
        if (Refused() is { } refused)
        {
            return refused;
        }

        var key = Key(query.Origin!);
        var origin = WidgetOrigin.Normalize(query.Origin)!;
        return (await MatchingAsync(currentUser.UserId, key, cancellationToken)).Any(v => string.Equals(v.Key, key, StringComparison.Ordinal) && v.Value == origin);
    }

    public async Task<Result> HandleAsync(GrantWidgetConsent command, CancellationToken cancellationToken)
    {
        if (Refused() is { } refused)
        {
            return refused;
        }

        if (!FromLoginPage())
        {
            return Error.Forbidden("widgets.consent_page", "A consent is given on the sign-in page only.");
        }

        var userId = currentUser.UserId;
        var key = Key(command.Origin!);
        // the value names the site, so the user's list of allowed sites (profile, privacy) can show it; the key stays a hash
        var origin = WidgetOrigin.Normalize(command.Origin)!;
        var rows = await MatchingAsync(userId, key, cancellationToken);
        // the collation's match that is not the exact key (a look-alike written through the client values API) becomes the consent row: a second row
        // would break the unique index (tenant, key, user)
        if ((rows.FirstOrDefault(v => string.Equals(v.Key, key, StringComparison.Ordinal)) ?? rows.FirstOrDefault()) is { } row)
        {
            row.Key = key;
            row.Value = origin;
            return Result.Success();
        }

        // the limit of the user's own client values: no endless rows from made-up sites
        var max = options.Value.MaxKeysPerUser;
        if (await db.Set<ClientValue>().CountAsync(v => v.UserId == userId, cancellationToken) >= max)
        {
            return Error.Validation(nameof(command.Origin), $"A user keeps at most {max} client values; delete one first.");
        }

        db.Add(new ClientValue { UserId = userId, Key = key, Value = origin });
        return Result.Success();
    }

    // the database narrows by its collation, which may ignore case, width or format characters (SQL Server's CI_AS); the caller compares ordinally
    private Task<List<ClientValue>> MatchingAsync(Guid? userId, string key, CancellationToken cancellationToken) =>
        db.Set<ClientValue>().Where(v => v.UserId == userId && v.Key == key).ToListAsync(cancellationToken);

    /// <summary>
    /// <c>widgets.consent.</c> and the first 32 hex digits of the SHA-256 of the normalized origin: no site address in the key. The value is the
    /// normalized origin, and only that value is the consent.
    /// </summary>
    internal static string Key(string origin) =>
        WidgetOrigin.ConsentKeyPrefix + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(WidgetOrigin.Normalize(origin)!)))[..32];

    // the user himself: not an API key (a publishable one sits in every visitor's page), not a service client, not someone signed in as him
    private Error? Refused() =>
        currentUser.ApiKeyId is not null || currentUser.ClientId is not null || currentUser.ImpersonatorId is not null
            ? Error.Forbidden("widgets.consent_own", "Only the user himself gives or reads his consent.")
        : currentUser is not { UserId: not null, TenantId: not null } ? Error.Unauthorized("widgets.sign_in", "Consents belong to a signed-in user of a tenant.")
        : null;

    // the browser's own word: Sec-Fetch-Site (scripts cannot set it; same-origin also for a first-party page behind the BFF, which forwards it), else the
    // Origin of an older browser, which must be the API's own; neither (no browser, no request) is refused
    private bool FromLoginPage()
    {
        if (http.HttpContext?.Request is not { } request)
        {
            return false;
        }

        if (request.Headers["Sec-Fetch-Site"] is { Count: > 0 } site)
        {
            return site == "same-origin";
        }

        return WidgetOrigin.Normalize(request.Headers.Origin) is { } origin && origin == WidgetOrigin.Normalize(GetWidgetsInfoHandler.PublicRoot(widgets.Value, request));
    }
}
