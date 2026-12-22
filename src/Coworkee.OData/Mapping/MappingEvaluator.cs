using System.Reflection;
using System.Text.Json;
using Coworkee.Contracts.Data;
using Coworkee.Core.Results;
using Coworkee.Domain;
using Coworkee.Formulas;
using Coworkee.OData.Transfer.Import;

namespace Coworkee.OData.Mapping;

/// <summary>What one source gave: per target its value (a value of the formula language: decimal, string, bool, DateOnly, DateTimeOffset or null) or why not.</summary>
public sealed record MappedValues(IReadOnlyDictionary<string, object?> Values, IReadOnlyDictionary<string, string> Errors)
{
    public bool IsValid => Errors.Count == 0;
}

/// <summary>
/// Answers the formulas of a mapping for the records of some sets (Coworkee.DynamicEntities for its records: value list labels and attributes,
/// references, the owner, children and constants). Without one, a compiled record answers its members, references and collections the user may
/// read (<see cref="CompiledMappingSource"/>).
/// </summary>
public interface IMappingSourceContext
{
    bool Handles(Type entityType);

    /// <summary>The names a formula may start with, for the current user.</summary>
    Task<IReadOnlyCollection<string>> ReadableAsync(Type entityType, CancellationToken cancellationToken);

    /// <summary>What a formula may name, for an editor (<see cref="FormulaFieldDto"/>), as the current user; null: worked out from the model like a compiled set.</summary>
    Task<IReadOnlyList<FormulaFieldDto>?> FieldsAsync(Type entityType, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<FormulaFieldDto>?>(null);

    /// <summary>One context per record, with what the formulas read loaded before.</summary>
    Task<IReadOnlyList<IFormulaContext>> ContextsAsync(IReadOnlyList<object> records, IReadOnlyList<Formula> formulas, CancellationToken cancellationToken);
}

/// <summary>
/// The constants administrators define (with the dynamic entities: a name and a value per period, <c>const("Name")</c> in formulas), for what reads
/// them outside a formula, like the <c>{{Name}}</c> placeholders of an external API's address. Registered by the dynamic entities.
/// </summary>
public interface IFormulaConstants
{
    /// <summary>Whether the constant exists, and its value on <paramref name="at"/> as invariant text (null when no period holds then).</summary>
    Task<(bool Found, string? Value)> ValueAsync(string name, DateOnly at, CancellationToken cancellationToken);
}

/// <summary>
/// Evaluates mapping rules (a formula per target): against the records of a registered entity set as the current user, or against any values
/// (a dictionary or JSON, e.g. the cells of an import or the body of an answer). Nothing is swallowed: a rule that cannot be computed names its
/// target and why.
/// </summary>
public sealed class MappingEvaluator(IServiceProvider services, ODataEntityRegistry registry, IEnumerable<IMappingSourceContext> sources, TimeProvider clock)
{
    /// <summary>The most rules of one mapping.</summary>
    public const int MostRules = 200;

    /// <summary>The longest formula of a rule.</summary>
    public const int MostFormulaLength = 2000;

    /// <summary>
    /// The rules against values: <c>{Name}</c> is the entry of that name (without regard to case), <c>{Name.Inner}</c> walks into a nested
    /// dictionary or JSON object. Numbers of any kind are numbers, a JSON text a text.
    /// </summary>
    public static MappedValues Evaluate(IReadOnlyDictionary<string, object?> values, IReadOnlyList<MappingRule> rules, DateOnly today) =>
        Evaluate(Parse(rules, null), new ValuesContext(values), today);

    /// <summary>
    /// The rules against records of <paramref name="sourceSet"/> as the current user: refused when he may not read the set; a formula that starts
    /// with a member he may not read is an error of its rule (also when nobody may read it).
    /// </summary>
    public async Task<Result<IReadOnlyList<MappedValues>>> EvaluateAsync(string sourceSet, IReadOnlyList<object> records, IReadOnlyList<MappingRule> rules, CancellationToken cancellationToken)
    {
        var readable = await ReadableAsync(sourceSet, cancellationToken);
        if (!readable.IsSuccess)
        {
            return readable.Error!;
        }

        var entity = registry.Find(sourceSet)!.EntityType;
        var parsed = Parse(rules, readable.Value);
        var formulas = parsed.Select(p => p.Formula).OfType<Formula>().ToList();
        var contexts = sources.FirstOrDefault(s => s.Handles(entity)) is { } source
            ? await source.ContextsAsync(records, formulas, cancellationToken)
            : await new CompiledMappingSource(services, registry).ContextsAsync(entity, records, formulas, cancellationToken);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        return contexts.Select(context => Evaluate(parsed, context, today)).ToList();
    }

    /// <summary>The names a formula over the set may start with, for the current user; refused when he may not read the set.</summary>
    public async Task<Result<IReadOnlyCollection<string>>> ReadableAsync(string sourceSet, CancellationToken cancellationToken)
    {
        if (registry.Find(sourceSet) is not { } set)
        {
            return Error.NotFound("mapping.unknown_set", $"There is no set '{sourceSet}'.");
        }

        if (!await ODataEntityAccess.IsGrantedAsync(services, set.EntityType, cancellationToken))
        {
            return Error.Forbidden("mapping.forbidden", $"You may not read {set.EntitySet}.");
        }

        if (sources.FirstOrDefault(s => s.Handles(set.EntityType)) is { } source)
        {
            return Result<IReadOnlyCollection<string>>.Success(await source.ReadableAsync(set.EntityType, cancellationToken));
        }

        return Result<IReadOnlyCollection<string>>.Success(await new CompiledMappingSource(services, registry).ReadableAsync(set.EntityType, cancellationToken));
    }

