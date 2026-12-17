using System.Text;
using System.Text.RegularExpressions;
using Coworkee.Contracts.Theming;

namespace Coworkee.Theming;

/// <summary>One bundled font file: its family, file name, weight (a range for variable fonts) and the characters it covers.</summary>
public sealed record SignInFontFile(string Family, string FileName, string Weight, string UnicodeRange);

/// <summary>
/// The fonts of <see cref="SignInFontFamilies"/>, embedded as woff2 (OFL, see Fonts/README.md) so the auth server and the Keycloak theme serve them without a
/// CDN, and the <c>@font-face</c> rules that name them.
/// </summary>
public static partial class SignInFonts
{
    /// <summary>The family name of an own font file (<see cref="SignInLook.FontUrl"/>).</summary>
    public const string CustomFamily = "SignInFont";

    /// <summary>The files of <paramref name="family"/> (case ignored); empty for a family that is not bundled.</summary>
    public static IReadOnlyList<SignInFontFile> Files(string family) =>
        SignInFontFamilies.Canonical(family) is { } name ? [.. Table.Where(f => f.Family == name)] : [];

    /// <summary>The bundled file <paramref name="fileName"/>; null for any other name.</summary>
    public static Stream? Open(string fileName) =>
        FileName().IsMatch(fileName) && Table.Any(f => f.FileName == fileName)
            ? typeof(SignInFonts).Assembly.GetManifestResourceStream($"Coworkee.Theming.Fonts.{fileName}")
            : null;

    /// <summary>One <c>@font-face</c> rule per file of <paramref name="family"/>, its files under <paramref name="urlPrefix"/>.</summary>
    public static string FaceCss(string family, string urlPrefix)
    {
        var css = new StringBuilder();
        foreach (var file in Files(family))
        {
            css.Append($"@font-face{{font-family:\"{file.Family}\";font-style:normal;font-display:swap;font-weight:{file.Weight};src:url(\"{urlPrefix}{file.FileName}\") format(\"woff2\");unicode-range:{file.UnicodeRange}}}");
        }

        return css.ToString();
    }

