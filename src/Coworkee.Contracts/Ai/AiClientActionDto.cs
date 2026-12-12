using System.Text.Json;

namespace Coworkee.Contracts.Ai;

/// <summary>
/// A tool the client runs itself (navigate, switch the theme...); <see cref="Parameters"/> is the JSON schema of its arguments. One that
/// <see cref="Answers"/> sends what it did back (<c>POST …/client-results</c>) and the model gets that instead of "requested".
/// </summary>
public sealed record AiClientActionDto(string Name, string Description, JsonElement? Parameters = null, bool Answers = false);
