namespace Coworkee.Ide;

/// <summary>What <c>coworkee ide</c> was started with: the solution folder, the IDE's process (the host ends with it), its colours and language.</summary>
public sealed record IdeOptions(string Solution, int? Parent, IdeTheme Theme, string Language);
