using System.Collections.Concurrent;
using System.Text.Json;
using Coworkee.Application.Ai;
using Coworkee.Core.Results;

namespace Coworkee.Extraction.Tests;

/// <summary>Answers structured requests with the queued answers in order; reads PDFs and pictures unless told otherwise.</summary>
public sealed class FakeStructuredAi : IAiStructuredGenerator
{
    private readonly ConcurrentQueue<Func<AiStructuredRequest, Result<AiStructuredAnswer>>> _answers = new();

    public ConcurrentQueue<AiStructuredRequest> Requests { get; } = new();

    public bool Available { get; set; } = true;

    public bool ReadsFiles { get; set; } = true;

    public void Reset()
    {
        _answers.Clear();
        Requests.Clear();
        (Available, ReadsFiles) = (true, true);
    }

    /// <summary>The next answer: an object that is serialized as the model's JSON.</summary>
    public FakeStructuredAi Answer(object value)
    {
        _answers.Enqueue(_ => new AiStructuredAnswer(JsonSerializer.SerializeToElement(value), "fake-model"));
        return this;
    }

    public FakeStructuredAi Fail(string message = "The AI provider could not answer.")
    {
        _answers.Enqueue(_ => Error.Unexpected("ai.provider", message));
        return this;
    }

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Task.FromResult(Available);

    public Task<bool> ReadsAsync(string contentType, CancellationToken cancellationToken) =>
        Task.FromResult(ReadsFiles && (contentType.StartsWith("image/", StringComparison.Ordinal) || contentType == "application/pdf"));

    public Task<Result<AiStructuredAnswer>> GenerateAsync(AiStructuredRequest request, CancellationToken cancellationToken)
    {
        Requests.Enqueue(request);
        return Task.FromResult(_answers.TryDequeue(out var answer) ? answer(request) : Error.Unexpected("ai.provider", "No answer queued."));
    }
}
