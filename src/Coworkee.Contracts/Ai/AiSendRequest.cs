namespace Coworkee.Contracts.Ai;

/// <param name="Files">Files for the model with this message (at most 10, 10 MB each, 20 MB together): pictures, PDFs where the provider reads them, text files.
/// The conversation keeps only their names.</param>
public sealed record AiSendRequest(string Text, AiUiContext? Ui = null, IReadOnlyList<AiFileDto>? Files = null);

/// <param name="Data">The content, Base64.</param>
public sealed record AiFileDto(string Name, string ContentType, string Data);
