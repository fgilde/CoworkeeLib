namespace Coworkee.Contracts.Localization;

/// <summary>A text typed in one language, to be machine translated into others (the inputs of texts per language offer it).</summary>
/// <param name="From">The language of <paramref name="Text"/>, e.g. <c>de</c>.</param>
/// <param name="To">The languages wanted, e.g. <c>en</c>, <c>fr</c>.</param>
public sealed record TranslateTextRequest(string Text, string From, IReadOnlyList<string> To);

/// <summary>The translations by language; a language the service did not translate is missing.</summary>
public sealed record TranslatedTextDto(IReadOnlyDictionary<string, string> Texts);

/// <summary>Whether the app has a machine translation service (its settings name one that is configured).</summary>
public sealed record TranslationAvailableDto(bool Available);
