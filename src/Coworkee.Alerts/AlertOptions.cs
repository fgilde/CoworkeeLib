namespace Coworkee.Alerts;

/// <summary>Limits from "Coworkee:Alerts" and the entity sets rules may watch, added in code with AddCoworkeeAlerts.</summary>
public sealed class AlertOptions
{
    public const string Section = "Coworkee:Alerts";

    /// <summary>At most this many rows of a rule are looked at per check; more set the rule's Truncated flag (and alert the rest at later checks once the first ones cleared).</summary>
    public int MaxMatchesPerRule { get; set; } = 5000;

    /// <summary>At most this many new alerts per rule and check; the rest follow at the next checks.</summary>
    public int MaxRaisesPerRun { get; set; } = 200;

    /// <summary>At most this many due rules per run of the job (every minute); the rest wait for the next run.</summary>
    public int MaxRulesPerRun { get; set; } = 50;

    /// <summary>A recipient with more new alerts of one check than this gets one summary instead of one notification per row.</summary>
    public int NotificationsPerRecipient { get; set; } = 3;

    /// <summary>The rows the preview of the editor shows.</summary>
    public int PreviewRows { get; set; } = 10;

    /// <summary>A Changed alert nobody acknowledged ends when its row did not change again for this long (the row may alert again); null or zero waits for the acknowledgement.</summary>
    public TimeSpan? ChangedClearAfter { get; set; } = TimeSpan.FromDays(1);

    /// <summary>The days the history (cleared alerts) is kept when the Retention module has no setting for it; 0 keeps it.</summary>
    public int HistoryDays { get; set; } = 180;

    internal HashSet<Type> Entities { get; } = [];

    internal HashSet<Type> Excluded { get; } = [];

    internal bool AllEntities { get; private set; }

    /// <summary>Rules may watch <typeparamref name="TEntity"/>, a registered OData set with a Guid id.</summary>
    public AlertOptions Entity<TEntity>()
        where TEntity : class
    {
        OData.ODataEntityAccess.RequireGuidId<TEntity>("Alert rules");
        Entities.Add(typeof(TEntity));
        return this;
    }

    /// <summary>Rules may watch every entity set of the app with a Guid id, those of external DbContexts included (the library's own sets left out).</summary>
    public AlertOptions AddAllEntities()
    {
        AllEntities = true;
        return this;
    }

    /// <summary>Leaves <typeparamref name="TEntity"/> out of <see cref="AddAllEntities"/> (and out of <see cref="Entity{TEntity}"/>).</summary>
    public AlertOptions Exclude<TEntity>()
        where TEntity : class
    {
        Excluded.Add(typeof(TEntity));
        return this;
    }
}

public static class AlertServiceCollectionExtensions
{
    /// <summary>The entity sets rules may watch and the limits of the checks, e.g. <c>services.AddCoworkeeAlerts(a => a.AddAllEntities())</c>.</summary>
    public static Microsoft.Extensions.DependencyInjection.IServiceCollection AddCoworkeeAlerts(
        this Microsoft.Extensions.DependencyInjection.IServiceCollection services, Action<AlertOptions> configure) =>
        Microsoft.Extensions.DependencyInjection.OptionsServiceCollectionExtensions.Configure(services, configure);
}
