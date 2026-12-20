using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Auditing;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.DynamicEntities.Records;

/// <param name="From">The version the record had when the job was started: what the audit entry says, also when the job runs again.</param>
internal sealed record RaiseJobArgs(Guid RecordId, int From, int To);

/// <summary>
/// The work of a <see cref="DynamicSchemaJobKind.Raise"/> job (run by <see cref="Schemas.DynamicSchemaJobRunner"/>, which the sweep queues again
/// for a job nobody runs): the record gets the new version and pins the current versions of what belongs to it, and every record under it, at
/// every level, gets the version of its schema. A record its new version refuses stays as it is, with everything under it. Bulk work: one
/// statement per record past the change tracker (the concurrency token is raised, a record someone has open is a conflict for them), one
/// audit entry for the job and one message per set. It can run again: a record that has its version already is only counted.
/// </summary>
internal sealed class RaiseJob(IServiceProvider services, DynamicRuntime runtime, CoworkeeDbContext db, TimeProvider clock)
{
    internal const int BatchSize = 200;

    public const string Reason = "Version raised";

    /// <returns>The keys of the schemas whose records changed.</returns>
    public async Task<IReadOnlyCollection<string>> RunAsync(DynamicSchemaJob job, CancellationToken cancellationToken)
    {
        var args = JsonSerializer.Deserialize<RaiseJobArgs>(job.Args ?? "null") ?? throw new InvalidOperationException("A raise job names its record.");
        var changed = new HashSet<string>(StringComparer.Ordinal);
        (job.Processed, job.Failed) = (0, 0);
        if (runtime.Current.ByKey(job.SchemaKey) is { } set && job.TenantId is { } tenant)
        {
            await RaiseAsync(set, tenant, args.RecordId, args.To, job, changed, cancellationToken);
        }

        job.Total = job.Processed + job.Failed;
        if (changed.Count > 0)
        {
            db.Add(new AuditEntry
            {
                TenantId = job.TenantId,
                EntityType = job.SchemaKey,
                EntityId = args.RecordId.ToString(),
                Action = AuditAction.Updated,
                ActorId = job.UserId == Guid.Empty ? null : job.UserId,
                OccurredAt = clock.GetUtcNow(),
                Reason = Reason,
                Changes =
                [
                    new AuditChange { Property = nameof(DynamicRecord.SchemaVersion), OldValue = Text(args.From), NewValue = Text(args.To) },
                    new AuditChange { Property = "RaisedRecords", NewValue = Text(job.Processed) },
                    new AuditChange { Property = "NotRaisedRecords", NewValue = Text(job.Failed) },
                ],
            });
        }

        return changed;
    }

    /// <summary>
    /// What <paramref name="version"/> refuses of the record as it is: its values by the names of that version, checked like a new record. A value
    /// in a property a formula computes in that version is no problem: it stays as it is (formulas are not computed yet).
    /// </summary>
    internal static IReadOnlyList<DynamicProblemDto> Problems(DynamicSetModel set, DynamicRecord record, int version) =>
        [.. RecordValidation.Check(
            set, version,
            set.Names[version].ToDictionary(n => n.Key, n => set.ClrType.GetProperty(n.Value)!.GetValue(record), StringComparer.OrdinalIgnoreCase),
            creating: true).Errors.Where(e => e.Code != RecordValidation.ReadOnly)];

