using System.Diagnostics;
using System.Net.Http.Headers;
using Coworkee.Contracts.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.Webhooks;

/// <summary>What an outside address answered, or why it was not reached.</summary>
/// <param name="Status">The HTTP status, null when no answer came.</param>
/// <param name="Body">The answer, cut after the read limit (then ending in "…").</param>
/// <param name="Error">Why the call failed (blocked address, network, timeout, a status that is no success), or null.</param>
/// <param name="Headers">The headers of the answer.</param>
public sealed record OutgoingResponse(int? Status, string? Body, string? Error, long DurationMs, IReadOnlyList<KeyValuePair<string, string>> Headers)
{
    public bool IsSuccess => Error is null;

    /// <summary>No answer, or one worth trying again: network errors, timeouts, 408, 429 and 5xx.</summary>
    public bool IsTransient => Status is null or 408 or 429 or >= 500;

    /// <summary>The request never left: the address was blocked or no connection came about (name, connect, TLS), so repeating it is always safe.</summary>
    public bool NotSent { get; init; }
}

/// <summary>
/// Calls of the library to addresses outside the system (webhook deliveries, external APIs): one policy for all of them. The address must pass
/// <see cref="WebhookUrlGuard"/> under the options that apply now (<c>Coworkee:Webhooks</c>, overridden by the webhook settings of WithAdminUI),
/// the connection goes only to public addresses (unless private networks are allowed or the address is trusted), no redirects, no proxy, one
/// timeout per call and a bounded read of the answer.
/// </summary>
public sealed class OutgoingRequests(IHttpClientFactory http, WebhookUrlGuard guard, IServiceProvider services)
{
    /// <summary>The client of calls that may reach public addresses only.</summary>
    public const string HttpClientName = "Coworkee.Webhooks";

    /// <summary>The client of calls while private networks are allowed (tests, closed networks) or to a trusted address.</summary>
    public const string PrivateHttpClientName = "Coworkee.Webhooks.Private";

    /// <summary>The options that apply now: the code values, overridden by the settings of WithAdminUI.</summary>
    public Task<WebhookOptions> OptionsAsync(CancellationToken cancellationToken) => services.GetRequiredService<WebhookSettings>().CurrentAsync(cancellationToken);

    /// <summary>Why <paramref name="url"/> may not be called under <paramref name="options"/>, or null; what is visible without DNS.</summary>
    public string? Check(string url, WebhookOptions options) => guard.Check(url, options);

