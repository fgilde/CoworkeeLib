using System.Reflection;
using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Domain;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.DynamicEntities.ValueLists;
using Coworkee.Formulas;
using Coworkee.Infrastructure.Persistence;
using Coworkee.OData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.DynamicEntities.Records;

/// <summary>
/// What a record's formulas give before it is saved, what a value of a value list brings along (its validity, the properties its attributes fill)
/// and the months of its time series. A formula reads what the record's tenant has, whoever saves (the value is the record's, one for everyone who
/// reads it); publish made sure it reads nothing only some of them may see. Lists and constants are read once per scope.
/// </summary>
internal sealed class RecordFormulas(IServiceProvider services, DynamicRuntime runtime, CoworkeeDbContext db, ODataEntityRegistry registry, TimeProvider clock)
{
    private readonly Dictionary<Guid, DynamicListValue?> _values = [];

    private DynamicRuntime Runtime { get; } = runtime;

    private IServiceProvider Services { get; } = services;

    private ODataEntityRegistry Registry { get; } = registry;
    private Dictionary<string, DynamicValueList>? _lists;
    private Dictionary<string, IReadOnlyList<DynamicPeriodValue>>? _constants;

    /// <summary>The day of the computation: <c>today()</c>, and the day values with a period are taken for outside a time series.</summary>
    public DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

    /// <summary>What <see cref="ApplyAsync"/> found: problems per property, the months of each time series, the properties it gave a value.</summary>
    internal sealed record Outcome(List<DynamicProblemDto> Problems, Dictionary<string, IReadOnlyList<string>> Months, HashSet<string> Computed);

    /// <summary>
    /// Adds to <paramref name="values"/> (by property name; the values a request writes) what the formulas of <paramref name="version"/> give and what
    /// the attributes of a newly chosen list value fill in, in the order the formulas read each other. Other values come from the record as it is.
    /// <paramref name="named"/>: what the request names (a target it names keeps its value).
    /// </summary>
    public async Task<Outcome> ApplyAsync(
        DynamicSetModel set, int version, DynamicRecord record, Dictionary<string, object?> values, IReadOnlySet<string> named, bool creating, CancellationToken cancellationToken)
    {
        var definition = set.Definition(version);
        var properties = definition.Properties.Where(p => set.MemberOf(version, p.Name) is not null).ToList();
        var outcome = new Outcome([], new(StringComparer.OrdinalIgnoreCase), new(StringComparer.OrdinalIgnoreCase));

        // a value chosen anew is one of its list and valid today; its attributes fill the properties they name
        foreach (var property in properties.Where(p => p.Type == DynamicPropertyType.ValueList && values.ContainsKey(p.Name)))
        {
            if (values[property.Name] is not Guid id || (!creating && Equals(Read(record, property.Name), id)))
            {
                continue;
            }

            await LoadValuesAsync([id], cancellationToken);
            var lists = await ListsAsync(cancellationToken);
            if (_values[id] is not { } value || property.ValueList is null || !lists.TryGetValue(property.ValueList, out var list) || value.ListId != list.Id
                || value.ValidFrom > Today || value.ValidTo < Today)
            {
                outcome.Problems.Add(RecordValidation.Problem(RecordValidation.Choice, property.Name));
                continue;
            }

            foreach (var attribute in ValueListHandlers.Attributes(list).Where(a => a.TargetProperty is not null && !named.Contains(a.TargetProperty)))
            {
                // a target the user may not write keeps its value: picking a value is no way around the property's write permission
                if (properties.FirstOrDefault(p => Named(p, attribute.TargetProperty!)) is not
                        { Formula: null, Type: not (DynamicPropertyType.Files or DynamicPropertyType.TimeSeries or DynamicPropertyType.Reference) } target
                    || (target.WritePermission is { Length: > 0 } permission
                        && !await Services.GetRequiredService<Application.Authorization.IPermissionChecker>().IsGrantedAsync(permission, cancellationToken)))
                {
                    continue;
                }

                try
                {
                    var filled = Element(value, attribute, Today) is { } element ? RecordValues.Read(target, element) : null;
                    // the rules a value someone writes keeps (length, range, choice, form)
                    if (filled is not null && RecordValidation.Broken(target, filled) is { } broken)
                    {
                        outcome.Problems.Add(RecordValidation.Problem(broken, target.Name));
                        continue;
                    }

                    values[target.Name] = filled;
                    outcome.Computed.Add(target.Name);
                }
                catch (FormatException)
                {
                    outcome.Problems.Add(RecordValidation.Problem(RecordValidation.InvalidValue, target.Name));
                }
            }
        }

        var formulas = new Dictionary<string, Formula>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in properties.Where(p => p.Formula is not null))
        {
            if (Formula.TryParse(property.Formula!, out var formula, out var error))
            {
                formulas[property.Name] = formula!;
            }
            else
            {
                outcome.Problems.Add(Problem(error!.Kind, property.Name));
            }
        }

