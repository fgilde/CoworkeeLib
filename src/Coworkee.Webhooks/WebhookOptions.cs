namespace Coworkee.Webhooks;

/// <summary>Delivery settings from "Coworkee:Webhooks" and the events an app offers, added in code with AddCoworkeeWebhooks.</summary>
public sealed class WebhookOptions
{
    public const string Section = "Coworkee:Webhooks";

    /// <summary>Endpoints must use https; switch off only for local tests.</summary>
    public bool RequireHttps { get; set; } = true;

    /// <summary>Lets endpoints reach loopback, private and link-local addresses; for tests and closed networks only.</summary>
    public bool AllowPrivateNetworks { get; set; }

    /// <summary>Ports besides 443 (and 80 without <see cref="RequireHttps"/>) an endpoint may use.</summary>
    public int[] AllowedPorts { get; set; } = [];

    /// <summary>
    /// Addresses of the system's own tools (e.g. the app host's n8n while developing): an endpoint below one of them (same scheme, host and port, path
    /// below) skips the https, port and private network rules. The app host sets them; keep the list to tools you run yourself.
    /// </summary>
    public string[] TrustedUrls { get; set; } = [];

    /// <summary>Endpoints the app host provisions (<c>Coworkee:Webhooks:Provisioned:{name}</c>): the migrations keep them in the tenant of their owner.</summary>
    public Dictionary<string, ProvisionedWebhook> Provisioned { get; set; } = new(StringComparer.Ordinal);

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Attempts per delivery, the first one included.</summary>
    public int MaxAttempts { get; set; } = 6;

    public TimeSpan FirstRetryDelay { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromHours(6);

    /// <summary>An endpoint whose deliveries failed this many times in a row is switched off and the admins are told.</summary>
    public int DisableAfterFailures { get; set; } = 5;

    /// <summary>Request and response bodies in the delivery log are cut after this many characters.</summary>
    public int LogBodyLimit { get; set; } = 4096;

    /// <summary>The default days of the delivery log; with the Retention module the setting Retention.webhook-deliveries.Days decides.</summary>
    public int LogRetentionDays { get; set; } = 30;

    /// <summary>How long the old secret still signs deliveries after a rotation, next to the new one (Standard Webhooks allows several signatures).</summary>
    public TimeSpan SecretGracePeriod { get; set; } = TimeSpan.FromHours(24);

    /// <summary>Domain events (by type name) other modules raise that become webhook events, with their data as they are; workflow transitions and rule alerts by default.</summary>
    public Dictionary<string, string> DomainEvents { get; set; } = new(StringComparer.Ordinal)
    {
        ["WorkflowTransitioned"] = "workflow.transitioned", ["AlertRaised"] = "alert.raised", ["AlertCleared"] = "alert.cleared",
    };

    /// <summary>Endpoints may filter the changed rows they get with the rules of the query builder; off ignores stored filters and hides the editor.</summary>
    public bool Filters { get; set; } = true;

    /// <summary>
    /// The library's own sets send events too: users, groups, roles and tenants (users.created, groups.deleted, tenants.created, ...), group
    /// members (groups.member_added, groups.member_removed) and roles given or taken (users.role_added, groups.role_removed, ...). Off leaves them out;
    /// <see cref="Exclude{TEntity}"/> leaves out one of them (Exclude&lt;User&gt;() also stops the member and role events that name a user).
    /// </summary>
    public bool SystemEntities { get; set; } = true;

    internal HashSet<Type> Entities { get; } = [];

    internal HashSet<Type> Excluded { get; } = [];

    internal bool AllEntities { get; private set; }

    internal bool AdminUI { get; private set; }

    internal Dictionary<string, string?> AppEvents { get; } = new(StringComparer.Ordinal);

    /// <summary>Changes of <typeparamref name="TEntity"/> (a registered OData set) become events like "products.created", "products.updated" and "products.deleted".</summary>
    public WebhookOptions Entity<TEntity>()
        where TEntity : class
    {
        Coworkee.OData.ODataEntityAccess.RequireGuidId<TEntity>("Webhook entity events");
        Entities.Add(typeof(TEntity));
        return this;
    }

    /// <summary>
    /// Changes of every entity set of the app's modules (the library's own sets left out, and sets without a Guid id), plus every set watched with
    /// AddRealtimeWatch: rows another system writes become "updated" events (or "created" when the watch has a CreatedAt date in the window).
    /// </summary>
    public WebhookOptions AddAllEntities()
    {
        AllEntities = true;
        return this;
    }

    /// <summary>Leaves <typeparamref name="TEntity"/> out of <see cref="AddAllEntities"/>, <see cref="SystemEntities"/> and <see cref="Entity{TEntity}"/>.</summary>
    public WebhookOptions Exclude<TEntity>()
        where TEntity : class
    {
        Excluded.Add(typeof(TEntity));
        return this;
    }

    /// <summary>
    /// The settings group "Webhooks" with every value of these options: administrators of the system organisation override them live for every instance,
    /// the values set here (and in "Coworkee:Webhooks") are the defaults they reset to.
    /// </summary>
    public WebhookOptions WithAdminUI()
    {
        AdminUI = true;
        return this;
    }

    internal WebhookOptions Copy() => (WebhookOptions)MemberwiseClone();

    /// <summary>An event the app publishes with <see cref="IWebhookPublisher"/>; listed for the admins to pick.</summary>
    public WebhookOptions Event(string type, string? description = null)
    {
        AppEvents[type] = description;
        return this;
    }
}
