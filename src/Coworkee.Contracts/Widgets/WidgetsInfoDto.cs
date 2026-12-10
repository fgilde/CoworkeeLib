namespace Coworkee.Contracts.Widgets;

/// <summary>
/// Where the widgets are served (<see cref="BaseUrl"/>, without trailing slash), their manifest, and each OData set with its entity type name
/// (the realtime topic of its rows).
/// </summary>
public sealed record WidgetsInfoDto(string BaseUrl, WidgetManifestDto Manifest, IReadOnlyDictionary<string, string> Sets);
