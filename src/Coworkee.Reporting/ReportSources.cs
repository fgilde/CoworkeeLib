using Coworkee.Reporting.Sources;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Reporting;

public static class ReportSources
{
    /// <summary>
    /// Whether an own source of the app (<c>AddReportSource</c>) has the name. Reports read the name as that source: an entity set published under it
    /// while the app runs never shows in reports, so whoever publishes sets refuses such a name.
    /// </summary>
    public static bool IsReportSource(this IServiceProvider services, string name) =>
        services.GetServices<ReportSourceRegistration>().Any(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
}