        var series = properties.Where(p => p.Type == DynamicPropertyType.TimeSeries && p.TimeSeries is not null).ToList();
        if (formulas.Count == 0 && series.Count == 0)
        {
            return outcome;
        }

        // a series sent that is no series is said as such, and gives what reads it no value
        var unreadable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in series.Where(p => p.Formula is null && values.ContainsKey(p.Name)))
        {
            try
            {
                DynamicSeriesValues.Parse(values[property.Name] as string);
            }
            catch (FormatException)
            {
                (values[property.Name], _) = (null, unreadable.Add(property.Name));
                outcome.Problems.Add(RecordValidation.Problem(RecordValidation.InvalidValue, property.Name));
            }
        }

        var run = new Run(this, set, definition, record, values);
        await run.PreloadAsync(formulas.Values, series, cancellationToken);
        IReadOnlyList<string> order;
        try
        {
            order = FormulaOrder.Sort(formulas.ToDictionary(
                f => f.Key,
                f => (IReadOnlyCollection<string>)[.. f.Value.Properties, .. series.Where(s => Named(s, f.Key)).SelectMany(s => Periods(s.TimeSeries!)).Where(p => p.Property is not null).Select(p => p.Property!)],
                StringComparer.OrdinalIgnoreCase));
        }
        catch (FormulaException cycle)
        {
            // publish refuses formulas that read each other: a version stored past the rules
            outcome.Problems.Add(Problem(cycle.Kind, formulas.Keys.First()));
            return outcome;
        }

        foreach (var name in order)
        {
            var property = properties.First(p => Named(p, name));
            try
            {
                var value = property.Type == DynamicPropertyType.TimeSeries ? run.Series(property, formulas[name], outcome) : Convert(property, formulas[name].Evaluate(run, FormulaScope.On(Today)));
                // a computed value keeps the property's rules too (length, Min and Max)
                if (value is not null && property.Type != DynamicPropertyType.TimeSeries && RecordValidation.Broken(property, value) is { } broken)
                {
                    values[property.Name] = null;
                    outcome.Problems.Add(RecordValidation.Problem(broken, property.Name));
                    continue;
                }

                values[property.Name] = value;
                outcome.Computed.Add(property.Name);
            }
            catch (FormulaException error)
            {
                // what reads it gets no value; the save is refused anyway
                values[property.Name] = null;
                outcome.Problems.Add(Problem(error.Kind, property.Name));
            }
        }

        // a series people fill in: months of its period only, checked when it or its period is written
        foreach (var property in series.Where(p => p.Formula is null && !unreadable.Contains(p.Name)))
        {
            IReadOnlyList<DateOnly> months;
            try
            {
                months = run.Months(property);
            }
            catch (FormulaException)
            {
                outcome.Problems.Add(RecordValidation.Problem(RecordValidation.Range, property.Name));
                continue;
            }

            outcome.Months[property.Name] = [.. months.Select(DynamicSeriesValues.Month)];
            var written = values.TryGetValue(property.Name, out var sent);
            if (!creating && !written && !Periods(property.TimeSeries!).Any(p => p.Property is { } own && (values.ContainsKey(own) || outcome.Computed.Contains(own))))
            {
                continue;
            }

            try
            {
                var stored = DynamicSeriesValues.Parse((written ? sent : Read(record, property.Name)) as string);
                var allowed = months.Select(DynamicSeriesValues.Month).ToHashSet(StringComparer.Ordinal);
                // a month the columns of what reads it could not hold is out of range as well
                if (stored.Keys.Any(m => !allowed.Contains(m)) || (written && stored.Values.Any(v => Math.Abs(v) >= Largest)))
                {
                    outcome.Problems.Add(RecordValidation.Problem(RecordValidation.Range, property.Name));
                }
                else if (written)
                {
                    values[property.Name] = DynamicSeriesValues.Write(stored);
                }
            }
            catch (FormatException)
            {
                outcome.Problems.Add(RecordValidation.Problem(RecordValidation.InvalidValue, property.Name));
            }
        }

        return outcome;
    }

    /// <summary>The most records under one owner computed again inside a save; with more, a recompute job of their schema does it.</summary>
    // settable for tests only
    internal static int MostFollowed { get; set; } = 500;

    /// <summary>
    /// After a record changed (or is deleted): its owners up the chain whose formulas take the children of its set are computed again, then the
    /// records under each changed record whose formulas read a value of it that changed. Changes the tracked records. A formula of another record
    /// that fails is no reason to refuse this change: that record's computed value becomes empty (the recompute job counts it later).
    /// </summary>
    /// <returns>The records it changed.</returns>
    public async Task<List<(DynamicSetModel Set, DynamicRecord Record)>> FollowAsync(DynamicSetModel set, DynamicRecord record, bool deleted, CancellationToken cancellationToken)
    {
        var changed = new List<(DynamicSetModel Set, DynamicRecord Record)>();
        var (childSet, child) = (set, record);
        while (OwnerRules.Belongs(childSet.Definition(RecordHandlers.Version(childSet, child))) is { } belongs && child.OwnerId is { } ownerId
               && Runtime.Current.ByKey(belongs.Reference!.Target) is { } ownerSet
               && ownerSet.Definitions.Values.SelectMany(Parsed).Any(f => f.Children.Any(c => Runtime.Current.Find(c.Set)?.Schema.Key == childSet.Schema.Key))
               && await TrackedAsync(ownerSet, ownerId, cancellationToken) is { } owner)
        {
            if (!await RecomputeAsync(ownerSet, owner, [], cancellationToken, lenient: true))
            {
                break;
            }

            changed.Add((ownerSet, owner));
            (childSet, child) = (ownerSet, owner);
        }

        var seen = new HashSet<Guid>(changed.Select(c => c.Record.Id)) { record.Id };
        var next = new Queue<(DynamicSetModel Set, DynamicRecord Record)>(deleted ? changed : [(set, record), .. changed]);
        while (next.TryDequeue(out var current))
        {
            foreach (var under in OwnerRules.Children(Runtime.Current, current.Set.Schema.Key))
            {
                // only what reads a value of the owner that this save changed
                var read = under.Definitions.Values.SelectMany(OwnerNames).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (read.Count == 0 || !Modified(current.Set, current.Record, read))
                {
                    continue;
                }

                var db = Services.DbContextFor(under.ClrType);
                if (await Generic<int>(nameof(CountChildrenAsync), under.ClrType, db, current.Record.Id, cancellationToken) > MostFollowed)
                {
                    // too many for this save: a job computes the records under this owner, queued once the save is committed
                    await Services.GetRequiredService<RecomputeQueue>().QueueOwnerAsync(under.Schema.Key, current.Record.Id, cancellationToken);
                    continue;
                }

                foreach (var row in await Generic<List<DynamicRecord>>(nameof(ChildrenAsync), under.ClrType, db, current.Record.Id, cancellationToken))
                {
                    if (seen.Add(row.Id) && await RecomputeAsync(under, row, [], cancellationToken, lenient: true))
                    {
                        changed.Add((under, row));
                        next.Enqueue((under, row));
                    }
                }
            }
        }

        return changed;
    }

    // the owner's properties the formulas and periods of a version read through owner.
    private static IEnumerable<string> OwnerNames(DynamicSchemaDefinition definition) =>
        Parsed(definition).SelectMany(f => f.Paths).Concat(definition.Properties.Where(p => p.TimeSeries is not null).SelectMany(p => Periods(p.TimeSeries!)))
            .Where(p => p.IsOwner && p.Segments.Count > 1).Select(p => p.Segments[1]);

    // whether the save changes one of the names: a new record has nothing under it yet
    private bool Modified(DynamicSetModel set, DynamicRecord record, IReadOnlySet<string> names)
    {
        var entry = Services.DbContextFor(set.ClrType).Entry(record);
        var version = RecordHandlers.Version(set, record);
        return entry.State == EntityState.Modified
            && names.Any(name => set.MemberOf(version, name) is { } member && entry.Properties.Any(p => p.Metadata.Name == member && p.IsModified));
    }

    /// <summary>
    /// Computes the formulas of a stored record again and sets what changed. False: nothing changed, or a formula failed (then nothing is set,
    /// unless <paramref name="lenient"/>: then what failed becomes empty and the rest is set).
    /// </summary>
    internal async Task<bool> RecomputeAsync(DynamicSetModel set, DynamicRecord record, List<DynamicProblemDto> problems, CancellationToken cancellationToken, bool lenient = false)
    {
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        var outcome = await ApplyAsync(set, RecordHandlers.Version(set, record), record, values, new HashSet<string>(), creating: false, cancellationToken);
        if (outcome.Problems.Count > 0)
        {
            problems.AddRange(outcome.Problems.Select(p => p with { Name = $"{set.Schema.EntitySet}.{p.Name}" }));
            if (!lenient)
            {
                return false;
            }
        }

        var changed = false;
        foreach (var name in (lenient ? (IEnumerable<string>)values.Keys : outcome.Computed).Where(name => !Equals(Read(record, name), values[name])).ToList())
        {
            record.SetValue(name, values[name]);
            changed = true;
        }

        return changed;
    }

    /// <summary>
    /// A context of <paramref name="record"/> as it is stored, with what <paramref name="formulas"/> read loaded (a mapping's source): read as the current
    /// user, so referenced, owner and child records come through his row and data filters (one he may not see has no value), untracked, and at most
    /// <see cref="MostChildren"/> children per set.
    /// </summary>
    internal async Task<IFormulaContext> ContextAsync(DynamicSetModel set, DynamicRecord record, IReadOnlyList<Formula> formulas, CancellationToken cancellationToken)
    {
        var run = new Run(this, set, set.Definition(RecordHandlers.Version(set, record)), record, new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase), Viewer: true);
        await run.PreloadAsync(formulas, [], cancellationToken);
        return run;
    }

    /// <summary>The most child records of one set a reader's context loads for a record; more is an error of the formula that reads them.</summary>
    internal const int MostChildren = 5000;

    /// <summary>Whether a version has formulas or periods that read the owner.</summary>
    internal static bool ReadsOwner(DynamicSchemaDefinition definition) =>
        Parsed(definition).Any(f => f.ReadsOwner) || definition.Properties.Any(p => p.TimeSeries is { } s && Periods(s).Any(path => path.IsOwner));

    internal static IEnumerable<Formula> Parsed(DynamicSchemaDefinition definition) => definition.Properties.Select(p => p.Formula).OfType<string>()
        .Select(text => Formula.TryParse(text, out var formula, out _) ? formula : null).OfType<Formula>();

    internal static DynamicProblemDto Problem(FormulaErrorKind kind, string property) => new(RecordValidation.FormulaError, FormulaException.TextOf(kind), property);

    private static IEnumerable<FormulaPath> Periods(DynamicTimeSeries series) => [Path(series.From), Path(series.To)];

    private static FormulaPath Path(string text) => new(text.Split('.'));

    private static bool Named(DynamicPropertyDefinition property, string name) => property.Name.Equals(name, StringComparison.OrdinalIgnoreCase);

    // a member the record's version does not have has no value
    private static object? Read(DynamicRecord record, string name)
    {
        try
        {
            return record.GetValue(name);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    // a formula's value as a value of the property's type
    private static object? Convert(DynamicPropertyDefinition property, object? value)
    {
        if (value is null)
        {
            return null;
        }

        var type = new FormulaException(FormulaErrorKind.Type, $"The formula of '{property.Name}' gives no value of its type ({property.Type}).");
        try
        {
            return property.Type switch
            {
                DynamicPropertyType.Number or DynamicPropertyType.Money => Fit(property, value as decimal? ?? throw type),
                DynamicPropertyType.Integer => value is decimal number ? (long)Math.Round(number, MidpointRounding.AwayFromZero) : throw type,
                DynamicPropertyType.Boolean => value as bool? ?? throw type,
                DynamicPropertyType.Date => value switch { DateOnly date => date, DateTimeOffset time => DateOnly.FromDateTime(time.UtcDateTime), _ => throw type },
                DynamicPropertyType.DateTime => value switch { DateTimeOffset time => time, DateOnly date => new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero), _ => throw type },
                _ => value as string ?? Values.Text(value),
            };
        }
        catch (OverflowException)
        {
            throw new FormulaException(FormulaErrorKind.Overflow, $"The formula of '{property.Name}' gives a number too large for it.");
        }
    }

    /// <summary>The largest amount a number column holds (decimal(28,8)): 10^20.</summary>
    internal const decimal Largest = 100_000_000_000_000_000_000m;

    // a number as the column keeps it: rounded to its scale, so a computation again finds the stored value the same; one the column cannot hold is an error
    internal static decimal Fit(DynamicPropertyDefinition property, decimal number)
    {
        var rounded = Math.Round(number, DynamicClrTypes.Scale, MidpointRounding.AwayFromZero);
        return Math.Abs(rounded) < Largest ? rounded : throw new FormulaException(FormulaErrorKind.Overflow, $"The formula of '{property.Name}' gives a number too large for it.");
    }

    private static JsonElement? Element(DynamicListValue value, DynamicListAttribute attribute, DateOnly at)
    {
        if (!ValueListHandlers.ReadAttributes(value.Attributes).TryGetValue(attribute.Name, out var element))
        {
            return null;
        }

        return !attribute.PerPeriod ? element : PeriodValues.Periods(element) is { } periods ? PeriodValues.At(periods, at) : null;
    }

    private async Task<Dictionary<string, DynamicValueList>> ListsAsync(CancellationToken cancellationToken) =>
        _lists ??= await db.Set<DynamicValueList>().AsNoTracking().ToDictionaryAsync(l => l.Key, StringComparer.Ordinal, cancellationToken);

    private async Task<Dictionary<string, IReadOnlyList<DynamicPeriodValue>>> ConstantsAsync(CancellationToken cancellationToken) =>
        _constants ??= (await db.Set<DynamicConstant>().AsNoTracking().ToListAsync(cancellationToken))
            .ToDictionary(c => c.Name, c => (IReadOnlyList<DynamicPeriodValue>)(ValueListHandlers.Json<List<DynamicPeriodValue>>(c.Values) ?? []), StringComparer.OrdinalIgnoreCase);

    private async Task LoadValuesAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        var missing = ids.Where(id => !_values.ContainsKey(id)).Distinct().ToList();
        if (missing.Count == 0)
        {
            return;
        }

        var rows = await db.Set<DynamicListValue>().AsNoTracking().Where(v => missing.Contains(v.Id)).ToDictionaryAsync(v => v.Id, cancellationToken);
        foreach (var id in missing)
        {
            _values[id] = rows.GetValueOrDefault(id);
        }
    }

    private Task<DynamicRecord?> TrackedAsync(DynamicSetModel set, Guid id, CancellationToken cancellationToken) =>
        Generic<DynamicRecord?>(nameof(OneTrackedAsync), set.ClrType, Services.DbContextFor(set.ClrType), id, cancellationToken);

    private static Task<TResult> Generic<TResult>(string method, Type type, params object?[] arguments) =>
        (Task<TResult>)typeof(RecordFormulas).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(type).Invoke(null, arguments)!;

    // the tenant's (the filters of the context), whoever saves; what the scope changed already, as it is now
    private static async Task<DynamicRecord?> OneTrackedAsync<T>(DbContext context, Guid id, CancellationToken cancellationToken)
        where T : DynamicRecord =>
        context.ChangeTracker.Entries<T>().FirstOrDefault(e => e.Entity.Id == id && e.State != EntityState.Deleted)?.Entity
        ?? await context.Set<T>().AsTracking().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    private static Task<int> CountChildrenAsync<T>(DbContext context, Guid owner, CancellationToken cancellationToken)
        where T : DynamicRecord =>
        context.Set<T>().CountAsync(r => r.OwnerId == owner, cancellationToken);

    // the records under an owner as the scope has them: loaded ones as they are now, new ones too, deleted ones not
    private static async Task<List<DynamicRecord>> ChildrenAsync<T>(DbContext context, Guid owner, CancellationToken cancellationToken)
        where T : DynamicRecord
    {
        await context.Set<T>().AsTracking().Where(r => r.OwnerId == owner).LoadAsync(cancellationToken);
        return [.. context.ChangeTracker.Entries<T>().Where(e => e.State != EntityState.Deleted && e.Entity.OwnerId == owner).Select(e => (DynamicRecord)e.Entity)];
    }

    private static async Task<object?> OneAsync<T>(DbContext context, Guid id, CancellationToken cancellationToken)
        where T : class =>
        context.ChangeTracker.Entries<T>().FirstOrDefault(e => e.State != EntityState.Deleted && Equals(e.Property(nameof(Entity.Id)).CurrentValue, id))?.Entity
        ?? await context.Set<T>().AsNoTracking().FirstOrDefaultAsync(e => EF.Property<Guid>(e, nameof(Entity.Id)) == id, cancellationToken);

    // a reader's view: the rows the user sees through the set (tenant, row filters, data filters), untracked
    private static async Task<object?> VisibleOneAsync<T>(IServiceProvider services, Guid id, CancellationToken cancellationToken)
        where T : class =>
        await (await ODataEntityAccess.VisibleAsync<T>(services, cancellationToken)).FirstOrDefaultAsync(e => EF.Property<Guid>(e, nameof(Entity.Id)) == id, cancellationToken);

    // null: more than MostChildren
    private static async Task<List<DynamicRecord>?> VisibleChildrenAsync<T>(IServiceProvider services, Guid owner, CancellationToken cancellationToken)
        where T : DynamicRecord
    {
        var rows = await (await ODataEntityAccess.VisibleAsync<T>(services, cancellationToken)).Where(r => r.OwnerId == owner).Take(MostChildren + 1).ToListAsync(cancellationToken);
        return rows.Count > MostChildren ? null : [.. rows];
    }

    /// <summary>
    /// One evaluation: the values of the record with what is written and computed so far, and what it reads, loaded before. <paramref name="Viewer"/>:
    /// read as the current user (a mapping), not as the record's own formulas (one value for everyone).
    /// </summary>
    private sealed class Run(RecordFormulas owner, DynamicSetModel set, DynamicSchemaDefinition definition, DynamicRecord record, Dictionary<string, object?> values, bool Viewer = false)
        : IFormulaContext
    {
        private readonly Dictionary<(Type Type, Guid Id), object?> _records = [];
        private readonly Dictionary<string, List<DynamicRecord>?> _children = new(StringComparer.Ordinal);
        private HashSet<(Type Type, Guid Id)>? _missingRecords;
        private HashSet<Guid>? _missingValues;

        /// <summary>Loads what the paths lead to, a level a round (a path has at most <see cref="FormulaRules.MostSegments"/> names), and the children.</summary>
        public async Task PreloadAsync(IEnumerable<Formula> formulas, IEnumerable<DynamicPropertyDefinition> series, CancellationToken cancellationToken)
        {
            var all = formulas.ToList();
            await owner.ListsAsync(cancellationToken);
            if (all.Any(f => f.Constants.Count > 0))
            {
                await owner.ConstantsAsync(cancellationToken);
            }

            foreach (var (name, _) in all.SelectMany(f => f.Children))
            {
                if (owner.Runtime.Current.Find(name) is { } children && !_children.ContainsKey(children.Schema.Key))
                {
                    _children[children.Schema.Key] = Viewer
                        ? await Generic<List<DynamicRecord>?>(nameof(VisibleChildrenAsync), children.ClrType, owner.Services, record.Id, cancellationToken)
                        : await Generic<List<DynamicRecord>>(nameof(ChildrenAsync), children.ClrType, owner.Services.DbContextFor(children.ClrType), record.Id, cancellationToken);
                }
            }

            var paths = all.SelectMany(f => f.Paths).Concat(series.SelectMany(s => Periods(s.TimeSeries!))).Distinct().ToList();
            var today = FormulaScope.On(owner.Today);
            for (var round = 0; round <= FormulaRules.MostSegments; round++)
            {
                (_missingRecords, _missingValues) = ([], []);
                foreach (var path in paths)
                {
                    try
                    {
                        Walk(path, today);
                    }
                    catch (FormulaException)
                    {
                        // the evaluation says it
                    }
                }

                // the labels of the values the children have
                foreach (var (name, member) in all.SelectMany(f => f.Children).Where(c => c.Member is not null))
                {
                    try
                    {
                        Children(name, member, today);
                    }
                    catch (FormulaException)
                    {
                    }
                }

                var (records, listValues) = (_missingRecords, _missingValues);
                (_missingRecords, _missingValues) = (null, null);
                if (records.Count == 0 && listValues.Count == 0)
                {
                    break;
                }

                foreach (var (type, id) in records)
                {
                    _records[(type, id)] = Viewer
                        ? await Generic<object?>(nameof(VisibleOneAsync), type, owner.Services, id, cancellationToken)
                        : await Generic<object?>(nameof(OneAsync), type, owner.Services.DbContextFor(type), id, cancellationToken);
                }

                await owner.LoadValuesAsync(listValues, cancellationToken);
            }
        }

        public object? Value(FormulaPath path, FormulaScope scope) => Walk(path, scope);

        public object? Constant(string name, DateOnly at) =>
            owner._constants?.GetValueOrDefault(name) is { } periods
                ? PeriodValues.At(periods, at) is { } element ? PeriodValues.Read(element, null) : null
                : throw new FormulaException(FormulaErrorKind.UnknownName, $"There is no constant '{name}'.");

        public IReadOnlyList<object?> Children(string set, string? member, FormulaScope scope)
        {
            if (owner.Runtime.Current.Find(set) is not { } model || !_children.TryGetValue(model.Schema.Key, out var rows))
            {
                return [];
            }

            if (rows is null)
            {
                throw new FormulaException(FormulaErrorKind.Overflow, $"More than {MostChildren} records of {set} belong to the record.");
            }

            var found = new List<object?>(rows.Count);
            foreach (var row in rows)
            {
                if (member is null)
                {
                    found.Add(true);
                    continue;
                }

                var childDefinition = model.Definition(RecordHandlers.Version(model, row));
                if (childDefinition.Properties.FirstOrDefault(p => Named(p, member)) is not { } property)
                {
                    found.Add(null);
                    continue;
                }

                if (DynamicDefinitionRules.Restricted(childDefinition).Contains(property.Name))
                {
                    throw new FormulaException(FormulaErrorKind.UnknownName, $"'{member}' of {set} is not for everyone to read.");
                }

                found.Add(ValueOf(property, Read(row, property.Name), scope));
            }

            return found;
        }

        /// <summary>The first day of each month of the series' period; none while a date of it has no value.</summary>
        /// <exception cref="FormulaException">The period has more than <see cref="DynamicTimeSeries.MostMonths"/> months.</exception>
        public IReadOnlyList<DateOnly> Months(DynamicPropertyDefinition property)
        {
            var today = FormulaScope.On(owner.Today);
            return Date(Walk(Path(property.TimeSeries!.From), today)) is not { } from || Date(Walk(Path(property.TimeSeries.To), today)) is not { } to || from > to
                ? []
                : DynamicSeriesValues.Months(from, to) ?? throw new FormulaException(FormulaErrorKind.Overflow, $"The period of '{property.Name}' has more than {DynamicTimeSeries.MostMonths} months.");
        }

        /// <summary>A series computed month by month: in each, values with a period are those of the month, another series the value of the month.</summary>
        public string? Series(DynamicPropertyDefinition property, Formula formula, Outcome outcome)
        {
            var months = Months(property);
            outcome.Months[property.Name] = [.. months.Select(DynamicSeriesValues.Month)];
            var computed = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
            foreach (var month in months)
            {
                switch (formula.Evaluate(this, new FormulaScope(owner.Today, month, Monthly: true)))
                {
                    case null:
                        break;
                    case decimal number:
                        computed[DynamicSeriesValues.Month(month)] = Fit(property, number);
                        break;
                    default:
                        throw new FormulaException(FormulaErrorKind.Type, $"The formula of '{property.Name}' gives no number for a month.");
                }
            }

            return DynamicSeriesValues.Write(computed);
        }

        private static DateOnly? Date(object? value) => value switch
        {
            DateOnly date => date,
            DateTimeOffset time => DateOnly.FromDateTime(time.UtcDateTime),
            _ => null,
        };

        private static FormulaException Unknown(FormulaPath path) => new(FormulaErrorKind.UnknownName, $"{{{path.Text}}} is no value.");

        private object? Own(string name) => values.TryGetValue(name, out var value) ? value : Read(record, name);

        private object? Walk(FormulaPath path, FormulaScope scope)
        {
            object source = record;
            var (model, version, self, i) = ((DynamicSetModel?)set, definition, true, 0);
            if (path.IsOwner)
            {
                if (path.Segments.Count == 1 || OwnerRules.Belongs(definition) is not { } belongs)
                {
                    throw Unknown(path);
                }

                if (Own(belongs.Name) is not Guid id || !Target(belongs.Reference!.Target, id, out source, out model, out version))
                {
                    return null;
                }

                (self, i) = (false, 1);
            }

            for (; i < path.Segments.Count; i++)
            {
                var (name, last) = (path.Segments[i], i == path.Segments.Count - 1);
                if (model is null)
                {
                    return last ? Member(source, name) : throw Unknown(path);
                }

                var property = version.Properties.FirstOrDefault(p => Named(p, name)) ?? throw Unknown(path);
                if (!self && DynamicDefinitionRules.Restricted(version).Contains(property.Name))
                {
                    throw Unknown(path);
                }

                var value = self ? Own(property.Name) : Read((DynamicRecord)source, property.Name);
                switch (property.Type)
                {
                    case DynamicPropertyType.Files:
                        throw Unknown(path);
                    case DynamicPropertyType.ValueList when !last:
                        return i + 1 == path.Segments.Count - 1 ? Attribute(property, value, path.Segments[i + 1], scope) : throw Unknown(path);
                    case DynamicPropertyType.Reference when !last:
                        if (value is not Guid id || !Target(property.Reference!.Target, id, out source, out model, out version))
                        {
                            return null;
                        }

                        self = false;
                        continue;
                    default:
                        return last ? ValueOf(property, value, scope) : throw Unknown(path);
                }
            }

            throw Unknown(path);
        }

        // a series reads as its aggregate, or as the value of the month a series is computed for; a list value as its label
        private object? ValueOf(DynamicPropertyDefinition property, object? value, FormulaScope scope)
        {
            switch (property.Type)
            {
                case DynamicPropertyType.TimeSeries:
                    SortedDictionary<string, decimal> months;
                    try
                    {
                        months = DynamicSeriesValues.Parse(value as string);
                    }
                    catch (FormatException)
                    {
                        throw new FormulaException(FormulaErrorKind.Type, $"'{property.Name}' is no time series.");
                    }

                    try
                    {
                        return scope.Monthly
                            ? months.TryGetValue(DynamicSeriesValues.Month(scope.At), out var month) ? month : null
                            : DynamicSeriesValues.Aggregate(months, property.TimeSeries?.Aggregate ?? DynamicSeriesAggregate.Sum);
                    }
                    catch (OverflowException)
                    {
                        throw new FormulaException(FormulaErrorKind.Overflow, $"The months of '{property.Name}' add up to a number too large.");
                    }
                case DynamicPropertyType.ValueList:
                    return value is Guid id ? ListValue(id)?.Label : null;
                default:
                    return value;
            }
        }

        private object? Attribute(DynamicPropertyDefinition property, object? value, string name, FormulaScope scope)
        {
            if (value is not Guid id || ListValue(id) is not { } row)
            {
                return null;
            }

            if (name.Equals("Label", StringComparison.OrdinalIgnoreCase))
            {
                return row.Label;
            }

            if (property.ValueList is null || owner._lists?.GetValueOrDefault(property.ValueList) is not { } list)
            {
                return null;
            }

            var attribute = ValueListHandlers.Attributes(list).FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                ?? throw new FormulaException(FormulaErrorKind.UnknownName, $"The value list '{list.Key}' has no attribute '{name}'.");
            return Element(row, attribute, scope.At) is { } element ? PeriodValues.Read(element, attribute.Type) : null;
        }

        private DynamicListValue? ListValue(Guid id)
        {
            if (owner._values.TryGetValue(id, out var row))
            {
                return row;
            }

            _missingValues?.Add(id);
            return null;
        }

        // a schema's record (also of an archived schema), else an entity of the app's code with a key that is a Guid
        private bool Target(string target, Guid id, out object source, out DynamicSetModel? model, out DynamicSchemaDefinition version)
        {
            (source, model, version) = (null!, null, definition);
            var type = owner.Runtime.Current.ByKey(target)?.ClrType ?? owner.Registry.Find(target)?.EntityType;
            if (type is null || type.GetProperty(nameof(Entity.Id))?.PropertyType != typeof(Guid))
            {
                return false;
            }

            if (!_records.TryGetValue((type, id), out var found))
            {
                _missingRecords?.Add((type, id));
                return false;
            }

            if (found is null)
            {
                return false;
            }

            source = found;
            if (found is DynamicRecord row)
            {
                model = owner.Runtime.Current.Find(row.GetType());
                if (model is null)
                {
                    return false;
                }

                version = model.Definition(RecordHandlers.Version(model, row));
            }

            return true;
        }

        // a member of an entity of the app's code that everyone who sees its set may read
        private object? Member(object entity, string name)
        {
            var property = entity.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            return property is null || !OData.Transfer.Import.ImportField.IsSimple(property.PropertyType) || property.IsDefined(typeof(SensitiveAttribute))
                   || owner.Registry.Find(entity.GetType()) is not { } registration || registration.HiddenProperties.Contains(property.Name)
                   || registration.ProtectedProperties.ContainsKey(property.Name)
                ? throw new FormulaException(FormulaErrorKind.UnknownName, $"'{name}' cannot be read.")
                : property.GetValue(entity);
        }
    }
}
