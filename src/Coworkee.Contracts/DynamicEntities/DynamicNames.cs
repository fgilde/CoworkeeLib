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

    /// <summary>The name is a C# keyword, in whatever casing.</summary>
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

    // the reserved words of C#; contextual ones (value, record, ...) are names like any other
    private static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
        "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock", "long",
        "namespace", "new", "null", "object", "operator", "out", "override", "params", "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short", "sizeof",
        "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void",
        "volatile", "while",
    };

    /// <summary>The members every record has, in any casing: no property is named like one.</summary>
    public static IReadOnlySet<string> Reserved => ReservedNames;

    /// <summary>Whether a property may have the name: null, or the code of what is wrong (<see cref="Invalid"/>, <see cref="IsReserved"/>, <see cref="IsKeyword"/>).</summary>
    public static string? Check(string name) => CheckSchema(name) ?? (ReservedNames.Contains(name) ? IsReserved : null);

    /// <summary>Whether a schema key or an entity set may have the name: null, <see cref="Invalid"/> or <see cref="IsKeyword"/>. Whether another one has it is a rule of the server.</summary>
    public static string? CheckSchema(string name) => name is null || !Name().IsMatch(name) ? Invalid : Keywords.Contains(name) ? IsKeyword : null;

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

    [GeneratedRegex("^[A-Z][A-Za-z0-9]{0,59}$", RegexOptions.CultureInvariant)]
    private static partial Regex Name();
}
