using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Coworkee.Infrastructure.Outbox;
using Coworkee.Infrastructure.Persistence;
using Coworkee.Realtime.Watch;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Workflows.Elsa;

/// <summary>
/// Rows another system writes (sets watched with <c>AddRealtimeWatch</c>) start <c>Entity changed</c> like the app's own entities, for the types an app
/// watches with <c>AddCoworkeeElsa(e =&gt; e.Watch&lt;T&gt;(...))</c>: one outbox message per changed row, the same id on every instance that finds the change.
/// </summary>
internal sealed class ElsaWatchListener(ElsaWorkflowOptions options, IServiceScopeFactory scopes, TimeProvider clock) : IRealtimeWatchListener
{
    private readonly ConcurrentDictionary<Type, bool> _external = new();

    public ValueTask<bool> WantsAsync(Type entityType, CancellationToken cancellationToken) => ValueTask.FromResult(options.Watched.ContainsKey(entityType) && IsExternal(entityType));

    public async Task ChangedAsync(Type entityType, IReadOnlyList<RealtimeWatchChange> changes, CancellationToken cancellationToken)
    {
        if (!options.Watched.TryGetValue(entityType, out var name) || !IsExternal(entityType))
        {
            return;
        }

        // ponytail: Elsa's entity triggers carry Guid ids; rows with other keys are left out until a workflow needs them
        var messages = changes.Where(c => Guid.TryParse(c.Id, out _)).Select(change => new OutboxMessage
        {
            Id = change.ChangedAt is { } at ? new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"elsa|{name}|{change.Id}|{at.UtcTicks}"))[..16]) : Guid.CreateVersion7(),
            Type = typeof(EntityChanged).AssemblyQualifiedName!,
            Payload = JsonSerializer.Serialize(new EntityChanged(name, Guid.Parse(change.Id), change.Action)),
            OccurredAt = clock.GetUtcNow(),
            TenantId = change.TenantId,
        }).ToList();
        if (messages.Count == 0)
        {
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>();
        var ids = messages.Select(m => m.Id).ToList();
        var written = await db.Set<OutboxMessage>().Where(m => ids.Contains(m.Id)).Select(m => m.Id).ToListAsync(cancellationToken);
        foreach (var message in messages.Where(m => !written.Contains(m.Id)))
        {
            // one by one: another instance may write the same change meanwhile
            try
            {
                db.Add(message);
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                db.ChangeTracker.Clear();
            }
        }
    }

    // a type of the app's own context starts Entity changed from its saves (ElsaChangeSink): a watch on it too would start every workflow twice
    private bool IsExternal(Type entityType) => _external.GetOrAdd(entityType, type =>
    {
        using var scope = scopes.CreateScope();
        return scope.ServiceProvider.GetRequiredService<CoworkeeDbContext>().Model.FindEntityType(type) is null;
    });
}
