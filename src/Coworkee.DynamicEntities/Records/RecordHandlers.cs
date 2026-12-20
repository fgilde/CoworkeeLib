using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Coworkee.Application.Authorization;
using Coworkee.Application.Groups;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.Core.Security;
using Coworkee.Domain;
using Coworkee.DynamicEntities.Api;
using Coworkee.DynamicEntities.Consumers;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Coworkee.OData.DataFilters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.DynamicEntities.Records;

/// <summary>
/// The records of a set through commands: a new record is of the schema's current version, a change follows the names and the rules of the version
/// the record has. The handlers only change the tracked record; the pipeline saves it, so audit trail, realtime, webhooks and history follow as
/// for a compiled entity. A record is read and found as the set's list shows it (tenant, the limits of the schema, data filters).
/// </summary>
internal sealed class RecordHandlers(
    IServiceProvider services, DynamicRuntime runtime, IPermissionChecker permissions, ICurrentUser user, ODataEntityRegistry registry, RecordFormulas formulas)
    : IHandler<CreateDynamicRecordCommand, Result<Guid>>,
      IHandler<UpdateDynamicRecordCommand, Result>,
      IHandler<DeleteDynamicRecordCommand, Result>,
      IHandler<GetDynamicRecordQuery, Result<DynamicRecordDto>>,
      IHandler<ComputeDynamicRecordQuery, Result<DynamicComputeDto>>
{
    public const string SetNotFoundCode = "dynamic.set_not_found";

    public const string RecordNotFoundCode = "dynamic.record_not_found";

    internal static readonly Error SetNotFound = Error.NotFound(SetNotFoundCode, "There is no such entity set.");

    internal static readonly Error RecordNotFound = Error.NotFound(RecordNotFoundCode, "There is no such record.");

    public async Task<Result<Guid>> HandleAsync(CreateDynamicRecordCommand command, CancellationToken cancellationToken)
    {
        var found = await SetAsync(command.Set, DynamicEntitiesPermissions.Create, command.Import, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error!;
        }

        var set = found.Value;
        if (user.TenantId is not { } tenant)
        {
            // a record is one of a tenant
            return Forbidden(DynamicEntitiesPermissions.Create(set.Schema.Key));
        }

        var record = (DynamicRecord)Activator.CreateInstance(set.ClrType)!;
        (record.TenantId, record.SchemaVersion) = (tenant, set.Schema.CurrentVersion);
        var values = Named(command.Values);
        var belongs = OwnerRules.Belongs(set.Definition(record.SchemaVersion));
        if (command.OwnerId is { } owner)
        {
            if (belongs is null)
            {
                return RecordValidation.ToError([RecordValidation.Problem(RecordValidation.UnknownProperty, nameof(DynamicRecord.OwnerId))]);
            }

            values.TryAdd(belongs.Name, RecordValues.Write(owner));
        }

        // a record under another one has the version its owner pinned; whether the user may name that owner is asked with the values
        if (belongs is not null && values.TryGetValue(belongs.Name, out var named) && named.ValueKind == JsonValueKind.String && named.TryGetGuid(out var ownerId)
            && runtime.Current.ByKey(belongs.Reference!.Target) is { } owners
            && await Generic<object?>(nameof(ReferredAsync), owners.ClrType, services.DbContextFor(owners.ClrType), ownerId, cancellationToken) is DynamicRecord above)
        {
            record.SchemaVersion = OwnerRules.VersionUnder(above, set);
        }

        record.ChildVersions = OwnerRules.Pin(runtime.Current, set.Schema.Key);

        if (await WriteAsync(set, record, values, creating: true, cancellationToken) is { } refused)
        {
            return refused;
        }

        services.DbContextFor(set.ClrType).Add(record);
        await FollowAsync(set, record, deleted: false, cancellationToken);
        return record.Id;
    }

    public async Task<Result> HandleAsync(UpdateDynamicRecordCommand command, CancellationToken cancellationToken)
    {
        var found = await SetAsync(command.Set, DynamicEntitiesPermissions.Edit, command.Import, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error!;
        }

        if (await FindAsync(found.Value, command.Id, tracked: true, cancellationToken) is not { } record)
        {
            return RecordNotFound;
        }

        // a change between this read and the save is refused by the save itself: the token is the row's concurrency token
        if (command.ConcurrencyToken is { } token && token != record.Version)
        {
            return Error.Conflict(Schemas.SchemaStore.ConflictCode, "The record was changed by someone else meanwhile. Load it again.");
        }

        if (await WriteAsync(found.Value, record, Named(command.Values), creating: false, cancellationToken) is { } refused)
        {
            return refused;
        }

        await FollowAsync(found.Value, record, deleted: false, cancellationToken);
        return Result.Success();
    }

    public async Task<Result> HandleAsync(DeleteDynamicRecordCommand command, CancellationToken cancellationToken)
    {
        var found = await SetAsync(command.Set, DynamicEntitiesPermissions.Delete, import: false, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error!;
        }

        if (await FindAsync(found.Value, command.Id, tracked: true, cancellationToken) is not { } record)
        {
            return RecordNotFound;
        }

        // the record is ISoftDelete: the save keeps the row. What belongs to it leaves with it, in the same save
        await RemoveOwnedAsync(found.Value, record.Id, cancellationToken);
        services.DbContextFor(found.Value.ClrType).Remove(record);
        await FollowAsync(found.Value, record, deleted: true, cancellationToken);
        return Result.Success();
    }

    /// <summary>
    /// The values the formulas of a record give with the values sent, without saving anything: what the edit dialog shows while someone types.
    /// The permission is the one the save needs (Create, or Edit of a stored record).
    /// </summary>
    public async Task<Result<DynamicComputeDto>> HandleAsync(ComputeDynamicRecordQuery query, CancellationToken cancellationToken)
    {
        var request = query.Request;
        var found = await SetAsync(query.Set, request.Id is null ? DynamicEntitiesPermissions.Create : DynamicEntitiesPermissions.Edit, import: false, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error!;
        }

        var set = found.Value;
        var values = Named(request.Values);
        DynamicRecord record;
        if (request.Id is { } id)
        {
            if (await FindAsync(set, id, tracked: false, cancellationToken) is not { } stored)
            {
                return RecordNotFound;
            }

            record = stored;
        }
        else
        {
            record = (DynamicRecord)Activator.CreateInstance(set.ClrType)!;
            (record.TenantId, record.SchemaVersion) = (user.TenantId ?? Guid.Empty, set.Schema.CurrentVersion);
            if (request.OwnerId is { } owner && OwnerRules.Belongs(set.Definition(record.SchemaVersion)) is { } belongs)
            {
                values.TryAdd(belongs.Name, RecordValues.Write(owner));
            }
        }

        var prepared = await PrepareAsync(set, record, values, creating: request.Id is null, cancellationToken);
        // what the reader may not read of a stored record they may not read here either: a computed value can tell what it is computed from
        var denied = await ODataEntityAccess.DeniedPropertiesAsync(services, set.ClrType, cancellationToken);
        bool Readable(string name) => set.MemberOf(prepared.Version, name) is { } member && !denied.Contains(member);
        return new DynamicComputeDto(
            prepared.Outcome.Computed.Where(Readable).ToDictionary(name => name, name => RecordValues.Write(prepared.Values.GetValueOrDefault(name)), StringComparer.Ordinal),
            prepared.Outcome.Months.Where(m => Readable(m.Key)).ToDictionary(m => m.Key, m => m.Value, StringComparer.OrdinalIgnoreCase),
            [.. prepared.Errors.Where(e => e.Name is not { } name || set.MemberOf(prepared.Version, name) is null || Readable(name))]);
    }

    // what the formulas of other records give after this change, with their displays; never a reason to refuse it
    private async Task FollowAsync(DynamicSetModel set, DynamicRecord record, bool deleted, CancellationToken cancellationToken)
    {
        foreach (var (model, other) in (await formulas.FollowAsync(set, record, deleted, cancellationToken)).Where(c => c.Set.Schema.DisplayTemplate is { Length: > 0 }))
        {
            other.Display = await DisplayAsync(model, other, Version(model, other), model.Schema.DisplayTemplate!, cancellationToken);
        }
    }

    // ponytail: every record under the owner is loaded and deleted by itself (an audit entry and a message each, as for any delete); a job like
    // the raise when an owner has tens of thousands of records under it
    private async Task RemoveOwnedAsync(DynamicSetModel set, Guid id, CancellationToken cancellationToken)
    {
        foreach (var child in OwnerRules.Children(runtime.Current, set.Schema.Key))
        {
            var db = services.DbContextFor(child.ClrType);
            foreach (var owned in await Generic<List<DynamicRecord>>(nameof(OwnedAsync), child.ClrType, db, id, cancellationToken))
            {
                await RemoveOwnedAsync(child, owned.Id, cancellationToken);
                db.Remove(owned);
            }
        }
    }

    // of the tenant and not deleted (the filters of the context), whatever the user sees of them: nothing stays behind without its owner
    private static async Task<List<DynamicRecord>> OwnedAsync<T>(DbContext db, Guid owner, CancellationToken cancellationToken)
        where T : DynamicRecord =>
        [.. await db.Set<T>().AsTracking().Where(r => r.OwnerId == owner).ToListAsync(cancellationToken)];

    public async Task<Result<DynamicRecordDto>> HandleAsync(GetDynamicRecordQuery query, CancellationToken cancellationToken)
    {
        var found = await SetAsync(query.Set, DynamicEntitiesPermissions.View, import: false, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error!;
        }

        var set = found.Value;
        if (await FindAsync(set, query.Id, tracked: false, cancellationToken) is not { } record)
        {
            return RecordNotFound;
        }

        var version = Version(set, record);
        // by the member behind each name: a column has the read permission of its property
        var denied = await ODataEntityAccess.DeniedPropertiesAsync(services, set.ClrType, cancellationToken);
        bool Readable(string? name) => name is not null && set.MemberOf(version, name) is { } member && !denied.Contains(member);
        var all = ((IDynamicRecord)record).Values;
        // only the schemas the reader may see are named
        var pins = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (key, pinned) in OwnerRules.Pins(record.ChildVersions))
        {
            if (runtime.Served(key) is { Registration.Permission: { } view } && runtime.Current.ByKey(key) is { } child
                && await permissions.IsGrantedAsync(view, cancellationToken) && await DynamicTenants.AllowsAsync(services, child.Schema, cancellationToken))
            {
                pins[key] = pinned;
            }
        }

        return new DynamicRecordDto(
            record.Id, version, record.Version, record.Display, record.OwnerId,
            all.Where(v => Readable(v.Key)).ToDictionary(v => v.Key, v => RecordValues.Write(v.Value), StringComparer.Ordinal),
            [.. RecordValidation.Check(set, version, all, creating: true).Warnings.Where(w => Readable(w.Name))],
            pins.Count > 0 ? pins : null,
            await RaiseJob.BehindAsync(services, runtime.Current, set, record.Id, version, record.ChildVersions, cancellationToken));
    }

    // the version a record's values are named and checked by: its own; a host that does not know it yet is behind (409, as for any change it meets)
    internal static int Version(DynamicSetModel set, DynamicRecord record)
    {
        var version = record.SchemaVersion == 0 ? set.Schema.CurrentVersion : record.SchemaVersion;
        return set.Definitions.ContainsKey(version) ? version : throw new DynamicSchemaChangedException();
    }

    // names without regard to case, as the record's own names are; of two that differ by case only the last one counts
    private static Dictionary<string, JsonElement> Named(IReadOnlyDictionary<string, JsonElement> values)
    {
        var named = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in values)
        {
            named[name] = value;
        }

        return named;
    }

    /// <summary>
    /// The set a request names (entity set or key) when it is served, the user holds <paramref name="permission"/> for it and the user's tenant
    /// has the schema (R16). The permissions are the schema's own or those of the schema it takes them from.
    /// </summary>
    internal async Task<Result<DynamicSetModel>> SetAsync(string name, Func<string, string> permission, bool import, CancellationToken cancellationToken)
    {
        var snapshot = runtime.Current;
        if (snapshot.Find(name) is not { } set || runtime.Served(set.Schema.Key) is not { } served)
        {
            return SetNotFound;
        }

        // the set is registered with the view permission of the schema that holds its permissions
        var holder = snapshot.Sets.FirstOrDefault(s => DynamicEntitiesPermissions.View(s.Schema.Key) == served.Registration.Permission)?.Schema.Key ?? set.Schema.Key;
        foreach (var needed in import ? [permission(holder), DynamicEntitiesPermissions.Import(holder)] : new[] { permission(holder) })
        {
            if (!await permissions.IsGrantedAsync(needed, cancellationToken))
            {
                return Forbidden(needed);
            }
        }

        return await DynamicTenants.AllowsAsync(services, set.Schema, cancellationToken) ? set : Forbidden(permission(holder));
    }

    private static Error Forbidden(string permission) =>
        new("auth.forbidden", $"Permission '{permission}' is required.", ErrorKind.Forbidden, null, "Permission '{0}' is required.", [permission]);

    /// <summary>
    /// Reads <paramref name="json"/> as values of the record's version, checks them and, when nothing is wrong, sets them and the display. Nothing
    /// of the record changes when anything is refused.
    /// </summary>
    private async Task<Error?> WriteAsync(DynamicSetModel set, DynamicRecord record, Dictionary<string, JsonElement> json, bool creating, CancellationToken cancellationToken)
    {
        var (version, values, errors, _) = await PrepareAsync(set, record, json, creating, cancellationToken);
        if (errors.Count > 0)
        {
            return RecordValidation.ToError(errors);
        }

        record.SchemaVersion = version;
        foreach (var (name, value) in values)
        {
            record.SetValue(name, value);
        }

        record.Display = set.Schema.DisplayTemplate is { Length: > 0 } template ? await DisplayAsync(set, record, version, template, cancellationToken) : null;
        return null;
    }

    private sealed record Prepared(int Version, Dictionary<string, object?> Values, List<DynamicProblemDto> Errors, RecordFormulas.Outcome Outcome);

    // the values a request writes as values of the record's version, checked, with what the formulas give; nothing of the record changes
    private async Task<Prepared> PrepareAsync(DynamicSetModel set, DynamicRecord record, Dictionary<string, JsonElement> json, bool creating, CancellationToken cancellationToken)
    {
        var version = Version(set, record);
        var properties = set.Definition(version).Properties.Where(p => set.MemberOf(version, p.Name) is not null).ToList();
        var errors = new List<DynamicProblemDto>();
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        IReadOnlySet<string>? denied = null;
        foreach (var (key, element) in json)
        {
            var property = properties.FirstOrDefault(p => string.Equals(p.Name, key, StringComparison.OrdinalIgnoreCase));
            var money = property is null
                ? properties.FirstOrDefault(p => p.Type == DynamicPropertyType.Money && string.Equals(p.Name + DynamicNames.CurrencySuffix, key, StringComparison.OrdinalIgnoreCase))
                : null;
            if ((property ?? money) is not { } written)
            {
                // the check names it
                values[key] = null;
                continue;
            }

            var name = property?.Name ?? money!.Name + DynamicNames.CurrencySuffix;
            object? value;
            try
            {
                value = property is not null ? RecordValues.Read(property, element) : Currency(element);
            }
            catch (FormatException)
            {
                errors.Add(RecordValidation.Problem(RecordValidation.InvalidValue, written.Name));
                continue;
            }

            var same = Equals(record.GetValue(name), value);
            if (property?.Formula is not null && same)
            {
                // a form sends every value it shows, the computed ones too: what is computed is computed again below
                continue;
            }

            if (written.WritePermission is { Length: > 0 } permission && !await permissions.IsGrantedAsync(permission, cancellationToken))
            {
                // the value the property has is no write: a form and an import send every value. Not so for a value the user may not see: the
                // answer would tell it
                if (!same || (denied ??= await ODataEntityAccess.DeniedPropertiesAsync(services, set.ClrType, cancellationToken)).Contains(set.MemberOf(version, name)!))
                {
                    errors.Add(RecordValidation.Problem(RecordValidation.Forbidden, written.Name));
                }

                continue;
            }

            if (property?.Reference is { } reference && !same)
            {
                if (reference.BelongsTo && !creating)
                {
                    // a record stays with the record it belongs to
                    errors.Add(RecordValidation.Problem(RecordValidation.ReadOnly, written.Name));
                    continue;
                }

                if (value is Guid id && !await SeenAsync(reference.Target, id, cancellationToken))
                {
                    errors.Add(RecordValidation.Problem(RecordValidation.ReferenceNotFound, written.Name));
                    continue;
                }
            }

            values[name] = value;
        }

        if (creating)
        {
            foreach (var property in properties.Where(p => p.Default is not null && p.Formula is null && !json.ContainsKey(p.Name)))
            {
                try
                {
                    var value = RecordValues.Read(property, property.Default!.Value);
                    // a default is the schema's, for every tenant: a record it names is taken only where the user could have named it themselves
                    if (property.Reference is null || value is not Guid id || await SeenAsync(property.Reference.Target, id, cancellationToken))
                    {
                        values[property.Name] = value;
                    }
                }
                catch (FormatException)
                {
                    // a default that is no value of the type is none
                }
            }
        }

        errors.AddRange(RecordValidation.Check(set, version, values, creating).Errors);
        if (creating && OwnerRules.Belongs(set.Definition(version)) is { } belongs && values.GetValueOrDefault(belongs.Name) is null && errors.TrueForAll(e => e.Name != belongs.Name))
        {
            // whatever the property says about being required: a record of the schema is one under an owner
            errors.Add(RecordValidation.Problem(RecordValidation.Required, belongs.Name));
        }

        // asked before the save; of two saves of the same value at once the second meets the unique index of the table (RecordUniqueMiddleware)
        var db = services.DbContextFor(set.ClrType);
        foreach (var property in properties.Where(p => p.Unique))
        {
            if (values.GetValueOrDefault(property.Name) is { } value && !Equals(record.GetValue(property.Name), value)
                && await Generic<bool>(nameof(TakenAsync), set.ClrType, db, set.MemberOf(version, property.Name)!, value, record.Id, cancellationToken))
            {
                errors.Add(RecordValidation.Problem(RecordValidation.Unique, property.Name));
            }
        }

        var outcome = await formulas.ApplyAsync(set, version, record, values, json.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase), creating, cancellationToken);
        errors.AddRange(outcome.Problems);
        return new(version, values, errors, outcome);
    }

    private static string? Currency(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        JsonValueKind.String => value.GetString() is { Length: > 0 } text ? text : null,
        _ => throw new FormatException("A currency is a text."),
    };

    // ponytail: R11, the display of a record does not follow when a record it refers to is renamed (a recompute of the schema renders it again)
    internal async Task<string> DisplayAsync(DynamicSetModel set, DynamicRecord record, int version, string template, CancellationToken cancellationToken)
    {
        // one text for everyone who sees the record, kept by the audit trail: nothing of what only some of them may read
        var restricted = DynamicDefinitionRules.Restricted(set.Definition(version));
        var referred = new Dictionary<Guid, object>();
        foreach (var property in set.Definition(version).Properties.Where(p => p.Reference is not null && !restricted.Contains(p.Name) && template.Contains(p.Name + ".", StringComparison.OrdinalIgnoreCase)))
        {
            if (set.MemberOf(version, property.Name) is not null && record.GetValue(property.Name) is Guid id && TargetType(property.Reference!.Target) is { } type
                && type.GetProperty(nameof(Entity.Id))?.PropertyType == typeof(Guid)
                && await Generic<object?>(nameof(ReferredAsync), type, services.DbContextFor(type), id, cancellationToken) is { } target)
            {
                referred[id] = target;
            }
        }

        // a value of a list shows as its label (the label of the moment: a renamed value reaches stored displays through the recompute job)
        var ids = set.Definition(version).Properties
            .Where(p => p.Type == DynamicPropertyType.ValueList && !restricted.Contains(p.Name) && set.MemberOf(version, p.Name) is not null && record.GetValue(p.Name) is Guid)
            .Select(p => (Guid)record.GetValue(p.Name)!).ToList();
        var labels = ids.Count == 0 ? null : await services.GetRequiredService<CoworkeeDbContext>().Set<DynamicListValue>().AsNoTracking()
            .Where(v => ids.Contains(v.Id)).ToDictionaryAsync(v => v.Id, v => v.Label, cancellationToken);
        return RecordDisplay.Render(
            template, record, (path, id) => referred.GetValueOrDefault(id) is { } target ? Title(target, path[(path.IndexOf('.', StringComparison.Ordinal) + 1)..]) : null, restricted, labels);
    }

    // a member of the record a reference names that everyone who sees the set may read: a property of a record, or a member of a compiled entity
    private string? Title(object target, string member)
    {
        if (target is DynamicRecord record)
        {
            // by the version the record has, as its own display is
            return string.Equals(member, nameof(DynamicRecord.Display), StringComparison.OrdinalIgnoreCase) ? record.Display
                : runtime.Current.Find(record.GetType()) is not { } set || DynamicDefinitionRules.Restricted(set.Definition(Version(set, record))).Contains(member) ? null
                : RecordDisplay.Text(((IDynamicRecord)record).Values.GetValueOrDefault(member));
        }

        var property = target.GetType().GetProperty(member, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
        return property is null || !OData.Transfer.Import.ImportField.IsSimple(property.PropertyType) || property.IsDefined(typeof(SensitiveAttribute))
            || registry.Find(target.GetType()) is not { } registration || registration.HiddenProperties.Contains(property.Name) || registration.ProtectedProperties.ContainsKey(property.Name)
            ? null
            : RecordDisplay.Text(property.GetValue(target));
    }

    // a schema of the snapshot (also an archived one: its records are still referred to), else a compiled entity set
    private Type? TargetType(string target) => runtime.Current.ByKey(target)?.ClrType ?? registry.Find(target)?.EntityType;

    private async Task<bool> SeenAsync(string target, Guid id, CancellationToken cancellationToken) =>
        TargetType(target) is { } type && type.GetProperty(nameof(Entity.Id))?.PropertyType == typeof(Guid)
        && await Generic<bool>(nameof(SeesAsync), type, services, id, cancellationToken);

    internal Task<DynamicRecord?> FindAsync(DynamicSetModel set, Guid id, bool tracked, CancellationToken cancellationToken) =>
        Generic<DynamicRecord?>(nameof(FindRecordAsync), set.ClrType, services, id, tracked, cancellationToken);

    private static Task<TResult> Generic<TResult>(string method, Type type, params object?[] arguments) =>
        (Task<TResult>)typeof(RecordHandlers).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(type).Invoke(null, arguments)!;

    // as the set shows it to the user, whatever groups they selected, and as a read by key of the data filters
    private static async Task<DynamicRecord?> FindRecordAsync<T>(IServiceProvider services, Guid id, bool tracked, CancellationToken cancellationToken)
        where T : DynamicRecord
    {
        using var unnarrowed = GroupScope.Unnarrowed();
        using var byKey = DataFilterScope.ByKey();
        var visible = await ODataEntityAccess.VisibleAsync<T>(services, cancellationToken);
        return await (tracked ? visible.AsTracking() : visible).FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
    }

    // the record a reference names as the context has it: of the user's tenant and not deleted, whoever of the tenant may see it (the display
    // is the same text whoever saves)
    private static async Task<object?> ReferredAsync<T>(DbContext db, Guid id, CancellationToken cancellationToken)
        where T : class =>
        await db.Set<T>().AsNoTracking().FirstOrDefaultAsync(e => EF.Property<Guid>(e, nameof(Entity.Id)) == id, cancellationToken);

    // a record the user may open: of their tenant, with the view permission of its set, past the data filters
    private static async Task<bool> SeesAsync<T>(IServiceProvider services, Guid id, CancellationToken cancellationToken)
        where T : class =>
        await ODataEntityAccess.VisibleIdsAsync<T>(services, cancellationToken) is { } ids && await ids.ContainsAsync(id, cancellationToken);

    // among the records of the tenant that are not deleted (the filters of the context), whatever the user may see of them
    private static Task<bool> TakenAsync<T>(DbContext db, string member, object value, Guid id, CancellationToken cancellationToken)
        where T : DynamicRecord
    {
        var row = Expression.Parameter(typeof(T), "r");
        var column = Expression.Property(row, member);
        // a field of an object, not a constant: the value is a parameter of the statement and the query is compiled once per member
        var box = Activator.CreateInstance(typeof(StrongBox<>).MakeGenericType(column.Type), value)!;
        var equal = Expression.Lambda<Func<T, bool>>(Expression.Equal(column, Expression.Field(Expression.Constant(box), nameof(StrongBox<int>.Value))), row);
        return db.Set<T>().Where(equal).AnyAsync(r => r.Id != id, cancellationToken);
    }
}

