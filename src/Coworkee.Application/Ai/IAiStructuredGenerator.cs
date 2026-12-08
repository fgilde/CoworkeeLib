using System.Text.Json;
using Coworkee.Core.Results;

namespace Coworkee.Application.Ai;

/// <summary>
/// Answers of the app's configured AI model as JSON that matches a schema (structured output), for modules that use it without depending on the AI module
/// (e.g. document extraction). The request may carry files: pictures, and PDFs where the provider reads them, go to the model as files.
/// </summary>
public interface IAiStructuredGenerator
{
    /// <summary>Whether a provider, model and key are configured.</summary>
    Task<bool> IsAvailableAsync(CancellationToken cancellationToken);

    /// <summary>Whether the configured model takes files of <paramref name="contentType"/> itself (pictures; PDFs with Anthropic, OpenAI and Azure OpenAI).</summary>
    Task<bool> ReadsAsync(string contentType, CancellationToken cancellationToken);

    /// <summary>
    /// The model's answer as a JSON value of <see cref="AiStructuredRequest.Schema"/>. Expected failures (no model configured, the provider failing, an
    /// answer that is no JSON) come back as <see cref="Error"/>, never as exception.
    /// </summary>
    Task<Result<AiStructuredAnswer>> GenerateAsync(AiStructuredRequest request, CancellationToken cancellationToken);
}

/// <param name="Instructions">The system prompt.</param>
/// <param name="Input">The user turn: the text to work on.</param>
/// <param name="Schema">The JSON schema the answer must match.</param>
/// <param name="SchemaName">The schema's name for the provider (letters, digits, <c>_</c> and <c>-</c>).</param>
/// <param name="Files">Files of the user turn; those the model cannot read become a note naming them.</param>
public sealed record AiStructuredRequest(string Instructions, string Input, JsonElement Schema, string SchemaName = "result", IReadOnlyList<AiChatFile>? Files = null);

/// <param name="Model">The model that answered.</param>
public sealed record AiStructuredAnswer(JsonElement Value, string? Model);
