namespace Coworkee.Contracts.ApiDocs;

/// <summary>
/// The API docs this visitor may open: <paramref name="Url"/> is the default reference UI (e.g. <c>/swagger</c>), <paramref name="Uis"/> all
/// enabled ones (<c>swagger</c>, <c>scalar</c>, <c>redoc</c>), <paramref name="Versions"/> the API versions with a document
/// (<c>/openapi/v{n}.json</c>). With <paramref name="Portal"/> the navigation entry and <c>/api-docs</c> lead to the developer portal (<c>/developer</c>).
/// </summary>
public sealed record ApiDocsDto(string Url, IReadOnlyList<string>? Uis = null, IReadOnlyList<int>? Versions = null, bool Portal = false);
