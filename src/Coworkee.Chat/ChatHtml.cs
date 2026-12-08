using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Coworkee.Contracts.Chat;
using Ganss.Xss;
using Markdig;

namespace Coworkee.Chat;

/// <summary>
/// Sanitizes what the editor sends (formatting, lists, quotes, code, links, mentions; nothing that runs), extracts its mentions and plain text,
/// and renders stored HTML for a reader: mentions become links, records the reader may not see a restricted chip.
/// </summary>
internal static partial class ChatHtml
{
    public const string MentionType = "Coworkee.Contracts.Chat.ChatMentionItem";
    private const string MentionSelector = "span.mention";

    private static readonly HtmlSanitizer Sanitizer = CreateSanitizer();
    private static readonly HtmlParser Parser = new();
    private static readonly string[] Blocks = ["P", "LI", "BLOCKQUOTE", "PRE", "H1", "H2", "H3", "DIV"];

    public static ChatContent Parse(string html)
    {
        var document = Sanitizer.SanitizeDom(html);
        var body = document.Body!;
        var mentions = new List<ChatMentionItem>();
        foreach (var span in body.QuerySelectorAll(MentionSelector).ToList())
        {
            if (Read(span) is { } mention)
            {
                mentions.Add(mention);
                span.Replace(Canonical(document, span.GetAttribute("data-denotation-char") ?? Denotation(mention), mention));
            }
            else
            {
                span.Replace(document.CreateTextNode(span.TextContent));
            }
        }

        return new ChatContent(body.InnerHtml.Trim(), PlainText(body), mentions);
    }

    /// <summary>
    /// Whether <paramref name="content"/> asks the assistant in its text without the mention from the list (<c>@AI</c> typed and sent before the list offered it):
    /// outside of code, links and other mentions, as a word of its own.
    /// </summary>
    public static bool TypesAssistant(ChatContent content) =>
        content.Mentions.All(m => m.Kind != ChatMentionItem.Ai) && TypedAssistant().IsMatch(content.Text) && TypedAssistantNodes(Parser.ParseDocument("<body>" + content.Html)).Any();

    /// <summary>The content with every <c>@AI</c> of <see cref="TypesAssistant"/> as mention of the assistant.</summary>
    public static ChatContent MentionTypedAssistant(ChatContent content)
    {
        var document = Parser.ParseDocument("<body>" + content.Html);
        foreach (var node in TypedAssistantNodes(document).ToList())
        {
            var text = node.TextContent;
            var at = 0;
            foreach (Match match in TypedAssistant().Matches(text))
            {
                node.Parent!.InsertBefore(document.CreateTextNode(text[at..match.Index]), node);
                node.Parent.InsertBefore(Canonical(document, "@", ChatAi.Mention), node);
                at = match.Index + match.Length;
            }

            node.Parent!.InsertBefore(document.CreateTextNode(text[at..]), node);
            node.Parent.RemoveChild(node);
        }

        return Parse(document.Body!.InnerHtml);
    }

    private static IEnumerable<IText> TypedAssistantNodes(IDocument document) =>
        document.Body!.Descendants<IText>().Where(t => TypedAssistant().IsMatch(t.Data)
            && !t.Ancestors<IElement>().Any(e => e.TagName is "CODE" or "PRE" or "A" || (e.TagName == "SPAN" && e.ClassList.Contains("mention"))));

