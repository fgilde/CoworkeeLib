namespace Coworkee.Contracts.Webhooks;

/// <summary>The settings of WithAdminUI: each overrides the WebhookOptions value of the same name for every instance; the code value is the default.</summary>
public static class WebhookSettingNames
{
    public const string Group = "Webhooks";

    public const string RequireHttps = "Webhooks.RequireHttps";
    public const string AllowPrivateNetworks = "Webhooks.AllowPrivateNetworks";

    /// <summary>Comma separated ports and ranges, e.g. "8443, 50000-60000".</summary>
    public const string AllowedPorts = "Webhooks.AllowedPorts";

    public const string TimeoutSeconds = "Webhooks.TimeoutSeconds";
    public const string MaxAttempts = "Webhooks.MaxAttempts";
    public const string FirstRetryDelaySeconds = "Webhooks.FirstRetryDelaySeconds";
    public const string MaxRetryDelaySeconds = "Webhooks.MaxRetryDelaySeconds";
    public const string DisableAfterFailures = "Webhooks.DisableAfterFailures";
    public const string LogBodyLimit = "Webhooks.LogBodyLimit";
    public const string LogRetentionDays = "Webhooks.LogRetentionDays";
    public const string SecretGracePeriodSeconds = "Webhooks.SecretGracePeriodSeconds";
    public const string Filters = "Webhooks.Filters";

    /// <summary>The settings that weaken the protection against requests into the server's own network.</summary>
    public static readonly IReadOnlyList<string> Security = [RequireHttps, AllowPrivateNetworks, AllowedPorts];
}
