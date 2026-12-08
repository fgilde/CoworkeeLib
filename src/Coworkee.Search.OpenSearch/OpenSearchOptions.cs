namespace Coworkee.Search.OpenSearch;

public sealed class OpenSearchOptions
{
    public const string Section = "Coworkee:Search:OpenSearch";
    public const string ConnectionStringName = "opensearch";

    /// <summary>Base address; user info in the url (http://admin:password@host:9200) is used for basic auth.</summary>
    public string? Url { get; set; }

    public string? Username { get; set; }

    public string? Password { get; set; }
}
