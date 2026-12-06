using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Settings;
using Coworkee.Infrastructure.Changes;
using Coworkee.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Coworkee.Ai;

/// <summary>
/// The n8n of the app host (<c>Coworkee:N8n</c>, set by the app host with <c>UseN8n</c>): its address and a key of its public API that may write
/// credentials. With both, the services keep n8n's credential of the AI settings (<see cref="N8nAiCredential"/>).
/// </summary>
public sealed class N8nOptions
{
    public const string Section = "Coworkee:N8n";

    /// <summary>n8n's own address as the services reach it (not the sign-in proxy).</summary>
    public string? Url { get; set; }

    /// <summary>A key of n8n's public API (<c>X-N8N-API-KEY</c>) with the scopes <c>credential:create</c>, <c>credential:update</c> and <c>credential:delete</c>.</summary>
    public string? ApiKey { get; set; }

    internal bool IsSet => !string.IsNullOrWhiteSpace(Url) && !string.IsNullOrWhiteSpace(ApiKey);
}

/// <summary>
/// Keeps a credential in n8n that matches the AI settings, so n8n's own AI nodes (Anthropic Chat Model, OpenAI, AI Agent, ...) work with the app's provider
/// and key: written when the services start and after every save of provider, endpoint or key, through n8n's public API. Each n8n credential type has a
/// fixed id (<see cref="Ids"/>) workflows refer to; the credential of another type, and every one once the key is cleared, is deleted.
/// </summary>
internal sealed class N8nAiCredential(IServiceScopeFactory scopes, IHttpClientFactory clients, IOptions<N8nOptions> options, ILogger<N8nAiCredential> logger)
    : BackgroundService
{
    public const string HttpClientName = "coworkee-n8n";

    /// <summary>The n8n credential type of each provider with a native one, and its id (n8n's public API takes ids of up to 16 characters).</summary>
    internal static readonly IReadOnlyDictionary<string, string> Ids = new Dictionary<string, string>
    {
        ["anthropicApi"] = "coworkeeanthro01",
        ["openAiApi"] = "coworkeeopenai01",
        ["azureOpenAiApi"] = "coworkeeazureai1",
        ["googlePalmApi"] = "coworkeegemini01",
        ["mistralCloudApi"] = "coworkeemistral1",
        ["groqApi"] = "coworkeegroq0001",
        ["deepSeekApi"] = "coworkeedeepsek1",
        ["openRouterApi"] = "coworkeeopenrtr1",
        ["xAiApi"] = "coworkeexai00001",
    };

    // the settings whose change changes the credential
    internal static readonly HashSet<string> Watched = [AiSettingNames.Provider, AiSettingNames.Endpoint, AiSettingNames.ApiKey];

    private readonly Channel<bool> _changes = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    /// <summary>After a failure (n8n not up yet, refused) the next attempt, unless a change comes first.</summary>
    internal TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>The n8n credential of a connection: type and fields; null without a key (Ollama, LM Studio) or for a provider unknown to n8n.</summary>
    internal static (string Type, Dictionary<string, object> Data)? For(AiConnection connection)
    {
        if (connection.ApiKey is not { Length: > 0 } key || connection.Info is not { } info)
        {
            return null;
        }

        // ponytail: an endpoint of the providers with a fixed address in n8n (Gemini, Mistral, Groq, ...) and extra headers are not taken over
        Dictionary<string, object> KeyOnly() => new() { ["apiKey"] = key };
        return info.Id switch
        {
            AiProviderCatalog.Anthropic => ("anthropicApi", new() { ["apiKey"] = key, ["url"] = connection.EffectiveEndpoint! }),
            AiProviderCatalog.AzureOpenAI when Uri.TryCreate(connection.EffectiveEndpoint, UriKind.Absolute, out var endpoint) =>
                ("azureOpenAiApi", new() { ["apiKey"] = key, ["resourceName"] = endpoint.Host.Split('.')[0], ["endpoint"] = connection.EffectiveEndpoint! }),
            AiProviderCatalog.Gemini => ("googlePalmApi", new() { ["apiKey"] = key, ["host"] = "https://generativelanguage.googleapis.com" }),
            AiProviderCatalog.Mistral => ("mistralCloudApi", KeyOnly()),
            AiProviderCatalog.Groq => ("groqApi", KeyOnly()),
            AiProviderCatalog.DeepSeek => ("deepSeekApi", KeyOnly()),
            AiProviderCatalog.OpenRouter => ("openRouterApi", KeyOnly()),
            AiProviderCatalog.XAi => ("xAiApi", KeyOnly()),
            // OpenAI and every server that speaks its API (Together, Fireworks, LM Studio, custom): n8n's OpenAI credential with the base address
            _ when info.Protocol == AiProtocol.OpenAI && connection.EffectiveEndpoint is { } url => ("openAiApi", new() { ["apiKey"] = key, ["url"] = url }),
            _ => null,
        };
    }

    /// <summary>The AI settings changed: write the credential soon.</summary>
    public void Changed() => _changes.Writer.TryWrite(true);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var written = false;
            try
            {
                await SyncAsync(stoppingToken);
                written = true;
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                // the message names n8n's answer, never the key (masked in SyncAsync)
                logger.LogWarning("n8n's credential of the AI settings could not be written, next attempt in {Delay}: {Error}", RetryDelay, exception.Message);
            }

            using var wait = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            if (!written)
            {
                wait.CancelAfter(RetryDelay);
            }

            try
            {
                await _changes.Reader.ReadAsync(wait.Token);
            }
            catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
            {
                // retry after a failure
            }
        }
    }

    /// <summary>Writes the credential of the saved AI connection and deletes the ones of the other types.</summary>
    internal async Task SyncAsync(CancellationToken cancellationToken)
    {
        AiConnection connection;
        await using (var scope = scopes.CreateAsyncScope())
        {
            // the change sinks may run before the settings cache is cleared (a save without transaction): read past it, the save is committed
            await scope.ServiceProvider.GetRequiredService<HybridCache>().RemoveByTagAsync(ISettingProvider.CacheTag, cancellationToken);
            connection = await scope.ServiceProvider.GetRequiredService<AiConnections>().GetSavedAsync(cancellationToken);
        }

        var wanted = For(connection);
        using var client = clients.CreateClient(HttpClientName);
        client.BaseAddress = new Uri(options.Value.Url!.TrimEnd('/') + "/api/v1/credentials/");
        client.DefaultRequestHeaders.Add("X-N8N-API-KEY", options.Value.ApiKey);
        foreach (var (type, id) in Ids.Where(i => i.Key != wanted?.Type))
        {
            await SendAsync(client, HttpMethod.Delete, id, null, connection.ApiKey, cancellationToken);
        }

        if (wanted is { } credential)
        {
            var id = Ids[credential.Type];
            var body = new { name = $"{connection.Info!.Name} (AI settings)", type = credential.Type, data = credential.Data };
            // n8n's PATCH replaces the fields; a credential that is not there yet is created with its fixed id
            if (!await SendAsync(client, HttpMethod.Patch, id, body, connection.ApiKey, cancellationToken))
            {
                await SendAsync(client, HttpMethod.Post, string.Empty, new { id, body.name, body.type, body.data }, connection.ApiKey, cancellationToken);
            }

            logger.LogInformation("n8n's credential {Id} ({Type}) follows the AI settings", id, credential.Type);
        }
    }

    // false: n8n has no credential of that id; other failures throw with n8n's message, the key masked
    private static async Task<bool> SendAsync(HttpClient client, HttpMethod method, string id, object? body, string? key, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, id) { Content = body is null ? null : JsonContent.Create(body) };
        using var response = await client.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound && method != HttpMethod.Post)
        {
            return false;
        }

        if (!response.IsSuccessStatusCode)
        {
            var message = await response.Content.ReadAsStringAsync(cancellationToken);
            if (message.StartsWith('{'))
            {
                using var json = JsonDocument.Parse(message);
                message = json.RootElement.TryGetProperty("message", out var text) ? text.GetString() : message;
            }

            message = message?.Length > 300 ? message[..300] : message;
            if (key is { Length: > 0 } && message is not null)
            {
                message = message.Replace(key, "****", StringComparison.Ordinal);
            }

            throw new HttpRequestException($"{method} {id} answered {(int)response.StatusCode}: {message}");
        }

        return true;
    }
}

/// <summary>Tells <see cref="N8nAiCredential"/> about a committed save of a watched AI setting.</summary>
internal sealed class N8nAiCredentialSink(N8nAiCredential credential) : IEntityChangeSink
{
    private bool _changed;

    public void Saving(DbContext context, IReadOnlyList<EntityChangeEntry> changes) =>
        _changed |= changes.Any(c => c.Entry.Entity is SettingValue { Scope: SettingScope.Global } setting && N8nAiCredential.Watched.Contains(setting.Name));

    public Task CommittedAsync(CancellationToken cancellationToken)
    {
        if (_changed)
        {
            _changed = false;
            credential.Changed();
        }

        return Task.CompletedTask;
    }

    public void Discarded() => _changed = false;
}
