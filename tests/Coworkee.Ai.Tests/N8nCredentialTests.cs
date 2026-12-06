using System.Net.Http.Json;
using Coworkee.Contracts.Ai;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;

namespace Coworkee.Ai.Tests;

/// <summary>n8n's credential of the AI settings: its type and fields per provider, written on a save, deleted with the key, never logged.</summary>
public sealed class N8nCredentialTests(AiApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;

    public async ValueTask InitializeAsync() => _setup = await app.SetupAsync();

    public ValueTask DisposeAsync()
    {
        app.N8n.Failure = null;
        return ValueTask.CompletedTask;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HttpClient Admin => app.As(_setup.AdminUserId, _setup.TenantId);

    [Theory]
    [InlineData(AiProviderCatalog.Anthropic, null, "anthropicApi", "apiKey,url", "https://api.anthropic.com")]
    [InlineData(AiProviderCatalog.OpenAI, null, "openAiApi", "apiKey,url", "https://api.openai.com/v1")]
    [InlineData(AiProviderCatalog.Together, null, "openAiApi", "apiKey,url", "https://api.together.xyz/v1")]
    [InlineData(AiProviderCatalog.Custom, "https://gateway.test/v1/", "openAiApi", "apiKey,url", "https://gateway.test/v1")]
    [InlineData(AiProviderCatalog.AzureOpenAI, "https://acme.openai.azure.com", "azureOpenAiApi", "apiKey,resourceName,endpoint", "acme")]
    [InlineData(AiProviderCatalog.Gemini, null, "googlePalmApi", "apiKey,host", "https://generativelanguage.googleapis.com")]
    [InlineData(AiProviderCatalog.Mistral, null, "mistralCloudApi", "apiKey", null)]
    [InlineData(AiProviderCatalog.Groq, null, "groqApi", "apiKey", null)]
    [InlineData(AiProviderCatalog.DeepSeek, null, "deepSeekApi", "apiKey", null)]
    [InlineData(AiProviderCatalog.OpenRouter, null, "openRouterApi", "apiKey", null)]
    [InlineData(AiProviderCatalog.XAi, null, "xAiApi", "apiKey", null)]
    public void The_credential_has_n8ns_type_of_the_provider(string provider, string? endpoint, string type, string fields, string? second)
    {
        var (actual, data) = N8nAiCredential.For(new AiConnection(provider, null, endpoint, "sk-1"))!.Value;

        actual.ShouldBe(type);
        string.Join(',', data.Keys).ShouldBe(fields);
        data["apiKey"].ShouldBe("sk-1");
        if (second is not null)
        {
            data[data.Keys.ElementAt(1)].ShouldBe(second);
        }

        N8nAiCredential.Ids[type].Length.ShouldBeLessThanOrEqualTo(16);   // n8n's public API takes no longer ids
    }

    [Theory]
    [InlineData(AiProviderCatalog.Anthropic, null)]
    [InlineData(AiProviderCatalog.Anthropic, "")]
    [InlineData(AiProviderCatalog.Ollama, "key")]
    [InlineData("unknown", "key")]
    public void Without_a_key_or_a_type_in_n8n_there_is_no_credential(string provider, string? key) =>
        N8nAiCredential.For(new AiConnection(provider, null, null, key)).ShouldBeNull();

    [Fact]
    public async Task A_save_writes_the_credential_with_its_fixed_id_and_a_provider_without_key_deletes_it()
    {
        await SaveAsync(AiProviderCatalog.OpenAI, "sk-n8n-first");

        var created = await CallAsync(c => c.Method == HttpMethod.Post && Key(c.Body) == "sk-n8n-first");
        created.Path.ShouldBe("/api/v1/credentials/");
        created.ApiKey.ShouldBe(FakeN8n.Key);
        created.Body!["id"]!.GetValue<string>().ShouldBe("coworkeeopenai01");
        created.Body["type"]!.GetValue<string>().ShouldBe("openAiApi");
        created.Body["name"]!.GetValue<string>().ShouldBe("OpenAI (AI settings)");
        created.Body["data"]!["url"]!.GetValue<string>().ShouldBe("https://api.openai.com/v1");
        // the credentials of the other types are gone, also the one of the provider before
        app.N8n.Credentials.Keys.ShouldBe(["coworkeeopenai01"]);

        // a new key replaces the fields of the same credential
        await SaveAsync(AiProviderCatalog.OpenAI, "sk-n8n-second");
        var updated = await CallAsync(c => c.Method == HttpMethod.Patch && Key(c.Body) == "sk-n8n-second");
        updated.Path.ShouldBe("/api/v1/credentials/coworkeeopenai01");

        // Ollama has no key: n8n keeps no credential of the AI settings
        app.N8n.Calls.Clear();
        await SaveAsync(AiProviderCatalog.Ollama, null);
        await CallAsync(c => c.Method == HttpMethod.Delete && c.Path.EndsWith("/coworkeeopenai01", StringComparison.Ordinal));
        app.N8n.Credentials.ShouldBeEmpty();
        app.N8n.Calls.ShouldNotContain(c => c.Method != HttpMethod.Delete);
    }

    [Fact]
    public async Task A_refusal_of_n8n_is_logged_without_the_key_and_tried_again_on_the_next_save()
    {
        app.N8n.Failure = "request.body.data sk-n8n-secret is not valid";
        await SaveAsync(AiProviderCatalog.Anthropic, "sk-n8n-secret");

        var warning = await WaitAsync(() => app.Logs.Lines.LastOrDefault(l => l.Contains("could not be written", StringComparison.Ordinal) && l.Contains("****", StringComparison.Ordinal)));
        warning.ShouldContain("400");
        app.Logs.Lines.ShouldNotContain(l => l.Contains("sk-n8n-secret", StringComparison.Ordinal));

        app.N8n.Failure = null;
        await SaveAsync(AiProviderCatalog.Anthropic, "sk-n8n-again");
        await WaitAsync(() => app.N8n.Credentials.TryGetValue("coworkeeanthro01", out var c) && Key(c) == "sk-n8n-again" ? "written" : null);
        app.Logs.Lines.ShouldNotContain(l => l.Contains("sk-n8n-", StringComparison.Ordinal));
    }

    private async Task SaveAsync(string provider, string? key) =>
        (await Admin.PutAsJsonAsync("/api/v1/settings/global", new SetSettingsRequest(new Dictionary<string, string?>
        {
            [AiSettingNames.Provider] = provider,
            [AiSettingNames.ApiKey] = key,
        }), Ct)).EnsureSuccessStatusCode();

    private static string? Key(System.Text.Json.Nodes.JsonObject? body) => body?["data"]?["apiKey"]?.GetValue<string>();

    private async Task<(HttpMethod Method, string Path, string? ApiKey, System.Text.Json.Nodes.JsonObject? Body)> CallAsync(
        Func<(HttpMethod Method, string Path, string? ApiKey, System.Text.Json.Nodes.JsonObject? Body), bool> match)
    {
        await WaitAsync(() => app.N8n.Calls.Any(match) ? "found" : null);
        return app.N8n.Calls.Last(match);
    }

    // the credential is written in the background after the commit
    private static async Task<T> WaitAsync<T>(Func<T?> found)
    {
        for (var i = 0; i < 100; i++)
        {
            if (found() is { } value)
            {
                return value;
            }

            await Task.Delay(100, Ct);
        }

        throw new TimeoutException("n8n got no such call");
    }
}
