using System.Text;
using Coworkee.Application.Ai;
using Coworkee.Contracts.Ai;
using Microsoft.Extensions.AI;

namespace Coworkee.Ai;

/// <summary>
/// Files for the model: pictures as pictures, PDFs as documents where the provider reads them (Anthropic, OpenAI, Azure OpenAI), text files as text,
/// everything else as a note naming the file, so the model can say what it could not read.
/// </summary>
internal static class AiFiles
{
    /// <summary>The most files of one turn.</summary>
    public const int MaxFiles = 10;

    /// <summary>The largest file passed to the model.</summary>
    public const int MaxBytes = AiChatFile.MaxBytes;

    /// <summary>The most bytes of all files of one turn sent with a message of an AI chat (the request stays below the server's 30 MB).</summary>
    public const int MaxTotalBytes = 20 * 1024 * 1024;

    /// <summary>The most characters of a text file passed to the model.</summary>
    public const int MaxTextLength = 50_000;

    private static readonly string[] Pictures = ["image/png", "image/jpeg", "image/gif", "image/webp"];

    private static readonly string[] TextTypes = ["application/json", "application/xml", "application/x-yaml", "application/yaml", "application/javascript", "application/sql"];

    private static readonly string[] TextExtensions = [".txt", ".md", ".csv", ".tsv", ".json", ".xml", ".yaml", ".yml", ".log", ".html", ".htm", ".sql", ".ini", ".cs", ".js", ".ts", ".py"];

    public static IEnumerable<AIContent> Contents(IReadOnlyList<AiChatFile>? files, AiConnection connection)
    {
        foreach (var file in (files ?? []).Take(MaxFiles))
        {
            var type = file.ContentType.Split(';')[0].Trim().ToLowerInvariant();
            if (file.Label is { Length: > 0 } label)
            {
                yield return new TextContent(label);
            }

            if (file.Content.Length is 0 or > MaxBytes)
            {
                yield return new TextContent($"[File \"{file.Name}\" was attached, but it is empty or too large to pass to the AI.]");
            }
            else if (Pictures.Contains(type))
            {
                yield return new DataContent(file.Content, type) { Name = file.Name };
            }
            else if (type == "application/pdf" && ReadsPdf(connection))
            {
                yield return new DataContent(file.Content, type) { Name = file.Name };
            }
            else if (type.StartsWith("text/", StringComparison.Ordinal) || TextTypes.Contains(type) || TextExtensions.Contains(Path.GetExtension(file.Name).ToLowerInvariant()))
            {
                var text = Encoding.UTF8.GetString(file.Content.Span);
                var cut = text.Length > MaxTextLength ? text[..MaxTextLength] + "\n[… cut off]" : text;
                yield return new TextContent($"File \"{file.Name}\":\n```\n{cut}\n```");
            }
            else
            {
                yield return new TextContent(type == "application/pdf"
                    ? $"[The PDF \"{file.Name}\" was attached, but the configured AI provider does not read PDFs.]"
                    : $"[File \"{file.Name}\" ({type}) was attached; the AI cannot read this kind of file.]");
            }
        }
    }

    /// <summary>The messages with a note in place of each picture; null when they hold none.</summary>
    public static List<ChatMessage>? WithoutPictures(IReadOnlyList<ChatMessage> messages)
    {
        if (!messages.Any(m => m.Contents.Any(IsPicture)))
        {
            return null;
        }

        return
        [
            .. messages.Select(m => m.Contents.Any(IsPicture)
                ? new ChatMessage(m.Role, [.. m.Contents.Select(c => IsPicture(c)
                    ? new TextContent($"[The picture \"{((DataContent)c).Name}\" was attached, but this AI model cannot read pictures.]")
                    : c)])
                : m),
        ];
    }

    private static bool IsPicture(AIContent content) => content is DataContent data && data.HasTopLevelMediaType("image");

    /// <summary>Whether <see cref="Contents"/> passes a file of <paramref name="contentType"/> to the model as a file (pictures, PDFs where the provider reads them).</summary>
    public static bool Reads(string contentType, AiConnection connection)
    {
        var type = contentType.Split(';')[0].Trim().ToLowerInvariant();
        return Pictures.Contains(type) || (type == "application/pdf" && ReadsPdf(connection));
    }

    // ponytail: by protocol and provider; OpenAI compatible servers differ per model, the rest gets a note instead of a refused request
    private static bool ReadsPdf(AiConnection connection) =>
        connection.Info?.Protocol is AiProtocol.Anthropic or AiProtocol.AzureOpenAI || connection.Provider == AiProviderCatalog.OpenAI;
}
