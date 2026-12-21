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
internal sealed partial class ExternalApiJobRunner(
    CoworkeeDbContext db, OutgoingRequests outgoing, ExternalApiSecrets secrets, IBackgroundJobs jobs, IMemoryCache tokens, TimeProvider clock,
    IOptions<ExternalApiOptions> options, IServiceProvider services)
    : IBackgroundJob<Guid>
{
    private const string Masked = "***";

    private ExternalApiOptions Options => options.Value;

    /// <summary>When the job runs next (a retry or status question), queued only after its row is saved.</summary>
    private TimeSpan? _next;

    public async Task ExecuteAsync(Guid args, CancellationToken cancellationToken)
    {
        var from = await db.Set<ExternalApiJob>().AsNoTracking().Where(j => j.Id == args).Select(j => (ExternalApiJobStatus?)j.Status).FirstOrDefaultAsync(cancellationToken);
        // a job that is done, or running elsewhere, is left alone
        if (from is not (ExternalApiJobStatus.Queued or ExternalApiJobStatus.Waiting))
        {
            return;
        }

        // the claim: of two runs of the same job (a queue that delivers twice, the sweep, Send again) only one goes on
        var claimed = await db.Set<ExternalApiJob>().Where(j => j.Id == args && j.Status == from)
            .ExecuteUpdateAsync(set => set.SetProperty(j => j.Status, ExternalApiJobStatus.Running).SetProperty(j => j.ModifiedAt, clock.GetUtcNow()), cancellationToken);
        if (claimed == 0)
        {
            return;
        }

        try
        {
            var job = await db.Set<ExternalApiJob>().FirstAsync(j => j.Id == args, cancellationToken);
            var operation = await db.Set<ExternalApiOperation>().AsNoTracking().FirstOrDefaultAsync(o => o.Id == job.OperationId, cancellationToken);
            var connection = operation is null ? null : await db.Set<ExternalApiConnection>().AsNoTracking().FirstOrDefaultAsync(c => c.Id == operation.ConnectionId, cancellationToken);
            if (operation is null || connection is null)
            {
                Finish(job, ExternalApiJobStatus.Failed, "The operation or its connection was deleted.");
            }
            else if (from == ExternalApiJobStatus.Queued)
            {
                await SendAsync(job, operation, connection, cancellationToken);
            }
            else
            {
                await PollAsync(job, operation, connection, cancellationToken);
            }

            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception exception)
        {
            // a job never stays Running: a status question goes on later, a send fails (it may have reached the API; Send again repeats it)
            db.ChangeTracker.Clear();
            _next = null;
            var job = await db.Set<ExternalApiJob>().FirstAsync(j => j.Id == args, CancellationToken.None);
            if (from == ExternalApiJobStatus.Waiting)
            {
                job.Status = ExternalApiJobStatus.Waiting;
                _next = Options.MaxDelay;
            }
            else
            {
                Finish(job, ExternalApiJobStatus.Failed, $"The run broke off: {exception.Message}");
            }

            await db.SaveChangesAsync(CancellationToken.None);
        }

        if (_next is { } delay)
        {
            jobs.Schedule<ExternalApiJobRunner, Guid>(args, delay);
        }
    }

    private async Task SendAsync(ExternalApiJob job, ExternalApiOperation operation, ExternalApiConnection connection, CancellationToken cancellationToken)
    {
        job.Attempts++;
        job.Status = ExternalApiJobStatus.Running;
        await db.SaveChangesAsync(cancellationToken);

        var headers = operation.IdempotencyKey ? new Dictionary<string, string>(job.Headers) { ["Idempotency-Key"] = job.Id.ToString() } : job.Headers;
        var response = await CallAsync(job, "send", new HttpMethod(operation.Method), job.Url, headers, job.Body, connection, cancellationToken);
        if (response is null)
        {
            return;
        }

        if (!response.IsSuccess)
        {
            // a call that may have created something is repeated only when the API can tell (idempotency key), or it never got it
            var repeatable = operation.IdempotencyKey || response.NotSent || response.Status == 429
                || operation.Method.ToUpperInvariant() is "GET" or "HEAD" or "OPTIONS" or "PUT" or "DELETE";
            if (response.IsTransient && repeatable && job.Attempts < Options.MaxAttempts)
            {
                job.Status = ExternalApiJobStatus.Queued;
                job.Error = response.Error;
                _next = Options.Delay(Options.FirstRetryDelay, job.Attempts);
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
        _next = Options.FirstPollDelay;
    }

    private async Task PollAsync(ExternalApiJob job, ExternalApiOperation operation, ExternalApiConnection connection, CancellationToken cancellationToken)
    {
        job.Polls++;
        job.Status = ExternalApiJobStatus.Waiting;
        var url = operation.StatusPath!.Replace("{id}", Uri.EscapeDataString(job.ResultId ?? ""), StringComparison.Ordinal);
        // the operation's headers (an API version, a tenant) belong to the status question too
        var response = await CallAsync(job, "status", HttpMethod.Get, url, job.Headers, null, connection, cancellationToken);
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
        // right after the submit the status may not be known yet (404, 425) for the first questions
        else if (!response.IsTransient && !(response.Status is 404 or 425 && job.Polls <= NotYetPolls))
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
        _next = Options.Delay(Options.FirstPollDelay, job.Polls + 1);
    }

    /// <summary>How many first status questions may answer 404 or 425 (not known yet).</summary>
    internal const int NotYetPolls = 3;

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
        var (request, logUrl, authError) = await RequestAsync(method, url, connection, policy, cancellationToken);
        if (authError is not null)
        {
            Finish(job, ExternalApiJobStatus.Failed, authError);
            return null;
        }

        using var _ = request;
        foreach (var (name, value) in headers)
        {
            // the connection's sign-in wins over an Authorization header of the operation
            if (!(name.Equals("Authorization", StringComparison.OrdinalIgnoreCase) && request!.Headers.Authorization is not null))
            {
                request!.Headers.TryAddWithoutValidation(name, value);
            }
        }

        if (body is not null)
        {
            request!.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        // the connection's key, and every header whose name looks like a credential (a key put on the operation, cookies of the answer)
        bool Secret(string header) => SecretHeader().IsMatch(header)
            || (connection.Auth == ExternalApiAuth.ApiKey && header.Equals(connection.AuthName, StringComparison.OrdinalIgnoreCase));
        var log = OutgoingRequests.Log($"{method} {logUrl}", OutgoingRequests.Headers(request!.Headers), body, Options.LogBodyLimit, Secret);
        // read whole up to AnswerLimit so an id or status in a long answer is found; the log keeps the first LogBodyLimit characters
        var response = await outgoing.SendAsync(request!, policy, Math.Max(Options.LogBodyLimit, AnswerLimit), cancellationToken);
        job.ResponseStatus = response.Status;
        if (response.Status == 401 && connection.Auth == ExternalApiAuth.OAuthClientCredentials)
        {
            // revoked early: the next try (or Send again) fetches a new token
            tokens.Remove(TokenKey(connection));
        }

        db.Add(new ExternalApiCall
        {
            TenantId = job.TenantId,
            JobId = job.Id,
            Kind = kind,
            Request = log,
            Response = response.Status is { } status ? OutgoingRequests.Log($"HTTP {status}", response.Headers, response.Body, Options.LogBodyLimit, Secret) : null,
            Status = response.Status,
            Error = response.Error,
            DurationMs = response.DurationMs,
            CreatedAt = clock.GetUtcNow(),
        });
        return response;
    }

    /// <summary>
    /// A request to <paramref name="url"/> signed in as the connection says (its key in the query or a header, bearer, basic, an OAuth token), with the
    /// address for the log (the key in the query masked); an error when no token came.
    /// </summary>
    internal async Task<(HttpRequestMessage? Request, string LogUrl, string? Error)> RequestAsync(
        HttpMethod method, string url, ExternalApiConnection connection, WebhookOptions policy, CancellationToken cancellationToken)
    {
        var secret = connection.ProtectedSecret is { } protectedSecret ? secrets.Unprotect(protectedSecret) : null;
        var logUrl = url;
        if (connection.Auth == ExternalApiAuth.ApiKey && connection.KeyLocation == ExternalApiKeyLocation.Query)
        {
            var separator = url.Contains('?', StringComparison.Ordinal) ? "&" : "?";
            logUrl = $"{url}{separator}{Uri.EscapeDataString(connection.AuthName!)}={Masked}";
            url = $"{url}{separator}{Uri.EscapeDataString(connection.AuthName!)}={Uri.EscapeDataString(secret ?? "")}";
        }

        var request = new HttpRequestMessage(method, url);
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
                    request.Dispose();
                    return (null, logUrl, tokenError);
                }

                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
                break;
        }

        return (request, logUrl, null);
    }

    /// <summary>The connection's base address: its service's address and its settings filled in.</summary>
    internal async Task<(string? Url, string? Error)> BaseUrlAsync(ExternalApiConnection connection, CancellationToken cancellationToken)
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

        return await services.GetRequiredService<ExternalApiAdmin>().SettingsAsync(baseUrl, cancellationToken);
    }

    /// <summary>The longest answer read (and parsed); beyond it the answer is cut.</summary>
    internal const int AnswerLimit = 1_000_000;

    // per connection and its last change: a changed connection never uses the token of before
    private static string TokenKey(ExternalApiConnection connection) =>
        $"coworkee-external-api-token:{connection.Id}:{connection.ModifiedAt?.UtcTicks ?? connection.CreatedAt.UtcTicks}";

    /// <summary>A token of the OAuth client credentials flow, kept until shortly before it expires (per connection and its last change).</summary>
    private async Task<(string? Token, string? Error)> TokenAsync(ExternalApiConnection connection, string? secret, WebhookOptions policy, CancellationToken cancellationToken)
    {
        var key = TokenKey(connection);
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

        var seconds = double.TryParse(Read(response.Body, "expires_in"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var expires)
            ? expires : 300;
        tokens.Set(key, token, TimeSpan.FromSeconds(Math.Max(30, seconds - 60)));
        return (token, null);
    }

    [System.Text.RegularExpressions.GeneratedRegex("auth|cookie|password|secret|token|credential|session|(?<!idempotency-)keys?(?![a-z])",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex SecretHeader();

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
