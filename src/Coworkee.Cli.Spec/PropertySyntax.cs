using System.Globalization;

namespace Coworkee.Cli.Spec;

/// <summary>
/// A property as the command line writes it (<c>--property</c>, <c>entity property add</c>): Name:type[:required][:maxLength][:flag][:key=value].
/// A <c>:</c> inside a value (label, default) is written as <c>\:</c>.
/// </summary>
public static class PropertySyntax
{
    public static string Format(PropertySpec p)
    {
        var parts = new List<string> { p.Name };
        parts.Add(p.Type switch
        {
            PropertyType.Enum => $"enum={p.Enum}",
            PropertyType.Reference => $"ref={p.Reference}",
            _ => Camel(p.Type.ToString()),
        });
        if (p.Required)
        {
            parts.Add("required");
        }

        if (p.MaxLength is { } max)
        {
            parts.Add(max.ToString(CultureInfo.InvariantCulture));
        }

        parts.AddRange(new[] { (p.Unique, "unique"), (p.Display, "display"), (p.Facet, "facet"), (p.Searchable == true, "searchable") }.Where(f => f.Item1).Select(f => f.Item2));
        Add(parts, "referenceDisplay", p.ReferenceDisplay);
        Add(parts, "onDelete", p.OnDelete is { } behavior ? Camel(behavior.ToString()) : null);
        Add(parts, "inverse", p.Inverse);
        Add(parts, "default", p.Default);
        Add(parts, "label", p.Label);
        Add(parts, "precision", p.Precision?.ToString(CultureInfo.InvariantCulture));
        Add(parts, "scale", p.Scale?.ToString(CultureInfo.InvariantCulture));
        Add(parts, "searchable", p.Searchable == false ? "false" : null);
        return string.Join(':', parts);
    }

    private static void Add(List<string> parts, string key, string? value)
    {
        if (value is not null)
        {
            parts.Add($"{key}={value.Replace(":", @"\:", StringComparison.Ordinal)}");
        }
    }

    private static string Camel(string name) => char.ToLowerInvariant(name[0]) + name[1..];
}
