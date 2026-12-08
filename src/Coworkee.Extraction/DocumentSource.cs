namespace Coworkee.Extraction;

/// <summary>A document an <see cref="IDocumentSourceResolver"/> registered for <see cref="Kind"/> opens, e.g. <c>file</c> and the id of a stored file.</summary>
public sealed record DocumentSource(string Kind, string Id)
{
    /// <summary>The built-in kind for the files of Coworkee.Files.</summary>
    public const string FileKind = "file";

    public static DocumentSource File(Guid id) => new(FileKind, id.ToString());

    public override string ToString() => $"{Kind}:{Id}";
}

/// <summary>The bytes of a document with its name and content type.</summary>
public sealed record DocumentContent(string FileName, string ContentType, byte[] Bytes);
