using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Features;
using Coworkee.OData;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.DynamicEntities.Consumers;

/// <summary>
/// A schema limited to tenants or to a feature (R16) has no rows for a tenant outside, also when another set leads to its records. Registered for
/// every entity type; only record types are looked at.
/// </summary>
internal sealed class DynamicTenantFilter<TEntity>(DynamicRuntime runtime, IServiceProvider services) : IODataEntityFilter<TEntity>
    where TEntity : class
{
    public async Task<IQueryable<TEntity>> ApplyAsync(IQueryable<TEntity> query, CancellationToken cancellationToken) =>
        !typeof(DynamicRecord).IsAssignableFrom(typeof(TEntity)) || await DynamicTenants.AllowsAsync(services, Schema(), cancellationToken) ? query : query.Where(_ => false);

    // a request that began on the type of an earlier shape is judged by the schema as it is now
    private DynamicSchema? Schema() => (runtime.Current.Find(typeof(TEntity)) ?? runtime.Current.ByKey(typeof(TEntity).Name))?.Schema;
}

internal static class DynamicTenants
{
    /// <summary>
    /// Whether the tenant of the current user has the schema: it is among <see cref="DynamicSchema.TenantIds"/> (null: every tenant) and has
    /// <see cref="DynamicSchema.Feature"/> (null: none needed). No schema, a list that cannot be read, or a feature in an app without the features
    /// module: it has not.
    /// </summary>
    public static async Task<bool> AllowsAsync(IServiceProvider services, DynamicSchema? schema, CancellationToken cancellationToken)
    {
        if (schema is null)
        {
            return false;
        }

        if (schema.TenantIds is { } text)
        {
            try
            {
                if (services.GetRequiredService<ICurrentUser>().TenantId is not { } tenant || JsonSerializer.Deserialize<List<Guid>>(text, DynamicDefinitionJson.Options)?.Contains(tenant) != true)
                {
                    return false;
                }
            }
            catch (JsonException)
            {
                return false;
            }
        }

        return schema.Feature is not { Length: > 0 } feature
            || (services.GetService<IFeatureChecker>() is { } features && await features.IsEnabledAsync(feature, cancellationToken));
    }
}
