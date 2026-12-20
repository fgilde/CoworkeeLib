using System.Reflection;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.DynamicEntities.Consumers;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.OData;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.DynamicEntities.Records;

/// <summary>
/// Who refers to a record: per set and reference property of its current version, how many of its records name this one, children ("belongs
/// to") and plain references alike. Only sets the user may see, properties they may read and records they see are counted.
/// </summary>
[NoPermissionRequired("The permission depends on the set: the handler asks for View of the schema, or of the schema it takes its permissions from, and of every set it counts.")]
public sealed record RelatedRecordsQuery(string Set, Guid Id) : IQuery<Result<IReadOnlyList<RelatedSetDto>>>;

internal sealed class RelatedRecordsHandler(IServiceProvider services, RecordHandlers records, DynamicRuntime runtime, IPermissionChecker permissions)
    : IHandler<RelatedRecordsQuery, Result<IReadOnlyList<RelatedSetDto>>>
{
    public async Task<Result<IReadOnlyList<RelatedSetDto>>> HandleAsync(RelatedRecordsQuery query, CancellationToken cancellationToken)
    {
        var found = await records.SetAsync(query.Set, DynamicEntitiesPermissions.View, import: false, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error!;
        }

        if (await records.FindAsync(found.Value, query.Id, tracked: false, cancellationToken) is null)
        {
            return RecordHandlers.RecordNotFound;
        }

        var related = new List<RelatedSetDto>();
        foreach (var other in runtime.Current.Sets)
        {
            var current = other.Schema.CurrentVersion;
            var references = other.Definition(current).Properties.Where(p => p.Reference?.Target == found.Value.Schema.Key).ToList();
            if (references.Count == 0 || runtime.Served(other.Schema.Key) is not { Registration.Permission: { } view }
                || !await permissions.IsGrantedAsync(view, cancellationToken) || !await DynamicTenants.AllowsAsync(services, other.Schema, cancellationToken))
            {
                continue;
            }

            var denied = await ODataEntityAccess.DeniedPropertiesAsync(services, other.ClrType, cancellationToken);
            foreach (var property in references)
            {
                if (other.MemberOf(current, property.Name) is { } member && !denied.Contains(member))
                {
                    var count = await (Task<int>)typeof(RelatedRecordsHandler).GetMethod(nameof(CountAsync), BindingFlags.NonPublic | BindingFlags.Static)!
                        .MakeGenericMethod(other.ClrType).Invoke(null, [services, member, query.Id, cancellationToken])!;
                    related.Add(new(other.Schema.EntitySet, property.Name, property.Reference!.BelongsTo, count));
                }
            }
        }

        return related;
    }

    // as the list of the set shows them
    private static async Task<int> CountAsync<T>(IServiceProvider services, string member, Guid id, CancellationToken cancellationToken)
        where T : DynamicRecord =>
        await (await ODataEntityAccess.VisibleAsync<T>(services, cancellationToken)).CountAsync(r => EF.Property<Guid?>(r, member) == id, cancellationToken);
}