    [GeneratedRegex(@"(?<![\p{L}\p{N}_@.])@AI(?![\p{L}\p{N}_])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TypedAssistant();

    private static readonly MarkdownPipeline Markdown = new MarkdownPipelineBuilder().UseEmphasisExtras().UseAutoLinks().UseSoftlineBreakAsHardlineBreak().DisableHtml().Build();

    /// <summary>
    /// Markdown (the assistant's answers) as content of a message: raw HTML in it stays text, the sanitizer keeps what a message may have; an answer too long
    /// for a message is cut off.
    /// </summary>
    public static ChatContent FromMarkdown(string markdown)
    {
        var text = markdown.Trim();
        for (var length = Math.Min(text.Length, ChatLimits.TextLength); length > 0; length /= 2)
        {
            var part = length < text.Length ? text[..length].TrimEnd() + " …" : text;
            var content = Parse(Markdig.Markdown.ToHtml(part, Markdown));
            if (content.Html.Length <= ChatLimits.HtmlLength)
            {
                return content with { Mentions = [] };
            }
        }

        return Parse(FromText(text.Length > 1000 ? text[..1000] + " …" : text)) with { Mentions = [] };
    }

    /// <summary>A plain text message (the API without formatting) as HTML.</summary>
    public static string FromText(string text) =>
        "<p>" + WebUtility.HtmlEncode(text.Trim()).ReplaceLineEndings("<br>") + "</p>";

    public static IReadOnlyList<ChatMentionItem> Mentions(string? html) =>
        string.IsNullOrEmpty(html) ? [] : [.. Parser.ParseDocument("<body>" + html).Body!.QuerySelectorAll(MentionSelector).Select(Read).OfType<ChatMentionItem>()];

    /// <param name="userName">The current name of a mentioned person, null for an unknown one.</param>
    /// <param name="visible">Whether the reader may see a mentioned record; null renders every record as restricted.</param>
    public static string Render(string? html, string text, Func<Guid, string?> userName, Func<ChatMentionItem, bool>? visible)
    {
        if (string.IsNullOrEmpty(html))
        {
            return FromText(text);
        }

        var document = Parser.ParseDocument("<body>" + html);
        foreach (var span in document.Body!.QuerySelectorAll(MentionSelector).ToList())
        {
            span.Replace(Read(span) is { } mention ? Link(document, mention, userName, visible) : document.CreateTextNode(span.TextContent));
        }

        foreach (var link in document.Body.QuerySelectorAll("a[href]:not(.cw-mention)"))
        {
            link.SetAttribute("target", "_blank");
            link.SetAttribute("rel", "noopener noreferrer nofollow");
        }

        return document.Body.InnerHtml;
    }

    private static INode Link(IDocument document, ChatMentionItem mention, Func<Guid, string?> userName, Func<ChatMentionItem, bool>? visible)
    {
        if (mention.Kind == ChatMentionItem.User && Guid.TryParse(mention.Id, out var userId))
        {
            var person = document.CreateElement("a");
            person.ClassName = "cw-mention";
            person.SetAttribute("href", $"/people/{userId}");
            person.SetAttribute("data-user", userId.ToString());
            person.TextContent = "@" + (userName(userId) ?? mention.Label);
            return person;
        }

        if (mention.Kind == ChatMentionItem.Ai)
        {
            var ai = document.CreateElement("span");
            ai.ClassName = "cw-mention cw-ai";
            ai.TextContent = "@" + ChatAi.Mention.Label;
            return ai;
        }

        if (visible is null || !visible(mention))
        {
            var hidden = document.CreateElement("span");
            hidden.ClassName = "cw-mention cw-restricted";
            return hidden;
        }

        var record = document.CreateElement(mention.Url is null ? "span" : "a");
        record.ClassName = "cw-mention cw-entity";
        if (mention.Url is { } url)
        {
            record.SetAttribute("href", url);
        }

        record.SetAttribute("data-entity", mention.Provider ?? string.Empty);
        record.TextContent = "#" + mention.Label;
        return record;
    }

    private static ChatMentionItem? Read(IElement span)
    {
        if (span.GetAttribute("data-__data-json") is not { Length: > 0 } json)
        {
            return null;
        }

        try
        {
            var mention = JsonSerializer.Deserialize<ChatMentionItem>(json, JsonSerializerOptions.Web);
            return mention switch
            {
                { Kind: ChatMentionItem.User, Id: var id, Label: { Length: > 0 } } when Guid.TryParse(id, out _) => mention with { Provider = null, Url = null, Icon = null },
                { Kind: ChatMentionItem.Ai } => ChatAi.Mention,
                { Kind: ChatMentionItem.Entity, Id: { Length: > 0 and <= 200 }, Provider: { Length: > 0 and <= 100 }, Label: { Length: > 0 } } =>
                    mention with { Url = IsLocal(mention.Url) ? mention.Url : null, Icon = null },
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // only addresses inside the app; a mention must not lead elsewhere
    private static bool IsLocal(string? url) =>
        url is { Length: > 1 and <= 500 } && url[0] == '/' && url[1] != '/' && url[1] != '\\' && !url.Contains(':', StringComparison.Ordinal);

    private static string Denotation(ChatMentionItem mention) => mention.Kind is ChatMentionItem.User or ChatMentionItem.Ai ? "@" : "#";

    private static IElement Canonical(IDocument document, string denotation, ChatMentionItem mention)
    {
        var span = document.CreateElement("span");
        span.ClassName = "mention";
        span.SetAttribute("data-__type", MentionType);
        span.SetAttribute("data-denotation-char", denotation is "@" or "#" ? denotation : Denotation(mention));
        span.SetAttribute("data-id", mention.Id);
        span.SetAttribute("data-value", mention.Label);
        span.SetAttribute("data-__data-json", JsonSerializer.Serialize(mention, JsonSerializerOptions.Web));
        span.TextContent = Denotation(mention) + mention.Label;
        return span;
    }

    private static string PlainText(IElement body)
    {
        var text = new StringBuilder();
        Append(body, text);
        var plain = string.Join('\n', text.ToString().Split('\n').Select(l => l.TrimEnd())).Trim();
        while (plain.Contains("\n\n\n", StringComparison.Ordinal))
        {
            plain = plain.Replace("\n\n\n", "\n\n", StringComparison.Ordinal);
        }

        return plain.Length > ChatLimits.TextLength ? plain[..(ChatLimits.TextLength - 1)] + "…" : plain;
    }

    private static void Append(INode node, StringBuilder text)
    {
        foreach (var child in node.ChildNodes)
        {
            switch (child)
            {
                case IElement { TagName: "SPAN" } span when span.ClassList.Contains("mention"):
                    text.Append(Read(span) is { Kind: ChatMentionItem.User or ChatMentionItem.Ai } person ? "@" + person.Label : "#");
                    break;
                case IElement { TagName: "BR" }:
                    text.Append('\n');
                    break;
                case IElement element:
                    Append(element, text);
                    if (Blocks.Contains(element.TagName))
                    {
                        text.Append('\n');
                    }

                    break;
                default:
                    text.Append(child.TextContent);
                    break;
            }
        }
    }

    private static HtmlSanitizer CreateSanitizer()
    {
        var sanitizer = new HtmlSanitizer { KeepChildNodes = true, AllowDataAttributes = true };
        // unknown wrappers keep their text, code does not
        sanitizer.RemovingTag += (_, e) =>
        {
            if (e.Tag.TagName is "SCRIPT" or "STYLE" or "TEMPLATE" or "NOSCRIPT" or "IFRAME" or "OBJECT" or "SVG" or "MATH" or "TEXTAREA" or "SELECT")
            {
                e.Tag.TextContent = string.Empty;
            }
        };
        sanitizer.AllowedTags.Clear();
        foreach (var tag in new[] { "p", "br", "strong", "b", "em", "i", "u", "s", "strike", "code", "pre", "blockquote", "ul", "ol", "li", "a", "span", "h1", "h2", "h3" })
        {
            sanitizer.AllowedTags.Add(tag);
        }

        sanitizer.AllowedAttributes.Clear();
        sanitizer.AllowedAttributes.Add("href");
        sanitizer.AllowedAttributes.Add("class");
        sanitizer.AllowedClasses.Add("mention");
        sanitizer.AllowedCssProperties.Clear();
        sanitizer.AllowedSchemes.Clear();
        sanitizer.AllowedSchemes.Add("http");
        sanitizer.AllowedSchemes.Add("https");
        sanitizer.AllowedSchemes.Add("mailto");
        return sanitizer;
    }
}
