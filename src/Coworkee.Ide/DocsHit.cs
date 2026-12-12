namespace Coworkee.Ide;

/// <summary>One result of the docs search.</summary>
public sealed record DocsHit(string Title, string Url, string Snippet);
