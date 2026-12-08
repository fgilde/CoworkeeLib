namespace Coworkee.Search.Meilisearch;

public sealed class MeilisearchOptions
{
    public const string Section = "Coworkee:Search:Meilisearch";
    public const string ConnectionStringName = "meilisearch";

    /// <summary>Base address, e.g. http://localhost:7700.</summary>
    public string? Url { get; set; }

    /// <summary>The master key or an admin API key (index creation, settings and swaps need one).</summary>
    public string? ApiKey { get; set; }
}