    /// <summary>Sends <paramref name="request"/> (its address checked first) and reads at most <paramref name="readLimit"/> characters of the answer.</summary>
    public async Task<OutgoingResponse> SendAsync(HttpRequestMessage request, WebhookOptions options, int readLimit, CancellationToken cancellationToken)
    {
        var url = request.RequestUri?.AbsoluteUri ?? string.Empty;
        // the address was allowed when it was saved; settings made stricter since apply to it too
        if (guard.Check(url, options) is { } blocked)
        {
            return new OutgoingResponse(null, null, blocked, 0, []) { NotSent = true };
        }

        var watch = Stopwatch.StartNew();
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(options.Timeout);
            var client = http.CreateClient(options.AllowPrivateNetworks || WebhookUrlGuard.IsTrusted(url, options) ? PrivateHttpClientName : HttpClientName);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var body = await ReadAsync(response, readLimit, timeout.Token);
            var status = (int)response.StatusCode;
            return new OutgoingResponse(status, body, response.IsSuccessStatusCode ? null : $"The endpoint answered {status}.", watch.ElapsedMilliseconds, Headers(response.Headers));
        }
        // IOException: the connection broke while the answer was read
        catch (Exception exception) when (exception is HttpRequestException or WebhookBlockedException or IOException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // the system's own messages come in the language of the server's operating system
            var host = request.RequestUri?.Host;
            var error = exception switch
            {
                OperationCanceledException => "No answer within the timeout.",
                HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError } when exception.InnerException is not WebhookBlockedException => $"The host {host} was not found.",
                HttpRequestException { HttpRequestError: HttpRequestError.ConnectionError } when exception.InnerException is not WebhookBlockedException => $"No connection to {host}.",
                HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError } => $"No secure connection to {host}.",
                _ => Truncate((exception.InnerException as WebhookBlockedException ?? exception).Message, 2000),
            };
            var notSent = exception is WebhookBlockedException || exception.InnerException is WebhookBlockedException
                || exception is HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError or HttpRequestError.SecureConnectionError };
            return new OutgoingResponse(null, null, error, watch.ElapsedMilliseconds, []) { NotSent = notSent };
        }
    }

    /// <summary>A request or answer as the logs keep it: the first line, the headers (those <paramref name="secret"/> names masked), an empty line, the body.</summary>
    public static string Log(string firstLine, IEnumerable<KeyValuePair<string, string>> headers, string? body, int bodyLimit, Func<string, bool>? secret = null) =>
        Truncate(string.Join('\n', [firstLine, .. headers.Select(h => $"{h.Key}: {(secret?.Invoke(h.Key) == true ? "***" : h.Value)}"), string.Empty, body ?? string.Empty]), bodyLimit + 1000);

    /// <summary>The headers of a request or answer as name and joined values.</summary>
    public static IReadOnlyList<KeyValuePair<string, string>> Headers(HttpHeaders headers) => [.. headers.Select(h => KeyValuePair.Create(h.Key, string.Join(", ", h.Value)))];

    public static string Truncate(string text, int limit) => text.Length <= limit ? text : text[..limit] + "…";

    private static async Task<string> ReadAsync(HttpResponseMessage response, int limit, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellationToken));
        var buffer = new char[limit + 1];
        var read = await reader.ReadBlockAsync(buffer, cancellationToken);
        return Truncate(new string(buffer, 0, read), limit);
    }
}

public static class OutgoingRequestsServiceCollectionExtensions
{
    /// <summary>
    /// <see cref="OutgoingRequests"/> with its policy: the options of <c>Coworkee:Webhooks</c> (Midway's capture listener trusted when the app host
    /// wires it), the URL guard and the two guarded clients. Every module that calls outside adds it; the first one registers, the others find it.
    /// </summary>
    public static IServiceCollection AddOutgoingRequests(this IServiceCollection services)
    {
        if (services.Any(d => d.ServiceType == typeof(OutgoingRequests)))
        {
            return services;
        }

        services.AddOptions<WebhookOptions>().BindConfiguration(WebhookOptions.Section)
            // Midway's capture listener of the app host is a trusted test target, exactly its address and nothing else
            .PostConfigure<IOptions<CoworkeeMidwayOptions>>((webhooks, midway) =>
            {
                if (midway.Value.IsWired && Uri.TryCreate(midway.Value.CaptureUrl, UriKind.Absolute, out var capture))
                {
                    // the capture path only (Midway's UI and API share its host and port)
                    webhooks.TrustedUrls = [.. webhooks.TrustedUrls, capture.AbsoluteUri.TrimEnd('/') + "/"];
                }
            });
        services.AddOptions<CoworkeeMidwayOptions>().BindConfiguration(CoworkeeMidwayOptions.Section);
        services.AddSingleton<WebhookUrlGuard>();
        services.AddScoped<WebhookSettings>();
        services.AddScoped<OutgoingRequests>();
        // two clients, so a connection opened while private networks were allowed is never reused after they are switched off; each call has its
        // own timeout (WebhookOptions.Timeout), the client's 100 seconds would cap it
        foreach (var (name, allowPrivate) in new[] { (OutgoingRequests.HttpClientName, false), (OutgoingRequests.PrivateHttpClientName, true) })
        {
            services.AddHttpClient(name)
                .ConfigureHttpClient(client => client.Timeout = Timeout.InfiniteTimeSpan)
                .ConfigurePrimaryHttpMessageHandler(provider => new SocketsHttpHandler
                {
                    ConnectCallback = (context, ct) => provider.GetRequiredService<WebhookUrlGuard>().ConnectAsync(context, allowPrivate, ct),
                    AllowAutoRedirect = false,
                    UseProxy = false,
                    PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                });
        }

        return services;
    }
}
