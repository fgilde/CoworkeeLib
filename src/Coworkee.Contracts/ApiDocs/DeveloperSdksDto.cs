namespace Coworkee.Contracts.ApiDocs;

/// <summary>The SDKs <c>GET /api/v1/developer/sdks/{language}?version=n</c> generates: its languages and the API versions.</summary>
public sealed record DeveloperSdksDto(IReadOnlyList<SdkLanguageDto> Languages, IReadOnlyList<int> Versions);

/// <summary>
/// A language of the SDK downloads: <paramref name="Id"/> goes into the address, <paramref name="Name"/> is shown. <paramref name="Install"/> (shell
/// commands) and <paramref name="FirstCall"/> (code with the app's address and an API key) are the README's, for the version the list was asked for.
/// <paramref name="FileName"/> is the name the download's zip carries.
/// </summary>
public sealed record SdkLanguageDto(string Id, string Name, string? Install = null, string? FirstCall = null, string? FileName = null);
