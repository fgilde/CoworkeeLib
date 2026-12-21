namespace Coworkee.OData;

public sealed record ODataEntityRegistration(Type EntityType, string EntitySet, string? Permission, IReadOnlyList<string> HiddenProperties)
{
    /// <summary>Properties only users with the permission see (property name to permission); for everyone else they are hidden.</summary>
    public IReadOnlyDictionary<string, string> ProtectedProperties { get; init; } = new Dictionary<string, string>();

    /// <summary>The key property of the set, <c>Id</c> unless <see cref="ODataEntityOptions{TEntity}.Key"/> named another.</summary>
    public string Key { get; init; } = "Id";

    /// <summary>The node limit of the set's queries (<see cref="ODataEntityOptions{TEntity}.MaxNodeCount"/>); null: <c>Coworkee:OData:MaxNodeCount</c>.</summary>
    public int? MaxNodeCount { get; init; }

    /// <summary>The facet cap of the set (<see cref="ODataEntityOptions{TEntity}.MaxFacetRows"/>), above which its facets count a sample; null: <c>Coworkee:OData:MaxFacetRows</c>.</summary>
    public int? MaxFacetRows { get; init; }

    /// <summary>Fields with an index the EF model does not declare (<see cref="ODataEntityOptions{TEntity}.IndexedFields"/>).</summary>
    public IReadOnlyList<string> IndexedFields { get; init; } = [];

    /// <summary>Records of the set download as documents from templates (Coworkee.Pdf); <see cref="ODataEntityOptions{TEntity}.WithoutDocuments"/> turns it off.</summary>
    public bool Documents { get; init; } = true;

    /// <summary>Changes of the set's records become webhook events (Coworkee.Webhooks); false leaves the set out of the event sources.</summary>
    public bool Webhooks { get; init; } = true;

    /// <summary>The set's name for people (<see cref="ODataEntityOptions{TEntity}.DisplayName"/>); null: <see cref="Title"/> puts the set's name in words.</summary>
    public string? DisplayName { get; init; }

    /// <summary>
    /// The set's name for people, an English text the clients and documents translate: <see cref="DisplayName"/>, else the set's name in words ("DocumentTypes":
    /// Document types). Import and export tiles, webhook events, document templates, record documents and list exports show it.
    /// </summary>
    public string Title => DisplayName ?? Contracts.Data.EnumLabels.Humanize(EntitySet);

    /// <summary>Titles of the set per language ("de" or "de-CH"), for sets whose people give them (dynamic schemas); null: <see cref="Title"/> only.</summary>
    public IReadOnlyDictionary<string, string>? Titles { get; init; }

    /// <summary>
    /// The title in <paramref name="culture"/> or the language it belongs to, from <see cref="Titles"/>; null when there is none: then
    /// <see cref="Title"/> is the English text to translate.
    /// </summary>
    public string? TitleIn(System.Globalization.CultureInfo culture) => Contracts.Localization.CultureTexts.In(Titles, culture);

    internal bool HasGuidId => Key == "Id" && EntityType.GetProperty("Id")?.PropertyType == typeof(Guid);

    internal Type KeyType => EntityType.GetProperty(Key)?.PropertyType ?? throw new InvalidOperationException($"{EntityType.Name} needs a {Key} property as the key of its OData set.");

    /// <summary>
    /// Hidden properties the EDM keeps: a base type other sets share declares them, so they cannot leave the model of this set alone.
    /// They are denied to everyone on this set, like a <see cref="ProtectedProperties"/> entry nobody holds the permission of.
    /// </summary>
    internal IReadOnlySet<string> SharedHidden => _sharedHidden;

    // replaced, never changed in place: requests read it while a model is built again after a change of the sets at runtime
    private volatile HashSet<string> _sharedHidden = new(StringComparer.OrdinalIgnoreCase);

    internal void ShareHidden(string property)
    {
        for (var seen = _sharedHidden; !seen.Contains(property); seen = _sharedHidden)
        {
            Interlocked.CompareExchange(ref _sharedHidden, new HashSet<string>(seen, StringComparer.OrdinalIgnoreCase) { property }, seen);
        }
    }

    internal bool HasDenials => ProtectedProperties.Count > 0 || SharedHidden.Count > 0;
}
