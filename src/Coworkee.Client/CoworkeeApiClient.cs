using System.Net.Http.Json;
using System.Text.Json;

namespace Coworkee.Client;

/// <summary>
/// Base for a typed API client. Give it an <see cref="HttpClient"/> whose base address is the API and whose requests carry
/// a bearer token, for example through <see cref="BearerTokenHandler"/>.
/// </summary>
public abstract class CoworkeeApiClient(HttpClient http)
{
    /// <summary><see cref="Coworkee.Contracts.CoworkeeJson.Web"/>: enums by name as the API sends them, numbers still read.</summary>
    protected static readonly JsonSerializerOptions Json = new(Contracts.CoworkeeJson.Web);

    protected HttpClient Http => http;

    public async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken = default)
    {
        using var response = await http.GetAsync(path, cancellationToken);
        await EnsureAsync(response, cancellationToken);
        return await ReadAsync<T>(response, cancellationToken);
    }

    public async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken = default)
    {
        using var response = await SendContentAsync(method, path, Content(body), cancellationToken);
        return await ReadAsync<T>(response, cancellationToken);
    }

    /// <summary>The body as <typeparamref name="T"/>, or default for an answer without one (204, or 200 with an empty body: a result that is null).</summary>
    protected static async Task<T> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        return body.AsSpan().Trim(" \t\r\n"u8).IsEmpty ? default! : JsonSerializer.Deserialize<T>(body, Json)!;
    }

    public async Task SendAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken = default)
    {
        using var response = await SendContentAsync(method, path, Content(body), cancellationToken);
    }

    /// <summary>Reads an OData entity set, e.g. "Products" with filter "Rate gt 10" and order "Name".</summary>
    public async Task<ODataResult<T>> QueryAsync<T>(
        string entitySet, string? filter = null, string? orderBy = null, int? top = null, int? skip = null, string? expand = null, CancellationToken cancellationToken = default)
    {
        var options = new[] { ("$filter", filter), ("$orderby", orderBy), ("$expand", expand), ("$top", top?.ToString()), ("$skip", skip?.ToString()) }
            .Where(o => !string.IsNullOrWhiteSpace(o.Item2))
            .Select(o => $"{o.Item1}={Uri.EscapeDataString(o.Item2!)}")
            .Append("$count=true");
        var page = await GetAsync<JsonElement>($"odata/{Uri.EscapeDataString(entitySet)}?{string.Join("&", options)}", cancellationToken);
        return new ODataResult<T>(
            page.GetProperty("value").Deserialize<List<T>>(Json) ?? [],
            page.TryGetProperty("@odata.count", out var count) ? count.GetInt64() : null);
    }

    /// <summary>Sends any content, for example a multipart upload; the caller disposes the response.</summary>
    protected async Task<HttpResponseMessage> SendContentAsync(HttpMethod method, string path, HttpContent? content, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path) { Content = content };
        var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        try
        {
            await EnsureAsync(response, cancellationToken);
            return response;
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    protected static async Task EnsureAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        string? title = null;
        string? code = null;
        Dictionary<string, string[]>? errors = null;
        try
        {
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            var root = problem.RootElement;
            title = root.TryGetProperty("title", out var t) ? t.GetString() : null;
            code = root.TryGetProperty("code", out var c) ? c.GetString() : null;
            errors = root.TryGetProperty("errors", out var e) ? e.Deserialize<Dictionary<string, string[]>>(Json) : null;
        }
        catch (JsonException)
        {
        }

        throw new CoworkeeApiException(response.StatusCode, title ?? $"The API answered {(int)response.StatusCode}.", code, errors);
    }

    private static JsonContent? Content(object? body) => body is null ? null : JsonContent.Create(body, body.GetType(), options: Json);
}