    /// <summary>The <c>@font-face</c> rule of an own font file as <see cref="CustomFamily"/>, its format from the extension.</summary>
    public static string CustomFaceCss(string url)
    {
        var path = url.Split('?', '#')[0];
        var format = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".woff" => "woff",
            ".ttf" => "truetype",
            ".otf" => "opentype",
            _ => "woff2",
        };
        return $"@font-face{{font-family:\"{CustomFamily}\";font-style:normal;font-display:swap;src:url(\"{CssString(url)}\") format(\"{format}\")}}";
    }

    // the address is checked before; this keeps it inside its string and the style element whatever it holds
    private static string CssString(string value)
    {
        var text = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            text.Append(c is '"' or '\\' or '<' or '>' || char.IsControl(c) ? $"\\{(int)c:x} " : c.ToString());
        }

        return text.ToString();
    }

    [GeneratedRegex(@"^[a-z0-9-]+\.woff2\z")]
    private static partial Regex FileName();

    private static readonly SignInFontFile[] Table =
    [
        new("Inter", "inter-cyrillic-ext-variable.woff2", "100 900", "U+0460-052F,U+1C80-1C8A,U+20B4,U+2DE0-2DFF,U+A640-A69F,U+FE2E-FE2F"),
        new("Inter", "inter-cyrillic-variable.woff2", "100 900", "U+0301,U+0400-045F,U+0490-0491,U+04B0-04B1,U+2116"),
        new("Inter", "inter-greek-variable.woff2", "100 900", "U+0370-0377,U+037A-037F,U+0384-038A,U+038C,U+038E-03A1,U+03A3-03FF"),
        new("Inter", "inter-vietnamese-variable.woff2", "100 900", "U+0102-0103,U+0110-0111,U+0128-0129,U+0168-0169,U+01A0-01A1,U+01AF-01B0,U+0300-0301,U+0303-0304,U+0308-0309,U+0323,U+0329,U+1EA0-1EF9,U+20AB"),
        new("Inter", "inter-latin-ext-variable.woff2", "100 900", "U+0100-02BA,U+02BD-02C5,U+02C7-02CC,U+02CE-02D7,U+02DD-02FF,U+0304,U+0308,U+0329,U+1D00-1DBF,U+1E00-1E9F,U+1EF2-1EFF,U+2020,U+20A0-20AB,U+20AD-20C4,U+2113,U+2C60-2C7F,U+A720-A7FF"),
        new("Inter", "inter-latin-variable.woff2", "100 900", "U+0000-00FF,U+0131,U+0152-0153,U+02BB-02BC,U+02C6,U+02DA,U+02DC,U+0304,U+0308,U+0329,U+2000-206F,U+20AC,U+2122,U+2191,U+2193,U+2212,U+2215,U+FEFF,U+FFFD"),
        new("Montserrat", "montserrat-cyrillic-ext-variable.woff2", "100 900", "U+0460-052F,U+1C80-1C8A,U+20B4,U+2DE0-2DFF,U+A640-A69F,U+FE2E-FE2F"),
        new("Montserrat", "montserrat-cyrillic-variable.woff2", "100 900", "U+0301,U+0400-045F,U+0490-0491,U+04B0-04B1,U+2116"),
        new("Montserrat", "montserrat-vietnamese-variable.woff2", "100 900", "U+0102-0103,U+0110-0111,U+0128-0129,U+0168-0169,U+01A0-01A1,U+01AF-01B0,U+0300-0301,U+0303-0304,U+0308-0309,U+0323,U+0329,U+1EA0-1EF9,U+20AB"),
        new("Montserrat", "montserrat-latin-ext-variable.woff2", "100 900", "U+0100-02BA,U+02BD-02C5,U+02C7-02CC,U+02CE-02D7,U+02DD-02FF,U+0304,U+0308,U+0329,U+1D00-1DBF,U+1E00-1E9F,U+1EF2-1EFF,U+2020,U+20A0-20AB,U+20AD-20C0,U+2113,U+2C60-2C7F,U+A720-A7FF"),
        new("Montserrat", "montserrat-latin-variable.woff2", "100 900", "U+0000-00FF,U+0131,U+0152-0153,U+02BB-02BC,U+02C6,U+02DA,U+02DC,U+0304,U+0308,U+0329,U+2000-206F,U+20AC,U+2122,U+2191,U+2193,U+2212,U+2215,U+FEFF,U+FFFD"),
        new("Roboto", "roboto-cyrillic-ext-variable.woff2", "100 900", "U+0460-052F,U+1C80-1C8A,U+20B4,U+2DE0-2DFF,U+A640-A69F,U+FE2E-FE2F"),
        new("Roboto", "roboto-cyrillic-variable.woff2", "100 900", "U+0301,U+0400-045F,U+0490-0491,U+04B0-04B1,U+2116"),
        new("Roboto", "roboto-greek-variable.woff2", "100 900", "U+0370-0377,U+037A-037F,U+0384-038A,U+038C,U+038E-03A1,U+03A3-03FF"),
        new("Roboto", "roboto-vietnamese-variable.woff2", "100 900", "U+0102-0103,U+0110-0111,U+0128-0129,U+0168-0169,U+01A0-01A1,U+01AF-01B0,U+0300-0301,U+0303-0304,U+0308-0309,U+0323,U+0329,U+1EA0-1EF9,U+20AB"),
        new("Roboto", "roboto-latin-ext-variable.woff2", "100 900", "U+0100-02BA,U+02BD-02C5,U+02C7-02CC,U+02CE-02D7,U+02DD-02FF,U+0304,U+0308,U+0329,U+1D00-1DBF,U+1E00-1E9F,U+1EF2-1EFF,U+2020,U+20A0-20AB,U+20AD-20C0,U+2113,U+2C60-2C7F,U+A720-A7FF"),
        new("Roboto", "roboto-latin-variable.woff2", "100 900", "U+0000-00FF,U+0131,U+0152-0153,U+02BB-02BC,U+02C6,U+02DA,U+02DC,U+0304,U+0308,U+0329,U+2000-206F,U+20AC,U+2122,U+2191,U+2193,U+2212,U+2215,U+FEFF,U+FFFD"),
        new("Open Sans", "open-sans-cyrillic-ext-variable.woff2", "300 800", "U+0460-052F,U+1C80-1C8A,U+20B4,U+2DE0-2DFF,U+A640-A69F,U+FE2E-FE2F"),
        new("Open Sans", "open-sans-cyrillic-variable.woff2", "300 800", "U+0301,U+0400-045F,U+0490-0491,U+04B0-04B1,U+2116"),
        new("Open Sans", "open-sans-greek-variable.woff2", "300 800", "U+0370-0377,U+037A-037F,U+0384-038A,U+038C,U+038E-03A1,U+03A3-03FF"),
        new("Open Sans", "open-sans-vietnamese-variable.woff2", "300 800", "U+0102-0103,U+0110-0111,U+0128-0129,U+0168-0169,U+01A0-01A1,U+01AF-01B0,U+0300-0301,U+0303-0304,U+0308-0309,U+0323,U+0329,U+1EA0-1EF9,U+20AB"),
        new("Open Sans", "open-sans-latin-ext-variable.woff2", "300 800", "U+0100-02BA,U+02BD-02C5,U+02C7-02CC,U+02CE-02D7,U+02DD-02FF,U+0304,U+0308,U+0329,U+1D00-1DBF,U+1E00-1E9F,U+1EF2-1EFF,U+2020,U+20A0-20AB,U+20AD-20C0,U+2113,U+2C60-2C7F,U+A720-A7FF"),
        new("Open Sans", "open-sans-latin-variable.woff2", "300 800", "U+0000-00FF,U+0131,U+0152-0153,U+02BB-02BC,U+02C6,U+02DA,U+02DC,U+0304,U+0308,U+0329,U+2000-206F,U+20AC,U+2122,U+2191,U+2193,U+2212,U+2215,U+FEFF,U+FFFD"),
        new("Lato", "lato-latin-ext-400.woff2", "400", "U+0100-02BA,U+02BD-02C5,U+02C7-02CC,U+02CE-02D7,U+02DD-02FF,U+0304,U+0308,U+0329,U+1D00-1DBF,U+1E00-1E9F,U+1EF2-1EFF,U+2020,U+20A0-20AB,U+20AD-20C0,U+2113,U+2C60-2C7F,U+A720-A7FF"),
        new("Lato", "lato-latin-400.woff2", "400", "U+0000-00FF,U+0131,U+0152-0153,U+02BB-02BC,U+02C6,U+02DA,U+02DC,U+0304,U+0308,U+0329,U+2000-206F,U+20AC,U+2122,U+2191,U+2193,U+2212,U+2215,U+FEFF,U+FFFD"),
        new("Lato", "lato-latin-ext-700.woff2", "700", "U+0100-02BA,U+02BD-02C5,U+02C7-02CC,U+02CE-02D7,U+02DD-02FF,U+0304,U+0308,U+0329,U+1D00-1DBF,U+1E00-1E9F,U+1EF2-1EFF,U+2020,U+20A0-20AB,U+20AD-20C0,U+2113,U+2C60-2C7F,U+A720-A7FF"),
        new("Lato", "lato-latin-700.woff2", "700", "U+0000-00FF,U+0131,U+0152-0153,U+02BB-02BC,U+02C6,U+02DA,U+02DC,U+0304,U+0308,U+0329,U+2000-206F,U+20AC,U+2122,U+2191,U+2193,U+2212,U+2215,U+FEFF,U+FFFD"),
        new("Poppins", "poppins-latin-ext-400.woff2", "400", "U+0100-02BA,U+02BD-02C5,U+02C7-02CC,U+02CE-02D7,U+02DD-02FF,U+0304,U+0308,U+0329,U+1D00-1DBF,U+1E00-1E9F,U+1EF2-1EFF,U+2020,U+20A0-20AB,U+20AD-20C0,U+2113,U+2C60-2C7F,U+A720-A7FF"),
        new("Poppins", "poppins-latin-400.woff2", "400", "U+0000-00FF,U+0131,U+0152-0153,U+02BB-02BC,U+02C6,U+02DA,U+02DC,U+0304,U+0308,U+0329,U+2000-206F,U+20AC,U+2122,U+2191,U+2193,U+2212,U+2215,U+FEFF,U+FFFD"),
        new("Poppins", "poppins-latin-ext-600.woff2", "600", "U+0100-02BA,U+02BD-02C5,U+02C7-02CC,U+02CE-02D7,U+02DD-02FF,U+0304,U+0308,U+0329,U+1D00-1DBF,U+1E00-1E9F,U+1EF2-1EFF,U+2020,U+20A0-20AB,U+20AD-20C0,U+2113,U+2C60-2C7F,U+A720-A7FF"),
        new("Poppins", "poppins-latin-600.woff2", "600", "U+0000-00FF,U+0131,U+0152-0153,U+02BB-02BC,U+02C6,U+02DA,U+02DC,U+0304,U+0308,U+0329,U+2000-206F,U+20AC,U+2122,U+2191,U+2193,U+2212,U+2215,U+FEFF,U+FFFD"),
        new("Source Sans 3", "source-sans-3-cyrillic-ext-variable.woff2", "200 900", "U+0460-052F,U+1C80-1C8A,U+20B4,U+2DE0-2DFF,U+A640-A69F,U+FE2E-FE2F"),
        new("Source Sans 3", "source-sans-3-cyrillic-variable.woff2", "200 900", "U+0301,U+0400-045F,U+0490-0491,U+04B0-04B1,U+2116"),
        new("Source Sans 3", "source-sans-3-greek-variable.woff2", "200 900", "U+0370-0377,U+037A-037F,U+0384-038A,U+038C,U+038E-03A1,U+03A3-03FF"),
        new("Source Sans 3", "source-sans-3-vietnamese-variable.woff2", "200 900", "U+0102-0103,U+0110-0111,U+0128-0129,U+0168-0169,U+01A0-01A1,U+01AF-01B0,U+0300-0301,U+0303-0304,U+0308-0309,U+0323,U+0329,U+1EA0-1EF9,U+20AB"),
        new("Source Sans 3", "source-sans-3-latin-ext-variable.woff2", "200 900", "U+0100-02BA,U+02BD-02C5,U+02C7-02CC,U+02CE-02D7,U+02DD-02FF,U+0304,U+0308,U+0329,U+1D00-1DBF,U+1E00-1E9F,U+1EF2-1EFF,U+2020,U+20A0-20AB,U+20AD-20C4,U+2113,U+2C60-2C7F,U+A720-A7FF"),
        new("Source Sans 3", "source-sans-3-latin-variable.woff2", "200 900", "U+0000-00FF,U+0131,U+0152-0153,U+02BB-02BC,U+02C6,U+02DA,U+02DC,U+0304,U+0308,U+0329,U+2000-206F,U+20AC,U+2122,U+2191,U+2193,U+2212,U+2215,U+FEFF,U+FFFD"),
        new("Nunito", "nunito-cyrillic-ext-variable.woff2", "200 1000", "U+0460-052F,U+1C80-1C8A,U+20B4,U+2DE0-2DFF,U+A640-A69F,U+FE2E-FE2F"),
        new("Nunito", "nunito-cyrillic-variable.woff2", "200 1000", "U+0301,U+0400-045F,U+0490-0491,U+04B0-04B1,U+2116"),
        new("Nunito", "nunito-vietnamese-variable.woff2", "200 1000", "U+0102-0103,U+0110-0111,U+0128-0129,U+0168-0169,U+01A0-01A1,U+01AF-01B0,U+0300-0301,U+0303-0304,U+0308-0309,U+0323,U+0329,U+1EA0-1EF9,U+20AB"),
        new("Nunito", "nunito-latin-ext-variable.woff2", "200 1000", "U+0100-02BA,U+02BD-02C5,U+02C7-02CC,U+02CE-02D7,U+02DD-02FF,U+0304,U+0308,U+0329,U+1D00-1DBF,U+1E00-1E9F,U+1EF2-1EFF,U+2020,U+20A0-20AB,U+20AD-20C0,U+2113,U+2C60-2C7F,U+A720-A7FF"),
        new("Nunito", "nunito-latin-variable.woff2", "200 1000", "U+0000-00FF,U+0131,U+0152-0153,U+02BB-02BC,U+02C6,U+02DA,U+02DC,U+0304,U+0308,U+0329,U+2000-206F,U+20AC,U+2122,U+2191,U+2193,U+2212,U+2215,U+FEFF,U+FFFD"),
    ];
}
