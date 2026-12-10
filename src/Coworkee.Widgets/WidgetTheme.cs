using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Coworkee.Contracts.Theming;
using MudBlazor;
using MudBlazor.Utilities;

namespace Coworkee.Widgets;

/// <summary>
/// The app's theme for widgets: palettes, typography and layout from the stored JSON, typography in px instead of rem, because rem follows the
/// host page's html font size.
/// </summary>
public static class WidgetTheme
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(PaletteLight))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(PaletteDark))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(Typography))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(BaseTypography))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(LayoutProperties))]
    public static MudTheme ToMudTheme(ThemeDto? dto)
    {
        var theme = new MudTheme();
        if (dto is not null)
        {
            Fill(theme.PaletteLight, dto.PaletteLight);
            Fill(theme.PaletteDark, dto.PaletteDark);
            Fill(theme.Typography, dto.Typography);
            Fill(theme.LayoutProperties, dto.LayoutProperties);
        }

        foreach (var typography in Typographies(theme))
        {
            typography.FontSize = Px(typography.FontSize);
            typography.LineHeight = Px(typography.LineHeight);
        }

        return theme;
    }

    /// <summary>
    /// The style for <c>.cw-root</c> that lets a page override the theme with <c>--cw-primary</c>, <c>--cw-radius</c> and <c>--cw-font</c>.
    /// </summary>
    internal static string CustomerVariables(MudTheme theme, bool dark)
    {
        var palette = dark ? (Palette)theme.PaletteDark : theme.PaletteLight;
        var css = new StringBuilder(".cw-root{")
            .Append("--mud-palette-primary:var(--cw-primary, ").Append(palette.Primary).Append(");")
            .Append("--mud-default-borderradius:var(--cw-radius, ").Append(theme.LayoutProperties.DefaultBorderRadius).Append(");");
        // every variant MudBlazor writes; one without its own family has the default one
        foreach (var property in typeof(Typography).GetProperties())
        {
            if (property.GetValue(theme.Typography) is BaseTypography typography
                && (typography.FontFamily is { Length: > 0 } ? typography.FontFamily : theme.Typography.Default.FontFamily) is { Length: > 0 } family)
            {
                css.Append("--mud-typography-").Append(property.Name.ToLowerInvariant()).Append("-family:var(--cw-font, ")
                    .Append(string.Join(", ", family)).Append(");");
            }
        }

        return css.Append('}').ToString();
    }

    private static IEnumerable<BaseTypography> Typographies(MudTheme theme) =>
        typeof(Typography).GetProperties().Select(p => p.GetValue(theme.Typography)).OfType<BaseTypography>();

    private static string Px(string? value) =>
        value is not null && value.EndsWith("rem", StringComparison.Ordinal)
        && double.TryParse(value[..^3], NumberStyles.Float, CultureInfo.InvariantCulture, out var rem)
            ? (rem * 16).ToString("0.###", CultureInfo.InvariantCulture) + "px"
            : value!;

    private static void Fill(object? target, JsonElement? values)
    {
        if (target is null || values is not { ValueKind: JsonValueKind.Object } json) return;

        var byName = target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0)
            .ToDictionary(p => p.Name, StringComparer.Ordinal);
        foreach (var value in json.EnumerateObject())
        {
            if (!byName.TryGetValue(value.Name, out var property)) continue;
            try
            {
                if (value.Value.ValueKind == JsonValueKind.Object && IsSection(property.PropertyType))
                    Fill(property.GetValue(target), value.Value);
                else
                    property.SetValue(target, Convert(property.PropertyType, value.Value));
            }
            catch (Exception exception) when (exception is FormatException or ArgumentException or InvalidOperationException or TargetInvocationException)
            {
                // a value of an older or newer theme format keeps the default
            }
        }
    }

    private static object? Convert(Type type, JsonElement value) => type switch
    {
        _ when value.ValueKind == JsonValueKind.Null => null,
        _ when type == typeof(MudColor) => new MudColor(value.GetString()!),
        _ when type == typeof(string) => value.GetString(),
        _ when type == typeof(string[]) => value.EnumerateArray().Select(v => v.GetString()!).ToArray(),
        _ when type == typeof(double) => value.GetDouble(),
        _ when type == typeof(int) => value.GetInt32(),
        _ when type == typeof(bool) => value.GetBoolean(),
        _ when type.IsEnum => Enum.Parse(type, value.ToString()),
        _ when Nullable.GetUnderlyingType(type) is { } underlying => Convert(underlying, value),
        _ => throw new InvalidOperationException($"Unsupported theme property type {type.Name}."),
    };

    private static bool IsSection(Type type) => type.IsClass && type != typeof(string) && type != typeof(MudColor) && !type.IsArray;
}
