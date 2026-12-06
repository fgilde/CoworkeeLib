namespace Coworkee.Contracts.Ai;

/// <summary>Notes the server puts into answers of the assistant, in English; clients show them in the reader's language (<see cref="Localize"/>).</summary>
public static class AiNotes
{
    /// <summary>Under an answer given without the pictures of the question, as the model does not read pictures.</summary>
    public const string PicturesUnread = "The picture could not be read: the AI model does not understand pictures.";

    /// <summary><paramref name="text"/> with every note translated by <paramref name="translate"/>.</summary>
    public static string Localize(string text, Func<string, string> translate) =>
        text.Contains(PicturesUnread, StringComparison.Ordinal) ? text.Replace(PicturesUnread, translate(PicturesUnread), StringComparison.Ordinal) : text;
}
