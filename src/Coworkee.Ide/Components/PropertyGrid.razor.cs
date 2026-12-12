using System.Text.RegularExpressions;
using Coworkee.Cli.Spec;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Ide.Components;

/// <summary>The properties of a new or existing entity; <see cref="Errors"/> says which rows keep the form from being sent.</summary>
public partial class PropertyGrid
{
    private static readonly HashSet<string> Keywords =
    [
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const", "continue", "decimal", "default", "delegate", "do", "double",
        "else", "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is",
        "lock", "long", "namespace", "new", "null", "object", "operator", "out", "override", "params", "private", "protected", "public", "readonly", "ref", "return", "sbyte",
        "sealed", "short", "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe",
        "ushort", "using", "virtual", "void", "volatile", "while",
    ];

    // the base entity has them
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase) { "Id", "TenantId" };

    [Parameter, EditorRequired] public List<PropertySpec> Properties { get; set; } = [];

    [Parameter] public IReadOnlyList<KnownEntity> Entities { get; set; } = [];

    /// <summary>Enums the app has already.</summary>
    [Parameter] public IReadOnlyList<string> Enums { get; set; } = [];

    /// <summary>Values of enums the grid introduces (name → "Open,Paid"); they go to <c>--enum</c>.</summary>
    [Parameter] public Dictionary<string, string> NewEnums { get; set; } = [];

    [Parameter] public EventCallback Changed { get; set; }

    [Inject] private IdeLocalizer L { get; set; } = null!;

    /// <summary>The first problem of each row that has one (English text, the key of its translation); empty when the grid can be sent.</summary>
    public static IReadOnlyDictionary<int, string> Errors(IReadOnlyList<PropertySpec> properties, IReadOnlyList<string> enums, IReadOnlyDictionary<string, string> newEnums)
    {
        var errors = new Dictionary<int, string>();
        for (var index = 0; index < properties.Count; index++)
        {
            var property = properties[index];
            var error = property.Name switch
            {
                "" => "Give the property a name.",
                var name when !Identifier().IsMatch(name) => "Letters, digits and _ only, not starting with a digit.",
                var name when Keywords.Contains(name) => "That is a C# keyword.",
                var name when Reserved.Contains(name) => "Every entity has Id and TenantId already.",
                var name when properties.Take(index).Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) => "Another property has that name.",
                _ when property.Type == PropertyType.Reference && string.IsNullOrEmpty(property.Reference) => "Choose the referenced entity.",
                _ when property.Type == PropertyType.Enum && (property.Enum is not { Length: > 0 } || !Identifier().IsMatch(property.Enum)) => "Give the enum a name.",
                _ when property.Type == PropertyType.Enum && !enums.Contains(property.Enum!, StringComparer.Ordinal)
                    && newEnums.GetValueOrDefault(property.Enum!)?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) is not { Length: > 0 } => "Give the values of the new enum.",
                _ => null,
            };
            if (error is not null)
            {
                errors[index] = error;
            }
        }

        if (properties.Count == 0)
        {
            errors[-1] = "Add at least one property.";
        }

        return errors;
    }

    /// <summary>The <c>--enum Name=Values</c> arguments for the new enums the properties use.</summary>
    public static IEnumerable<string> EnumArguments(IEnumerable<PropertySpec> properties, IReadOnlyList<string> enums, IReadOnlyDictionary<string, string> newEnums) =>
        properties.Where(p => p.Type == PropertyType.Enum && p.Enum is not null && !enums.Contains(p.Enum, StringComparer.Ordinal))
            .Select(p => p.Enum!).Distinct(StringComparer.Ordinal)
            .SelectMany(e => new[] { "--enum", $"{e}={string.Join(',', newEnums.GetValueOrDefault(e, string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))}" });

    public static bool HasLength(PropertyType type) => type is PropertyType.String or PropertyType.Email or PropertyType.Url;

    private string TypeText(PropertyType type) => type switch
    {
        PropertyType.String => L["Text (short)"],
        PropertyType.Text => L["Text (long)"],
        PropertyType.Int => L["Whole number"],
        PropertyType.Long => L["Large whole number"],
        PropertyType.Decimal => L["Decimal"],
        PropertyType.Double => L["Floating point"],
        PropertyType.Money => L["Money"],
        PropertyType.Bool => L["Yes/no"],
        PropertyType.DateTime => L["Date and time"],
        PropertyType.DateOnly => L["Date"],
        PropertyType.TimeOnly => L["Time"],
        PropertyType.Guid => "Guid",
        PropertyType.Email => L["Email"],
        PropertyType.Url => L["Web address"],
        PropertyType.Enum => L["Choice (enum)"],
        _ => L["Reference"],
    };

    private static void SetType(PropertySpec property, PropertyType type)
    {
        property.Type = type;
        if (!HasLength(type))
        {
            property.MaxLength = null;
        }

        if (type != PropertyType.Reference)
        {
            property.Reference = null;
        }

        if (type != PropertyType.Enum)
        {
            property.Enum = null;
        }
    }

    private Task<IEnumerable<string>> SearchEnums(string? text, CancellationToken cancellationToken) =>
        Task.FromResult(Enums.Where(e => string.IsNullOrEmpty(text) || e.Contains(text, StringComparison.OrdinalIgnoreCase)));

    private Task Add() => Set(() => Properties.Add(new PropertySpec { Name = string.Empty, MaxLength = 200 }));

    private async Task Set(Action change)
    {
        change();
        await Changed.InvokeAsync();
    }

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*$")]
    private static partial Regex Identifier();
}
