namespace Coworkee.Contracts.ApiDocs;

/// <summary>The API docs this visitor may open: <paramref name="Url"/> is the default reference UI (e.g. <c>/swagger</c>).</summary>
public sealed record ApiDocsDto(string Url);
