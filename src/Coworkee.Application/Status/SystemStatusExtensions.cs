using Coworkee.Contracts;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Coworkee.Application.Status;

public static class SystemStatusExtensions
{
    public static IServiceCollection AddSystemStatus<T>(this IServiceCollection services) where T : class, ISystemStatusContributor
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ISystemStatusContributor, T>());
        return services;
    }

    /// <summary>
    /// Links to the tools of the app host this app has (<c>Coworkee:Services:{tool}:Url</c>), each by its sign-in proxy <c>{tool}-signin</c> when there is one;
    /// tools the app lacks are left out, null when none is left.
    /// </summary>
    public static IReadOnlyList<StatusLink>? ToolLinks(this CoworkeeServicesOptions services, params (string Tool, string Title)[] tools)
    {
        List<StatusLink> links =
        [
            .. tools.Select(t => (t.Tool, t.Title, Url: new[] { t.Tool + "-signin", t.Tool }.Select(n => services.GetValueOrDefault(n)?.Url).FirstOrDefault(WebAddress.IsWeb)))
                .Where(t => t.Url is not null)
                .Select(t => new StatusLink(t.Title, t.Url!, t.Tool)),
        ];
        return links.Count == 0 ? null : links;
    }

    /// <summary>Bytes as "1.5 MB".</summary>
    public static string Bytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{value:0.#} {units[unit]}");
    }
}
