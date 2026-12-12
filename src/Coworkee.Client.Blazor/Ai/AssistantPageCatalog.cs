using System.Reflection;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace Coworkee.Client.Blazor.Ai;

public enum AssistantPageStatus
{
    Found,
    NotFound,
    NotAllowed,
}

/// <summary>An address checked by <see cref="AssistantPageCatalog.ResolveAsync"/>: <see cref="Href"/> is the address to open (a library page at its current address, the query kept).</summary>
public sealed record AssistantPageResolution(AssistantPageStatus Status, string Href, string? Title = null);

/// <summary>
/// Every page the signed-in user may open, for the assistant: the entries of his navigation, the library's pages (<see cref="CoworkeePages"/>, current
/// addresses, turned off ones gone) and the app's own <c>@page</c> components of <see cref="CoworkeeClientOptions.PageAssemblies"/>. A page is closed to
/// him when its <see cref="AuthorizeAttribute"/> fails or a menu entry on its address is not for him (permission, feature, <c>HostOnly</c>, <c>Visible</c>);
/// <see cref="AssistantPageAttribute.Hidden"/> pages do not exist for the assistant.
/// </summary>
public sealed partial class AssistantPageCatalog(
    VisibleNavigation navigation, IEnumerable<INavigationContributor> contributors, CoworkeePages pages, CoworkeeClientOptions options,
    AuthenticationStateProvider authentication, IAuthorizationService authorization, Features.FeatureStore features, IServiceProvider services, CoworkeeLocalizer l)
{
    private IReadOnlyList<(string Template, Type Component)>? _appRoutes;

    public async Task<AssistantPageResolution> ResolveAsync(string href, CancellationToken cancellationToken)
    {
        var cut = href.IndexOfAny(['?', '#']);
        var query = cut < 0 ? string.Empty : href[cut..];
        // an old library address goes on to the current one; null: a turned off page
        if (pages.Href(cut < 0 ? href : href[..cut]) is not { } current)
        {
            return new AssistantPageResolution(AssistantPageStatus.NotFound, href);
        }

        var user = (await authentication.GetAuthenticationStateAsync()).User;
        var (_, entries) = await navigation.BuildAsync(user);
        var entry = entries.FirstOrDefault(e => e.Href is { } h && string.Equals(h.Split('?', '#')[0], current, StringComparison.OrdinalIgnoreCase));
        var component = Component(current);
        if (component is null)
        {
            return entry is null
                ? new AssistantPageResolution(AssistantPageStatus.NotFound, href)
                : new AssistantPageResolution(AssistantPageStatus.Found, current + query, l[entry.Title]);
        }

        var page = component.GetCustomAttribute<AssistantPageAttribute>();
        if (page?.Hidden == true)
        {
            return new AssistantPageResolution(AssistantPageStatus.NotFound, href);
        }

        if (!await MayOpenAsync(component, user) || !await MenuAllowsAsync(current, user))
        {
            return new AssistantPageResolution(AssistantPageStatus.NotAllowed, href);
        }

        return new AssistantPageResolution(AssistantPageStatus.Found, current + query, entry is not null ? l[entry.Title] : l[page?.Title ?? Title(component)]);
    }

    // the component behind an address: a library page (or the app's replacement), else an own @page of the app
    private Type? Component(string path)
    {
        if (pages.Match(path) is { } match)
        {
            return match.Component;
        }

        var segments = path.Trim('/') is { Length: > 0 } bare ? bare.Split('/').Select(Uri.UnescapeDataString).ToArray() : [];
        return AppRoutes().FirstOrDefault(r => PageRoute.TryMatch(r.Template, segments, out _)).Component;
    }

    private IReadOnlyList<(string Template, Type Component)> AppRoutes() => _appRoutes ??= [..
        (options.PageAssemblies.Count > 0 ? options.PageAssemblies : [Assembly.GetEntryAssembly()!]).Where(a => a is not null).Distinct()
            .SelectMany(a => a.GetExportedTypes())
            .Where(t => typeof(IComponent).IsAssignableFrom(t) && !t.IsAbstract && t != typeof(CoworkeePageHost))
            .SelectMany(t => t.GetCustomAttributes<RouteAttribute>().Select(r => (Template: r.Template.Trim('/'), Component: t)))
            .Where(r => !PageRoute.IsCatchAll(r.Template))
            // literal routes before ones with parameters, as the router picks them
            .OrderBy(r => r.Template.Count(c => c == '{'))];

    private async Task<bool> MayOpenAsync(Type component, ClaimsPrincipal user)
    {
        if (component.GetCustomAttribute<AllowAnonymousAttribute>() is not null)
        {
            return true;
        }

        foreach (var rule in component.GetCustomAttributes<AuthorizeAttribute>(inherit: true))
        {
            if (user.Identity?.IsAuthenticated != true
                || (rule.Policy is { } policy && !(await authorization.AuthorizeAsync(user, policy)).Succeeded)
                || (rule.Roles is { } roles && !roles.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Any(user.IsInRole)))
            {
                return false;
            }
        }

        return true;
    }

    // a menu entry of a module on this address that is not for the user closes the page too (feature off, HostOnly, Visible)
    private async Task<bool> MenuAllowsAsync(string path, ClaimsPrincipal user)
    {
        var onPath = contributors.SelectMany(c => c.Items)
            .Where(i => !i.ForceLoad && string.Equals(pages.Href(i.Href)?.Split('?', '#')[0], path, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return onPath.Count == 0 || (await NavigationAccess.AllowedAsync(onPath, user, authorization, features, services)).Count > 0;
    }

    // ProductDetailPage -> "Product Detail"
    private static string Title(Type component)
    {
        var name = component.Name.Split('`')[0];
        name = name.EndsWith("Page", StringComparison.Ordinal) && name.Length > 4 ? name[..^4] : name;
        return Words().Replace(name, " $1");
    }

    [GeneratedRegex("(?<=[a-z0-9])([A-Z])")]
    private static partial Regex Words();
}
