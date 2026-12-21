using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts;

namespace Coworkee.Client.Blazor.Api;

/// <summary>
/// Base for typed API clients behind the BFF: sends the CSRF header and maps problem details to <see cref="ApiException"/>.
/// Bodies are read and written with <see cref="CoworkeeJson.Web"/> (enums by name, numbers still read).
/// </summary>
public abstract class ApiClientBase(HttpClient http)
{
    protected async Task<T> GetAsync<T>(string url, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(url, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await ReadAsync<T>(response, cancellationToken);
    }

    protected async Task<T> SendAsync<T>(HttpMethod method, string url, object? body, CancellationToken cancellationToken)
    {
        using var response = await SendCoreAsync(method, url, body, cancellationToken);
        return await ReadAsync<T>(response, cancellationToken);
    }

    /// <summary>
    /// The body as <typeparamref name="T"/>, or default for an answer without one: 204, or 200 with an empty body, which is how the API writes a
    /// result that is null (a query for something that may not be there).
    /// </summary>
    protected static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return body.AsSpan().Trim(" \t\r\n"u8).IsEmpty ? default! : JsonSerializer.Deserialize<T>(body, CoworkeeJson.Web)!;
    }

    protected async Task SendAsync(HttpMethod method, string url, object? body, CancellationToken cancellationToken)
    {
        using var response = await SendCoreAsync(method, url, body, cancellationToken);
    }

    protected Task<HttpResponseMessage> SendCoreAsync(HttpMethod method, string url, object? body, CancellationToken cancellationToken) =>
        SendContentAsync(method, url, body is null ? null : JsonContent.Create(body, body.GetType(), options: CoworkeeJson.Web), cancellationToken);

    /// <summary>Sends any content, for example binary chunks; the caller disposes the response.</summary>
    protected async Task<HttpResponseMessage> SendContentAsync(HttpMethod method, string url, HttpContent? content, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.Add("X-CSRF", "1");
        var response = await http.SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return response;
    }

    /// <summary>Reads a response of JSON lines as they arrive (application/x-ndjson), e.g. a streamed assistant answer.</summary>
    protected IAsyncEnumerable<T> StreamAsync<T>(string url, object body, CancellationToken cancellationToken) =>
        StreamAsync<T>(new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body, body.GetType(), options: CoworkeeJson.Web) }, cancellationToken);

    /// <summary>Reads JSON lines of a GET as they arrive, e.g. the hits of the global search.</summary>
    protected IAsyncEnumerable<T> StreamAsync<T>(string url, CancellationToken cancellationToken) =>
        StreamAsync<T>(new HttpRequestMessage(HttpMethod.Get, url), cancellationToken);

    private async IAsyncEnumerable<T> StreamAsync<T>(HttpRequestMessage message, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var request = message;
        request.Headers.Add("X-CSRF", "1");
        request.Options.Set(new HttpRequestOptionsKey<bool>("WebAssemblyEnableStreamingResponse"), true);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellationToken));
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (line.Length > 0)
            {
                yield return JsonSerializer.Deserialize<T>(line, CoworkeeJson.Web)!;
            }
        }
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        string? code = null;
        string? title = null;
        Dictionary<string, string[]>? errors = null;
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            code = problem.TryGetProperty("code", out var c) ? c.GetString() : null;
            title = problem.TryGetProperty("title", out var t) ? t.GetString() : null;
            errors = problem.TryGetProperty("errors", out var e) ? e.Deserialize<Dictionary<string, string[]>>() : null;
        }
        catch (JsonException)
        {
        }

        throw new ApiException((int)response.StatusCode, code, errors, title);
    }
}
