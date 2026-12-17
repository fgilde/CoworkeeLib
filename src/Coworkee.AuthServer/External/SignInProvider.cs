using Coworkee.Contracts.Configuration;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Coworkee.Domain;
using Coworkee.Settings;

namespace Coworkee.AuthServer.External;

/// <summary>
/// A sign-in provider added on the admin page (<see cref="SignInProviderSource.Ui"/>), or one of the code or configuration with the admin's label and order
/// (<see cref="SignInProviderSource.Code"/>, written by <see cref="SignInProviderSync"/>, never with secrets). App-wide, for every tenant.
/// </summary>
[Realtime(SettingsPermissions.Manage)]
public sealed class SignInProvider : AuditedEntity
{
    public string Scheme { get; set; } = string.Empty;

    public SignInProviderSource Source { get; set; }

    public ExternalProviderType Type { get; set; }

    public string DisplayName { get; set; } = string.Empty;

    /// <summary>The admin's label; for a provider from code the override of <see cref="ConfiguredLabel"/>.</summary>
    public string? ButtonLabel { get; set; }

    /// <summary>The admin's order; for a provider from code the override of <see cref="ConfiguredOrder"/>.</summary>
    public int? Order { get; set; }

    /// <summary>A provider from code: the label the code sets.</summary>
    public string? ConfiguredLabel { get; set; }

    /// <summary>A provider from code: the order the code sets.</summary>
    public int? ConfiguredOrder { get; set; }

    /// <summary>A provider from code: its place among the providers of the code and configuration, which orders those without an order.</summary>
    public int Position { get; set; }

    public string? IconUrl { get; set; }

    public string? Authority { get; set; }

    public string? ClientId { get; set; }

    /// <summary>Encrypted with <see cref="SettingProtector"/>.</summary>
    public string? ClientSecret { get; set; }

    /// <summary>Entra ID: the directory (tenant) id or domain; not named TenantId, which audit and history take for the row's tenant.</summary>
    public string? DirectoryId { get; set; }

    public string? Domain { get; set; }

    public string? TeamId { get; set; }

    public string? KeyId { get; set; }

    /// <summary>Encrypted with <see cref="SettingProtector"/>.</summary>
    public string? PrivateKey { get; set; }

    public List<string> Scopes { get; set; } = [];

    public bool TrustEmail { get; set; }

    /// <summary>The order of the admin list, as the sign-in page shows them: by order, then the providers of the code in their configuration order, then the others by creation.</summary>
    public static IEnumerable<SignInProvider> Ordered(IEnumerable<SignInProvider> rows) =>
        rows.OrderBy(r => (r.Order ?? (r.Source == SignInProviderSource.Code ? r.ConfiguredOrder : null)) ?? int.MaxValue)
            .ThenBy(r => r.Source)
            .ThenBy(r => r.Source == SignInProviderSource.Code ? r.Position : 0)
            .ThenBy(r => r.CreatedAt == default ? DateTimeOffset.MaxValue : r.CreatedAt)
            .ThenBy(r => r.Scheme, StringComparer.Ordinal);

    /// <summary>Takes what the code says about the provider; never its secrets, the admin's label or order.</summary>
    internal void TakeFrom(ExternalProviderOptions o)
    {
        Type = o.Type;
        DisplayName = o.DisplayName ?? Scheme;
        Authority = string.IsNullOrEmpty(o.Authority) ? null : o.Authority;
        ClientId = string.IsNullOrEmpty(o.ClientId) ? null : o.ClientId;
        DirectoryId = o.TenantId;
        Domain = o.Domain;
        TeamId = o.TeamId;
        KeyId = o.KeyId;
        IconUrl = o.IconUrl;
        Scopes = [.. o.Scopes];
        TrustEmail = o.TrustEmail;
        ConfiguredLabel = o.ButtonLabel;
        ConfiguredOrder = o.Order;
    }

    /// <summary>The provider of a row from the admin page with its secrets decrypted; null when a stored secret cannot be decrypted.</summary>
    internal ExternalProviderOptions? ToOptions(SettingProtector protector)
    {
        var secret = protector.Unprotect(ClientSecret);
        var key = protector.Unprotect(PrivateKey);
        if ((ClientSecret is not null && secret is null) || (PrivateKey is not null && key is null))
        {
            return null;
        }

        return new ExternalProviderOptions
        {
            Type = Type,
            DisplayName = DisplayName,
            Authority = Authority ?? string.Empty,
            // only the OpenID Connect types may name an http authority (a provider in the same network)
            RequireHttpsMetadata = Authority?.StartsWith("http://", StringComparison.OrdinalIgnoreCase) != true,
            ClientId = ClientId ?? string.Empty,
            ClientSecret = secret,
            TenantId = DirectoryId,
            Domain = Domain,
            TeamId = TeamId,
            KeyId = KeyId,
            PrivateKey = key,
            Scopes = Scopes.Count > 0 ? [.. Scopes] : [.. ExternalProviderOptions.DefaultScopes],
            TrustEmail = TrustEmail,
            ButtonLabel = ButtonLabel,
            Order = Order,
            IconUrl = IconUrl,
        };
    }
}
