using System.Text;
using System.Text.RegularExpressions;

namespace Coworkee.Pdf.Tests;

/// <summary>What a test can read of a Chromium PDF without a PDF library: the header, the pages and their media boxes (the text is compressed).</summary>
internal static partial class PdfFiles
{
    public static void ShouldBePdf(this byte[] file) => Encoding.ASCII.GetString(file, 0, 5).ShouldBe("%PDF-");

    public static int Pages(byte[] file) => PageType().Count(Encoding.Latin1.GetString(file));

    /// <summary>Width and height in points of the first page.</summary>
    public static (double Width, double Height) Size(byte[] file)
    {
        var box = MediaBox().Match(Encoding.Latin1.GetString(file));
        return (double.Parse(box.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), double.Parse(box.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
    }

    [GeneratedRegex(@"/Type\s*/Page[^s]")]
    private static partial Regex PageType();

    [GeneratedRegex(@"/MediaBox\s*\[\s*0\s+0\s+([\d.]+)\s+([\d.]+)\s*\]")]
    private static partial Regex MediaBox();
}