    /// <summary>
    /// Whether raising the record changes something: it, or a record under it at any level, is on a version before the current one of its schema,
    /// or pins older versions than the current ones. Every record under it counts, also those the user does not see: they are raised with it.
    /// </summary>
    // ponytail: walks every record under the record until one is behind; a stored flag on the owner when trees of many thousand records are opened often
    internal static async Task<bool> BehindAsync(IServiceProvider services, DynamicModelSnapshot snapshot, DynamicSetModel set, Guid id, int version, string? pins, CancellationToken cancellationToken)
    {
        if (version < set.Schema.CurrentVersion || pins != OwnerRules.Pin(snapshot, set.Schema.Key))
        {
            return true;
        }

        foreach (var child in OwnerRules.Children(snapshot, set.Schema.Key))
        {
            foreach (var (owned, ownedVersion, ownedPins) in await Generic<List<(Guid, int, string?)>>(nameof(UnderAsync), child.ClrType, services.DbContextFor(child.ClrType), id, cancellationToken))
            {
                if (await BehindAsync(services, snapshot, child, owned, ownedVersion == 0 ? child.Schema.CurrentVersion : ownedVersion, ownedPins, cancellationToken))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private async Task RaiseAsync(DynamicSetModel set, Guid tenant, Guid id, int to, DynamicSchemaJob job, HashSet<string> changed, CancellationToken cancellationToken)
    {
        var context = services.DbContextFor(set.ClrType);
        var pins = OwnerRules.Pin(runtime.Current, set.Schema.Key);
        for (var attempt = 1; ; attempt++)
        {
            if (await Generic<DynamicRecord?>(nameof(ReadAsync), set.ClrType, context, tenant, id, cancellationToken) is not { } record)
            {
                // deleted since
                return;
            }

            var from = record.SchemaVersion == 0 ? set.Schema.CurrentVersion : record.SchemaVersion;
            if (from < to && (!set.Definitions.ContainsKey(from) || Problems(set, record, to).Count > 0))
            {
                job.Failed++;
                return;
            }

            if (from >= to && record.ChildVersions == pins)
            {
                break;
            }

            // the formulas of the new version, then the display by its names, as a save would render it
            record.SchemaVersion = Math.Max(from, to);
            var computed = new List<(string Member, Type Type, object? Value)>();
            if (from < to)
            {
                var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                var outcome = await services.GetRequiredService<RecordFormulas>().ApplyAsync(set, record.SchemaVersion, record, values, new HashSet<string>(), creating: false, cancellationToken);
                if (outcome.Problems.Count > 0)
                {
                    job.Failed++;
                    return;
                }

                foreach (var name in outcome.Computed)
                {
                    record.SetValue(name, values[name]);
                    var member = set.MemberOf(record.SchemaVersion, name)!;
                    computed.Add((member, set.ClrType.GetProperty(member)!.PropertyType, set.ClrType.GetProperty(member)!.GetValue(record)));
                }
            }

            var display = set.Schema.DisplayTemplate is { Length: > 0 } template
                ? await services.GetRequiredService<RecordHandlers>().DisplayAsync(set, record, record.SchemaVersion, template, cancellationToken)
                : null;
            // only the record as it was read: one saved meanwhile is read and checked again
            if (await Generic<int>(nameof(WriteAsync), set.ClrType, context, id, record.Version, record.SchemaVersion, pins, display, computed, !db.Database.IsNpgsql(), cancellationToken) > 0)
            {
                changed.Add(set.Schema.Key);
                break;
            }

            if (attempt == 3)
            {
                // changed again and again while the job ran: left for the next raise
                job.Failed++;
                return;
            }
        }

        job.Processed++;
        foreach (var child in OwnerRules.Children(runtime.Current, set.Schema.Key))
        {
            Guid? last = null;
            while (true)
            {
                // by the key, as the conversion pages: every record under the owner is passed once whatever changes meanwhile
                var batch = await Generic<List<Guid>>(nameof(OwnedAsync), child.ClrType, services.DbContextFor(child.ClrType), tenant, id, last, cancellationToken);
                foreach (var owned in batch)
                {
                    last = owned;
                    await RaiseAsync(child, tenant, owned, child.Schema.CurrentVersion, job, changed, cancellationToken);
                }

                // the progress its owner follows; also how the job learns that its row is gone
                job.Total = job.Processed + job.Failed;
                await db.SaveChangesAsync(cancellationToken);
                if (batch.Count < BatchSize)
                {
                    break;
                }
            }
        }
    }

    // s.SetProperty(r => r.<member>, value) for a member the type was emitted with
    internal static void SetMember<T>(UpdateSettersBuilder<T> setters, string member, Type type, object? value)
    {
        var row = Expression.Parameter(typeof(T), "r");
        var setter = typeof(UpdateSettersBuilder<T>).GetMethods()
            .Single(m => m.Name == nameof(UpdateSettersBuilder<T>.SetProperty) && m.GetParameters()[1].ParameterType.IsGenericParameter).MakeGenericMethod(type);
        setter.Invoke(setters, [Expression.Lambda(typeof(Func<,>).MakeGenericType(typeof(T), type), Expression.Property(row, member), row), value]);
    }

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static Task<TResult> Generic<TResult>(string method, Type type, params object?[] arguments) =>
        (Task<TResult>)typeof(RaiseJob).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(type).Invoke(null, arguments)!;

    // of the job's tenant whoever runs it, and not deleted
    private static async Task<DynamicRecord?> ReadAsync<T>(DbContext context, Guid tenant, Guid id, CancellationToken cancellationToken)
        where T : DynamicRecord =>
        await context.Set<T>().AsNoTracking().FirstOrDefaultAsync(r => r.Id == id && r.TenantId == tenant, cancellationToken);

    // the context's filters: of the user's tenant, not deleted
    private static async Task<List<(Guid, int, string?)>> UnderAsync<T>(DbContext context, Guid owner, CancellationToken cancellationToken)
        where T : DynamicRecord =>
        [.. (await context.Set<T>().Where(r => r.OwnerId == owner).Select(r => new { r.Id, r.SchemaVersion, r.ChildVersions }).ToListAsync(cancellationToken))
            .Select(r => (r.Id, r.SchemaVersion, r.ChildVersions))];

    private static Task<List<Guid>> OwnedAsync<T>(DbContext context, Guid tenant, Guid owner, Guid? after, CancellationToken cancellationToken)
        where T : DynamicRecord
    {
        var rows = context.Set<T>().Where(r => r.OwnerId == owner && r.TenantId == tenant);
        return (after is { } last ? rows.Where(r => r.Id.CompareTo(last) > 0) : rows).OrderBy(r => r.Id).Select(r => r.Id).Take(BatchSize).ToListAsync(cancellationToken);
    }

    // off PostgreSQL (xmin does it there) the token is raised by hand: the statement goes past the change tracker
    private static Task<int> WriteAsync<T>(
        DbContext context, Guid id, uint token, int version, string? pins, string? display, List<(string Member, Type Type, object? Value)> computed, bool raise,
        CancellationToken cancellationToken)
        where T : DynamicRecord =>
        context.Set<T>().Where(r => r.Id == id && r.Version == token).ExecuteUpdateAsync(
            s =>
            {
                s.SetProperty(r => r.SchemaVersion, version);
                s.SetProperty(r => r.ChildVersions, pins);
                s.SetProperty(r => r.Display, display);
                foreach (var (member, type, value) in computed)
                {
                    SetMember(s, member, type, value);
                }

                if (raise)
                {
                    s.SetProperty(r => r.Version, r => r.Version + 1);
                }
            },
            cancellationToken);
}
