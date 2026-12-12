using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Monitoring;
using Microsoft.Extensions.Configuration;

namespace Coworkee.Features.Monitoring;

/// <summary>
/// The container apps and jobs of the app's resource group, read through Azure Resource Manager with the API's managed identity (the role
/// "Coworkee environment reader" of the app host: read and listSecrets, nothing else). Secret values are read per resource, only when asked.
/// </summary>
internal sealed class AzureContainerAppsSource(HttpClient http, IConfiguration configuration) : IEnvironmentSource
{
    private const string Management = "https://management.azure.com";
    private const string ApiVersion = "api-version=2024-03-01";

    private string? ResourceGroupId => configuration[$"{EnvironmentViewOptions.Section}:{nameof(EnvironmentViewOptions.ResourceGroupId)}"];

    public bool IsAvailable =>
        !string.IsNullOrEmpty(configuration["CONTAINER_APP_NAME"]) && !string.IsNullOrEmpty(configuration["IDENTITY_ENDPOINT"]) && !string.IsNullOrEmpty(ResourceGroupId);

    public EnvironmentSourceState State => EnvironmentSourceState.Azure;

    public async Task<IReadOnlyList<EnvironmentResource>> ListAsync(CancellationToken ct)
    {
        var token = await TokenAsync(ct);
        var resources = new List<EnvironmentResource>();
        foreach (var (type, job) in new[] { ("containerApps", false), ("jobs", true) })
        {
            for (var url = $"{Management}{ResourceGroupId}/providers/Microsoft.App/{type}?{ApiVersion}"; url is not null;)
            {
                var page = await SendAsync(HttpMethod.Get, url, token, ct);
                resources.AddRange(page.GetProperty("value").EnumerateArray().Select(item => Resource(item, job)));
                url = page.TryGetProperty("nextLink", out var next) && next.ValueKind == JsonValueKind.String ? next.GetString() : null;
            }
        }

        return resources;
    }

    public async Task<string?> ValueAsync(EnvironmentResource resource, EnvironmentVariable variable, CancellationToken ct)
    {
        if (variable.SecretRef is null)
        {
            return variable.Value;
        }

        var type = resource.Kind == EnvironmentResourceKind.Job ? "jobs" : "containerApps";
        var secrets = await SendAsync(HttpMethod.Post,
            $"{Management}{ResourceGroupId}/providers/Microsoft.App/{type}/{Uri.EscapeDataString(resource.Name)}/listSecrets?{ApiVersion}", await TokenAsync(ct), ct);
        return secrets.GetProperty("value").EnumerateArray()
            .Where(s => s.GetProperty("name").GetString() == variable.SecretRef)
            .Select(s => s.TryGetProperty("value", out var value) ? value.GetString() : null)
            .FirstOrDefault();
    }

    private static EnvironmentResource Resource(JsonElement item, bool job)
    {
        var properties = item.GetProperty("properties");
        var keyVault = Array(properties.TryGetProperty("configuration", out var configuration) ? configuration : default, "secrets")
            .Where(s => s.TryGetProperty("keyVaultUrl", out var url) && url.ValueKind == JsonValueKind.String)
            .ToDictionary(s => s.GetProperty("name").GetString()!, s => s.GetProperty("keyVaultUrl").GetString(), StringComparer.Ordinal);
        // Aspire writes one container per app; more than one flatten into one resource
        var containers = Array(properties.TryGetProperty("template", out var template) ? template : default, "containers").ToList();
        var variables = containers.SelectMany(c => Array(c, "env")).Select(e =>
        {
            var secretRef = e.TryGetProperty("secretRef", out var reference) ? reference.GetString() : null;
            return new EnvironmentVariable(e.GetProperty("name").GetString()!, e.TryGetProperty("value", out var value) ? value.GetString() : null,
                secretRef, secretRef is not null && keyVault.TryGetValue(secretRef, out var url) ? url : null);
        }).ToList();
        var image = containers.Select(c => c.TryGetProperty("image", out var i) ? i.GetString() : null).FirstOrDefault(i => i is not null);
        var kind = job ? EnvironmentResourceKind.Job
            : image is not null && image.Split('/')[0].EndsWith(".azurecr.io", StringComparison.OrdinalIgnoreCase) ? EnvironmentResourceKind.Project
            : EnvironmentResourceKind.Container;
        return new EnvironmentResource(item.GetProperty("name").GetString()!, kind, image, variables);
    }

    private static IEnumerable<JsonElement> Array(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var array) && array.ValueKind == JsonValueKind.Array ? array.EnumerateArray() : [];

    // ponytail: one local identity call per admin action, no token cache; cache it when it shows up in traces
    private async Task<string> TokenAsync(CancellationToken ct)
    {
        var url = $"{configuration["IDENTITY_ENDPOINT"]}?resource={Uri.EscapeDataString(Management + "/")}&api-version=2019-08-01"
                  + (configuration["AZURE_CLIENT_ID"] is { Length: > 0 } client ? "&client_id=" + Uri.EscapeDataString(client) : "");
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("X-IDENTITY-HEADER", configuration["IDENTITY_HEADER"]);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("access_token").GetString()!;
    }

    // failures surface as HttpRequestException with the status only: an ARM error body may echo request details
    private async Task<JsonElement> SendAsync(HttpMethod method, string url, string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }
}
