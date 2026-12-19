using System.Text.Json;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.AspNetCore.Http;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.DynamicEntities.Consumers;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Coworkee.DynamicEntities.Schemas;

/// <summary>
/// The published schemas as a client needs them to list and edit their records: those that are entity sets, whose records the user may see and
/// that the user's tenant has (R16). A property whose read permission the user lacks is left out of every version, and so is its column.
/// </summary>
[NoPermissionRequired("Every signed-in user gets the schemas whose records they may see: the handler asks for View of each schema, or of the schema it takes its permissions from.")]
public sealed record ListSchemaDescriptionsQuery : IQuery<Result<IReadOnlyList<DynamicSchemaDescriptionDto>>>;

internal sealed class ListSchemaDescriptionsHandler(IServiceProvider services, DynamicRuntime runtime, IPermissionChecker permissions, CoworkeeDbContext db)
    : IHandler<ListSchemaDescriptionsQuery, Result<IReadOnlyList<DynamicSchemaDescriptionDto>>>
{
    public async Task<Result<IReadOnlyList<DynamicSchemaDescriptionDto>>> HandleAsync(ListSchemaDescriptionsQuery query, CancellationToken cancellationToken)
    {
        var snapshot = runtime.Current;
        var descriptions = new List<DynamicSchemaDescriptionDto>();
        foreach (var set in snapshot.Sets)
        {
            if (runtime.Served(set.Schema.Key) is not { Registration.Permission: { } view }
                || !await permissions.IsGrantedAsync(view, cancellationToken)
                || !await DynamicTenants.AllowsAsync(services, set.Schema, cancellationToken))
            {
                continue;
            }

            // the set is registered with the view permission of the schema that holds its permissions
            var holder = snapshot.Sets.FirstOrDefault(s => DynamicEntitiesPermissions.View(s.Schema.Key) == view)?.Schema.Key ?? set.Schema.Key;
            // hidden members (columns no version uses, navigations to what is no set) and those whose read permission the user lacks
            var denied = await ODataEntityAccess.DeniedPropertiesAsync(services, set.ClrType, cancellationToken);
            // and by the permission itself: a property without a member (files) is in no list of members
            var lacking = new HashSet<string>(StringComparer.Ordinal);
            foreach (var permission in set.Definitions.Values.SelectMany(d => d.Properties).Select(p => p.ReadPermission).OfType<string>().Where(p => p.Length > 0).Distinct(StringComparer.Ordinal))
            {
                if (!await permissions.IsGrantedAsync(permission, cancellationToken))
                {
                    lacking.Add(permission);
                }
            }

            descriptions.Add(Describe(set, holder, denied, lacking));
        }

        // the value lists the properties the user got name, with their values (ponytail: every value of every list; by list on demand when lists hold thousands)
        var named = descriptions.SelectMany(d => d.Versions).SelectMany(v => v.Definition.Properties).Select(p => p.ValueList).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var lists = named.Count == 0 ? [] : await ValueListDescriptionsAsync(db, named, cancellationToken);

        // who refers to a schema, among what the user got: the sets and properties of the list itself
        return descriptions.ConvertAll(schema => schema with
        {
            ValueLists = [.. lists.Where(l => schema.Versions.Any(v => v.Definition.Properties.Any(p => p.ValueList == l.Key)))],
            ReferredBy =
            [
                .. descriptions.SelectMany(other => other.Versions.Where(v => v.Number == other.CurrentVersion).SelectMany(v => v.Definition.Properties)
                    .Where(p => p.Reference?.Target == schema.Key).Select(p => new DynamicReferrerDto(other.EntitySet, p.Name, p.Reference!.BelongsTo))),
            ],
        });
    }

    internal static async Task<List<DynamicValueListDescriptionDto>> ValueListDescriptionsAsync(CoworkeeDbContext db, IReadOnlySet<string> keys, CancellationToken cancellationToken)
    {
        var lists = await db.Set<DynamicValueList>().AsNoTracking().Where(l => keys.Contains(l.Key)).ToListAsync(cancellationToken);
        var ids = lists.Select(l => l.Id).ToList();
        var values = (await db.Set<DynamicListValue>().AsNoTracking().Where(v => ids.Contains(v.ListId)).OrderBy(v => v.Order).ThenBy(v => v.Label).ToListAsync(cancellationToken))
            .ToLookup(v => v.ListId);
        return lists.ConvertAll(l => new DynamicValueListDescriptionDto(l.Key, Json<Dictionary<string, string>>(l.Titles) ?? [],
            [.. values[l.Id].Select(v => new DynamicListValueDescriptionDto(v.Id, v.Label, Json<Dictionary<string, string>>(v.Titles) ?? [], v.ValidFrom, v.ValidTo))]));
    }

    internal static DynamicSchemaDescriptionDto Describe(DynamicSetModel set, string holder, IReadOnlySet<string> denied, IReadOnlySet<string> lacking)
    {
        var schema = set.Schema;
        var versions = new List<DynamicSchemaVersionDescriptionDto>();
        foreach (var version in set.Versions.OrderBy(v => v.Number))
        {
            var definition = set.Definition(version.Number);
            var members = new Dictionary<Guid, string>();
            var properties = new List<DynamicPropertyDefinition>();
            foreach (var property in definition.Properties)
            {
                var member = set.MemberOf(version.Number, property.Name);
                if ((member is not null && denied.Contains(member)) || (property.ReadPermission is { } read && lacking.Contains(read)))
                {
                    continue;
                }

                properties.Add(property);
                if (member is not null)
                {
                    members[property.Id] = member;
                }
            }

            versions.Add(new(version.Number, definition with { Properties = properties }, members));
        }

        var shown = versions.SelectMany(v => v.Definition.Properties).Select(p => p.ColumnId).ToHashSet();
        return new(
            schema.Key, schema.EntitySet, Json<Dictionary<string, string>>(schema.Titles) ?? [], schema.Icon, schema.DisplayTemplate, schema.GroupingStyle,
            new(DynamicEntitiesPermissions.View(holder), DynamicEntitiesPermissions.Create(holder), DynamicEntitiesPermissions.Edit(holder),
                DynamicEntitiesPermissions.Delete(holder), DynamicEntitiesPermissions.Import(holder), DynamicEntitiesPermissions.Export(holder)),
            schema.Documents, schema.LocalCopies, schema.History, Json<JsonElement?>(schema.ListDefaults), schema.CurrentVersion, versions,
            [.. set.Columns.Where(c => shown.Contains(c.Id))]);
    }

    private static T? Json<T>(string? text)
    {
        try
        {
            return text is null ? default : JsonSerializer.Deserialize<T>(text, DynamicDefinitionJson.Options);
        }
        catch (JsonException)
        {
            return default;
        }
    }
}

internal static class DescriptionEndpoints
{
    /// <summary><c>GET /api/v1/dynamic/schemas</c>, for any signed-in user. The literal route wins over <c>/api/v1/dynamic/{set}</c>, which has no GET.</summary>
    public static void Map(WebApplication app) =>
        app.MapCoworkeeApi("/api/v1/dynamic/schemas").WithTags("Dynamic entities").RequireAuthorization()
            .MapGet("/", (IDispatcher d, CancellationToken ct) => d.SendAsync(new ListSchemaDescriptionsQuery(), ct).ToHttpResult());
}
