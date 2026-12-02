using System.Globalization;
using Coworkee.Application.Status;
using Coworkee.Contracts.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Coworkee.Storage;

/// <summary>The antivirus card of the System status page: whether clamd answers, its version and the date of its signatures (clamd has no web interface to link).</summary>
internal sealed class AntivirusStatus(IConfiguration configuration) : ISystemStatusContributor
{
    public async Task<SystemStatusSection> GetAsync(CancellationToken cancellationToken)
    {
        var health = await new ClamAvHealthCheck(configuration).CheckHealthAsync(new HealthCheckContext(), cancellationToken);
        // a warning like on the Services page: clamd answers nothing while it loads its signatures after a start
        if (health.Status != HealthStatus.Healthy)
        {
            return new SystemStatusSection("antivirus", "Antivirus", [SystemStatusEntry.Text("ClamAV", "Not reachable", SystemStatusLevel.Warning)],
                [new SystemStatusProblem("ClamAV", health.Description ?? string.Empty)], Order: 6);
        }

        // "ClamAV 1.4.2/27463/Mon Nov 16 09:30:00 2026": version, signature database, its date
        var parts = health.Description!.Split('/', 3);
        List<SystemStatusEntry> entries = [SystemStatusEntry.Text("ClamAV", "Reachable", SystemStatusLevel.Ok), new("Version", parts[0].Replace("ClamAV", string.Empty, StringComparison.Ordinal).Trim())];
        if (parts.Length == 3)
        {
            entries.Add(new("Signatures", parts[1]));
            entries.Add(new("Signature date", DateTime.TryParseExact(parts[2], "ddd MMM d HH:mm:ss yyyy", CultureInfo.InvariantCulture, DateTimeStyles.AllowInnerWhite, out var date)
                ? date.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
                : parts[2]));
        }

        return new SystemStatusSection("antivirus", "Antivirus", entries, Order: 6);
    }
}
