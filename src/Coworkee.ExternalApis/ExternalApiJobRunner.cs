using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.ExternalApis;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Settings;
using Coworkee.Webhooks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.ExternalApis;

/// <summary>
/// Runs a job as the user who started it: sends its call (retried with back-off while the failure is on the way), then, for an operation that
/// answers with an id, asks the status endpoint on the server with back-off until a done or failed value or <see cref="ExternalApiOptions.PollFor"/>.
/// Every exchange is logged with the secrets masked.
/// </summary>
internal sealed class ExternalApiJobRunner(
    CoworkeeDbContext db, OutgoingRequests outgoing, ExternalApiSecrets secrets, IBackgroundJobs jobs, IMemoryCache tokens, TimeProvider clock,
    IOptions<ExternalApiOptions> options, IServiceProvider services)
    : IBackgroundJob<Guid>
{
    private const string Masked = "***";

    private ExternalApiOptions Options => options.Value;

    public async Task ExecuteAsync(Guid args, CancellationToken cancellationToken)
    {
        var job = await db.Set<ExternalApiJob>().FirstOrDefaultAsync(j => j.Id == args, cancellationToken);
        // a job that is done, or running elsewhere, is left alone
        if (job is null || job.Status is not (ExternalApiJobStatus.Queued or ExternalApiJobStatus.Waiting))
        {
            return;
        }

        var operation = await db.Set<ExternalApiOperation>().AsNoTracking().FirstOrDefaultAsync(o => o.Id == job.OperationId, cancellationToken);
        var connection = operation is null ? null : await db.Set<ExternalApiConnection>().AsNoTracking().FirstOrDefaultAsync(c => c.Id == operation.ConnectionId, cancellationToken);
        if (operation is null || connection is null)
        {
            Finish(job, ExternalApiJobStatus.Failed, "The operation or its connection was deleted.");
        }
        else if (job.Status == ExternalApiJobStatus.Queued)
        {
            await SendAsync(job, operation, connection, cancellationToken);
        }
        else
        {
            await PollAsync(job, operation, connection, cancellationToken);
        }

        await db.SaveChangesAsync(CancellationToken.None);
    }

    private async Task SendAsync(ExternalApiJob job, ExternalApiOperation operation, ExternalApiConnection connection, CancellationToken cancellationToken)
    {
        job.Attempts++;
        job.Status = ExternalApiJobStatus.Running;
        await db.SaveChangesAsync(cancellationToken);

        var response = await CallAsync(job, "send", new HttpMethod(operation.Method), job.Url, job.Headers, job.Body, connection, cancellationToken);
        if (response is null)
        {
            return;
        }

        if (!response.IsSuccess)
        {
            if (response.IsTransient && job.Attempts < Options.MaxAttempts)
            {
                job.Status = ExternalApiJobStatus.Queued;
                job.Error = response.Error;
                jobs.Schedule<ExternalApiJobRunner, Guid>(job.Id, Options.Delay(Options.FirstRetryDelay, job.Attempts));
                return;
            }

            job.Result = response.Body;
            Finish(job, ExternalApiJobStatus.Failed, response.Error);
            return;
        }

        job.Result = response.Body;
        if (operation.ResponseMode == ExternalApiResponseMode.Direct)
        {
            Finish(job, ExternalApiJobStatus.Succeeded, null);
            return;
        }

        if (Read(response.Body, operation.ResultIdPath!) is not { Length: > 0 } id)
        {
            Finish(job, ExternalApiJobStatus.Failed, $"The answer has no id at '{operation.ResultIdPath}'.");
            return;
        }

        job.ResultId = id.Length > 500 ? id[..500] : id;
        job.Status = ExternalApiJobStatus.Waiting;
        job.WaitingSince = clock.GetUtcNow();
        job.Error = null;
        jobs.Schedule<ExternalApiJobRunner, Guid>(job.Id, Options.FirstPollDelay);
    }

    private async Task PollAsync(ExternalApiJob job, ExternalApiOperation operation, ExternalApiConnection connection, CancellationToken cancellationToken)
    {
        job.Polls++;
        var url = operation.StatusPath!.Replace("{id}", Uri.EscapeDataString(job.ResultId ?? ""), StringComparison.Ordinal);
        var response = await CallAsync(job, "status", HttpMethod.Get, url, new Dictionary<string, string>(), null, connection, cancellationToken);
        if (response is null)
        {
            return;
        }

        if (response.IsSuccess)
        {
            job.Result = response.Body;
            var status = Read(response.Body, operation.StatusField!);
            if (status is not null && operation.DoneValues.Contains(status, StringComparer.OrdinalIgnoreCase))
            {
                Finish(job, ExternalApiJobStatus.Succeeded, null);
                return;
            }

            if (status is not null && operation.FailedValues.Contains(status, StringComparer.OrdinalIgnoreCase))
            {
                Finish(job, ExternalApiJobStatus.Failed, $"The API reported the status '{status}'.");
                return;
            }
        }
        else if (!response.IsTransient)
        {
            Finish(job, ExternalApiJobStatus.Failed, response.Error);
            return;
        }

        if (clock.GetUtcNow() - (job.WaitingSince ?? clock.GetUtcNow()) >= Options.PollFor)
        {
            Finish(job, ExternalApiJobStatus.Failed, $"No final status within {Options.PollFor}.");
            return;
        }

        job.Error = response.Error;
        jobs.Schedule<ExternalApiJobRunner, Guid>(job.Id, Options.Delay(Options.FirstPollDelay, job.Polls + 1));
    }

    private void Finish(ExternalApiJob job, ExternalApiJobStatus status, string? error)
    {
        job.Status = status;
        job.Error = error is { Length: > 4000 } ? error[..4000] : error;
        job.FinishedAt = clock.GetUtcNow();
    }

    /// <summary>One exchange, logged; null when it could not be made (the job is failed then).</summary>
    private async Task<OutgoingResponse?> CallAsync(
        ExternalApiJob job, string kind, HttpMethod method, string relative, IReadOnlyDictionary<string, string> headers, string? body, ExternalApiConnection connection,
        CancellationToken cancellationToken)
    {
        var policy = await outgoing.OptionsAsync(cancellationToken);
        var baseUrl = await BaseUrlAsync(connection, cancellationToken);
        if (baseUrl.Error is { } baseError)
        {
            Finish(job, ExternalApiJobStatus.Failed, baseError);
            return null;
        }

        var url = $"{baseUrl.Url!.TrimEnd('/')}/{relative.TrimStart('/')}";
        var secret = connection.ProtectedSecret is { } protectedSecret ? secrets.Unprotect(protectedSecret) : null;
        var logUrl = url;
        if (connection.Auth == ExternalApiAuth.ApiKey && connection.KeyLocation == ExternalApiKeyLocation.Query)
        {
            var separator = url.Contains('?', StringComparison.Ordinal) ? "&" : "?";
            logUrl = $"{url}{separator}{Uri.EscapeDataString(connection.AuthName!)}={Masked}";
            url = $"{url}{separator}{Uri.EscapeDataString(connection.AuthName!)}={Uri.EscapeDataString(secret ?? "")}";
        }

        using var request = new HttpRequestMessage(method, url);
        foreach (var (name, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        switch (connection.Auth)
        {
            case ExternalApiAuth.Bearer:
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
                break;
            case ExternalApiAuth.Basic:
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{connection.AuthName}:{secret}")));
                break;
            case ExternalApiAuth.ApiKey when connection.KeyLocation == ExternalApiKeyLocation.Header:
                request.Headers.TryAddWithoutValidation(connection.AuthName!, secret);
                break;
            case ExternalApiAuth.OAuthClientCredentials:
                var token = await TokenAsync(connection, secret, policy, cancellationToken);
                if (token.Error is { } tokenError)
                {
                    Finish(job, ExternalApiJobStatus.Failed, tokenError);
                    return null;
                }

                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
                break;
        }

        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        bool Secret(string header) => header.Equals("Authorization", StringComparison.OrdinalIgnoreCase)
            || (connection.Auth == ExternalApiAuth.ApiKey && header.Equals(connection.AuthName, StringComparison.OrdinalIgnoreCase));
        var log = OutgoingRequests.Log($"{method} {logUrl}", OutgoingRequests.Headers(request.Headers), body, Options.LogBodyLimit, Secret);
        var response = await outgoing.SendAsync(request, policy, Options.LogBodyLimit, cancellationToken);
        job.ResponseStatus = response.Status;
        db.Add(new ExternalApiCall
        {
            TenantId = job.TenantId,
            JobId = job.Id,
            Kind = kind,
            Request = log,
            Response = response.Status is { } status ? OutgoingRequests.Log($"HTTP {status}", response.Headers, response.Body, Options.LogBodyLimit) : null,
            Status = response.Status,
            Error = response.Error,
            DurationMs = response.DurationMs,
            CreatedAt = clock.GetUtcNow(),
        });
        return response;
    }

    private async Task<(string? Url, string? Error)> BaseUrlAsync(ExternalApiConnection connection, CancellationToken cancellationToken)
    {
        var baseUrl = connection.BaseUrl ?? "";
        if (connection.Service is { } name)
        {
            var service = services.GetService<IServiceDirectory>() is { } directory ? await directory.ResolveAsync(name, cancellationToken) : null;
            if (service?.Url is not { Length: > 0 } address)
            {
                return (null, $"The service '{name}' has no address.");
            }

            baseUrl = baseUrl.Length == 0 ? address : $"{address.TrimEnd('/')}/{baseUrl.TrimStart('/')}";
        }

        foreach (var match in ExternalApiAdmin.SettingPlaceholder().Matches(baseUrl).Select(m => m.Groups[1].Value).Distinct().ToList())
        {
            if (services.GetRequiredService<ExternalApiAdmin>().Setting(match) is { } problem)
            {
                return (null, problem);
            }

            var value = services.GetService<ISettingProvider>() is { } settings ? await settings.GetAsync(match, cancellationToken) : null;
            if (string.IsNullOrWhiteSpace(value))
            {
                return (null, $"The setting '{match}' has no value.");
            }

            baseUrl = baseUrl.Replace("{setting:" + match + "}", value, StringComparison.Ordinal);
        }

        return (baseUrl, null);
    }

    /// <summary>A token of the OAuth client credentials flow, kept until shortly before it expires (per connection and its last change).</summary>
    private async Task<(string? Token, string? Error)> TokenAsync(ExternalApiConnection connection, string? secret, WebhookOptions policy, CancellationToken cancellationToken)
    {
        var key = $"coworkee-external-api-token:{connection.Id}:{connection.ModifiedAt?.UtcTicks ?? connection.CreatedAt.UtcTicks}";
        if (tokens.TryGetValue(key, out string? cached))
        {
            return (cached, null);
        }

        var form = new Dictionary<string, string> { ["grant_type"] = "client_credentials", ["client_id"] = connection.AuthName!, ["client_secret"] = secret ?? "" };
        if (connection.Scope is { } scope)
        {
            form["scope"] = scope;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, connection.TokenUrl) { Content = new FormUrlEncodedContent(form) };
        var response = await outgoing.SendAsync(request, policy, 64_000, cancellationToken);
        if (!response.IsSuccess || Read(response.Body, "access_token") is not { Length: > 0 } token)
        {
            return (null, $"No token from the token address: {response.Error ?? "the answer has no access_token"}");
        }

        var seconds = int.TryParse(Read(response.Body, "expires_in"), out var expires) ? expires : 300;
        tokens.Set(key, token, TimeSpan.FromSeconds(Math.Max(30, seconds - 60)));
        return (token, null);
    }

    /// <summary>The value at a dot path of a JSON answer as text, or null.</summary>
    internal static string? Read(string? json, string path)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var element = document.RootElement;
            foreach (var part in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
            {
                if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(part, out element))
                {
                    return null;
                }
            }

            return element.ValueKind switch
            {
                JsonValueKind.String => element.GetString(),
                JsonValueKind.Null or JsonValueKind.Undefined or JsonValueKind.Object or JsonValueKind.Array => null,
                _ => element.GetRawText(),
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
