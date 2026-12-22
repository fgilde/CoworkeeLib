using System.Text.RegularExpressions;

namespace Coworkee.Contracts.DynamicEntities;

/// <summary>
/// The names of a schema: which a property, a schema key or an entity set may have, and which members of the record type and columns of the table
/// follow from a property. Server and client name them the same way.
/// </summary>
public static partial class DynamicNames
{
    /// <summary>The name is not a capital letter followed by up to 59 letters and digits.</summary>
    public const string Invalid = "dynamic.name_invalid";

    /// <summary>The name is a member every record has (<see cref="Reserved"/>).</summary>
    public const string IsReserved = "dynamic.name_reserved";

    /// <summary>The name is a word the query languages read as an operator or a literal (<see cref="QueryWords"/>).</summary>
    public const string IsKeyword = "dynamic.name_keyword";

    /// <summary>What <see cref="Columns(DynamicColumn)"/> puts behind the name of a money column.</summary>
    public const string CurrencySuffix = "Currency";

    /// <summary>What a reference's key has behind the name of the property.</summary>
    public const string KeySuffix = "Id";

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Id", "TenantId", "CreatedAt", "CreatedBy", "ModifiedAt", "ModifiedBy", "IsDeleted", "DeletedAt", "DeletedBy", "Version", "SchemaVersion", "OwnerId", "Display", "ChildVersions",
        "Schema", "Values", "GetValue", "SetValue", "Equals", "GetHashCode", "GetType", "ToString", "MemberwiseClone", "Finalize",
    };

    // Only what really cannot be asked for (NamesTests asks both parsers for every one of them, and for the names that are fine):
    // OData reads "not" as its operator and, on a route with lower camel case, "true", "false" and "null" as literals, "INF" and "NaN" as numbers;
    // System.Linq.Dynamic.Core (Where(string) of the developer API) reads the others as operators in any casing, also behind "it.".
    // C# keywords are fine: the type is emitted, not compiled. "It", "Parent", "Root", "New", "Is", "As" work in Where(string) as "it.Parent".
    private static readonly HashSet<string> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        "Not", "True", "False", "Null", "INF", "NaN",
        "And", "Or", "Eq", "Ne", "Neq", "Lt", "Le", "Gt", "Ge", "Mod", "Equal", "NotEqual", "LessThan", "LessThanEqual", "GreaterThan", "GreaterThanEqual", "AndAlso", "OrElse",
    };

    /// <summary>The members every record has, in any casing: no property is named like one.</summary>
    public static IReadOnlySet<string> Reserved => ReservedNames;

    /// <summary>The names no property has because a filter could not ask for them, in any casing: operators and literals of OData and of <c>Where(string)</c>.</summary>
    public static IReadOnlySet<string> QueryWords => Words;

    /// <summary>Whether a property may have the name: null, or the code of what is wrong (<see cref="Invalid"/>, <see cref="IsReserved"/>, <see cref="IsKeyword"/>).</summary>
    public static string? Check(string name) => CheckSchema(name) ?? (ReservedNames.Contains(name) ? IsReserved : Words.Contains(name) ? IsKeyword : null);

    /// <summary>Whether a schema key or an entity set may have the name: null or <see cref="Invalid"/>. Whether another one has it is a rule of the server.</summary>
    public static string? CheckSchema(string name) => name is null || !Name().IsMatch(name) ? Invalid : null;

    /// <summary>
    /// Whether a constant may have the name: null or <see cref="Invalid"/>. A capital letter, then letters, digits and <c>_</c> (60 at most): formulas
    /// read it as text (<c>const("VatRate")</c>), and addresses of other tools name it as they write it (<c>{{WAY2OFD_URL}}</c>).
    /// </summary>
    public static string? CheckConstant(string name) => name is null || !ConstantName().IsMatch(name) ? Invalid : null;

    /// <summary>
    /// The members of the record type a property takes: its name; money also <c>NameCurrency</c>; a reference its key <c>NameId</c> and the navigation
    /// <c>Name</c> (only a reference to a schema gets the navigation, the name is taken either way); "belongs to" only the navigation (its key is
    /// <c>OwnerId</c>); files none.
    /// </summary>
    public static IReadOnlyList<string> Members(DynamicPropertyDefinition property) => Members(property.Name, property.Type, property.Reference?.BelongsTo ?? false);

    /// <summary>The same for a column: <paramref name="name"/> is the member the column plan gives it (the property's name, or <c>Name_Old</c> once no property of the current version uses it).</summary>
    public static IReadOnlyList<string> Members(string name, DynamicPropertyType type, bool belongsTo = false) =>
        type == DynamicPropertyType.Reference ? [.. Columns(name, type, belongsTo), name] : Columns(name, type, belongsTo);

    /// <summary>
    /// The columns of the table behind one column record, in the order of <see cref="Members(string, DynamicPropertyType, bool)"/>: <c>Name</c>; money
    /// <c>Name</c> (amount) and <c>NameCurrency</c>; a reference <c>NameId</c>; none for "belongs to" (the value is in <c>OwnerId</c>) and for files.
    /// </summary>
    public static IReadOnlyList<string> Columns(string name, DynamicPropertyType type, bool belongsTo = false) => type switch
    {
        DynamicPropertyType.Files => [],
        DynamicPropertyType.Reference => belongsTo ? [] : [name + KeySuffix],
        DynamicPropertyType.Money => [name, name + CurrencySuffix],
        _ => [name],
    };

    /// <inheritdoc cref="Columns(string, DynamicPropertyType, bool)"/>
    public static IReadOnlyList<string> Columns(DynamicColumn column) => Columns(column.Name, column.Type, column.BelongsTo);

    /// <summary>
    /// The plural of a name as the code builder makes it (<c>Order</c> → <c>Orders</c>, <c>Company</c> → <c>Companies</c>, <c>Box</c> → <c>Boxes</c>):
    /// the entity set a new schema is offered. English only; the administrator changes it where it does not fit.
    /// </summary>
    public static string Plural(string name) => name switch
    {
        "" => name,
        [.., not ('a' or 'e' or 'i' or 'o' or 'u'), 'y'] => name[..^1] + "ies",
        [.., 's'] or [.., 'x'] or [.., 'z'] or [.., 'c', 'h'] or [.., 's', 'h'] => name + "es",
        _ => name + "s",
    };

    /// <summary>
    /// A name from a title: its words in PascalCase, letters and digits only (umlauts as ae/oe/ue, ß as ss, accents dropped), starting with a
    /// letter, at most 60 characters (<c>Umzugskunde</c>, <c>Moving customer</c> → <c>MovingCustomer</c>). Empty when the title has no letter.
    /// </summary>
    public static string FromTitle(string? title)
    {
        var text = (title ?? string.Empty).Replace("ä", "ae").Replace("ö", "oe").Replace("ü", "ue").Replace("Ä", "Ae").Replace("Ö", "Oe").Replace("Ü", "Ue").Replace("ß", "ss")
            .Normalize(System.Text.NormalizationForm.FormD);
        var name = new System.Text.StringBuilder();
        var upper = true;
        foreach (var c in text)
        {
            if (c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' || (char.IsAsciiDigit(c) && name.Length > 0))
            {
                name.Append(upper ? char.ToUpperInvariant(c) : c);
                upper = false;
            }
            else if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                // a space, a hyphen, a digit before the first letter: the next letter starts a word
                upper = true;
            }
        }

        return name.Length > 60 ? name.ToString(0, 60) : name.ToString();
    }

    // \z, not $: a name with a line break behind it is none
    [GeneratedRegex(@"^[A-Z][A-Za-z0-9]{0,59}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Name();

    [GeneratedRegex(@"^[A-Z][A-Za-z0-9_]{0,59}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ConstantName();
}
