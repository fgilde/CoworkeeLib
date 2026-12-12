namespace Coworkee.Client.Blazor.Ai;

/// <summary>
/// What a client action did, shown as a note under the answer, e.g. "Switched to dark mode". With <paramref name="Href"/> the note is a link the user
/// clicks to open that address, in a new tab with <paramref name="NewTab"/> (e.g. when the browser blocked a tab no click opened), else here (the "Go there"
/// button of a page the assistant offers instead of opening it). <paramref name="Answer"/> is what an action that answers
/// (<see cref="IAssistantClientAction.Answers"/>) tells the model, serialized as a JSON object; without it the model gets <c>{"succeeded", "note"}</c>.
/// </summary>
public sealed record AssistantActionResult(bool Succeeded, string Note, string? Href = null, bool NewTab = true, object? Answer = null);
