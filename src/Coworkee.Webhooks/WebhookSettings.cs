using System.Globalization;
using Coworkee.Contracts.Webhooks;
using Coworkee.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Webhooks;

/// <summary>
/// The options that apply now: the code values, overridden by the settings of WithAdminUI. Settings are cached per instance and cleared on every
/// instance when one is saved (at once with Redis, else within the minute of the settings cache), so a change applies without a restart.
/// </summary>
internal sealed class WebhookSettings(IOptions<WebhookOptions> options, IServiceProvider services)
{
    private WebhookOptions? _current;

    public async Task<WebhookOptions> CurrentAsync(CancellationToken cancellationToken)
    {
        var code = options.Value;
        if (!code.AdminUI || services.GetService<ISettingProvider>() is not { } settings)
        {
            return code;
        }

        if (_current is not null)
        {
            return _current;
        }

        async Task<int> IntAsync(string name, int min) => Math.Max(min, await settings.GetAsync<int>(name, cancellationToken));
        var current = code.Copy();
        current.RequireHttps = await settings.GetAsync<bool>(WebhookSettingNames.RequireHttps, cancellationToken);
        current.AllowPrivateNetworks = await settings.GetAsync<bool>(WebhookSettingNames.AllowPrivateNetworks, cancellationToken);
        current.AllowedPorts = WebhookPorts.Parse(await settings.GetAsync(WebhookSettingNames.AllowedPorts, cancellationToken));
        current.Timeout = TimeSpan.FromSeconds(await IntAsync(WebhookSettingNames.TimeoutSeconds, 1));
        current.MaxAttempts = await IntAsync(WebhookSettingNames.MaxAttempts, 1);
        current.FirstRetryDelay = TimeSpan.FromSeconds(await IntAsync(WebhookSettingNames.FirstRetryDelaySeconds, 1));
        current.MaxRetryDelay = TimeSpan.FromSeconds(await IntAsync(WebhookSettingNames.MaxRetryDelaySeconds, 1));
        current.DisableAfterFailures = await IntAsync(WebhookSettingNames.DisableAfterFailures, 1);
        current.LogBodyLimit = await IntAsync(WebhookSettingNames.LogBodyLimit, 0);
        current.LogRetentionDays = await IntAsync(WebhookSettingNames.LogRetentionDays, 0);
        current.SecretGracePeriod = TimeSpan.FromSeconds(await IntAsync(WebhookSettingNames.SecretGracePeriodSeconds, 0));
        current.Filters = await settings.GetAsync<bool>(WebhookSettingNames.Filters, cancellationToken);
        return _current = current;
    }
}

/// <summary>Ports as the setting writes them: "8443, 50000-60000".</summary>
internal static class WebhookPorts
{
    public static int[] Parse(string? text) => [.. Parts(text).SelectMany(Range).Distinct().Order()];

    /// <summary>Consecutive ports as ranges, the others one by one.</summary>
    public static string Format(IEnumerable<int> ports)
    {
        var ranges = new List<(int From, int To)>();
        foreach (var port in ports.Distinct().Order())
        {
            if (ranges.Count > 0 && ranges[^1].To == port - 1)
            {
                ranges[^1] = (ranges[^1].From, port);
            }
            else
            {
                ranges.Add((port, port));
            }
        }

        return string.Join(", ", ranges.Select(r => r.From == r.To ? Invariant(r.From) : $"{Invariant(r.From)}-{Invariant(r.To)}"));
    }

    /// <summary>Why the text is no list of ports, or null.</summary>
    public static string? Problem(string? text) =>
        Parts(text).Any(part => !Range(part).Any()) ? "Enter ports from 1 to 65535 or ranges like 50000-60000, comma separated." : null;

    private static string[] Parts(string? text) => (text ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static IEnumerable<int> Range(string part)
    {
        var ends = part.Split('-', 2, StringSplitOptions.TrimEntries);
        if (!Port(ends[0], out var from))
        {
            return [];
        }

        return ends.Length == 1 ? [from] : Port(ends[1], out var to) && to >= from ? Enumerable.Range(from, to - from + 1) : [];
    }

    private static bool Port(string text, out int port) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out port) && port is > 0 and <= 65535;

    private static string Invariant(int port) => port.ToString(CultureInfo.InvariantCulture);
}
