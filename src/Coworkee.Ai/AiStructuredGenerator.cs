using System.Text.Json;
using Coworkee.Application.Ai;
using Coworkee.Core.Results;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;

namespace Coworkee.Ai;

/// <summary>
/// Structured output of the saved model: the JSON schema goes to the provider as response format (OpenAI's json_schema, Anthropic's output format), the
/// answer is parsed as JSON. A provider that rejects the schema as output format (Anthropic allows at most 16 nullable or union-typed properties) is asked
/// once more with the schema in the instructions instead. A model that refuses the pictures of a request is asked once more without them.
/// </summary>
internal sealed class AiStructuredGenerator(AiConnections connections, IAiChatClientFactory clients, ILogger<AiStructuredGenerator> logger) : IAiStructuredGenerator
{
    private static readonly Error Unavailable = Error.Forbidden("ai.unavailable", "No AI model is configured; an administrator sets one up under AI settings.");

    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => (await connections.GetSavedAsync(cancellationToken)).IsComplete;

    public async Task<bool> ReadsAsync(string contentType, CancellationToken cancellationToken) =>
        await connections.GetSavedAsync(cancellationToken) is { IsComplete: true } connection && AiFiles.Reads(contentType, connection);

    public async Task<Result<AiStructuredAnswer>> GenerateAsync(AiStructuredRequest request, CancellationToken cancellationToken)
    {
        if (await connections.GetSavedAsync(cancellationToken) is not { IsComplete: true } connection)
        {
            return Unavailable;
        }

        List<ChatMessage> messages =
        [
            new(ChatRole.System, request.Instructions),
            new(ChatRole.User, [new TextContent(request.Input), .. AiFiles.Contents(request.Files, connection)]),
        ];
        var options = new ChatOptions { ResponseFormat = ChatResponseFormat.ForJsonSchema(request.Schema, request.SchemaName) };
        using var client = clients.Create(connection);
        var answer = await AskAsync(client, messages, options, cancellationToken);
        if (SchemaRejected(answer))
        {
            logger.LogInformation("The AI provider rejected the schema {Schema} as output format; it goes in the instructions instead", request.SchemaName);
            messages[0] = new ChatMessage(ChatRole.System, InstructionsWithSchema(request));
            options = new ChatOptions();
            answer = await AskAsync(client, messages, options, cancellationToken);
        }

        if (answer.Error?.Code == ProviderFailed && AiFiles.WithoutPictures(messages) is { } withoutPictures)
        {
            answer = await AskAsync(client, withoutPictures, options, cancellationToken);
        }

        return answer.IsSuccess ? new AiStructuredAnswer(answer.Value, connection.EffectiveModel) : answer.Error!;
    }

    private const string ProviderFailed = "ai.provider";

    // the provider names the schema when it refuses it (too many unions, an unsupported keyword); a refused picture or an overloaded model does not
    private static bool SchemaRejected(Result<JsonElement> answer) =>
        answer.Error is { Code: ProviderFailed } error && error.Message.Contains("schema", StringComparison.OrdinalIgnoreCase);

    internal static string InstructionsWithSchema(AiStructuredRequest request) =>
        $"""
        {request.Instructions}

        Answer with one JSON object only, no other text and no code fence. It follows this JSON schema:
        {request.Schema.GetRawText()}
        """;

    // a model without an output format may still wrap the object in a code fence or a sentence
    internal static string JsonPart(string text)
    {
        var (start, end) = (text.IndexOf('{'), text.LastIndexOf('}'));
        return start >= 0 && end > start ? text[start..(end + 1)] : text;
    }

    private async Task<Result<JsonElement>> AskAsync(IChatClient client, List<ChatMessage> messages, ChatOptions options, CancellationToken cancellationToken)
    {
        ChatResponse response;
        try
        {
            response = await client.GetResponseAsync(messages, options, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(exception, "The AI provider failed");
            return Error.Unexpected(ProviderFailed, $"The AI provider could not answer: {exception.Message}");
        }

        if (response.FinishReason == ChatFinishReason.Length)
        {
            return Error.Unexpected("ai.too_long", "The AI answer was cut off at the token limit.");
        }

        try
        {
            using var document = JsonDocument.Parse(JsonPart(response.Text));
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Error.Unexpected("ai.no_json", "The AI answer was no JSON.");
        }
    }
}
