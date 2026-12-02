namespace Coworkee.AspNetCore.Http;

/// <summary>An API version declared with <see cref="CoworkeeApiVersions.AddCoworkeeApiVersion"/>: one per version in the services.</summary>
public sealed record CoworkeeApiVersion(int Version);
