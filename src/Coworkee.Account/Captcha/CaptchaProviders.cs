using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Coworkee.Contracts.Captcha;
using Coworkee.Contracts.Settings;
using Coworkee.Core.Results;
using Coworkee.Settings;
using Microsoft.Extensions.Logging;

namespace Coworkee.Account.Captcha;

/// <summary>A stored provider configuration, with its secret key: never send it to a client or into a log (ToString leaves the key out).</summary>
public sealed record CaptchaProviderConfig(Guid Id, string Name, CaptchaProviderType Type, string SiteKey, string? SecretKey, double? ScoreThreshold, bool Enabled)
{
    [JsonIgnore]
    public CaptchaProviderInfo Info => CaptchaProviderInfo.For(Type);

    [JsonIgnore]
    public double EffectiveThreshold => ScoreThreshold ?? CaptchaSettings.DefaultScoreThreshold;

    public CaptchaProviderDto ToDto() => new(Id, Name, Type, SiteKey, !string.IsNullOrEmpty(SecretKey), ScoreThreshold, Enabled);

    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"Id = {Id}, Name = {Name}, Type = {Type}, SiteKey = {SiteKey}, ScoreThreshold = {ScoreThreshold}, Enabled = {Enabled}");
        return true;
    }
}

/// <summary>
/// The provider configurations, kept as one encrypted setting (<see cref="CaptchaSettings.Providers"/>): encrypted at rest with the settings' data protector,
/// cached and dropped on change like every setting, and the generic settings API answers it only with "is set".
/// </summary>
public sealed class CaptchaProviders(ISettingProvider settings, SettingWriter writer, ILogger<CaptchaProviders> logger)
{
    public async Task<IReadOnlyList<CaptchaProviderConfig>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        if (await settings.GetAsync(CaptchaSettings.Providers, cancellationToken) is not { Length: > 0 } json)
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<CaptchaProviderConfig>>(json, JsonSerializerOptions.Web) ?? [];
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "The stored captcha providers cannot be read; captchas are off until they are saved again");
            return [];
        }
    }

    public async Task<CaptchaProviderConfig?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        (await GetAllAsync(cancellationToken)).FirstOrDefault(p => p.Id == id);

    // ponytail: read, change, write the whole list; two admins saving at the same moment may lose one change, a table with rows if that matters
    internal Task<Error?> SaveAsync(IEnumerable<CaptchaProviderConfig> providers, CancellationToken cancellationToken) =>
        writer.WriteAsync(SettingScope.Global, null,
            new Dictionary<string, string?> { [CaptchaSettings.Providers] = JsonSerializer.Serialize(providers.ToList(), JsonSerializerOptions.Web) }, cancellationToken);
}
