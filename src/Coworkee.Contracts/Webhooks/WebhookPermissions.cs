namespace Coworkee.Contracts.Webhooks;

public static class WebhookPermissions
{
    public const string GroupName = "Webhooks";

    /// <summary>Register, change and test own webhook endpoints and read their delivery log; an endpoint receives what its owner may read.</summary>
    public const string Manage = "Webhooks.Manage";

    /// <summary>Every endpoint of the organisation with its secret and delivery log, whoever owns it; implies <see cref="Manage"/>.</summary>
    public const string ManageAll = "Webhooks.ManageAll";
}
