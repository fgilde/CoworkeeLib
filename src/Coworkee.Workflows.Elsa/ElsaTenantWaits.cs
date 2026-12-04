using System.Text.Json;
using Coworkee.Workflows.Elsa.Activities;
using Elsa.Common;
using Elsa.Common.Models;
using Elsa.Workflows;
using Elsa.Workflows.Helpers;
using Elsa.Workflows.Management;
using Elsa.Workflows.Management.Filters;
using Elsa.Workflows.Runtime;
using Elsa.Workflows.Runtime.Filters;
using Elsa.Workflows.Runtime.Tasks;
using Microsoft.Extensions.Logging;

namespace Coworkee.Workflows.Elsa;

/// <summary>
/// Waits of "Workflow state reached" and "Entity changed" created before they were tenant-scoped carry the trigger's stimulus, so any tenant's
/// transition or change resumed them. At every start (idempotent, in batches, on any number of instances) they get the stimulus of their instance's
/// tenant, in the bookmark store and in the instance's state. A wait whose tenant is unknown stays as it is and is logged: it keeps going on with the
/// trigger's stimulus, from any tenant, until it finishes.
/// </summary>
[TaskDependency(typeof(PopulateRegistriesStartupTask))]
internal sealed partial class ElsaTenantWaits(
    IBookmarkStore bookmarks, IWorkflowInstanceStore instances, IStimulusHasher hasher, ILogger<ElsaTenantWaits> logger) : IStartupTask
{
    private const int BatchSize = 100;

    private static readonly string StateReached = ActivityTypeNameHelper.GenerateTypeName<WorkflowStateReached>();
    private static readonly string EntityChanged = ActivityTypeNameHelper.GenerateTypeName<EntityChangedTrigger>();

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var filter = new BookmarkFilter { Names = [StateReached, EntityChanged] };
        for (var offset = 0; ; offset += BatchSize)
        {
            var page = await bookmarks.FindManyAsync(filter, PageArgs.FromRange(offset, BatchSize), cancellationToken);
            var legacy = page.Items.Select(b => (Bookmark: b, Scoped: Scope(b.Name!, b.Payload))).Where(b => b.Scoped is not null).ToList();
            if (legacy.Count > 0)
            {
                await MigrateAsync(legacy, cancellationToken);
            }

            if (page.Items.Count < BatchSize)
            {
                return;
            }
        }
    }

    private async Task MigrateAsync(List<(global::Elsa.Workflows.Runtime.Entities.StoredBookmark Bookmark, Func<Guid, object>? Scoped)> legacy, CancellationToken cancellationToken)
    {
        var owners = (await instances.FindManyAsync(new WorkflowInstanceFilter { Ids = [.. legacy.Select(b => b.Bookmark.WorkflowInstanceId).Distinct()] }, cancellationToken))
            .ToDictionary(i => i.Id);
        foreach (var (bookmark, scoped) in legacy)
        {
            var owner = owners.GetValueOrDefault(bookmark.WorkflowInstanceId);
            var tenantId = owner is null ? null
                : ElsaValues.Identity(owner.WorkflowState.Properties, ElsaInputs.TenantId)
                  ?? (owner.WorkflowState.Input.TryGetValue(ElsaInputs.TenantId, out var input) && Guid.TryParse(input?.ToString(), out var id) ? id : null);
            if (owner is null || tenantId is null)
            {
                LogUnknownTenant(bookmark.Id, bookmark.WorkflowInstanceId);
                continue;
            }

            var payload = scoped!(tenantId.Value);
            var hash = hasher.Hash(bookmark.Name!, payload);
            foreach (var kept in owner.WorkflowState.Bookmarks.Where(b => b.Id == bookmark.Id))
            {
                (kept.Payload, kept.Hash) = (payload, hash);
            }

            (bookmark.Payload, bookmark.Hash) = (payload, hash);
            await instances.SaveAsync(owner, cancellationToken);
            await bookmarks.SaveAsync(bookmark, cancellationToken);
        }
    }

    /// <summary>The tenant-scoped payload of a wait from before, or null for one that is scoped already.</summary>
    internal static Func<Guid, object>? Scope(string name, object? payload)
    {
        if (payload is TenantStateStimulus or TenantEntityChangeStimulus || Read(payload) is not { } json || Has(json, "TenantId"))
        {
            return null;
        }

        var entityType = Text(json, "EntityType");
        return entityType is null ? null
            : name == StateReached && Text(json, "State") is { } state ? tenant => new TenantStateStimulus(entityType, state, tenant)
            : name == EntityChanged && Text(json, "Action") is { } action ? tenant => new TenantEntityChangeStimulus(entityType, action, tenant)
            : null;
    }

    // Elsa's serializer may write the names in camel case
    private static bool Has(JsonElement json, string name) => json.EnumerateObject().Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

    private static string? Text(JsonElement json, string name) =>
        json.EnumerateObject().Where(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String)
            .Select(p => p.Value.GetString()).FirstOrDefault();

    // the store hands the payload back typed or as JSON, depending on how it was saved
    private static JsonElement? Read(object? payload) => payload switch
    {
        null => null,
        JsonElement element => element.ValueKind == JsonValueKind.Object ? element : null,
        _ => JsonSerializer.SerializeToElement(payload, payload.GetType()),
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Elsa wait {BookmarkId} of the instance {InstanceId} has no known tenant: it stays as it was and goes on with a transition or change of any tenant until it finishes")]
    private partial void LogUnknownTenant(string bookmarkId, string instanceId);
}
