using System.Reflection;
using System.Text.Json;
using Coworkee.Application.Authorization;
using Coworkee.Application.Messaging;
using Coworkee.BackgroundJobs;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.DynamicEntities.Schemas;
using Coworkee.DynamicEntities.Consumers;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Coworkee.DynamicEntities.Records;

internal sealed partial class RaiseHandlers(
    IServiceProvider services, RecordHandlers records, DynamicRuntime runtime, CoworkeeDbContext db, IPermissionChecker permissions, ICurrentUser user, IBackgroundJobs jobs,
    TimeProvider clock, ILogger<RaiseHandlers> logger)
    : IHandler<PreviewRaiseQuery, Result<RaisePreviewDto>>,
      IHandler<RaiseRecordVersionCommand, Result<Guid>>
{
    public const string VersionInvalidCode = "dynamic.version_invalid";

    public const string VersionCurrentCode = "dynamic.version_current";

    public const string RaisedWithOwnerCode = "dynamic.raised_with_owner";

    public async Task<Result<RaisePreviewDto>> HandleAsync(PreviewRaiseQuery query, CancellationToken cancellationToken)
    {
        var found = await RaisableAsync(query.Set, query.Id, query.ToVersion, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error!;
        }

        var (set, record, from, to) = found.Value;
        // by the property, not by its name: a renamed one neither appears nor disappears. Nothing of what the user may not read is named
        var (old, next) = (set.Definition(from).Properties, set.Definition(to).Properties);
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in old.Concat(next).Where(p => p.ReadPermission is { Length: > 0 }))
        {
            if (!await permissions.IsGrantedAsync(property.ReadPermission!, cancellationToken))
            {
                hidden.Add(property.Name);
            }
        }

        // the sets the user may see, the records as the list shows them; the others are raised as well and not named (the owner's Edit covers what belongs to it)
        var children = new List<RaiseChildDto>();
        var pins = OwnerRules.Pins(record.ChildVersions);
        foreach (var child in OwnerRules.Children(runtime.Current, set.Schema.Key))
        {
            if (runtime.Served(child.Schema.Key) is not { Registration.Permission: { } view } || !await permissions.IsGrantedAsync(view, cancellationToken)
                || !await DynamicTenants.AllowsAsync(services, child.Schema, cancellationToken))
            {
                continue;
            }

            // ponytail: the records directly under this one are counted; those under them are raised as well and not listed
            var (count, lowest) = await (Task<(int, int?)>)typeof(RaiseHandlers).GetMethod(nameof(UnderAsync), BindingFlags.NonPublic | BindingFlags.Static)!
                .MakeGenericMethod(child.ClrType).Invoke(null, [services, record.Id, cancellationToken])!;
            var current = child.Schema.CurrentVersion;
            children.Add(new(child.Schema.EntitySet, lowest ?? pins.GetValueOrDefault(child.Schema.Key, current), current, count));
        }

        return new RaisePreviewDto(
            from, to,
            [.. next.Where(p => old.All(o => o.Id != p.Id) && !hidden.Contains(p.Name)).Select(p => p.Name)],
            [.. old.Where(p => next.All(n => n.Id != p.Id) && !hidden.Contains(p.Name)).Select(p => p.Name)],
            [.. next.Where(p => p.Formula is not null && old.FirstOrDefault(o => o.Id == p.Id)?.Formula is null && !hidden.Contains(p.Name)).Select(p => p.Name)],
            [.. RaiseJob.Problems(set, record, to).Where(p => p.Name is null || !hidden.Contains(p.Name))],
            children);
    }

    public async Task<Result<Guid>> HandleAsync(RaiseRecordVersionCommand command, CancellationToken cancellationToken)
    {
        var found = await RaisableAsync(command.Set, command.Id, command.ToVersion, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error!;
        }

        var (set, record, from, to) = found.Value;
        var job = new DynamicSchemaJob
        {
            Kind = DynamicSchemaJobKind.Raise,
            SchemaKey = set.Schema.Key,
            Args = JsonSerializer.Serialize(new RaiseJobArgs(record.Id, from, to)),
            UserId = user.UserId ?? Guid.Empty,
            TenantId = user.TenantId,
            CreatedAt = clock.GetUtcNow(),
        };
        db.Add(job);
        // saved here and not by the pipeline: the job reads its row, so the row is there before the queue has the job
        await db.SaveChangesAsync(cancellationToken);
        try
        {
            jobs.Enqueue<DynamicSchemaJobRunner, Guid>(job.Id);
        }
        catch (Exception exception)
        {
            // the row stays queued and the sweep (DynamicSchemaJobSweep) queues it again
            LogNotQueued(exception, job.Id);
        }

        return job.Id;
    }

    /// <summary>The record with the version it has and the one it gets, when the user may edit it and there is something to raise.</summary>
    private async Task<Result<(DynamicSetModel Set, DynamicRecord Record, int From, int To)>> RaisableAsync(string name, Guid id, int? toVersion, CancellationToken cancellationToken)
    {
        var found = await records.SetAsync(name, DynamicEntitiesPermissions.Edit, import: false, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error!;
        }

        var set = found.Value;
        if (await records.FindAsync(set, id, tracked: false, cancellationToken) is not { } record)
        {
            return RecordHandlers.RecordNotFound;
        }

        var (from, to) = (RecordHandlers.Version(set, record), toVersion ?? set.Schema.CurrentVersion);
        if (to < from || !set.Definitions.ContainsKey(to))
        {
            return new Error(VersionInvalidCode, "The schema has no such version after the one the record has.", ErrorKind.Validation);
        }

        if (record.OwnerId is not null)
        {
            return Error.Conflict(RaisedWithOwnerCode, "A record that belongs to another one is raised with the record it belongs to.");
        }

        // the same version, and the record and everything under it are as a raise would leave them: nothing to do
        return from == to && !await RaiseJob.BehindAsync(services, runtime.Current, set, record.Id, Math.Max(from, set.Schema.CurrentVersion), record.ChildVersions, cancellationToken)
            ? Error.Conflict(VersionCurrentCode, "The record has the newest version already.")
            : (set, record, from, to);
    }

    // as the list of the set shows them, with the lowest version among them (a version 0, the current one, is left out)
    private static async Task<(int, int?)> UnderAsync<T>(IServiceProvider services, Guid owner, CancellationToken cancellationToken)
        where T : DynamicRecord
    {
        var rows = (await ODataEntityAccess.VisibleAsync<T>(services, cancellationToken)).Where(r => r.OwnerId == owner);
        return (await rows.CountAsync(cancellationToken), await rows.Where(r => r.SchemaVersion > 0).MinAsync(r => (int?)r.SchemaVersion, cancellationToken));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The job {JobId} on the records of a schema could not be queued; it is queued again later.")]
    private partial void LogNotQueued(Exception exception, Guid jobId);
}
