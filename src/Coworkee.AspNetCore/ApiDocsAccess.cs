using Coworkee.Application.Authorization;
using Coworkee.Contracts.ApiDocs;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.AspNetCore;

/// <summary>
/// Whether the API docs are open to visitors who are not signed in (setting <c>Developer.PortalAccess</c> of the settings module); without an
/// implementation they never are: signed in with the API docs permission only.
/// </summary>
public interface IApiDocsAccess
{
    Task<bool> IsPublicAsync(CancellationToken cancellationToken);
}

/// <summary>The rule of the reference UIs, also for the developer portal and its SDK downloads.</summary>
public static class ApiDocsAccess
{
    /// <summary>Null when the visitor may read the docs, else 401 (not signed in) or 403 (without <see cref="ApiDocsPermissions.View"/>).</summary>
    public static async Task<int?> RefusedAsync(HttpContext context)
    {
        if (context.RequestServices.GetService<IApiDocsAccess>() is { } access && await access.IsPublicAsync(context.RequestAborted))
        {
            return null;
        }

        if (context.User.Identity?.IsAuthenticated != true)
        {
            return StatusCodes.Status401Unauthorized;
        }

        return await context.RequestServices.GetRequiredService<IPermissionChecker>().IsGrantedAsync(ApiDocsPermissions.View, context.RequestAborted)
            ? null
            : StatusCodes.Status403Forbidden;
    }
}
