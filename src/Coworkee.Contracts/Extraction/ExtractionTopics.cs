namespace Coworkee.Contracts.Extraction;

public static class ExtractionTopics
{
    public const string Prefix = "extractions:";

    /// <summary>Every change of the extractions of one document; only users who may read the document follow it.</summary>
    public static string Source(string kind, string id) => $"{Prefix}{kind}:{id}";
}
