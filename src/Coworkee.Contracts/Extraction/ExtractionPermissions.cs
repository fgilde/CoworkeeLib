namespace Coworkee.Contracts.Extraction;

public static class ExtractionPermissions
{
    public const string GroupName = "Extraction";

    /// <summary>See the data extracted from documents the reader may read.</summary>
    public const string View = "Extraction.View";

    /// <summary>Extract data from documents (and extract again); implies <see cref="View"/>.</summary>
    public const string Run = "Extraction.Run";

    /// <summary>Correct extracted values and mark them reviewed; implies <see cref="View"/>.</summary>
    public const string Correct = "Extraction.Correct";
}
