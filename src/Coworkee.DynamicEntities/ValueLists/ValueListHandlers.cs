using System.Reflection;
using System.Text.Json;
using Coworkee.Application.Messaging;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Core.Results;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Coworkee.DynamicEntities.ValueLists;

/// <summary>
/// The value lists, their values and the constants. The handlers change tracked rows; the pipeline saves them (audit trail, and the realtime signal
/// every client of every tenant follows). What formulas compute from a changed list or constant is computed again by a job (<see cref="RecomputeQueue"/>).
/// </summary>
internal sealed class ValueListHandlers(CoworkeeDbContext db, IServiceProvider services, DynamicRuntime runtime, RecomputeQueue recompute)
    : IHandler<ListValueListsQuery, Result<IReadOnlyList<DynamicValueListDto>>>,
      IHandler<CreateValueListCommand, Result<DynamicValueListDto>>,
      IHandler<UpdateValueListCommand, Result<DynamicValueListDto>>,
      IHandler<DeleteValueListCommand, Result>,
      IHandler<ListValuesQuery, Result<IReadOnlyList<DynamicListValueDto>>>,
      IHandler<CreateListValueCommand, Result<DynamicListValueDto>>,
      IHandler<UpdateListValueCommand, Result<DynamicListValueDto>>,
      IHandler<DeleteListValueCommand, Result>,
      IHandler<ListConstantsQuery, Result<IReadOnlyList<DynamicConstantDto>>>,
      IHandler<CreateConstantCommand, Result<DynamicConstantDto>>,
      IHandler<UpdateConstantCommand, Result<DynamicConstantDto>>,
      IHandler<DeleteConstantCommand, Result>
{
    public const string InUseCode = "dynamic.in_use";

    public const string InvalidCode = "dynamic.value_list_invalid";

    // the answer carries the token the row has once stored: PostgreSQL gives it (xmin) only on the save, which the pipeline would do after the answer
    // is built; the pipeline's own save finds nothing left (as for the schema handlers, SchemaStore.CommitAsync)
    private async Task<T> SavedAsync<T>(Func<T> answer, CancellationToken cancellationToken)
    {
        await db.SaveChangesAsync(cancellationToken);
        return answer();
    }

    private static readonly Error ListNotFound = Error.NotFound("dynamic.value_list_not_found", "There is no such value list.");

    private static readonly Error ValueNotFound = Error.NotFound("dynamic.value_not_found", "There is no such value.");

    private static readonly Error ConstantNotFound = Error.NotFound("dynamic.constant_not_found", "There is no such constant.");

    private static readonly Error Declared = Error.Conflict(Schemas.CodeSchemaSync.DeclaredInCode, "It is declared in code: it cannot be deleted here.");

    private static readonly Error Changed = Error.Conflict("concurrency.conflict", "It was changed by someone else meanwhile. Load it again.");

    public async Task<Result<IReadOnlyList<DynamicValueListDto>>> HandleAsync(ListValueListsQuery query, CancellationToken cancellationToken)
    {
        var uses = await FormulaUses.LoadAsync(db, cancellationToken);
        var counts = await db.Set<DynamicListValue>().AsNoTracking().GroupBy(v => v.ListId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(g => g.Key, g => g.Count, cancellationToken);
        return (await db.Set<DynamicValueList>().AsNoTracking().OrderBy(l => l.Key).ToListAsync(cancellationToken))
            .ConvertAll(l => ToDto(l, counts.GetValueOrDefault(l.Id), uses));
    }

    public async Task<Result<DynamicValueListDto>> HandleAsync(CreateValueListCommand command, CancellationToken cancellationToken)
    {
        if (Check(command.Request) is { } invalid)
        {
            return invalid;
        }

        if (await db.Set<DynamicValueList>().AnyAsync(l => l.Key == command.Request.Key, cancellationToken))
        {
            return Invalid(DynamicDefinitionRules.NameTaken, "key", $"The key '{command.Request.Key}' is taken already.");
        }

        var list = new DynamicValueList { Key = command.Request.Key };
        Apply(list, command.Request);
        db.Add(list);
        return await SavedAsync(() => ToDto(list, 0, []), cancellationToken);
    }

    public async Task<Result<DynamicValueListDto>> HandleAsync(UpdateValueListCommand command, CancellationToken cancellationToken)
    {
        if (await db.Set<DynamicValueList>().SingleOrDefaultAsync(l => l.Key == command.Key, cancellationToken) is not { } list)
        {
            return ListNotFound;
        }

        if (command.ConcurrencyToken is { } token && token != list.Version)
        {
            return Changed;
        }

        if (Check(command.Request with { Key = list.Key }) is { } invalid)
        {
            return invalid;
        }

        var uses = await FormulaUses.LoadAsync(db, cancellationToken);
        var attributes = command.Request.Attributes;
        if (FormulaUses.Attributes(uses, list.Key).FirstOrDefault(read => !read.Equals("Label", StringComparison.OrdinalIgnoreCase) && attributes.All(a => !a.Name.Equals(read, StringComparison.OrdinalIgnoreCase))) is { } read)
        {
            return Invalid(InUseCode, read, $"A formula reads the attribute '{read}': it cannot be removed.");
        }

        // the values keep only attributes the list has, and those must fit the attribute as it is now
        var values = await db.Set<DynamicListValue>().Where(v => v.ListId == list.Id).ToListAsync(cancellationToken);
        foreach (var value in values)
        {
            // an attribute with data in a value is not removed by the way: its values (rates per period) are history
            if (ReadAttributes(value.Attributes).FirstOrDefault(a => a.Value.ValueKind != JsonValueKind.Null && attributes.All(d => d.Name != a.Key)) is { Key: { } dropped })
            {
                return Invalid(InUseCode, dropped, $"The value '{value.Label}' has data for the attribute '{dropped}': clear it there before the attribute is removed.");
            }

            var kept = ReadAttributes(value.Attributes).Where(a => attributes.Any(d => d.Name == a.Key)).ToDictionary();
            if (CheckAttributes(kept, attributes) is { } wrong)
            {
                return Invalid(InvalidCode, value.Label, $"The value '{value.Label}' does not fit the attributes: {wrong}");
            }

            var text = JsonSerializer.Serialize(kept, PeriodValues.Json);
            if (text != value.Attributes)
            {
                value.Attributes = text;
            }
        }

        Apply(list, command.Request);
        await recompute.QueueAsync(FormulaUses.Reading(uses, list.Key), cancellationToken);
        return await SavedAsync(() => ToDto(list, values.Count, uses), cancellationToken);
    }

    public async Task<Result> HandleAsync(DeleteValueListCommand command, CancellationToken cancellationToken)
    {
        if (await db.Set<DynamicValueList>().SingleOrDefaultAsync(l => l.Key == command.Key, cancellationToken) is not { } list)
        {
            return ListNotFound;
        }

        if (list.Source == DynamicSchemaSource.Code)
        {
            return Declared;
        }

        if (FormulaUses.Names(await FormulaUses.LoadAsync(db, cancellationToken), list.Key))
        {
            return Error.Conflict(InUseCode, "A schema names the value list in a version or its draft: it cannot be deleted.");
        }

        // its values go with it (cascade); each by itself, for the audit trail
        db.RemoveRange(await db.Set<DynamicListValue>().Where(v => v.ListId == list.Id).ToListAsync(cancellationToken));
        db.Remove(list);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<DynamicListValueDto>>> HandleAsync(ListValuesQuery query, CancellationToken cancellationToken) =>
        await db.Set<DynamicValueList>().AsNoTracking().SingleOrDefaultAsync(l => l.Key == query.Key, cancellationToken) is not { } list
            ? ListNotFound
            : (await db.Set<DynamicListValue>().AsNoTracking().Where(v => v.ListId == list.Id).OrderBy(v => v.Order).ThenBy(v => v.Label).ToListAsync(cancellationToken)).ConvertAll(ToDto);

    public async Task<Result<DynamicListValueDto>> HandleAsync(CreateListValueCommand command, CancellationToken cancellationToken)
    {
        if (await db.Set<DynamicValueList>().AsNoTracking().SingleOrDefaultAsync(l => l.Key == command.Key, cancellationToken) is not { } list)
        {
            return ListNotFound;
        }

        var value = new DynamicListValue { ListId = list.Id, Label = command.Request.Label };
        if (await WriteAsync(list, value, command.Request, cancellationToken) is { } invalid)
        {
            return invalid;
        }

        db.Add(value);
        return await SavedAsync(() => ToDto(value), cancellationToken);
    }

    public async Task<Result<DynamicListValueDto>> HandleAsync(UpdateListValueCommand command, CancellationToken cancellationToken)
    {
        if (await db.Set<DynamicValueList>().AsNoTracking().SingleOrDefaultAsync(l => l.Key == command.Key, cancellationToken) is not { } list)
        {
            return ListNotFound;
        }

        if (await db.Set<DynamicListValue>().SingleOrDefaultAsync(v => v.Id == command.Id && v.ListId == list.Id, cancellationToken) is not { } value)
        {
            return ValueNotFound;
        }

        if (command.ConcurrencyToken is { } token && token != value.Version)
        {
            return Changed;
        }

        if (await WriteAsync(list, value, command.Request, cancellationToken) is { } invalid)
        {
            return invalid;
        }

        await recompute.QueueAsync(FormulaUses.Reading(await FormulaUses.LoadAsync(db, cancellationToken), list.Key), cancellationToken);
        return await SavedAsync(() => ToDto(value), cancellationToken);
    }

    public async Task<Result> HandleAsync(DeleteListValueCommand command, CancellationToken cancellationToken)
    {
        if (await db.Set<DynamicValueList>().AsNoTracking().SingleOrDefaultAsync(l => l.Key == command.Key, cancellationToken) is not { } list)
        {
            return ListNotFound;
        }

        if (await db.Set<DynamicListValue>().SingleOrDefaultAsync(v => v.Id == command.Id && v.ListId == list.Id, cancellationToken) is not { } value)
        {
            return ValueNotFound;
        }

        // the seed would add it again
        if (services.GetRequiredService<IOptions<DynamicEntitiesOptions>>().Value.ValueLists.FirstOrDefault(l => l.Key == list.Key) is { } code
            && code.Values.Any(v => string.Equals(v.Label, value.Label, StringComparison.OrdinalIgnoreCase)))
        {
            return Declared;
        }

        if (await UsedAsync(list.Key, value.Id, cancellationToken))
        {
            return Error.Conflict(InUseCode, "Records have this value: it cannot be deleted. Let its validity end instead.");
        }

        db.Remove(value);
        return Result.Success();
    }

    public async Task<Result<IReadOnlyList<DynamicConstantDto>>> HandleAsync(ListConstantsQuery query, CancellationToken cancellationToken) =>
        (await db.Set<DynamicConstant>().AsNoTracking().OrderBy(c => c.Name).ToListAsync(cancellationToken)).ConvertAll(ToDto);

    public async Task<Result<DynamicConstantDto>> HandleAsync(CreateConstantCommand command, CancellationToken cancellationToken)
    {
        var constant = new DynamicConstant { Name = command.Request.Name };
        if (await WriteAsync(constant, command.Request, cancellationToken) is { } invalid)
        {
            return invalid;
        }

        db.Add(constant);
        return await SavedAsync(() => ToDto(constant), cancellationToken);
    }

    public async Task<Result<DynamicConstantDto>> HandleAsync(UpdateConstantCommand command, CancellationToken cancellationToken)
    {
        if (await db.Set<DynamicConstant>().SingleOrDefaultAsync(c => c.Id == command.Id, cancellationToken) is not { } constant)
        {
            return ConstantNotFound;
        }

        if (command.ConcurrencyToken is { } token && token != constant.Version)
        {
            return Changed;
        }

        var uses = await FormulaUses.LoadAsync(db, cancellationToken);
        if (!constant.Name.Equals(command.Request.Name, StringComparison.OrdinalIgnoreCase) && FormulaUses.ReadingConstant(uses, constant.Name).Any())
        {
            return Invalid(InUseCode, "name", $"A formula reads the constant '{constant.Name}': it keeps its name.");
        }

        if (await WriteAsync(constant, command.Request, cancellationToken) is { } invalid)
        {
            return invalid;
        }

        await recompute.QueueAsync(FormulaUses.ReadingConstant(uses, constant.Name), cancellationToken);
        return await SavedAsync(() => ToDto(constant), cancellationToken);
    }

    public async Task<Result> HandleAsync(DeleteConstantCommand command, CancellationToken cancellationToken)
    {
        if (await db.Set<DynamicConstant>().SingleOrDefaultAsync(c => c.Id == command.Id, cancellationToken) is not { } constant)
        {
            return ConstantNotFound;
        }

        if (FormulaUses.ReadingConstant(await FormulaUses.LoadAsync(db, cancellationToken), constant.Name).Any())
        {
            return Error.Conflict(InUseCode, "A formula of a schema reads the constant: it cannot be deleted.");
        }

        db.Remove(constant);
        return Result.Success();
    }

    internal static DynamicValueListDto ToDto(DynamicValueList list, int count, IReadOnlyList<SchemaUses> uses) => new(
        list.Id, list.Key, Json<Dictionary<string, string>>(list.Titles) ?? [], Json<List<DynamicListAttribute>>(list.Attributes) ?? [], list.Source, count,
        [.. uses.Where(s => FormulaUses.Names([s], list.Key)).Select(s => s.Key)], list.Version);

    internal static DynamicListValueDto ToDto(DynamicListValue value) => new(
        value.Id, value.Label, Json<Dictionary<string, string>>(value.Titles) ?? [], Json<List<string>>(value.Aliases) ?? [], value.ValidFrom, value.ValidTo, value.Order,
        ReadAttributes(value.Attributes), value.Version);

    internal static DynamicConstantDto ToDto(DynamicConstant constant) =>
        new(constant.Id, constant.Name, constant.Description, Json<List<DynamicPeriodValue>>(constant.Values) ?? [], constant.Version);

    internal static IReadOnlyList<DynamicListAttribute> Attributes(DynamicValueList list) => Json<List<DynamicListAttribute>>(list.Attributes) ?? [];

    internal static Dictionary<string, JsonElement> ReadAttributes(string text) => Json<Dictionary<string, JsonElement>>(text) ?? [];

    internal static T? Json<T>(string? text)
    {
        try
        {
            return text is null ? default : JsonSerializer.Deserialize<T>(text, PeriodValues.Json);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static void Apply(DynamicValueList list, ValueListRequest request)
    {
        list.Titles = JsonSerializer.Serialize(request.Titles, PeriodValues.Json);
        list.Attributes = JsonSerializer.Serialize(request.Attributes, PeriodValues.Json);
    }

    private static Error? Check(ValueListRequest request)
    {
        if (DynamicNames.CheckSchema(request.Key) is not null)
        {
            return Invalid(DynamicNames.Invalid, "key", $"'{request.Key}' is no key for a value list: a capital letter, then letters and digits (60 at most).");
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var attribute in request.Attributes)
        {
            if (DynamicNames.CheckSchema(attribute.Name) is not null || attribute.Name.Equals("Label", StringComparison.OrdinalIgnoreCase) || !names.Add(attribute.Name)
                || !Enum.IsDefined(attribute.Type) || (attribute.TargetProperty is { } target && DynamicNames.CheckSchema(target) is not null))
            {
                return Invalid(InvalidCode, attribute.Name ?? "attributes",
                    $"The attribute '{attribute.Name}' needs a name of its own (a capital letter, then letters and digits; not Label), a type, and a property name as its target.");
            }
        }

        return null;
    }

    private async Task<Error?> WriteAsync(DynamicValueList list, DynamicListValue value, ListValueRequest request, CancellationToken cancellationToken)
    {
        if (request.ValidFrom > request.ValidTo)
        {
            return Invalid(InvalidCode, "validTo", "The value is valid until a day before it is valid from.");
        }

        var attributes = request.Attributes ?? new Dictionary<string, JsonElement>();
        if (CheckAttributes(attributes, Attributes(list)) is { } wrong)
        {
            return Invalid(InvalidCode, "attributes", wrong);
        }

        var label = request.Label.Trim();
        if (await db.Set<DynamicListValue>().AnyAsync(v => v.ListId == list.Id && v.Id != value.Id && v.Label.ToLower() == label.ToLower(), cancellationToken))
        {
            return Invalid(DynamicDefinitionRules.NameTaken, "label", $"The list has a value '{label}' already.");
        }

        (value.Label, value.ValidFrom, value.ValidTo, value.Order) = (label, request.ValidFrom, request.ValidTo, request.Order);
        value.Titles = JsonSerializer.Serialize(request.Titles ?? new Dictionary<string, string>(), PeriodValues.Json);
        value.Aliases = JsonSerializer.Serialize((request.Aliases ?? []).Select(a => a.Trim()).Where(a => a.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase), PeriodValues.Json);
        value.Attributes = JsonSerializer.Serialize(attributes, PeriodValues.Json);
        return null;
    }

    private async Task<Error?> WriteAsync(DynamicConstant constant, ConstantRequest request, CancellationToken cancellationToken)
    {
        if (DynamicNames.CheckConstant(request.Name) is not null)
        {
            return Invalid(DynamicNames.Invalid, "name", $"'{request.Name}' is no name for a constant: a capital letter, then letters, digits and _ (60 at most).");
        }

        if (await db.Set<DynamicConstant>().AnyAsync(c => c.Id != constant.Id && c.Name.ToLower() == request.Name.ToLower(), cancellationToken))
        {
            return Invalid(DynamicDefinitionRules.NameTaken, "name", $"The name '{request.Name}' is taken already.");
        }

        if (PeriodValues.Check(request.Values, PeriodValues.IsConstant) is { } wrong)
        {
            return Invalid(InvalidCode, "values", wrong);
        }

        (constant.Name, constant.Description) = (request.Name, request.Description);
        constant.Values = JsonSerializer.Serialize(request.Values.OrderBy(p => p.From ?? DateOnly.MinValue), PeriodValues.Json);
        return null;
    }

    // each named attribute exists and has a value of its type: one, or one per period
    private static string? CheckAttributes(IReadOnlyDictionary<string, JsonElement> values, IReadOnlyList<DynamicListAttribute> attributes)
    {
        foreach (var (name, value) in values)
        {
            if (attributes.FirstOrDefault(a => a.Name == name) is not { } attribute)
            {
                return $"The list has no attribute '{name}'.";
            }

            if (attribute.PerPeriod
                    ? value.ValueKind != JsonValueKind.Null && PeriodValues.Check(PeriodValues.Periods(value), v => PeriodValues.Fits(attribute.Type, v)) is not null
                    : !PeriodValues.Fits(attribute.Type, value))
            {
                return $"The attribute '{name}' needs {(attribute.PerPeriod ? "periods, each with a value" : "a value")} of the type {attribute.Type}.";
            }
        }

        return null;
    }

    // ponytail: one query per table that has a column of the list (all tenants, deleted records too); a usage count column when lists are huge
    private async Task<bool> UsedAsync(string list, Guid id, CancellationToken cancellationToken)
    {
        foreach (var set in runtime.Current.Sets)
        {
            var columns = set.Definitions.Values.SelectMany(d => d.Properties).Where(p => p.Type == DynamicPropertyType.ValueList && p.ValueList == list && p.ColumnId is not null)
                .Select(p => p.ColumnId!.Value).Distinct();
            foreach (var member in columns.Select(c => set.Members.GetValueOrDefault(c)).OfType<string>())
            {
                if (await (Task<bool>)typeof(ValueListHandlers).GetMethod(nameof(HasAsync), BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(set.ClrType)
                        .Invoke(null, [services.DbContextFor(set.ClrType), member, id, cancellationToken])!)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static Task<bool> HasAsync<T>(DbContext context, string member, Guid id, CancellationToken cancellationToken)
        where T : DynamicRecord =>
        context.Set<T>().IgnoreQueryFilters().AnyAsync(r => EF.Property<Guid?>(r, member) == id, cancellationToken);

    private static Error Invalid(string code, string field, string message) =>
        new(code, message, ErrorKind.Validation, new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] });
}
