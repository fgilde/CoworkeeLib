using Coworkee.Application.Authorization;
using Coworkee.Contracts.ApiDocs;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Coworkee.AspNetCore;

/// <summary>
/// The API docs of the host (<c>Coworkee:OpenApi</c>): <c>Enabled</c> (always in Development), the reference UIs <c>Uis</c> (<see cref="Known"/>,
/// a list or comma separated; default <c>swagger</c>) and <c>DefaultUi</c> (default the first of them), which <c>/api-docs</c> leads to. <c>Portal</c>
/// turns on the developer portal with its SDK downloads (module Coworkee.Developer).
/// </summary>
public sealed record ApiDocsOptions(bool Enabled, IReadOnlyList<string> Uis, string DefaultUi, bool Portal = false)
{
    public const string Section = "Coworkee:OpenApi";

    public static readonly IReadOnlyList<string> Known = ["swagger", "scalar", "redoc"];

    /// <summary>The address of the default reference UI, e.g. <c>/swagger</c>.</summary>
    public string DefaultPath => "/" + DefaultUi;

    public static ApiDocsOptions From(IConfiguration configuration, IHostEnvironment environment)
    {
        var section = configuration.GetSection(Section);
        var listed = section.GetSection(nameof(Uis)) is { Value: { } csv } ? csv.Split(',') : section.GetSection(nameof(Uis)).Get<string[]>() ?? [];
        var uis = listed.Select(u => u.Trim().ToLowerInvariant()).Where(u => u.Length > 0).Distinct().ToList();
        if (uis.Count == 0)
        {
            uis = ["swagger"];
        }

        if (uis.Except(Known).ToList() is { Count: > 0 } unknown)
        {
            throw new InvalidOperationException($"{Section}:{nameof(Uis)} names unknown reference UIs ({string.Join(", ", unknown)}); known are {string.Join(", ", Known)}.");
        }

        var defaultUi = section[nameof(DefaultUi)] is { Length: > 0 } configured ? configured.Trim().ToLowerInvariant() : uis[0];
        if (!uis.Contains(defaultUi))
        {
            throw new InvalidOperationException($"{Section}:{nameof(DefaultUi)} '{defaultUi}' is not one of {Section}:{nameof(Uis)} ({string.Join(", ", uis)}).");
        }

        return new ApiDocsOptions(environment.IsDevelopment() || section.GetValue<bool>("Enabled"), uis, defaultUi, section.GetValue<bool>(nameof(Portal)));
    }
}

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
