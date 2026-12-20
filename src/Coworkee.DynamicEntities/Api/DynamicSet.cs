using System.Linq.Dynamic.Core;
using System.Reflection;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Records;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.DynamicEntities.Schemas;
using Coworkee.OData;
using Microsoft.EntityFrameworkCore;

namespace Coworkee.DynamicEntities.Api;

/// <summary>The developer API: lookups through <see cref="DynamicRuntime"/> and <see cref="RecordHandlers"/>, writes through the record commands.</summary>
internal sealed class DynamicEntities(IServiceProvider services, DynamicRuntime runtime, RecordHandlers records, IDispatcher dispatcher) : IDynamicEntities
{
    internal IServiceProvider Services => services;

    internal DynamicRuntime Runtime => runtime;

    public IDynamicSet Set(string name) => new DynamicSet(this, name);

    public IDynamicSet<T> Set<T>(string name)
        where T : class => new TypedDynamicSet<T>(new DynamicSet(this, name));

    public DynamicSchemaDescriptionDto? Schema(string keyOrSet)
    {
        var snapshot = runtime.Current;
        if (snapshot.Find(keyOrSet) is not { } set || runtime.Served(set.Schema.Key) is not { Registration.Permission: { } view })
        {
            return null;
        }

        var holder = snapshot.Sets.FirstOrDefault(s => DynamicEntitiesPermissions.View(s.Schema.Key) == view)?.Schema.Key ?? set.Schema.Key;
        return ListSchemaDescriptionsHandler.Describe(set, holder, new HashSet<string>(), new HashSet<string>());
    }

    /// <summary>The set with the user's permission <paramref name="permission"/> on it, on the stored generation.</summary>
    internal async Task<DynamicSetModel> SetAsync(string name, Func<string, string> permission, CancellationToken cancellationToken)
    {
        await runtime.EnsureCurrentAsync(cancellationToken);
        var found = await records.SetAsync(name, permission, import: false, cancellationToken);
        return found.IsSuccess ? found.Value : throw new DynamicRecordException([found.Error!]);
    }

    internal Task<DynamicRecord?> FindAsync(DynamicSetModel set, Guid id, CancellationToken cancellationToken) => records.FindAsync(set, id, tracked: false, cancellationToken);

    internal async Task<T> SendAsync<T>(IRequest<T> request, CancellationToken cancellationToken)
        where T : Result
    {
        var result = await dispatcher.SendAsync(request, cancellationToken);
        return result.IsSuccess ? result : throw new DynamicRecordException([result.Error!]);
    }
}

internal sealed class DynamicSet(DynamicEntities owner, string name) : IDynamicSet
{
    public string Name => name;

    internal DynamicEntities Owner => owner;

    public async Task<IDynamicRecord?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        await owner.FindAsync(await owner.SetAsync(name, DynamicEntitiesPermissions.View, cancellationToken), id, cancellationToken);

    public async Task<Guid> CreateAsync(object values, CancellationToken cancellationToken = default)
    {
        await owner.Runtime.EnsureCurrentAsync(cancellationToken);
        var schema = owner.Schema(name) ?? throw new DynamicRecordException([RecordHandlers.SetNotFound]);
        var json = DynamicRecords.From(schema, values).ToDictionary(v => v.Key, v => RecordValues.Write(v.Value), StringComparer.Ordinal);
        return (await owner.SendAsync(new CreateDynamicRecordCommand(name, json), cancellationToken)).Value;
    }

    public async Task UpdateAsync(Guid id, Action<IDynamicRecord> change, CancellationToken cancellationToken = default)
    {
        var record = (DynamicRecord?)await FindAsync(id, cancellationToken) ?? throw new DynamicRecordException([RecordHandlers.RecordNotFound]);
        var before = ((IDynamicRecord)record).Values;
        change(record);
        // only what changed: a value the user may not write is refused only when it is written
        var changed = ((IDynamicRecord)record).Values.Where(v => !Equals(before.GetValueOrDefault(v.Key), v.Value))
            .ToDictionary(v => v.Key, v => RecordValues.Write(v.Value), StringComparer.Ordinal);
        if (changed.Count > 0)
        {
            await owner.SendAsync(new UpdateDynamicRecordCommand(name, id, changed, record.Version), cancellationToken);
        }
    }

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) => owner.SendAsync(new DeleteDynamicRecordCommand(name, id), cancellationToken);

    public IDynamicQuery Query() => new DynamicQuery(this, []);

    /// <summary>The rows of the set the user may see (View on the set, tenant, the schema's tenants, data filters), not tracked.</summary>
    internal async Task<(DynamicSetModel Set, IQueryable Rows)> VisibleAsync(CancellationToken cancellationToken)
    {
        var set = await owner.SetAsync(name, DynamicEntitiesPermissions.View, cancellationToken);
        var visible = typeof(DynamicSet).GetMethod(nameof(Visible), BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(set.ClrType);
        return (set, await (Task<IQueryable>)visible.Invoke(null, [owner.Services, cancellationToken])!);
    }

    private static async Task<IQueryable> Visible<TRecord>(IServiceProvider services, CancellationToken cancellationToken)
        where TRecord : class => await ODataEntityAccess.VisibleAsync<TRecord>(services, cancellationToken);
}

/// <summary>Immutable: every call gives a query of its own, so a query can be the start of several.</summary>
internal sealed class DynamicQuery(DynamicSet set, IReadOnlyList<Func<IQueryable, IQueryable>> steps) : IDynamicQuery
{
    public IDynamicQuery Where(string predicate, params object?[] args) => Then(q => q.Where(predicate, args!));

    public IDynamicQuery OrderBy(string ordering) => Then(q => q.OrderBy(ordering));

    public IDynamicQuery Take(int count) => Then(q => q.Take(count));

    public async Task<IReadOnlyList<IDynamicRecord>> ToListAsync(CancellationToken cancellationToken = default) =>
        (IReadOnlyList<IDynamicRecord>)await RunAsync(count: false, cancellationToken);

    public async Task<int> CountAsync(CancellationToken cancellationToken = default) => (int)await RunAsync(count: true, cancellationToken);

    private DynamicQuery Then(Func<IQueryable, IQueryable> step) => new(set, [.. steps, step]);

    private async Task<object> RunAsync(bool count, CancellationToken cancellationToken)
    {
        var (model, rows) = await set.VisibleAsync(cancellationToken);
        var query = steps.Aggregate(rows, (q, step) => step(q));
        var run = typeof(DynamicQuery).GetMethod(nameof(Run), BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(model.ClrType);
        return await (Task<object>)run.Invoke(null, [query, count, cancellationToken])!;
    }

    private static async Task<object> Run<TRecord>(IQueryable query, bool count, CancellationToken cancellationToken)
        where TRecord : DynamicRecord
    {
        var typed = (IQueryable<TRecord>)query;
        return count ? await typed.CountAsync(cancellationToken) : (IReadOnlyList<IDynamicRecord>)[.. await typed.ToListAsync(cancellationToken)];
    }
}