    /// <summary>
    /// What a formula over the set may name, for an editor's completion and field explorer, as the current user: the names of
    /// <see cref="ReadableAsync"/>, the members of the records they refer to (up to three steps) and the collections for <c>children("Set")</c>.
    /// </summary>
    public async Task<Result<IReadOnlyList<FormulaFieldDto>>> FieldsAsync(string sourceSet, CancellationToken cancellationToken)
    {
        var readable = await ReadableAsync(sourceSet, cancellationToken);
        if (!readable.IsSuccess)
        {
            return readable.Error!;
        }

        var entity = registry.Find(sourceSet)!.EntityType;
        var fields = sources.FirstOrDefault(s => s.Handles(entity)) is { } source ? await source.FieldsAsync(entity, cancellationToken) : null;
        return Result<IReadOnlyList<FormulaFieldDto>>.Success(fields ?? await new CompiledMappingSource(services, registry).FieldsAsync(entity, cancellationToken));
    }

    /// <summary>The simple members of a compiled set the current user may read: not hidden, not sensitive, not denied to him.</summary>
    public static async Task<IReadOnlySet<string>> MembersAsync(IServiceProvider services, ODataEntityRegistration set, CancellationToken cancellationToken)
    {
        var denied = await ODataEntityAccess.DeniedPropertiesAsync(services, set.EntityType, cancellationToken);
        return set.EntityType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => ImportField.IsSimple(p.PropertyType) && !p.IsDefined(typeof(SensitiveAttribute)) && !set.HiddenProperties.Contains(p.Name) && !denied.Contains(p.Name))
            .Select(p => p.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The first problem of a rule's formula (syntax, a name the source does not offer), or null.</summary>
    public static string? Problem(MappingRule rule, IReadOnlyCollection<string>? readable) => Parse([rule], readable)[0].Error;

    private sealed record Parsed(string Target, Formula? Formula, string? Error);

    private static List<Parsed> Parse(IReadOnlyList<MappingRule> rules, IReadOnlyCollection<string>? readable) =>
    [
        .. rules.Select(rule =>
        {
            if (rule.Formula?.Length > MostFormulaLength)
            {
                return new Parsed(rule.Target, null, $"A formula has at most {MostFormulaLength} characters.");
            }

            if (!Formula.TryParse(rule.Formula ?? string.Empty, out var formula, out var error))
            {
                return new Parsed(rule.Target, null, error!.Message);
            }

            var unknown = readable is null ? null : formula!.Properties.FirstOrDefault(name => !readable.Contains(name));
            return unknown is null ? new Parsed(rule.Target, formula, null) : new Parsed(rule.Target, null, $"'{unknown}' cannot be read.");
        }),
    ];

    private static MappedValues Evaluate(List<Parsed> rules, IFormulaContext context, DateOnly today)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        var errors = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var rule in rules)
        {
            if (rule.Formula is null)
            {
                errors[rule.Target] = rule.Error!;
                continue;
            }

            try
            {
                values[rule.Target] = rule.Formula.Evaluate(context, FormulaScope.On(today));
            }
            catch (FormulaException e)
            {
                errors[rule.Target] = e.Message;
            }
        }

        return new MappedValues(values, errors);
    }

    /// <summary>Values by name; a path walks into nested dictionaries and JSON objects. No constants, no children.</summary>
    private sealed class ValuesContext(IReadOnlyDictionary<string, object?> values) : IFormulaContext
    {
        public object? Value(FormulaPath path, FormulaScope scope)
        {
            object? current = values;
            foreach (var name in path.Segments)
            {
                current = current switch
                {
                    IReadOnlyDictionary<string, object?> map => Find(map, name, path),
                    JsonElement { ValueKind: JsonValueKind.Object } json => Find(json, name, path),
                    _ => throw Unknown(path),
                };
            }

            return current is JsonElement element ? Json(element) : Values.Normalize(current);
        }

        public object? Constant(string name, DateOnly at) => throw new FormulaException(FormulaErrorKind.UnknownName, $"There is no constant '{name}' here.");

        public IReadOnlyList<object?> Children(string set, string? member, FormulaScope scope) =>
            throw new FormulaException(FormulaErrorKind.UnknownName, $"There are no records of {set} here.");

        private static object? Find(IReadOnlyDictionary<string, object?> map, string name, FormulaPath path) =>
            map.TryGetValue(name, out var value) ? value
            : map.FirstOrDefault(e => e.Key.Equals(name, StringComparison.OrdinalIgnoreCase)) is { Key: not null } entry ? entry.Value
            : throw Unknown(path);

        private static JsonElement Find(JsonElement json, string name, FormulaPath path)
        {
            foreach (var property in json.EnumerateObject())
            {
                if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    return property.Value;
                }
            }

            throw Unknown(path);
        }

        private static object? Json(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Number => element.GetDecimal(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Array => element.EnumerateArray().Select(Json).ToList(),
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            _ => throw new FormulaException(FormulaErrorKind.Type, "An object is no value; name one of its members."),
        };

        private static FormulaException Unknown(FormulaPath path) => new(FormulaErrorKind.UnknownName, $"{{{path.Text}}} is no value.");
    }
}