/// <summary>
/// The unique check of a record is a question before the save: two saves of the same value at once both pass it, and the unique index of the
/// table refuses the second. Around the save of the pipeline, that refusal becomes the error of the check (<see cref="RecordValidation.Unique"/>)
/// instead of the database's own.
/// </summary>
internal sealed class RecordUniqueMiddleware(DynamicRuntime runtime) : IRequestMiddleware
{
    public int Order => MiddlewareOrder.UnitOfWork - 1;

    public async Task<TResult> InvokeAsync<TRequest, TResult>(TRequest request, RequestHandlerDelegate<TResult> next, CancellationToken cancellationToken)
        where TRequest : IRequest<TResult>
    {
        if (request is not (CreateDynamicRecordCommand or UpdateDynamicRecordCommand))
        {
            return await next();
        }

        try
        {
            return await next();
        }
        catch (DbUpdateException exception)
            when (Persistence.DynamicDdl.Duplicate(exception) is { } duplicate && exception.Entries.Select(e => e.Entity).OfType<DynamicRecord>().FirstOrDefault() is { } record)
        {
            // nothing of it is saved by a later save of the scope (an import goes on with its next row)
            foreach (var entry in exception.Entries)
            {
                entry.State = EntityState.Detached;
            }

            var error = RecordValidation.ToError([RecordValidation.Problem(RecordValidation.Unique, Property(record, duplicate.Message))]);
            return (TResult)(object)(typeof(TResult) == typeof(Result) ? Result.Failure(error) : (Result<Guid>)error);
        }
    }

    // ponytail: the database names the index, and the index its columns: the unique property whose column the message names, else the first one
    // (an index name too long for the database is shortened and may not name it); the constraint's own name per provider when that is seen
    private string Property(DynamicRecord record, string message)
    {
        if (runtime.Current.Find(record.GetType()) is not { } set || !set.Definitions.TryGetValue(record.SchemaVersion, out var definition))
        {
            return string.Empty;
        }

        var unique = definition.Properties.Where(p => p.Unique).ToList();
        return (unique.Where(p => set.MemberOf(record.SchemaVersion, p.Name) is { } member && message.Contains(member, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => p.Name.Length).FirstOrDefault() ?? unique.FirstOrDefault())?.Name ?? string.Empty;
    }
}
