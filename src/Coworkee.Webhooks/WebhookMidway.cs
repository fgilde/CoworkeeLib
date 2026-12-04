using Coworkee.Contracts.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Webhooks;

/// <summary>Midway of the app host for webhook tests: its capture listener answers and records every delivery.</summary>
internal static class WebhookMidway
{
    /// <summary>The test target the endpoint dialog offers (<c>{CaptureUrl}/webhooks</c>), or null without Midway.</summary>
    public static string? CaptureUrl(IServiceProvider services) =>
        services.GetService<IOptions<CoworkeeMidwayOptions>>()?.Value is { IsWired: true, CaptureUrl: { } url } && Uri.TryCreate(url, UriKind.Absolute, out var capture)
            ? capture.GetLeftPart(UriPartial.Authority) + "/webhooks"
            : null;
}
