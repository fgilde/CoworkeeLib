namespace Coworkee.Client.Blazor.Ai;

/// <summary>
/// What a client action did, shown as a note under the answer, e.g. "Switched to dark mode". With <paramref name="Href"/> the note is a link the user
/// clicks to open that address in a new tab (e.g. when the browser blocked a tab no click opened).
/// </summary>
public sealed record AssistantActionResult(bool Succeeded, string Note, string? Href = null);
