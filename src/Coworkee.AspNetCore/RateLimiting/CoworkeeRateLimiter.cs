using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace Coworkee.AspNetCore.RateLimiting;

internal static class CoworkeeRateLimiter
{
    /// <summary>
    /// ASP.NET Core's limiter stays for policies an app adds itself; the Coworkee policies are registered without a limit there (their endpoints must find
    /// them) and counted by <see cref="CoworkeeRateLimitMiddleware"/>.
    /// </summary>
    public static void Configure(RateLimiterOptions limiter, IOptions<CoworkeeRateLimitOptions> options)
    {
        limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        limiter.OnRejected = (context, _) => RejectAsync(context.HttpContext,
            context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter) ? retryAfter : null);
        foreach (var name in options.Value.Policies.Keys)
        {
            limiter.AddPolicy(name, _ => RateLimitPartition.GetNoLimiter(string.Empty));
        }
    }

    public static async ValueTask RejectAsync(HttpContext context, TimeSpan? retryAfter)
    {
        if (retryAfter is { } wait)
        {
            context.Response.Headers.RetryAfter = Math.Max(1, CoworkeeRateLimitMiddleware.Seconds(wait)).ToString(CultureInfo.InvariantCulture);
        }

        await TypedResults.Problem(
            title: "Too many requests. Please wait a moment and try again.",
            statusCode: StatusCodes.Status429TooManyRequests,
            extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = "rate_limited" })
            .ExecuteAsync(context);
    }
}
