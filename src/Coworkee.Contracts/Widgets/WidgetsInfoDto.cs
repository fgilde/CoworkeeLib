namespace Coworkee.Contracts.Widgets;

/// <summary>
/// Where the widgets are served (<see cref="BaseUrl"/>, without trailing slash), their manifest, and each OData set with its entity type name
/// (the realtime topic of its rows). <see cref="Columns"/>, only when asked for (<c>?columns=true</c>): each of those sets with the properties
/// <c>$select</c> takes from the caller, in the model's order; the editors offer them for parameters of format <see cref="WidgetFormats.ODataColumns"/>.
/// </summary>
public sealed record WidgetsInfoDto(string BaseUrl, WidgetManifestDto Manifest, IReadOnlyDictionary<string, string> Sets,
    IReadOnlyDictionary<string, IReadOnlyList<string>>? Columns = null);
