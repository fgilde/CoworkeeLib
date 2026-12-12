using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Monitoring;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace Coworkee.Features.Monitoring;

/// <summary>
/// Who sees the environment: an administrator of the system tenant in his own sign-in (no API key, service client or "Log in as"), signed in
/// at most <see cref="StepUp.MaxAgeSeconds"/> ago. The role itself, no permission: nothing an administrator could grant to someone else.
/// </summary>
internal sealed class EnvironmentAccess(ICurrentUser currentUser, IServiceProvider services, TimeProvider clock, IConfiguration configuration,
    IHttpContextAccessor http)
{
    public static readonly Error SystemAdminOnly = Error.Forbidden(EnvironmentErrorCodes.SystemAdminOnly, "Only the administrators of the system tenant see the environment.");

    public static readonly Error WrongClient = Error.Forbidden(EnvironmentErrorCodes.WrongClient, "Open this page in the administration app.");

    public static readonly Error StepUpRequired = Error.Unauthorized(EnvironmentErrorCodes.StepUpRequired, "Sign in again to see the environment.");

    /// <summary>Seconds until the sign-in is too old; valid after <see cref="CheckAsync"/> passed.</summary>
    public int SecondsLeft { get; private set; }

    public async Task<Error?> CheckAsync(CancellationToken cancellationToken)
    {
        if (currentUser is not { UserId: { } userId, TenantId: { } tenantId } || currentUser.ApiKeyId is not null || currentUser.ClientId is not null
            || currentUser.ImpersonatorId is not null || !await SystemAdmins.IsSystemAdminAsync(services, userId, tenantId, cancellationToken))
        {
            return SystemAdminOnly;
        }

        // only after the admin check: others learn nothing about the clients
        if (!FromOwnClient())
        {
            return WrongClient;
        }

        var left = currentUser.AuthenticatedAt is { } at ? StepUp.MaxAgeSeconds - (clock.GetUtcNow() - at).TotalSeconds : 0;
        if (left <= 0)
        {
            return StepUpRequired;
        }

        SecondsLeft = (int)Math.Min(left, StepUp.MaxAgeSeconds);
        return null;
    }

    // the token's client (OpenIddict writes client_id into access tokens) is one of the app's own web clients
    private bool FromOwnClient() =>
        http.HttpContext?.User.FindFirst("client_id")?.Value is { } client
        && (configuration.GetSection($"{EnvironmentViewOptions.Section}:{nameof(EnvironmentViewOptions.Clients)}").Get<string[]>() ?? []).Contains(client, StringComparer.Ordinal);
}
